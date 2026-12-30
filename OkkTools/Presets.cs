using System.IO;
using System.Text.Json;
namespace OkkTools;

public sealed class Presets
{
    public static readonly Dictionary<string,string> Modes=new(){
        ["remux"]="格式转换",["compress"]="视频压缩",["frames"]="提取序列帧",
        ["sequence"]="图片序列合成",["mux"]="音视频合并",["cut"]="视频剪切"
    };
    public static readonly string[] Encoders=["h264_nvenc","hevc_nvenc","av1_nvenc","libx264"];
    public static readonly string[] Speeds=["速度优先","均衡","质量优先"];
    public static string Root=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Okk Tools");
    static readonly string FileName=Path.Combine(Root,"presets.json");
    public Dictionary<string,Job> Named {get;set;}=new();
    public Dictionary<string,Job> Last {get;set;}=new();
    public Dictionary<string,string> Fixed {get;set;}=new();
    public Dictionary<string,Job> Quick {get;set;}=new();
    public static Job Default(string mode)=>mode switch{
        "frames"=>new(mode,"jpg"),"sequence"=>new(mode,Rate:"30"),"cut"=>new(mode,"copy",Speed:0),_=>new(mode)
    };
    public static string? Error {get;private set;}
    public static Presets Current {get;}=Read();
    static Presets Read(){
        try{
            if(File.Exists(FileName))return JsonSerializer.Deserialize<Presets>(File.ReadAllText(FileName))??throw new IOException("配置为空");
            var p=new Presets();
            string old=Path.Combine(Root,"sequence.json");
            if(File.Exists(old)&&JsonSerializer.Deserialize<Job>(File.ReadAllText(old)) is Job job)p.Last["sequence"]=job;
            return p;
        }catch(Exception ex){Error="预设库读取失败，已禁用写入："+ex.Message;return new();}
    }
    public void Save(string file){
        if(file==FileName&&Error!=null)throw new IOException(Error);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        string tmp=file+"."+Guid.NewGuid().ToString("N");
        try{File.WriteAllText(tmp,JsonSerializer.Serialize(this));File.Move(tmp,file,true);}
        finally{File.Delete(tmp);}
    }
    public void Commit()=>Save(FileName);
    public void Remember(Job job){
        if(!Preferences.Current.Remember)return;
        Last[job.Mode]=job;
        try{Commit();}catch(Exception ex){Error="无法保存参数："+ex.Message;}
    }
    public Job Resolve(string mode){
        if(Fixed.TryGetValue(mode,out var key)&&Named.TryGetValue(key,out var job)&&job.Mode==mode)return job;
        return Preferences.Current.Remember?Last.GetValueOrDefault(mode)??Default(mode):Default(mode);
    }
    public Job Shortcut(string verb)=>verb switch{
        "mp4" or "mkv" or "mov"=>new("remux",verb),
        "compress" or "frames"=>Quick.GetValueOrDefault(verb)??Default(verb),
        "audio" or "subtitle"=>Default(verb),
        _=>throw new ArgumentException("不支持的快捷操作")
    };
    public void Remove(string name){
        if(Named.Remove(name,out var job)&&Fixed.GetValueOrDefault(job.Mode)==name)Fixed.Remove(job.Mode);
    }
    public static void Validate(Job job){
        if(!Modes.ContainsKey(job.Mode))throw new IOException("未知功能");
        if(job.Mode is "compress" or "sequence"){
            if(!Encoders.Contains(job.Encoder)||job.Speed is <0 or >2||job.Quality is <0 or >51||job.Encoder!="libx264"&&job.Quality==0)
                throw new IOException("请检查编码器和质量值，CRF 为 0–51，CQ 为 1–51");
            if(job.Rate!=""||job.Mode=="sequence")Engine.ParseRate(job.Rate);
        }
        if(job.Mode=="frames"&&job.Format is not ("jpg" or "png"))throw new IOException("图片格式仅支持 JPG 或 PNG");
        if(job.Mode is "remux" or "sequence"&&!System.Text.RegularExpressions.Regex.IsMatch(job.Format,"^[a-zA-Z0-9]{1,12}$"))throw new IOException("扩展名无效");
    }
    public static string Describe(Job j)=>j.Mode switch{
        "compress" or "sequence"=>$"{(j.Mode=="sequence"?j.Format+" · ":"")}{j.Encoder} · {(j.Encoder=="libx264"?"CRF":"CQ")} {j.Quality} · {(j.Rate==""?"原帧率":j.Rate+" fps")}"+(j.Mode=="compress"?" · "+Speeds[j.Speed]:""),
        "cut"=>(j.Format=="copy"?"无损":"精准")+" · "+(j.Speed==0?"分别导出":"合并导出"),
        _=>j.Format.ToUpperInvariant()
    };
}
