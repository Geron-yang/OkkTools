using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.IO;
using Microsoft.Win32;
namespace OkkTools;

public partial class MuxWindow:Window
{
    record Item(Source Media){
        public override string ToString()=>Path.GetFileName(Media.Path);
    }
    readonly string[] initial;
    readonly List<Item> entries=[];
    CancellationTokenSource? running;
    internal bool Busy=>running!=null;
    string? output;
    Source? Video=>(Videos.SelectedItem as Item)?.Media;
    Source? Audio=>(Audios.SelectedItem as Item)?.Media;
    bool Ready=>Video!=null&&Audio!=null&&!Video.Path.Equals(Audio.Path,StringComparison.OrdinalIgnoreCase);
    public MuxWindow(string[] paths){
        initial=paths;InitializeComponent();Format.SelectedIndex=Presets.Current.Resolve("mux").Format=="mp4"?0:1;
        Status.Text="等待导入 · 支持 MP4、M4S、M4A、WebM 等，也可 Ctrl + V 粘贴";
    }
    void Init(object sender,RoutedEventArgs e){if(initial.Length>0)Import(initial);}
    void PresetsClick(object sender,RoutedEventArgs e){
        var dialog=new PresetWindow(new Job("mux",Format.SelectedIndex==0?"mp4":"mkv")){Owner=this};
        dialog.ShowDialog();if(dialog.Result!=null)Format.SelectedIndex=dialog.Result.Format=="mp4"?0:1;
    }
    void Pick(object sender,RoutedEventArgs e){
        var d=new OpenFileDialog{Multiselect=true,Title="选择视频与音频，可分次添加"};
        if(d.ShowDialog(this)==true)Import(d.FileNames);
    }
    void Folder(object sender,RoutedEventArgs e){
        var d=new OpenFolderDialog();
        if(d.ShowDialog(this)==true)Import([d.FolderName]);
    }
    void Dropped(object sender,DragEventArgs e){if(e.Data.GetData(DataFormats.FileDrop) is string[] f)Import(f);}
    void Keys(object sender,KeyEventArgs e){
        if(e.Key==Key.V&&Keyboard.Modifiers==ModifierKeys.Control&&Clipboard.ContainsFileDropList()){
            e.Handled=true;Import(Clipboard.GetFileDropList().Cast<string>().ToArray());
        }
    }
    void Clear(object sender,RoutedEventArgs e){
        entries.Clear();Videos.ItemsSource=Audios.ItemsSource=null;Refresh();
        Status.Text="等待导入";
    }
    void Changed(object sender,SelectionChangedEventArgs e){if(Warning!=null)Refresh();}
    void Refresh(){
        Reveal.Visibility=Visibility.Collapsed;Bar.Value=0;
        VideoInfo.Text=Video is {} v?$"{v.Video.codec_name}   ·   {v.Video.width} × {v.Video.height}   ·   {v.Seconds:0.##} 秒   ·   {v.Path}":"请选择包含画面的文件";
        AudioInfo.Text=Audio is {} a?$"{a.Select("audio").codec_name}   ·   {a.Seconds:0.##} 秒   ·   {a.Path}":"请选择包含声音的文件";
        var notes=new List<string>();
        if(Video!=null&&Audio!=null&&!Ready)notes.Add("请选择两个不同的源文件。");
        if(Ready&&Math.Abs(Video!.Seconds-Audio!.Seconds)>1)notes.Add($"时长相差 {Math.Abs(Video.Seconds-Audio.Seconds):0.##} 秒，将保留完整音视频，不自动裁切。");
        if(Video!=null&&Engine.HasSound(Video))notes.Add("视频文件内的原音轨不会写入成品。");
        if(Audio!=null&&Audio.Tracks.Count(t=>t.codec_type=="audio")>1)notes.Add("使用默认音轨，无默认标记时使用第一条。");
        Warning.Text=string.Join(" ",notes);
        if(running==null){Run.IsEnabled=Ready;Status.Text=Ready?"已就绪，请确认画面与声音来源。":"请补充或选择音视频来源。";}
    }
    async Task Work(Func<CancellationToken,Task> work){
        if(running!=null)return;
        using var request=new CancellationTokenSource();
        running=request;Body.IsEnabled=false;Run.Content="取消";Run.IsEnabled=true;Reveal.Visibility=Visibility.Collapsed;
        Bar.Value=0;Bar.IsIndeterminate=true;
        try{await work(request.Token);}
        catch(OperationCanceledException){Status.Text="已取消";}
        catch(Exception ex){Status.Text=ex.Message;}
        finally{running=null;Body.IsEnabled=true;Run.Content="开始合并";Run.IsEnabled=Ready;Bar.IsIndeterminate=false;}
    }
    static string[] Scan(string[] paths,CancellationToken token){
        string[] extensions=[".mp4",".m4s",".m4a",".webm",".opus",".aac",".mkv",".mov",".mp3",".flac",".wav",".ts",".ogg",".mka",".m4v",".flv",".avi"];
        var list=new List<string>();
        foreach(var path in paths){
            if(path.StartsWith(@"\\")||!Path.IsPathFullyQualified(path))throw new IOException("请选择本地文件");
            if(!Directory.Exists(path)){list.Add(path);continue;}
            foreach(var f in Directory.EnumerateFiles(path)){
                token.ThrowIfCancellationRequested();
                if(extensions.Contains(Path.GetExtension(f),StringComparer.OrdinalIgnoreCase))list.Add(f);
            }
        }
        return list.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(Engine.SortKey).ToArray();
    }
    async void Import(string[] paths){
        await Work(async token=>{
            Status.Text="正在识别媒体流…";
            var files=await Task.Run(()=>Scan(paths,token),token);
            var found=new List<Item>();
            var errors=new List<string>();
            foreach(var f in files){
                token.ThrowIfCancellationRequested();
                Status.Text="正在识别 "+Path.GetFileName(f);
                try{
                    var s=await Engine.ReadMedia(f,token);
                    if(Engine.HasPicture(s)||Engine.HasSound(s))found.Add(new Item(s));
                    else errors.Add(Path.GetFileName(f));
                }catch(Exception ex)when(ex is IOException or System.Text.Json.JsonException or FormatException){errors.Add(Path.GetFileName(f));}
            }
            token.ThrowIfCancellationRequested();
            if(found.Count==0)throw new IOException(files.Length==0?"目录中没有支持的媒体文件":"无法读取媒体流，分段文件可能缺少初始化信息："+string.Join("、",errors));
            if(paths.Any(Directory.Exists)||found.Count>1)entries.Clear();
            foreach(var x in found){
                entries.RemoveAll(old=>old.Media.Path.Equals(x.Media.Path,StringComparison.OrdinalIgnoreCase));
                entries.Add(x);
            }
            var videos=entries.Where(x=>Engine.HasPicture(x.Media)).ToArray();
            var audios=entries.Where(x=>Engine.HasSound(x.Media)).ToArray();
            var silent=videos.Where(x=>!Engine.HasSound(x.Media)).ToArray();
            var pure=audios.Where(x=>!Engine.HasPicture(x.Media)).ToArray();
            Videos.ItemsSource=videos;Audios.ItemsSource=audios;
            Videos.SelectedItem=silent.Length==1?silent[0]:videos.Length==1?videos[0]:null;
            Audios.SelectedItem=pure.Length==1?pure[0]:audios.Length==1&&!ReferenceEquals(audios[0],Videos.SelectedItem)?audios[0]:null;
            Refresh();
            Status.Text=(Ready?"已识别画面与声音，请确认后合并。":"请在上方选择两个不同的来源，或继续添加文件。")+
                (errors.Count==0?"":" 跳过无法识别的文件："+string.Join("、",errors));
        });
    }
    async void Start(object sender,RoutedEventArgs e){
        if(running!=null){running.Cancel();return;}
        if(!Ready)return;
        var v=Video!;var a=Audio!;
        await Work(async token=>{
            Status.Text="正在复制音视频流…";
            var duration=Math.Max(v.Seconds,a.Seconds);
            var progress=new Progress<string>(line=>{
                if(running?.Token!=token||duration<=0||!line.StartsWith("out_time_us=")||!long.TryParse(line[12..],out var us))return;
                Bar.IsIndeterminate=false;Bar.Value=Math.Clamp(us/1e6/duration,0,.999);
            });
            output=await Engine.Mux(v.Path,a.Path,Format.SelectedIndex==0?"mp4":"mkv",token,progress);
            Presets.Current.Remember(new Job("mux",Format.SelectedIndex==0?"mp4":"mkv"));
            Status.Text="已完成   "+output;Bar.Value=1;Reveal.Visibility=Visibility.Visible;
        });
    }
    void ShowFile(object sender,RoutedEventArgs e){
        if(output==null||!File.Exists(output)){Status.Text="文件已移动或删除";return;}
        try{System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe","/select,\""+output+"\""){UseShellExecute=true});}
        catch(Exception ex){Status.Text=ex.Message;}
    }
    void Leave(object? sender,System.ComponentModel.CancelEventArgs e){
        if(running!=null){e.Cancel=true;Status.Text="请先取消任务或等待完成";}
    }
}
