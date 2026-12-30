using System.Diagnostics;
using System.Runtime.InteropServices;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace OkkTools;

public record Track(int index, string codec_type, string codec_name, int width, int height,
    string avg_frame_rate, Dictionary<string,int>? disposition);
public record Source(string Path, double Seconds, Track[] Tracks)
{
    public Track Video => Tracks.First(t => t.codec_type=="video" && t.disposition?.GetValueOrDefault("attached_pic")!=1);
    public Track Select(string type) => Tracks.Where(t=>t.codec_type==type)
        .OrderByDescending(t=>t.disposition?.GetValueOrDefault("default")).FirstOrDefault()
        ?? throw new InvalidOperationException(type=="audio"?"没有音轨":"没有内封字幕");
}
public record Job(string Mode,string Format="mp4",string Encoder="h264_nvenc",int Quality=23,
    string Rate="",int Speed=1);

public sealed class OutputDeniedException(string path,Exception cause)
    : IOException($"当前进程无法在此位置创建输出：{path}。{cause.Message}",cause);

public static partial class Engine
{
    // Portable preview builds share a workspace with the existing Exports folder.
    public static string LocalOutput {
        get {
            var app=new DirectoryInfo(AppContext.BaseDirectory);
            if(app.Name.StartsWith("Preview-",StringComparison.OrdinalIgnoreCase) && app.Parent!=null){
                var exports=Path.Combine(app.Parent.FullName,"Exports");
                if(Directory.Exists(exports))return exports;
            }
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Okk Tools","Exports");
        }
    }

    public static void CheckWrite(string parent)
    {
        if(parent==LocalOutput)Directory.CreateDirectory(parent);
        if(!Directory.Exists(parent))throw new DirectoryNotFoundException(parent);
        var folder=ReserveFrames(parent,"OkkCheck-"+Guid.NewGuid().ToString("N"),default);
        try {
            using var file=new FileStream(Path.Combine(folder,"check.tmp"),FileMode.CreateNew,
                FileAccess.Write,FileShare.None,4096,FileOptions.DeleteOnClose);
            file.WriteByte(1);
        }finally{Directory.Delete(folder,false);}
    }

    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
    static extern bool CreateDirectoryW(string path, IntPtr securityAttributes);

    // Reserve a fresh folder atomically. Never reuse a user's existing directory.
    static string ReserveFrames(string parent,string stem,CancellationToken token)
    {
        for(int i=0;;i++){
            token.ThrowIfCancellationRequested();
            var leaf=i==0?stem:stem+"_"+i.ToString("000");
            if(string.IsNullOrWhiteSpace(leaf)||leaf.EndsWith('.')||leaf.EndsWith(' ')) continue;
            var path=Path.Combine(parent,leaf);
            if(CreateDirectoryW(path,IntPtr.Zero))return path;
            int error=Marshal.GetLastWin32Error();
            if(error is 80 or 183)continue;
            if(error==5)throw new OutputDeniedException(path,new System.ComponentModel.Win32Exception(error));
            throw new IOException($"无法创建序列帧目录：{path}。{new System.ComponentModel.Win32Exception(error).Message}（系统错误 {error}）。请检查源文件夹的写入权限。");
        }
    }

    static async Task<string> ExportFrames(string dir,string name,string format,List<string> args,
        CancellationToken token,IProgress<string>? progress,CommandRunner? control)
    {
        var folder=ReserveFrames(dir,name,token);
        try {
            args.Add(Path.Combine(folder.Replace("%","%%"),"%06d."+format));
            await Run("ffmpeg",args,token,progress,control:control);
            token.ThrowIfCancellationRequested();
            if(!File.Exists(Path.Combine(folder,"000001."+format)))throw new IOException("未生成首帧");
            return folder;
        } catch(Exception original) {
            try {
                for(int attempt=0;;attempt++){
                    try {
                        if(!Directory.Exists(folder))break;
                        if(File.GetAttributes(folder).HasFlag(FileAttributes.ReparsePoint))
                            throw new IOException("目录已被替换，停止清理");
                        foreach(var file in Directory.EnumerateFiles(folder))
                            if(Regex.IsMatch(Path.GetFileName(file),@"^[0-9]{6,}\."+format+"$"))File.Delete(file);
                        Directory.Delete(folder,false);
                        break;
                    }catch(Exception ex) when(attempt<4 && ex is IOException or UnauthorizedAccessException){
                        await Task.Delay(150*(attempt+1));
                    }
                }
            }catch(Exception cleanup){
                throw new IOException($"导出中断：{original.Message}\n清理未完成：{folder}。{cleanup.Message}",original);
            }
            if(original is OperationCanceledException)throw;
            if(original.Message.Contains("Permission denied",StringComparison.OrdinalIgnoreCase)
                || original is UnauthorizedAccessException)
                throw new OutputDeniedException(folder,original);
            throw new IOException($"序列帧导出失败：{folder}\n{original.Message}",original);
        }
    }

    static async Task<string> Run(string tool,List<string> args,CancellationToken token, IProgress<string>? progress=null,string[]? images=null,CommandRunner? control=null)
    {
        var start=new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory,"Media",tool+".exe"))
        { UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,RedirectStandardInput=images!=null,
          StandardErrorEncoding=System.Text.Encoding.UTF8,StandardOutputEncoding=System.Text.Encoding.UTF8 };
        foreach(var arg in args) start.ArgumentList.Add(arg);
        token.ThrowIfCancellationRequested();
        using var p=Process.Start(start) ?? throw new IOException("无法启动 "+tool);
        control?.Attach(p);
        try{
        using var stop=token.Register(()=>{try{p.Kill(true);}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}});
        var err=p.StandardError.ReadToEndAsync();
        var feed=images==null?Task.CompletedTask:FeedImages(p.StandardInput.BaseStream,images,token);
        string output="";
        if(progress==null) output=await p.StandardOutput.ReadToEndAsync();
        else while(await p.StandardOutput.ReadLineAsync() is string line) progress.Report(line);
        await p.WaitForExitAsync();
        var diagnostic=await err;
        try{await feed;}catch(IOException)when(p.ExitCode!=0&&diagnostic.Length>0){}
        token.ThrowIfCancellationRequested();
        if(p.ExitCode!=0) throw new IOException(diagnostic.Length>0?diagnostic:"处理失败 "+p.ExitCode);
        return output;
        }finally{control?.Attach(null);}
    }

    static readonly string[] Local=["-protocol_whitelist","file"];
    public static async Task<Source> ReadMedia(string path,CancellationToken token=default)
    {
        if(!Path.IsPathFullyQualified(path)||path.StartsWith(@"\\")||!File.Exists(path)) throw new IOException("请选择本地视频文件");
        var json=await Run("ffprobe",["-v","error","-show_streams","-show_format","-of","json",..Local,path],token);
        using var doc=JsonDocument.Parse(json);
        var root=doc.RootElement;
        var seconds=root.GetProperty("format").TryGetProperty("duration",out var d)?double.Parse(d.GetString()!,System.Globalization.CultureInfo.InvariantCulture):0;
        var source=new Source(path,seconds,root.GetProperty("streams").Deserialize<Track[]>()!);
        return source;
    }
    public static async Task<Source> Probe(string path,CancellationToken token=default)
    {
        var source=await ReadMedia(path,token);
        if(!source.Tracks.Any(t=>t.codec_type=="video" && t.disposition?.GetValueOrDefault("attached_pic")!=1))
            throw new IOException("没有可用的视频流");
        return source;
    }

    public static async Task<string> Execute(Source s,Job j,CancellationToken token,IProgress<string>? progress=null,string? outputDirectory=null,CommandRunner? control=null)
    {
        var dir=outputDirectory??Path.GetDirectoryName(s.Path)!;
        if(!Path.IsPathFullyQualified(dir)||dir.StartsWith(@"\\")||!Directory.Exists(dir))
            throw new IOException("请选择现有的本地输出目录");
        var name=Path.GetFileNameWithoutExtension(s.Path);
        var ext=Path.GetExtension(s.Path);
        bool frames=j.Mode=="frames";
        List<string> args=["-nostdin","-n","-hide_banner","-v","error","-xerror","-progress","pipe:1",..Local,"-i",s.Path];
        switch(j.Mode)
        {
            case "remux":
                if(!Regex.IsMatch(j.Format,@"^[a-zA-Z0-9]{1,12}$")) throw new IOException("请输入封装扩展名");
                ext="."+j.Format;
                if(!new[]{"mp4","mov","mkv","avi","webm","ts","flv","m4v","mxf","mpeg","mpg","ogv","vob","nut","asf","3gp","wmv","m2ts"}.Contains(j.Format,StringComparer.OrdinalIgnoreCase))
                    throw new IOException("此预览版暂不支持该封装格式");
                args.AddRange(["-map","0","-map_metadata","0","-map_chapters","0","-c","copy"]);
                break;
            case "compress":
                if(j.Quality is <0 or >51 || j.Encoder!="libx264" && j.Quality==0) throw new IOException("CRF 范围 0–51，CQ 范围 1–51");
                if(ext.Equals(".webm",StringComparison.OrdinalIgnoreCase)&&j.Encoder!="av1_nvenc") throw new IOException("WebM 不支持所选编码，请改选 AV1");
                bool cpu=j.Encoder=="libx264";
                var preset=(cpu?new[]{"fast","medium","slow"}:new[]{"p2","p4","p6"})[j.Speed];
                args.AddRange(["-map","0","-map_metadata","0","-map_chapters","0","-c","copy","-c:"+s.Video.index,j.Encoder,
                    "-preset:"+s.Video.index,preset]);
                if(!cpu) args.AddRange(["-rc:v","vbr","-b:v","0"]);
                args.AddRange([cpu?"-crf":"-cq",j.Quality.ToString()]);
                if(j.Rate!="") {
                    if(!Regex.IsMatch(j.Rate,@"^[0-9]+([./][0-9]+)?$")) throw new IOException("帧率格式无效");
                    args.AddRange(["-r:"+s.Video.index,j.Rate]);
                } else args.AddRange(["-fps_mode:"+s.Video.index,"passthrough"]);
                break;
            case "audio": case "subtitle":
                var track=s.Select(j.Mode);
                ext=track.codec_name switch{
                    "aac"=>".m4a","subrip"=>".srt","webvtt"=>".vtt","hdmv_pgs_subtitle"=>".sup",
                    "mp3" or "flac" or "opus" or "ac3" or "ass" or "eac3"=>"."+track.codec_name,
                    "mov_text"=>".mp4",_=>j.Mode=="audio"?".mka":".mks"};
                args.AddRange(["-map","0:"+track.index,"-c","copy"]);
                if(ext is ".mka" or ".mks") args.AddRange(["-f","matroska"]);
                break;
            case "frames":
                if(j.Format is not ("jpg" or "png")) throw new IOException("图片格式无效");
                ext="";
                args.AddRange(["-map","0:"+s.Video.index,"-fps_mode","passthrough","-start_number","1"]);
                if(j.Format=="jpg") args.AddRange(["-q:v","2"]);
                break;
            default: throw new ArgumentException("未知操作");
        }

        if(frames)return await ExportFrames(dir,name,j.Format,args,token,progress,control);
        var stage=Path.Combine(dir,".okk-"+Guid.NewGuid().ToString("N"));
        try {Directory.CreateDirectory(stage);}
        catch(UnauthorizedAccessException e){throw new OutputDeniedException(dir,e);}
        var temp=Path.Combine(stage,"output"+ext);
        try {
            args.Add(temp);
            await Run("ffmpeg",args,token,progress,control:control);
            if(new FileInfo(temp).Length==0) throw new IOException("未生成有效输出");
            for(int i=0;;i++){
                token.ThrowIfCancellationRequested();
                var dest=Path.Combine(dir,name+(i==0?"":"_"+i.ToString("000"))+ext);
                if(File.Exists(dest)||Directory.Exists(dest)) continue;
                try {
                    File.Move(temp,dest);
                    return dest;
                } catch(IOException) when(File.Exists(dest)||Directory.Exists(dest)) {}
            }
        } finally {
            if(Directory.Exists(stage)){
                if(File.Exists(temp)) File.Delete(temp);
                if(!Directory.EnumerateFileSystemEntries(stage).Any()) Directory.Delete(stage);
            }
        }
    }
}
