using System.IO;
namespace OkkTools;

public static partial class Engine
{
    public static bool HasPicture(Source s)=>s.Tracks.Any(t=>t.codec_type=="video"&&t.disposition?.GetValueOrDefault("attached_pic")!=1);
    public static bool HasSound(Source s)=>s.Tracks.Any(t=>t.codec_type=="audio");
    public static async Task<string> Mux(string video,string audio,string format,CancellationToken token,IProgress<string>? progress=null){
        RequireLocal(video);RequireLocal(audio);
        if(Path.GetFullPath(video).Equals(Path.GetFullPath(audio),StringComparison.OrdinalIgnoreCase))
            throw new IOException("请使用两个独立的文件");
        if(format is not ("mp4" or "mkv"))throw new IOException("请选择 MP4 或 MKV");
        var picture=await Probe(video,token);
        var sound=await ReadMedia(audio,token);
        var v=picture.Video;
        var a=sound.Select("audio");
        var dir=Path.GetDirectoryName(video)!;
        return await Produce(dir,Path.GetFileNameWithoutExtension(video),"."+format,token,async(temp,_)=>{
            List<string> args=["-nostdin","-n","-v","error","-xerror","-progress","pipe:1",..Local,"-i",video,
                ..Local,"-i",audio,"-map","0:"+v.index,"-map","1:"+a.index,"-c","copy","-map_chapters","-1"];
            if(format=="mp4")args.AddRange(["-movflags","+faststart"]);
            args.Add(temp);
            try{await Run("ffmpeg",args,token,progress);}
            catch(IOException ex)when(format=="mp4" && (ex.Message.Contains("not currently supported")||ex.Message.Contains("Could not find tag"))){
                throw new IOException("MP4 无法封装这组编码，请选择 MKV 重试。\n"+ex.Message,ex);
            }
            var check=await Probe(temp,token);
            if(check.Tracks.Length!=2||check.Video.codec_name!=v.codec_name||check.Select("audio").codec_name!=a.codec_name||
                check.Video.width!=v.width||check.Video.height!=v.height)
                throw new IOException("成品音视频轨道校验失败，未输出");
        });
    }
}
