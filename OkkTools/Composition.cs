using System.IO;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Media.Imaging;

namespace OkkTools;

public record FrameSet(string Label,string[] Files){
    public override string ToString()=>$"{Label}    ·    {Files.Length} 张";
}
public static partial class Engine
{
    static void RequireLocal(string path){
        if(!Path.IsPathFullyQualified(path)||path.StartsWith(@"\\")||path.Contains('\n')||path.Contains('\r'))
            throw new IOException("请选择本地文件");
    }
    public static string SortKey(string path)=>Regex.Replace(Path.GetFileName(path),@"[0-9]+",m=>m.Value.PadLeft(32,'0'));
    public static FrameSet[] Groups(string[] paths,bool first,CancellationToken token){
        if(paths.Length==0)return [];
        foreach(var p in paths)RequireLocal(p);
        var dir=Directory.Exists(paths[0])?paths[0]:Path.GetDirectoryName(paths[0])!;
        IEnumerable<string> files=first||Directory.Exists(paths[0])?Directory.EnumerateFiles(dir):paths;
        if(paths.Length>1&&paths.Any(f=>Directory.Exists(f)||!dir.Equals(Path.GetDirectoryName(f),StringComparison.OrdinalIgnoreCase)))
            throw new IOException("每次请导入一个目录，或同一目录内的多张图片");
        var candidates=new List<(string File,string Prefix,string Digits,string Suffix)>();
        var padded=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var f in files.Distinct(StringComparer.OrdinalIgnoreCase)){
            token.ThrowIfCancellationRequested();
            var ext=Path.GetExtension(f).ToLowerInvariant();
            if(ext is not (".png" or ".jpg" or ".jpeg"))continue;
            var stem=Path.GetFileNameWithoutExtension(f);
            var match=Regex.Match(stem,@"^(.*?)([0-9]+)([^0-9]*)$");
            if(match.Success){
                var n=match.Groups[2].Value;
                var prefix=match.Groups[1].Value;
                var suffix=match.Groups[3].Value+ext;
                if(n.StartsWith('0')&&n.Length>1)padded.Add(prefix+":"+n.Length+":"+suffix);
                candidates.Add((f,prefix,n,suffix));
            }else candidates.Add((f,"无编号图片 ","",ext));
        }
        var groups=new Dictionary<string,List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach(var (f,prefix,n,suffix) in candidates){
            token.ThrowIfCancellationRequested();
            var marker=n==""?"":padded.Contains(prefix+":"+n.Length+":"+suffix)?new string('#',n.Length):"#";
            var key=prefix+marker+suffix;
            if(!groups.TryGetValue(key,out var list))groups[key]=list=[];
            list.Add(f);
        }
        var sets=new List<FrameSet>();
        foreach(var (key,items) in groups.OrderBy(p=>p.Key)){
            var ordered=items.OrderBy(SortKey,StringComparer.OrdinalIgnoreCase).ToArray();
            int start=first?Array.FindIndex(ordered,f=>f.Equals(paths[0],StringComparison.OrdinalIgnoreCase)):0;
            if(start<0)continue;
            token.ThrowIfCancellationRequested();
            string label=key;
            try{
                var dimensions=Inspect(new FrameSet(key,[ordered[start]]),token);
                label+=$"    ·    {dimensions.Width} × {dimensions.Height}";
            }catch(IOException){label+="    ·    首图无法读取";}
            sets.Add(new FrameSet(label,ordered[start..]));
        }
        if(sets.Count==0)throw new IOException("未找到 JPG、JPEG 或 PNG 图片");
        return sets.ToArray();
    }
    public static (int Width,int Height) Inspect(FrameSet set,CancellationToken token){
        (int,int) size=default;
        var errors=new List<string>();
        foreach(var path in set.Files){
            token.ThrowIfCancellationRequested();
            RequireLocal(path);
            using var file=File.OpenRead(path);
            try{
                var frame=BitmapDecoder.Create(file,BitmapCreateOptions.DelayCreation,BitmapCacheOption.None).Frames[0];
                var dimensions=(frame.PixelWidth,frame.PixelHeight);
                if(size==default)size=dimensions;
                if(dimensions!=size)errors.Add($"{Path.GetFileName(path)}  {dimensions.PixelWidth} × {dimensions.PixelHeight}");
            }catch(Exception ex){throw new IOException($"无法读取 {Path.GetFileName(path)}：{ex.Message}");}
        }
        if(errors.Count>0)throw new IOException($"尺寸不一致，应为 {size.Item1} × {size.Item2}：\n"+string.Join("\n",errors));
        return size;
    }
    static async Task FeedImages(Stream stream,string[] files,CancellationToken token){
        await using var pipe=stream;
        foreach(var path in files){
            token.ThrowIfCancellationRequested();
            await using var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,65536,true);
            await input.CopyToAsync(pipe,token).ConfigureAwait(false);
        }
    }

    static async Task<string> Produce(string dir,string stem,string ext,CancellationToken token,
        Func<string,string,Task> render){
        var stage=ReserveFrames(dir,".okk-render-"+Guid.NewGuid().ToString("N"),token);
        string temp=Path.Combine(stage,"output"+ext),list=Path.Combine(stage,"inputs.txt");
        try{
            await render(temp,list);
            for(int n=0;;n++){
                token.ThrowIfCancellationRequested();
                var dest=Path.Combine(dir,stem+(n==0?"":"_"+n.ToString("000"))+ext);
                if(File.Exists(dest)||Directory.Exists(dest))continue;
                try{File.Move(temp,dest);return dest;}
                catch(IOException)when(File.Exists(dest)||Directory.Exists(dest)){}
            }
        }finally{
            File.Delete(list);File.Delete(temp);
            if(!Directory.EnumerateFileSystemEntries(stage).Any())Directory.Delete(stage);
        }
    }

    public static double ParseRate(string value){
        if(Regex.IsMatch(value,@"^[0-9]+([./][0-9]+)?$")){
            var parts=value.Split('/');
            var rate=double.Parse(parts[0],CultureInfo.InvariantCulture)/(parts.Length>1?double.Parse(parts[1],CultureInfo.InvariantCulture):1);
            if(double.IsFinite(rate)&&rate>0)return rate;
        }
        throw new IOException("请输入正数帧率，例如 30 或 24000/1001");
    }

    public static async Task<string> Sequence(FrameSet set,Job settings,CancellationToken token,IProgress<string>? progress=null){
        if(set.Files.Length==0)throw new IOException("请先选择一组图片");
        var dir=Path.GetDirectoryName(set.Files[0])!;
        var (w,h)=await Task.Run(()=>Inspect(set,token),token);
        var cpu=settings.Encoder=="libx264";
        if(!cpu&&settings.Encoder is not ("h264_nvenc" or "hevc_nvenc" or "av1_nvenc"))throw new IOException("编码器无效");
        if(settings.Quality is <0 or >51||!cpu&&settings.Quality==0)throw new IOException("CRF 范围 0–51，CQ 范围 1–51");
        if(!Regex.IsMatch(settings.Format,@"^(mp4|mov|mkv|avi|webm|ts|flv|m4v|mpeg|mpg|nut|asf|3gp|m2ts)$"))
            throw new IOException("不支持该封装格式");
        if(settings.Format=="webm"&&settings.Encoder!="av1_nvenc")throw new IOException("WebM 请选 AV1 编码器");
        if((w%2!=0||h%2!=0)&&!cpu)throw new IOException("奇数宽高请使用 libx264，保留原始尺寸");
        ParseRate(settings.Rate);
        var name=new DirectoryInfo(dir).Name;
        if(name.Contains(':'))name="sequence";
        return await Produce(dir,name,"."+settings.Format,token,async(temp,_)=>{
            List<string> args=["-nostdin","-n","-v","error","-xerror","-progress","pipe:1","-f","image2pipe",
                "-framerate",settings.Rate,"-c:v",Path.GetExtension(set.Files[0]).Equals(".png",StringComparison.OrdinalIgnoreCase)?"png":"mjpeg",
                "-noautorotate","-i","pipe:0","-an","-c:v",settings.Encoder,"-pix_fmt",w%2==0&&h%2==0?"yuv420p":"yuv444p"];
            if(!cpu)args.AddRange(["-rc","vbr","-b:v","0"]);
            args.AddRange([cpu?"-crf":"-cq",settings.Quality.ToString(),temp]);
            await Run("ffmpeg",args,token,progress,set.Files);
            var output=await Probe(temp,token);
            var count=await Run("ffprobe",["-v","error","-select_streams","v:0","-count_packets","-show_entries","stream=nb_read_packets","-of","csv=p=0",..Local,temp],token);
            if(output.Video.width!=w||output.Video.height!=h||output.Tracks.Any(t=>t.codec_type=="audio")||
                !int.TryParse(count.Split('\n')[0].Trim().TrimEnd(','),out var frames)||frames!=set.Files.Length)
                throw new IOException("输出尺寸、帧数或音轨校验失败，未提交结果");
        });
    }
}
