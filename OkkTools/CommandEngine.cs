using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace OkkTools;

public sealed record CommandRecord(string Command,string Input,string[] Outputs);
public sealed record CommandTick(string Key,string Value);

public sealed class CommandRunner
{
    [DllImport("shell32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern IntPtr CommandLineToArgvW(string text,out int count);
    [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr ptr);
    [DllImport("ntdll.dll")] static extern int NtSuspendProcess(IntPtr handle);
    [DllImport("ntdll.dll")] static extern int NtResumeProcess(IntPtr handle);

    public static readonly string[] Extensions=[".mp4",".mkv",".mov",".webm",".avi",".m4v",".m4s",".flv",".ts",".mts",".m2ts",".wmv",".mpeg",".mpg",".3gp",".vob",".mxf",".ogv",".asf"];
    static readonly Regex Vars=new(@"\{(input|input_dir|name|index|ext|output(?::[a-zA-Z0-9]{1,12})?)\}");
    static readonly Regex Target=new(@"^\{output(?::([a-zA-Z0-9]{1,12}))?\}$");
    public static IEnumerable<string> Collect(IEnumerable<string> paths){
        foreach(var path in paths){
            Local(path);
            if(Directory.Exists(path)){
                foreach(var file in Directory.EnumerateFiles(path))
                    if(Extensions.Contains(Path.GetExtension(file),StringComparer.OrdinalIgnoreCase))yield return file;
            }else if(File.Exists(path))yield return path;
            else throw new IOException("找不到文件："+path);
        }
    }
    static void Local(string text){
        if(Regex.IsMatch(text,@"(?i)(?:^|[=,;\s'""\[])((?:[a-z][a-z0-9+.-]+):(?:/{2})?|\\\\|//)")||
           Regex.IsMatch(text,@"(?i)(?:https?|rtmps?|rtsps?|srt|tcp|udp|ftp|smb|zmq|tls|rist|sctp|concat|crypto|pipe|data):")||
           text.Contains("://")||text.Contains(@"\\")||text.StartsWith("//"))
            throw new ArgumentException("命令模式只支持本地文件，不支持网络地址或管道。");
    }
    public static string[] Parse(string command){
        command=command.Trim();
        if(command.Length==0||command.IndexOfAny(['\n','\r','\0'])>=0)throw new ArgumentException("请填写单条 FFmpeg 命令");
        bool quote=false;int slashes=0;
        foreach(char c in command){
            if(c=='"'&&slashes%2==0)quote=!quote;
            if(!quote&&c is '|' or '&' or '>' or '<' or ';')throw new ArgumentException("不支持 shell 操作符，路径与滤镜请使用双引号。");
            slashes=c=='\\'?slashes+1:0;
        }
        if(quote)throw new ArgumentException("双引号未闭合");
        var ptr=CommandLineToArgvW(command,out int count);
        if(ptr==IntPtr.Zero)throw new IOException("命令格式无效");
        string[] words;
        try{words=Enumerable.Range(0,count).Select(i=>Marshal.PtrToStringUni(Marshal.ReadIntPtr(ptr,i*IntPtr.Size))!).ToArray();}
        finally{LocalFree(ptr);}
        if(words.Length<2||words[0].ToLowerInvariant() is not ("ffmpeg" or "ffmpeg.exe"))
            throw new ArgumentException("只接受以 ffmpeg 或 ffmpeg.exe 开头的命令");
        var args=words[1..];
        foreach(string a in args){
            Local(a);
            if(a is "-progress" or "-report" or "-stdin" or "-protocol_whitelist" or "-protocol_blacklist" or "-")
                throw new ArgumentException("命令模式不支持此参数："+a);
            if(a.Contains("{output")&&!Target.IsMatch(a))throw new ArgumentException("请单独使用 {output} 或 {output:mp4}，不要额外拼接路径。");
        }
        return args;
    }

    public static string Expand(string arg,string input,int index){
        return Vars.Replace(arg,m=>m.Groups[1].Value switch{
            "input"=>input,"name"=>Path.GetFileNameWithoutExtension(input),
            "ext"=>Path.GetExtension(input).TrimStart('.'),"input_dir"=>Path.GetDirectoryName(input)!,
            "index"=>index.ToString("000"),_=>m.Value});
    }
    public static bool NeedsFile(string[] args)=>args.Any(a=>Vars.IsMatch(a));
    public static string Quote(string text){
        if(text.Length>0&&!text.Any(c=>char.IsWhiteSpace(c)||"\"&|;<>".Contains(c)))return text;
        return "\""+Regex.Replace(text,@"(\\*)(""|$)",m=>new string('\\',m.Groups[1].Length*2)+(m.Groups[2].Length==0?"":"\\\""))+"\"";
    }

    readonly object gate=new();
    Process? child;
    internal void Attach(Process? process){lock(gate){child=process;Paused=false;}}
    public bool Paused{get;private set;}
    public bool Toggle(){
        lock(gate){
            if(child==null||child.HasExited)return false;
            var status=Paused?NtResumeProcess(child.Handle):NtSuspendProcess(child.Handle);
            if(status!=0)throw new IOException("无法切换暂停状态，系统返回 "+status);
            Paused=!Paused;
            return Paused;
        }
    }
    void Abort(){
        lock(gate){
            try{if(child!=null&&!child.HasExited)child.Kill(true);}
            catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
        }
    }

    public async Task<CommandRecord> Execute(string[] template,string input,int index,CancellationToken token,
        IProgress<CommandTick>? sink=null,Func<string,Task<bool>>? confirm=null){
        if(NeedsFile(template)&&string.IsNullOrEmpty(input))throw new ArgumentException("模板含变量，请先添加素材");
        var directory=input.Length==0?Environment.GetFolderPath(Environment.SpecialFolder.MyVideos):Path.GetDirectoryName(input)!;
        if(!Directory.Exists(directory))directory=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        Local(directory);
        var staged=new List<(string Temp,string Final)>();
        var actual=new List<string>();
        var display=new List<string>();
        var outputs=new List<string>();
        string? stage=null;
        try{
            for(int i=0;i<template.Length;i++){
                token.ThrowIfCancellationRequested();
                var arg=Expand(template[i],input,index);
                var match=Target.Match(template[i]);
                if(match.Success){
                    if(i>0&&template[i-1]=="-i")throw new ArgumentException("输出变量不能作为输入");
                    string ext=match.Groups[1].Success?"."+match.Groups[1].Value:Path.GetExtension(input);
                    if(!Regex.IsMatch(ext,@"^\.[a-zA-Z0-9]{1,12}$"))throw new IOException("请指定有效扩展名");
                    if(Regex.IsMatch(ext,@"(?i)^\.(m3u8|mpd|ism|ismv|f4m)$")||template.Any(x=>x is "segment" or "hls" or "dash" or "stream_segment" or "tee"))
                        throw new IOException("多文件封装需要手写输出路径");
                    string stem=Path.GetFileNameWithoutExtension(input);
                    int n=0;
                    do{arg=Path.Combine(directory,stem+(n==0?"":"_"+n.ToString("000"))+ext);n++;}
                    while(File.Exists(arg)||Directory.Exists(arg)||outputs.Contains(arg,StringComparer.OrdinalIgnoreCase));
                    stage??=Directory.CreateDirectory(Path.Combine(directory,".okk-command-"+Guid.NewGuid().ToString("N"))).FullName;
                    var temp=Path.Combine(stage,"out"+staged.Count+ext);
                    staged.Add((temp,arg));outputs.Add(arg);
                    actual.Add(temp);display.Add(arg);
                    continue;
                }
                Local(arg);
                if(arg=="-i"){
                    if(i+1==template.Length)throw new ArgumentException("缺少输入路径");
                    actual.AddRange(["-protocol_whitelist","file"]);
                }
                if(i==template.Length-1&&!arg.StartsWith('-')&&Path.HasExtension(arg)&&i>0&&template[i-1]!="-i")
                    outputs.Add(Path.GetFullPath(arg,directory));
                actual.Add(arg);display.Add(arg);
            }
            var command="ffmpeg "+string.Join(" ",display.Select(Quote));
            sink?.Report(new("command",command));
            var psi=new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory,"Media","ffmpeg.exe")){
                UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=directory,
                RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,
                StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8};
            foreach(var a in new[]{"-nostats","-progress","pipe:1"}.Concat(actual))psi.ArgumentList.Add(a);
            token.ThrowIfCancellationRequested();
            using var proc=Process.Start(psi)??throw new IOException("无法启动 FFmpeg");
            lock(gate){child=proc;Paused=false;}
            using var cancel=token.Register(Abort);
            var errors=new Queue<string>();
            async Task ReadLog(){
                var buffer=new char[2048];var pending=new StringBuilder();
                void Flush(){
                    string line=pending.ToString();pending.Clear();
                    if(line.Length==0)return;
                    sink?.Report(new("log",line));errors.Enqueue(line);if(errors.Count>6)errors.Dequeue();
                }
                int n;
                while((n=await proc.StandardError.ReadAsync(buffer.AsMemory()).ConfigureAwait(false))>0){
                    for(int j=0;j<n;j++){
                        if(buffer[j] is '\r' or '\n'){Flush();continue;}
                        pending.Append(buffer[j]);
                        if(pending.Length>=4096)Flush();
                    }
                    if(pending.ToString().Contains("Overwrite? [y/N]")){
                        var yes=confirm!=null&&await confirm(pending.ToString()).ConfigureAwait(false);
                        Flush();
                        if(!proc.HasExited)await proc.StandardInput.WriteLineAsync(yes?"y":"n").ConfigureAwait(false);
                    }
                }
                Flush();
            }
            async Task ReadProgress(){
                while(await proc.StandardOutput.ReadLineAsync().ConfigureAwait(false) is string line){
                    int sep=line.IndexOf('=');
                    if(sep>0)sink?.Report(new(line[..sep],line[(sep+1)..].Trim()));
                    else sink?.Report(new("log",line));
                }
            }
            try{
                var log=ReadLog();var progress=ReadProgress();
                await proc.WaitForExitAsync().ConfigureAwait(false);
                await Task.WhenAll(log,progress).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                if(proc.ExitCode!=0)throw new IOException(string.Join(Environment.NewLine,errors.DefaultIfEmpty("FFmpeg 退出码 "+proc.ExitCode)));
            }finally{lock(gate){child=null;Paused=false;}}
            foreach(var (temp,final) in staged){
                if(!File.Exists(temp)||new FileInfo(temp).Length==0)throw new IOException("没有生成有效输出文件");
                if(File.Exists(final)||Directory.Exists(final))throw new IOException("执行期间出现同名文件，未覆盖："+final);
            }
            token.ThrowIfCancellationRequested();
            foreach(var (temp,final) in staged)File.Move(temp,final);
            return new(command,input,outputs.ToArray());
        }finally{
            foreach(var entry in staged)File.Delete(entry.Temp);
            if(stage!=null&&Directory.Exists(stage)&&!Directory.EnumerateFileSystemEntries(stage).Any())Directory.Delete(stage);
        }
    }
}
