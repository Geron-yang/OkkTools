using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Shell;
using System.IO;
using Microsoft.Win32;

namespace OkkTools;

public partial class MainWindow : Window
{
    internal bool Busy=>active!=null;
    void SettingsClick(object sender,RoutedEventArgs e){
        new SettingsWindow(){Owner=this}.ShowDialog();
        if(source!=null){
            if(!Preferences.Current.Thumbnails){posterRequest?.Cancel();Poster.Source=null;}
            else if(Poster.Source==null&&posterRequest==null)_=UpdatePoster(source);
        }
    }
    internal void ImportFile(string path)=>LoadFile([path]);
    Job Snapshot()=>selected switch{
        0 or 2=>new Job(tools[selected].mode,Format.Text.Trim().ToLowerInvariant()),
        1=>new Job("compress",Encoder:Encoder.Text,Quality:int.TryParse(Quality.Text,out int q)?q:-1,Rate:Rate.Text=="原始"?"":Rate.Text,Speed:Speed.SelectedIndex),
        _=>Presets.Default(tools[selected].mode)
    };
    void Restore(Job job){
        if(selected==1){
            Encoder.SelectedItem=job.Encoder;Quality.Text=job.Quality.ToString();
            Rate.Text=job.Rate==""?"原始":job.Rate;Speed.SelectedIndex=job.Speed;
        }else if(selected is 0 or 2)Format.Text=job.Format;
    }
    void ManagePresets(object sender,RoutedEventArgs e){
        Job? current=selected is 0 or 1 or 2?Snapshot():null;
        var dialog=new PresetWindow(current){Owner=this};dialog.ShowDialog();
        if(dialog.Result is Job job)Restore(job);
    }
    void OpenCommands(object sender,RoutedEventArgs e){
        if(active==null)new CommandWindow(source==null?[]:[source.Path]){Owner=this}.ShowDialog();
    }
    void CommandDrop(object sender,DragEventArgs e){
        e.Handled=true;
        if(active==null&&e.Data.GetData(DataFormats.FileDrop) is string[] files)
            Dispatcher.InvokeAsync(()=>new CommandWindow(files){Owner=this}.ShowDialog());
    }
    readonly (string mode,string title,string hint,string icon)[] tools=[
        ("remux","格式转换","仅更换封装，不重新编码。可直接输入其他封装扩展名。","⇄"),
        ("compress","视频压缩","保持封装与分辨率，复制音频。质量数值越低，通常画质越高。","⇲"),
        ("frames","提取序列帧","全部画面逐帧保存至同名子目录，JPG 使用固定高质量。","▧"),
        ("audio","提取音频","复制默认音轨，没有默认音轨时使用第一条。","♫"),
        ("subtitle","提取字幕","复制默认内封字幕，没有默认字幕时使用第一条。","CC"),
        ("cut","视频剪切","在剪切窗口中预览、标记片段并调整导出顺序。","✂"),
        ("mux","音视频合并","画面和声音合成一个文件","♫+"),
        ("sequence","序列合成","图片序列合成视频","▤")];
    void Compose(int i,string[] files){
        if(active!=null)return;
        if(i==6)new MuxWindow(files){Owner=this}.ShowDialog();
        else new Composer(files){Owner=this}.ShowDialog();
    }
    CancellationTokenSource? posterRequest;
    void PreviewClick(object sender,RoutedEventArgs e){
        if(source!=null && active==null)new Editor(source,selected==5){Owner=this}.ShowDialog();
    }
    async Task UpdatePoster(Source s){
        using var request=new CancellationTokenSource();
        posterRequest=request;
        try{var bitmap=await Engine.Picture(s,0,240,request.Token); if(source==s)Poster.Source=bitmap;}
        catch(Exception ex){if(!request.IsCancellationRequested)PreviewButton.ToolTip=ex.Message;}
        finally{if(posterRequest==request)posterRequest=null;}
    }
    Source? source;
    int selected;
    CancellationTokenSource? active;
    bool exiting;
    public MainWindow()
    {
        InitializeComponent();
        TaskbarItemInfo=new TaskbarItemInfo();
        Encoder.ItemsSource=new[]{"h264_nvenc","hevc_nvenc","av1_nvenc","libx264"};
        Rate.ItemsSource=new[]{"原始","23.976","24","25","29.97","30","50","59.94","60","120"};
        Speed.ItemsSource=new[]{"速度优先","均衡","质量优先"};
        Encoder.SelectedIndex=Rate.SelectedIndex=0;
        Speed.SelectedIndex=1;
        string[] labels=["更换封装","调整画质与帧率","逐帧导出图片","保留原始音轨","导出内封字幕","截取多个片段","组合画面与声音","图片生成视频"];
        string[] glyphs=["\uE8AB","\uE73F","\uEB9F","\uE8D6","\uE7F0","\uE8C6","\uE8B8","\uE714"];
        foreach(var t in tools){
            int i=Cards.Children.Count;
            var panel=new StackPanel{Orientation=Orientation.Horizontal};
            var icon=new Border{Width=40,Height=40,CornerRadius=new CornerRadius(11),Margin=new Thickness(0,0,12,0),
                Child=new TextBlock{FontFamily=new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),Text=glyphs[i],FontSize=20,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center}};
            icon.SetResourceReference(BackgroundProperty,"Tint");
            icon.SetResourceReference(ForegroundProperty,"Accent");
            panel.Children.Add(icon);
            var words=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
            words.Children.Add(new TextBlock{Text=t.title,FontSize=16,FontWeight=FontWeights.SemiBold});
            var sub=new TextBlock{Text=labels[i],Margin=new Thickness(0,4,0,0),FontSize=12};
            sub.SetResourceReference(ForegroundProperty,"Muted");
            words.Children.Add(sub);panel.Children.Add(words);
            var b=new Button{Content=panel,Margin=new Thickness(6),Height=90,HorizontalContentAlignment=HorizontalAlignment.Left,Padding=new Thickness(14,8,6,8)};
            b.Click+=(_,_)=>{if(i>=6)Compose(i,[]);else Choose(i);};
            b.Drop+=(_,e)=>{
                if(active!=null)return;
                if(i<6){Choose(i);return;}
                e.Handled=true;
                if(e.Data.GetData(DataFormats.FileDrop) is string[] files)
                    Dispatcher.InvokeAsync(()=>Compose(i,files));
            };
            Cards.Children.Add(b);
        }
        Choose(Preferences.Current.StartPage);
    }
    void Choose(int i){
        selected=i;
        Action.Content=i==5?"打开剪切窗口":"开始处理";
        for(int k=0;k<tools.Length;k++){
            var button=(Button)Cards.Children[k];
            button.SetResourceReference(BackgroundProperty,k==i?"Tint":"Panel");
            button.SetResourceReference(ForegroundProperty,k==i?"Accent":"Text");
            button.SetResourceReference(BorderBrushProperty,k==i?"Accent":"Line");
        }
        Heading.Text=tools[i].title;
        Hint.Text=tools[i].hint;
        Formats.Visibility=i is 0 or 2?Visibility.Visible:Visibility.Collapsed;
        Options.Visibility=i==1?Visibility.Visible:Visibility.Collapsed;
        Format.IsEditable=i==0;
        Format.ItemsSource=i==0?new[]{"mp4","mkv","mov"}:new[]{"jpg","png"};
        Format.SelectedIndex=0;
        Restore(Presets.Current.Resolve(tools[i].mode));
        if(source!=null)Status.Text="就绪 · 重名文件将自动追加序号";
        Bar.Value=0;
    }
    void EncoderChanged(object sender,SelectionChangedEventArgs e)=>QualityLabel.Text=Encoder.SelectedIndex==3?"CRF":"CQ";
    void Pick(object sender,RoutedEventArgs e){
        OpenFileDialog dialog=new(){Title="选择一个本地视频"};
        if(dialog.ShowDialog()==true) LoadFile([dialog.FileName]);
    }
    void OnKey(object sender,KeyEventArgs e){
        if(active==null&&e.Key==Key.V&&Keyboard.Modifiers==ModifierKeys.Control&&Clipboard.ContainsFileDropList()){
            e.Handled=true;
            LoadFile(Clipboard.GetFileDropList().Cast<string>().ToArray());
        }
    }
    void OnDrop(object sender,DragEventArgs e){
        if(active==null&&e.Data.GetData(DataFormats.FileDrop) is string[] files)LoadFile(files);
    }
    CancellationToken Begin(){
        Manage.IsEnabled=Commands.IsEnabled=false;
        ShowResult.Visibility=Visibility.Collapsed;
        active=new();
        Workspace.IsEnabled=Action.IsEnabled=false;
        Cancel.Visibility=Visibility.Visible;
        Bar.Value=0;
        Bar.IsIndeterminate=true;
        TaskbarItemInfo.ProgressState=TaskbarItemProgressState.Indeterminate;
        return active.Token;
    }
    void End(){
        Manage.IsEnabled=Commands.IsEnabled=true;
        active?.Dispose();active=null;
        Bar.IsIndeterminate=false;
        TaskbarItemInfo.ProgressState=TaskbarItemProgressState.None;
        Workspace.IsEnabled=true;
        Action.IsEnabled=source!=null;
        Cancel.Visibility=Visibility.Collapsed;
        if(exiting)Close();
    }
    async void LoadFile(string[] files){
        if(files.Length!=1){Status.Text="请只导入一个视频";return;}
        posterRequest?.Cancel();
        Poster.Source=null;
        PreviewButton.Visibility=Visibility.Collapsed;
        source=null;
        Filename.Text=Path.GetFileName(files[0]);Info.Text="";
        Status.Text="读取视频信息…";
        try{
            source=await Engine.Probe(files[0],Begin());
            var v=source.Video;
            var rate=v.avg_frame_rate.Split('/');
            string fps=rate.Length==2 && double.TryParse(rate[1],out double den)&&den>0?(double.Parse(rate[0])/den).ToString("0.###"):"—";
            var size=new FileInfo(source.Path).Length;
            Info.Text=$"{v.codec_name}   ·   {v.width} × {v.height}   ·   {fps} fps   ·   {source.Seconds:0.##} 秒   ·   {size/1048576d:0.##} MB   ·   {(source.Seconds>0?size*8/source.Seconds/1000:0):0} kb/s";
            Status.Text="就绪 · 输出保存在源目录，重名自动编号";
            PreviewButton.Visibility=Visibility.Visible;
            PreviewButton.ToolTip="点击播放";
            if(Preferences.Current.Thumbnails)_=UpdatePoster(source);
        }catch(Exception ex){Status.Text=ex is OperationCanceledException?"已取消":ex.Message;}
        finally{End();}
    }
    async void Start(object sender,RoutedEventArgs e){
        if(source==null||active!=null)return;
        if(selected==5){PreviewClick(sender,e);return;}
        var s=source;
        var job=Snapshot();
        var token=Begin();
        Status.Text="正在处理…";
        try{
            var progress=new Progress<string>(line=>{
                if(active?.Token!=token||!line.StartsWith("out_time_us=")||s.Seconds<=0||!long.TryParse(line[12..],out var us))return;
                Bar.IsIndeterminate=false;
                Bar.Value=Math.Clamp(us/1e6/s.Seconds,0,.999);
                TaskbarItemInfo.ProgressState=TaskbarItemProgressState.Normal;
                TaskbarItemInfo.ProgressValue=Bar.Value;
                Status.Text=$"正在{tools[selected].title}   {Bar.Value:P0}";
            });
            string? output=null;
            string result;
            while(true){
                token.ThrowIfCancellationRequested();
                try{
                    result=await Engine.Execute(s,job,token,progress,output);
                    break;
                }catch(OutputDeniedException denied){
                    Status.Text=denied.Message;
                    if(output!=Engine.LocalOutput){
                        try {
                            Engine.CheckWrite(Engine.LocalOutput);
                            var answer=MessageBox.Show(this,denied.Message+"\n\n以下目录已通过写入测试，是否改存到这里？\n"+Engine.LocalOutput+
                                "\n\n是：使用此目录　否：自行选择　取消：停止任务",
                                "保存位置不可用",MessageBoxButton.YesNoCancel,MessageBoxImage.Warning);
                            if(answer==MessageBoxResult.Cancel)return;
                            if(answer==MessageBoxResult.Yes){
                                output=Engine.LocalOutput;
                                Status.Text="正在处理 · "+output;
                                continue;
                            }
                        }catch(Exception check){
                            Status.Text=denied.Message+"\n本地目录也无法写入："+check.Message;
                            MessageBox.Show(this,Status.Text,"写入检查失败");
                        }
                    }
                    var picker=new OpenFolderDialog{Title="选择本次任务的输出位置",InitialDirectory=Engine.LocalOutput};
                    if(picker.ShowDialog(this)!=true)return;
                    output=picker.FolderName;
                    Status.Text="正在处理 · "+output;
                }
            }
            Bar.Value=1;
            Status.Text="已完成   "+result;
            if(selected is 0 or 1 or 2)Presets.Current.Remember(job);
            lastOutput=job.Mode=="frames"?result:Path.GetDirectoryName(result);
            ShowResult.Visibility=Visibility.Visible;
        }catch(OperationCanceledException){Status.Text="已取消";}
        catch(Exception ex){Status.Text="处理失败   "+ex.Message;}
        finally{End();}
    }
    string? lastOutput;
    void OpenResult(object sender,RoutedEventArgs e){
        if(lastOutput==null||!Directory.Exists(lastOutput)){Status.Text="输出目录已移动或删除";return;}
        try{System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(lastOutput){UseShellExecute=true});}
        catch(Exception ex){Status.Text=ex.Message;}
    }
    void Stop(object sender,RoutedEventArgs e)=>active?.Cancel();
    void OnClosing(object? sender,System.ComponentModel.CancelEventArgs e){
        if(active==null){posterRequest?.Cancel();return;}
        e.Cancel=true;
        if(MessageBox.Show("终止当前任务并退出？","Okk Tools",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes){
            exiting=true;
            if(active!=null)active.Cancel();else e.Cancel=false;
        }
    }
}
