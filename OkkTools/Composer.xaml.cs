using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.IO;
using System.Text.Json;
using Microsoft.Win32;

namespace OkkTools;

public partial class Composer:Window
{
    readonly string[] initial;
    CancellationTokenSource? running;
    internal bool Busy=>running!=null;
    string? result;
    bool valid;
    string Caption=>"合成视频";
    public Composer(string[] files){
        initial=files;
        InitializeComponent();
        Heading.Text="图片序列合成视频";
        Title="Okk Tools · "+Heading.Text;
        Hint.Text="按文件名自然排序，跳过缺号。多组序列请选一组，保留原图尺寸，不添加音频。";
        Invite.Text="拖入图片文件夹或多张 JPG、JPEG、PNG";
        Pick.Content="选择图片";
        Go.Content=Caption;
        Rate.ItemsSource=new[]{"23.976","24","25","29.97","30","50","59.94","60","120"};
        Rate.SelectedIndex=4;
        Encoder.ItemsSource=new[]{"h264_nvenc","hevc_nvenc","av1_nvenc","libx264"};
        Format.ItemsSource=new[]{"mp4","mkv","mov","webm","avi","ts"};
        Encoder.SelectedIndex=Format.SelectedIndex=0;
        Reset();
        RestoreSettings(Presets.Current.Resolve("sequence"));
    }
    void RestoreSettings(Job job){
        try{
            if(job==null||!Encoder.Items.Contains(job.Encoder))return;
            Engine.ParseRate(job.Rate);
            Encoder.SelectedItem=job.Encoder;
            Rate.Text=job.Rate;Quality.Text=job.Quality.ToString();Format.Text=job.Format;
        }catch(Exception ex){Status.Text="已使用默认参数，读取上次配置失败："+ex.Message;}
    }
    void PresetsClick(object sender,RoutedEventArgs e){
        var dialog=new PresetWindow(new Job("sequence",Format.Text,Encoder.Text,int.TryParse(Quality.Text,out int q)?q:-1,Rate.Text)){Owner=this};
        dialog.ShowDialog();if(dialog.Result!=null)RestoreSettings(dialog.Result);
    }
    void ChangeQuality(object sender,SelectionChangedEventArgs e)=>QualityLabel.Text=Encoder.SelectedIndex==3?"CRF":"CQ";
    void Init(object sender,RoutedEventArgs e){if(initial.Length>0)Import(initial);}
    void SelectFolder(object sender,RoutedEventArgs e){
        var d=new OpenFolderDialog();
        if(d.ShowDialog(this)==true)Import([d.FolderName]);
    }
    void SelectFiles(object sender,RoutedEventArgs e)=>Browse(false);
    void SelectFirst(object sender,RoutedEventArgs e)=>Browse(true);
    void Browse(bool first){
        var d=new OpenFileDialog{Multiselect=!first,Filter="图片|*.jpg;*.jpeg;*.png"};
        if(d.ShowDialog(this)==true)Import(d.FileNames,first);
    }
    void FilesDropped(object sender,DragEventArgs e){
        if(e.Data.GetData(DataFormats.FileDrop) is string[] files)Import(files);
    }
    void KeyPressed(object sender,KeyEventArgs e){
        if(Keyboard.Modifiers==ModifierKeys.Control&&e.Key==Key.V&&Clipboard.ContainsFileDropList()){
            e.Handled=true;Import(Clipboard.GetFileDropList().Cast<string>().ToArray());
        }
    }
    async Task Work(Func<CancellationToken,Task> action){
        if(running!=null)return;
        using var request=new CancellationTokenSource();
        running=request;Body.IsEnabled=false;
        Go.Content="取消";Go.IsEnabled=true;Reveal.Visibility=Visibility.Collapsed;
        Bar.Value=0;Bar.IsIndeterminate=true;
        try{await action(request.Token);}
        catch(OperationCanceledException){Status.Text="已取消";}
        catch(Exception ex){Status.Text=ex.Message;}
        finally{
            running=null;Go.Content=Caption;Go.IsEnabled=valid;Body.IsEnabled=true;Bar.IsIndeterminate=false;
        }
    }
    async void Import(string[] paths,bool first=false){
        if(paths.Length==0||running!=null)return;
        await Work(async token=>{
            Status.Text="正在读取素材…";
            {
                Reset();Status.Text="正在识别序列…";
                var sets=await Task.Run(()=>Engine.Groups(paths,first,token),token);
                Empty.Visibility=Visibility.Collapsed;
                Groups.ItemsSource=sets;
                if(sets.Length==1){Groups.SelectedIndex=0;await Inspect(sets[0],token);}
                else Status.Text=$"发现 {sets.Length} 组图片，请从预览上方的列表选择一组";
            
            }
        });
    }
    async void GroupChanged(object sender,SelectionChangedEventArgs e){
        if(running==null&&Groups.SelectedItem is FrameSet set)await Work(token=>Inspect(set,token));
    }
    async Task Inspect(FrameSet set,CancellationToken token){
        valid=false;Poster.Source=null;ImageDetails.Text="";Summary.Text="";
        Status.Text="检查图片尺寸…";
        var size=await Task.Run(()=>Engine.Inspect(set,token),token);
        var bmp=new BitmapImage();
        using(var file=File.OpenRead(set.Files[0])){
            bmp.BeginInit();bmp.DecodePixelWidth=Math.Min(size.Width,750);bmp.CacheOption=BitmapCacheOption.OnLoad;bmp.StreamSource=file;bmp.EndInit();
        }
        Poster.Source=bmp;
        ImageDetails.Text=$"{set.Files.Length} 张   ·   {size.Width} × {size.Height}   ·   {Path.GetFileName(set.Files[0])} → {Path.GetFileName(set.Files[^1])}";
        var dir=new DirectoryInfo(Path.GetDirectoryName(set.Files[0])!);
        Summary.Text="保存至图片目录\n"+dir.FullName+"\n以文件夹名称命名，重名自动编号。";
        valid=true;Status.Text="尺寸一致，可以合成";
    }
    void Reset(){
        Groups.ItemsSource=null;Poster.Source=null;Empty.Visibility=Visibility.Visible;
        Summary.Text="默认 30 fps，使用图片文件夹名作为输出文件名。";
        valid=false;Status.Text="等待导入";Bar.Value=0;Reveal.Visibility=Visibility.Collapsed;
    }
    void Clear(object sender,RoutedEventArgs e){Reset();Go.IsEnabled=false;}
    async void Start(object sender,RoutedEventArgs e){
        if(running!=null){running.Cancel();return;}
        if(!valid)return;
        await Work(async token=>{
            Status.Text="正在检查并准备输出…";
            var set=Groups.SelectedItem as FrameSet;
            double duration=set!.Files.Length/Engine.ParseRate(Rate.Text);
            var progress=new Progress<string>(line=>{
                if(running?.Token!=token||duration<=0||!line.StartsWith("out_time_us=")||!long.TryParse(line[12..],out long us))return;
                Bar.IsIndeterminate=false;Bar.Value=Math.Clamp(us/1e6/duration,0,.999);
                Status.Text=$"{Caption}   {Bar.Value:P0}";
            });
            var job=new Job("sequence",Format.Text.Trim().ToLowerInvariant(),Encoder.Text,
                int.TryParse(Quality.Text,out int q)?q:-1,Rate.Text.Trim());
            result=await Engine.Sequence(set!,job,token,progress);
            Bar.Value=1;Status.Text="已完成   "+result;Reveal.Visibility=Visibility.Visible;
            Presets.Current.Remember(job);
        });
    }
    void OpenResult(object sender,RoutedEventArgs e){
        try{System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Path.GetDirectoryName(result!)!){UseShellExecute=true});}
        catch(Exception ex){Status.Text=ex.Message;}
    }
    void Leave(object? sender,System.ComponentModel.CancelEventArgs e){
        if(running!=null){e.Cancel=true;Status.Text="请先取消任务或等待完成";}
    }
}
