using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows.Media.Imaging;

namespace OkkTools;

public record Segment(double Start,double End)
{
    public static string Stamp(double t)=>TimeSpan.FromSeconds(Math.Round(t,6)).ToString(@"hh\:mm\:ss\.ffffff");
    public override string ToString()=>$"{Stamp(Start)}  →  {Stamp(End)}";
}

public static partial class Engine
{
    static string Number(double value)=>value.ToString("0.######",CultureInfo.InvariantCulture);
    public static async Task<BitmapSource> Picture(Source s,double at,int width,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var info=new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory,"Media","ffmpeg.exe")){
            RedirectStandardOutput=true,RedirectStandardError=true,UseShellExecute=false,CreateNoWindow=true};
        foreach(var arg in new[]{"-nostdin","-v","error","-ss",Number(at),"-protocol_whitelist","file","-i",s.Path,
            "-map","0:"+s.Video.index,"-frames:v","1","-vf",$"scale={width}:{width}:force_original_aspect_ratio=decrease",
            "-c:v","bmp","-f","image2pipe","pipe:1"})info.ArgumentList.Add(arg);
        using var proc=Process.Start(info)!;
        using var registration=token.Register(()=>{try{proc.Kill(true);}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}});
        using var data=new MemoryStream();
        var err=proc.StandardError.ReadToEndAsync();
        await proc.StandardOutput.BaseStream.CopyToAsync(data).ConfigureAwait(false);
        await proc.WaitForExitAsync().ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if(proc.ExitCode!=0||data.Length==0)throw new IOException("无法预览该帧 "+await err);
        data.Position=0;
        var bitmap=BitmapFrame.Create(data,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);
        bitmap.Freeze();
        return bitmap;
    }

    public static async Task<double[]> Times(Source s,CancellationToken token){
        var raw=await Run("ffprobe",["-v","error","-select_streams",s.Video.index.ToString(),"-show_entries",
            "packet=pts_time","-of","csv=p=0",..Local,s.Path],token).ConfigureAwait(false);
        var values=new List<double>();
        foreach(var line in raw.Split('\n')){
            if(double.TryParse(line.Split(',')[0],NumberStyles.Float,CultureInfo.InvariantCulture,out var t))values.Add(t);
        }
        values.Sort();
        if(values.Count==0)throw new IOException("无法获取帧时间戳");
        var offset=values[0];
        return values.Select(v=>Math.Round(v-offset,6)).Distinct().ToArray();
    }

    public static async Task<string[]> Cut(Source s,Segment[] cuts,bool precise,bool combined,CancellationToken token,
        IProgress<string>? progress=null){
        if(cuts.Length==0||cuts.Any(c=>!double.IsFinite(c.Start+c.End)||c.Start<0||c.End<=c.Start||c.End>s.Seconds+.000001))
            throw new ArgumentException("请检查片段起止时间");
        var dir=Path.GetDirectoryName(s.Path)!;
        var ext=Path.GetExtension(s.Path);
        if(precise && !new[]{".mp4",".mov",".mkv"}.Contains(ext,StringComparer.OrdinalIgnoreCase))
            throw new IOException("精准模式暂支持 MP4、MOV 和 MKV");
        var stage=ReserveFrames(dir,".okk-cut-"+Guid.NewGuid().ToString("N"),token);
        var temps=new List<string>();
        string Temp(string leaf){var file=Path.Combine(stage,leaf);temps.Add(file);return file;}
        var ready=new List<string>();
        string[] common=["-nostdin","-n","-hide_banner","-v","error","-xerror",..Local];
        try{
            var audio=s.Tracks.Any(t=>t.codec_type=="audio")?s.Select("audio"):null;
            if(precise){
                var groups=combined?new[]{cuts}:cuts.Select(c=>new[]{c}).ToArray();
                for(int g=0;g<groups.Length;g++){
                    progress?.Report($"精准编码 {g+1} / {groups.Length}");
                    var group=groups[g];
                    List<string> args=[..common];
                    var filters=new List<string>();
                    var inputs="";
                    for(int i=0;i<group.Length;i++){
                        var c=group[i];
                        args.AddRange(["-ss",Number(c.Start),"-t",Number(c.End-c.Start),"-i",s.Path]);
                        filters.Add($"[{i}:{s.Video.index}]setpts=PTS-STARTPTS[v{i}]");
                        inputs+=$"[v{i}]";
                        if(audio!=null){
                            filters.Add($"[{i}:{audio.index}]asetpts=PTS-STARTPTS[a{i}]");
                            inputs+=$"[a{i}]";
                        }
                    }
                    filters.Add(inputs+$"concat=n={group.Length}:v=1:a={(audio==null?0:1)}[outv]"+(audio==null?"":"[outa]"));
                    args.AddRange(["-filter_complex",string.Join(';',filters),"-map","[outv]","-c:v","libx264","-crf","18","-fps_mode","vfr"]);
                    if(audio!=null)args.AddRange(["-map","[outa]","-c:a","aac","-b:a","192k"]);
                    var dest=Temp($"exact{g}"+ext);
                    args.Add(dest);
                    await Run("ffmpeg",args,token);
                    ready.Add(dest);
                }
            }else{
                for(int i=0;i<cuts.Length;i++){
                    progress?.Report($"复制片段 {i+1} / {cuts.Length}");
                    var c=cuts[i];
                    var dest=Temp($"part{i}"+ext);
                    await Run("ffmpeg",[..common,"-ss",Number(c.Start),"-i",s.Path,"-t",Number(c.End-c.Start),
                        "-map","0","-c","copy","-avoid_negative_ts","make_zero",dest],token);
                    ready.Add(dest);
                }
                if(combined&&cuts.Length>1){
                    progress?.Report("合并片段");
                    var list=Temp("parts.txt");
                    await File.WriteAllLinesAsync(list,ready.Select(f=>"file "+Path.GetFileName(f)),token);
                    var dest=Temp("joined"+ext);
                    await Run("ffmpeg",[..common,"-f","concat","-safe","1","-i",list,"-map","0","-c","copy",dest],token);
                    ready.Clear();ready.Add(dest);
                }
            }
            foreach(var f in ready){
                var probe=await Probe(f,token);
                if(probe.Seconds<=0)throw new IOException("片段没有可播放时长");
            }
            token.ThrowIfCancellationRequested();
            var results=new List<string>();
            int n=0;
            foreach(var file in ready){
                while(true){
                    var output=Path.Combine(dir,Path.GetFileNameWithoutExtension(s.Path)+"_"+(++n).ToString("000")+ext);
                    if(File.Exists(output)||Directory.Exists(output))continue;
                    try{File.Move(file,output);results.Add(output);break;}
                    catch(IOException)when(File.Exists(output)||Directory.Exists(output)){}
                }
            }
            return results.ToArray();
        }finally{
            foreach(var file in temps)File.Delete(file);
            if(!Directory.EnumerateFileSystemEntries(stage).Any())Directory.Delete(stage);
        }
    }
}
