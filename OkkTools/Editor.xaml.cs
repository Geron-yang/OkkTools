using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace OkkTools;

public partial class Editor:Window
{
    readonly Source source;
    readonly ObservableCollection<Segment> clips=new();
    readonly CancellationTokenSource lifetime=new();
    readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromMilliseconds(60)};
    CancellationTokenSource? still,export;
    internal bool Busy=>export!=null;
    Task<double[]>? times;
    bool updating,failed;
    Point drag;
    double anchor;
    readonly Border cursor=new(){Width=2,Background=Brushes.White};
    public Editor(Source s,bool editing){
        source=s;
        InitializeComponent();
        Title=editing?"Okk Tools · 视频剪切":"Okk Tools · 视频预览";
        TitleText.Text=Path.GetFileName(s.Path);
        if(!editing){Sidebar.Visibility=Save.Visibility=Visibility.Collapsed;Width=990;MinWidth=710;}
        Clips.ItemsSource=clips;
        Restore(Presets.Current.Resolve("cut")); Speed.SelectedIndex=1;
        Seek.Maximum=Math.Max(0,s.Seconds);
        InPoint.Text=Segment.Stamp(0);OutPoint.Text=Segment.Stamp(s.Seconds);
        timer.Tick+=(_,_)=>SetPosition(Video.Position.TotalSeconds);
        SetPosition(0);
        clips.CollectionChanged+=(_,_)=>DrawMarks();
    }
    async void Init(object sender,RoutedEventArgs e){
        Video.Source=new Uri(source.Path);
        Video.Pause();
        RenderStill(0);
        var token=lifetime.Token;
        for(int i=0;i<9;i++){
            var image=new Image{Stretch=Stretch.UniformToFill,ClipToBounds=true};
            Strip.Children.Add(image);
            try{image.Source=await Engine.Picture(source,source.Seconds*i/9,144,token);}
            catch(OperationCanceledException){return;}
            catch(Exception ex){image.ToolTip=ex.Message;}
        }
    }
    void SetPosition(double value){
        updating=true;
        Seek.Value=Math.Clamp(value,0,Seek.Maximum);
        updating=false;
        Canvas.SetLeft(cursor,Seek.Value/Math.Max(.001,Seek.Maximum)*Marks.ActualWidth);
        Clock.Text=Segment.Stamp(Seek.Value)[..12]+" / "+Segment.Stamp(source.Seconds)[..12];
    }
    async void RenderStill(double at){
        still?.Cancel();
        using var req=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        still=req;
        try{
            await Task.Delay(85,req.Token);
            var bmp=await Engine.Picture(source,Math.Max(0,Math.Min(source.Seconds-.001,at)-.00001),850,req.Token);
            if(!req.IsCancellationRequested)Still.Source=bmp;
        }catch(OperationCanceledException){}
        catch(Exception ex){Still.ToolTip=ex.Message;}
        finally{if(still==req)still=null;}
    }
    void Pause(){timer.Stop();Video.Pause();PlayButton.Content="播放";}
    void Go(double at){
        Pause();SetPosition(at);
        Video.Position=TimeSpan.FromSeconds(Seek.Value);
        RenderStill(Seek.Value);
    }
    void Moved(object sender,RoutedPropertyChangedEventArgs<double> e){if(!updating&&IsLoaded)Go(e.NewValue);}
    double At(MouseEventArgs e)=>Math.Clamp(e.GetPosition(Strip).X/Strip.ActualWidth,0,1)*source.Seconds;
    void Jump(object sender,MouseButtonEventArgs e){
        anchor=At(e);Go(anchor);
        if(Sidebar.IsVisible)Strip.CaptureMouse();
    }
    void Sweep(object sender,MouseEventArgs e){
        if(!Strip.IsMouseCaptured)return;
        var at=At(e);
        if(Math.Abs(at-anchor)*Strip.ActualWidth<=source.Seconds*3)return;
        Go(at);
        var c=new Segment(Math.Min(at,anchor),Math.Max(at,anchor));
        InPoint.Text=Segment.Stamp(c.Start);OutPoint.Text=Segment.Stamp(c.End);
        DrawMarks(c);
    }
    void FinishSweep(object sender,MouseButtonEventArgs e)=>Strip.ReleaseMouseCapture();
    void ResizeMarks(object sender,SizeChangedEventArgs e)=>DrawMarks();
    void DrawMarks(Segment? draft=null){
        Marks.Children.Clear();
        double scale=Marks.ActualWidth/Math.Max(.001,source.Seconds);
        void Block(Segment c,Brush brush,string label){
            var box=new Border{Width=Math.Max(1,(c.End-c.Start)*scale),Height=Marks.ActualHeight,
                BorderBrush=brush,BorderThickness=new Thickness(2),Background=new SolidColorBrush(Color.FromArgb(68,34,100,236)),
                Child=new TextBlock{Text=label,Foreground=Brushes.White,FontWeight=FontWeights.Bold}};
            Canvas.SetLeft(box,c.Start*scale);Marks.Children.Add(box);
        }
        for(int i=0;i<clips.Count;i++)Block(clips[i],i==Clips.SelectedIndex?Brushes.Gold:Brushes.DeepSkyBlue,(i+1).ToString());
        if(draft!=null)Block(draft,Brushes.LimeGreen,"+");
        cursor.Height=Marks.ActualHeight;Canvas.SetLeft(cursor,Seek.Value*scale);Marks.Children.Add(cursor);
    }
    void Play(object sender,RoutedEventArgs e){
        if(failed)return;
        if(timer.IsEnabled){Pause();return;}
        if(Seek.Value>=Seek.Maximum-.001)SetPosition(0);
        still?.Cancel();Still.Source=null;
        Video.Position=TimeSpan.FromSeconds(Seek.Value);
        Video.Play();PlayButton.Content="暂停";timer.Start();
    }
    void Failed(object sender,ExceptionRoutedEventArgs e){
        failed=true;timer.Stop();PlayButton.IsEnabled=false;
        Message.Text="系统播放器无法播放此编码，可用时间轴和逐帧预览。";
        RenderStill(Seek.Value);
    }
    void Ended(object sender,RoutedEventArgs e){Pause();SetPosition(source.Seconds);}
    void SetSpeed(object sender,SelectionChangedEventArgs e){
        if(Speed.SelectedIndex>=0)Video.SpeedRatio=(Speed.SelectedIndex+1)*.5;
    }
    async Task Step(int delta){
        Pause();
        try{
            var stamps=await(times??=Engine.Times(source,lifetime.Token));
            if(lifetime.IsCancellationRequested)return;
            int i=Array.BinarySearch(stamps,Math.Round(Seek.Value,6));
            int target=i>=0?i+delta:~i+(delta<0?-1:0);
            Go(stamps[Math.Clamp(target,0,stamps.Length-1)]);
        }catch(OperationCanceledException){}
        catch(Exception ex){Message.Text=ex.Message;}
    }
    async void Previous(object sender,RoutedEventArgs e)=>await Step(-1);
    async void Next(object sender,RoutedEventArgs e)=>await Step(1);
    void MarkIn(object sender,RoutedEventArgs e)=>InPoint.Text=Segment.Stamp(Seek.Value);
    void MarkOut(object sender,RoutedEventArgs e)=>OutPoint.Text=Segment.Stamp(Seek.Value);
    Segment? Read(){
        if(TimeSpan.TryParse(InPoint.Text,System.Globalization.CultureInfo.InvariantCulture,out var a)&&
           TimeSpan.TryParse(OutPoint.Text,System.Globalization.CultureInfo.InvariantCulture,out var b)&&
           a>=TimeSpan.Zero&&b>a&&b.TotalSeconds<=source.Seconds+.000001)return new(a.TotalSeconds,b.TotalSeconds);
        Message.Text="请输入时:分:秒.小数，出点须晚于入点且不超过视频时长。";return null;
    }
    void Add(object sender,RoutedEventArgs e){
        if(Read() is Segment c){clips.Add(c);Clips.SelectedIndex=clips.Count-1;Message.Text="已添加片段。修改时间后请点更新或添加。";}
    }
    void Update(object sender,RoutedEventArgs e){
        int i=Clips.SelectedIndex;
        if(i<0){Message.Text="请先选择片段";return;}
        if(Read() is Segment c){clips[i]=c;Clips.SelectedIndex=i;Message.Text="已更新";}
    }
    void SelectClip(object sender,SelectionChangedEventArgs e){
        DrawMarks();
        if(Clips.SelectedItem is Segment c){InPoint.Text=Segment.Stamp(c.Start);OutPoint.Text=Segment.Stamp(c.End);Go(c.Start);}
    }
    void MoveClip(int to){
        int from=Clips.SelectedIndex;
        if(from>=0&&to>=0&&to<clips.Count){clips.Move(from,to);Clips.SelectedIndex=to;}
    }
    void Up(object sender,RoutedEventArgs e)=>MoveClip(Clips.SelectedIndex-1);
    void Down(object sender,RoutedEventArgs e)=>MoveClip(Clips.SelectedIndex+1);
    void Remove(object sender,RoutedEventArgs e){if(Clips.SelectedIndex>=0)clips.RemoveAt(Clips.SelectedIndex);}
    void DragStart(object sender,MouseButtonEventArgs e)=>drag=e.GetPosition(Clips);
    void DragMoveClip(object sender,MouseEventArgs e){
        if(e.LeftButton==MouseButtonState.Pressed&&Clips.SelectedIndex>=0&&(e.GetPosition(Clips)-drag).Length>7)
            DragDrop.DoDragDrop(Clips,new DataObject("OkkClip",true),DragDropEffects.Move);
    }
    void DropClip(object sender,DragEventArgs e){
        if(e.Data.GetDataPresent("OkkClip")&&ItemsControl.ContainerFromElement(Clips,(DependencyObject)e.OriginalSource) is ListBoxItem item)
            MoveClip(Clips.ItemContainerGenerator.IndexFromContainer(item));
    }
    void Explain(object sender,SelectionChangedEventArgs e)=>Note.Text=Mode.SelectedIndex==0?
        "直接复制流，实际切点可能移至附近关键帧。":"仅 MP4 / MOV / MKV。输出 H.264 及默认音轨 AAC，不含其他轨道或字幕。";
    Job ClipSettings()=>new Job("cut",Mode.SelectedIndex==0?"copy":"exact",Speed:Grouping.SelectedIndex);
    void Restore(Job job){Mode.SelectedIndex=job.Format=="copy"?0:1;Grouping.SelectedIndex=job.Speed;}
    void PresetsClick(object sender,RoutedEventArgs e){
        var dialog=new PresetWindow(ClipSettings()){Owner=this};dialog.ShowDialog();
        if(dialog.Result!=null)Restore(dialog.Result);
    }
    async void Export(object sender,RoutedEventArgs e){
        if(export!=null){export.Cancel();return;}
        if(clips.Count==0){Message.Text="请先添加片段，再导出。";return;}
        if(Read() is not Segment edit)return;
        if(Clips.SelectedItem is Segment selected && selected!=edit){Message.Text="时间已变更，请先更新选中片段或添加新片段。";return;}
        Pause();
        Body.IsEnabled=false;Save.Content="取消导出";Reveal.Visibility=Visibility.Collapsed;
        using var request=new CancellationTokenSource();
        export=request;
        try{
            var paths=await Engine.Cut(source,clips.ToArray(),Mode.SelectedIndex==1,Grouping.SelectedIndex==1,request.Token,
                new Progress<string>(m=>{if(export==request)Message.Text=m;}));
            Message.Text=$"已导出 {paths.Length} 个文件 · "+paths[0];
            Presets.Current.Remember(ClipSettings());
            Reveal.Visibility=Visibility.Visible;
        }catch(OperationCanceledException){Message.Text="已取消导出";}
        catch(Exception ex){Message.Text=ex.Message;}
        finally{export=null;Body.IsEnabled=true;Save.Content="导出片段";}
    }
    void ShowFolder(object sender,RoutedEventArgs e){
        try{System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Path.GetDirectoryName(source.Path)!){UseShellExecute=true});}
        catch(Exception ex){Message.Text=ex.Message;}
    }
    void Leave(object? sender,System.ComponentModel.CancelEventArgs e){
        if(export!=null){e.Cancel=true;Message.Text="请先取消导出或等待完成";return;}
        lifetime.Cancel();timer.Stop();Video.Close();
    }
}
