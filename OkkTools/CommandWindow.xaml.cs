using Microsoft.Win32;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Threading;

namespace OkkTools;

public class CommandLibrary
{
    public Dictionary<string,string> Templates {get;set;}=new();
    public List<CommandRecord> History {get;set;}=[];
    public static string Location=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Okk Tools","commands.json");
    public static CommandLibrary Load(string file)=>File.Exists(file)?JsonSerializer.Deserialize<CommandLibrary>(File.ReadAllText(file))??throw new IOException("命令库为空"):new();
    public void Save(string file){
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var temp=file+"."+Guid.NewGuid().ToString("N");
        try{File.WriteAllText(temp,JsonSerializer.Serialize(this));File.Move(temp,file,true);}
        finally{File.Delete(temp);}
    }
}

public partial class CommandWindow:Window
{
    sealed class Row(string file,int n){
        public string FilePath=>file;
        public string Index=>n.ToString("000");
        public string Label=>file==""?"独立命令":Path.GetFileName(file);
        public string State{get;set;}="等待";
        public string Result{get;set;}="";
        public Queue<string> LogLines{get;}=new();
        public string? Command;
    }
    readonly Dictionary<string,string> defaults=new(){
        ["内置 · 无损封装 MKV"]="ffmpeg -i \"{input}\" -map 0 -c copy \"{output:mkv}\"",
        ["内置 · H.264 软件压缩"]="ffmpeg -i \"{input}\" -map 0:v:0 -map 0:a? -c:v libx264 -crf 23 -fps_mode passthrough -c:a copy \"{output:mp4}\"",
        ["内置 · NVIDIA H.264 压缩"]="ffmpeg -i \"{input}\" -map 0:v:0 -map 0:a? -c:v h264_nvenc -rc vbr -cq 23 -b:v 0 -fps_mode passthrough -c:a copy \"{output:mp4}\"",
        ["内置 · 提取音频 MKV 音频文件"]="ffmpeg -i \"{input}\" -map 0:a:0 -c:a copy \"{output:mka}\""
    };
    CommandLibrary library=new();
    readonly List<string> files=[];
    readonly string[] initial;
    readonly string libraryPath;
    readonly CommandRunner runner=new();
    readonly Stopwatch watch=new();
    readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromMilliseconds(300)};
    readonly List<Row> rows=[];
    CancellationTokenSource? current;
    bool busy,exiting,loading,libraryFailed;
    internal bool Busy=>busy||loading;
    Row? item;
    double seconds,elapsed;
    string fps="",speed="";
    string Verbose=>string.Join(Environment.NewLine,(Table.SelectedItem as Row)?.LogLines??new Queue<string>());
    public CommandWindow(string[] paths,string? storage=null){
        libraryPath=storage??CommandLibrary.Location;
        initial=paths;
        InitializeComponent();
        TaskbarItemInfo=new TaskbarItemInfo();
        Variables.Text="{input} 文件路径     {name} 文件名     {ext} 扩展名     {input_dir} 目录     {index} 序号     {output} 自动路径     {output:mp4} 指定格式";
        Code.Text=defaults.First().Value;
        Details.IsExpanded=Preferences.Current.Logs;
        timer.Tick+=(_,_)=>Tick();
        Status.Text="选择模板或直接输入一条 FFmpeg 命令";
        Stats.Text="手写完整路径时可以不添加文件。双击成功项可定位成品。";
    }
    async void Init(object sender,RoutedEventArgs e){
        try{library=CommandLibrary.Load(libraryPath);}
        catch(Exception ex){libraryFailed=true;Status.Text="命令库读取失败，已停止写入："+ex.Message;}
        ListTemplates();
        Templates.SelectedIndex=0;
        if(initial.Length>0)await Import(initial);
    }
    void SaveLibrary(){
        if(libraryFailed)throw new IOException("原命令库无法读取，已禁止覆盖");
        library.Save(libraryPath);
    }
    void ListTemplates(){
        Templates.ItemsSource=defaults.Keys.Concat(library.Templates.Keys.OrderBy(x=>x)).ToArray();
        Templates.SelectedIndex=-1;
    }
    void ChooseTemplate(object sender,SelectionChangedEventArgs e){
        if(Templates.SelectedItem is not string key)return;
        TemplateName.Text=defaults.ContainsKey(key)?"":key;
        Code.Text=defaults.TryGetValue(key,out var preset)?preset:library.Templates[key];
        Code.CaretIndex=Code.Text.Length;
        Suggestions.IsOpen=false;
    }
    void SaveTemplate(object sender,RoutedEventArgs e){
        try{
            var name=TemplateName.Text.Trim();
            if(name.Length==0||defaults.ContainsKey(name))throw new IOException("请填写新的模板名称");
            CommandRunner.Parse(Code.Text);
            if(library.Templates.ContainsKey(name)&&MessageBox.Show(this,"更新模板「"+name+"」？","保存模板",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
            library.Templates[name]=Code.Text.Trim();SaveLibrary();ListTemplates();Templates.SelectedItem=name;
            Status.Text="模板已保存";
        }catch(Exception ex){Status.Text=ex.Message;}
    }
    void RemoveTemplate(object sender,RoutedEventArgs e){
        if(Templates.SelectedItem is not string name||!library.Templates.ContainsKey(name)){Status.Text="请先选中自定义模板";return;}
        if(MessageBox.Show(this,"删除模板「"+name+"」？","模板",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
        try{library.Templates.Remove(name);SaveLibrary();ListTemplates();TemplateName.Clear();Status.Text="已删除模板";}
        catch(Exception ex){Status.Text=ex.Message;}
    }
    void CopyCommand(object sender,RoutedEventArgs e){try{Clipboard.SetText(Code.Text);}catch(Exception ex){Status.Text=ex.Message;}}
    void ShowHistory(object sender,RoutedEventArgs e){
        var dialog=new Window{Owner=this,Title="命令历史 · 仅保留完整命令和路径",Width=840,Height=510,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var panel=new DockPanel{Margin=new Thickness(16)};
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,12,0,0)};
        DockPanel.SetDock(buttons,Dock.Bottom);panel.Children.Add(buttons);
        var list=new ListBox{DisplayMemberPath="Command",FontFamily=new FontFamily("Consolas")};
        var detail=new TextBox{IsReadOnly=true,Height=110,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        DockPanel.SetDock(detail,Dock.Bottom);panel.Children.Add(detail);panel.Children.Add(list);
        list.SelectionChanged+=(_,_)=>detail.Text=list.SelectedItem is CommandRecord r?r.Command+"\n"+r.Input+"\n"+string.Join("\n",r.Outputs):"";
        void Reload(){list.ItemsSource=library.History.AsEnumerable().Reverse().ToArray();list.SelectedIndex=0;}
        void ButtonFor(string text,Action<CommandRecord> act){
            var b=new Button{Content=text,Padding=new Thickness(12,7,12,7),Margin=new Thickness(0,0,7,0)};
            b.Click+=(_,_)=>{if(list.SelectedItem is CommandRecord r)try{act(r);}catch(Exception ex){MessageBox.Show(dialog,ex.Message);}};
            buttons.Children.Add(b);
        }
        ButtonFor("复制",r=>Clipboard.SetText(r.Command));
        ButtonFor("载入命令",r=>{dialog.Close();ClearList(this,new());Code.Text=r.Command;});
        ButtonFor("转为模板",r=>{
            var args=CommandRunner.Parse(r.Command);
            for(int i=0;i<args.Length;i++){
                if(i>0&&args[i-1]=="-i"&&args[i]==r.Input)args[i]="{input}";
                else if(r.Outputs.Contains(args[i])&&Regex.IsMatch(Path.GetExtension(args[i]),@"^\.[a-zA-Z0-9]+$"))
                    args[i]="{output:"+Path.GetExtension(args[i])[1..]+"}";
            }
            dialog.Close();Templates.SelectedIndex=-1;TemplateName.Clear();
            Code.Text="ffmpeg "+string.Join(" ",args.Select(CommandRunner.Quote));
            Status.Text="核对变量，填写模板名称后保存。未识别的路径需手动替换。";
        });
        ButtonFor("定位文件",r=>LocatePath(r.Outputs.FirstOrDefault()??r.Input));
        ButtonFor("删除记录",r=>{library.History.Remove(r);SaveLibrary();Reload();});
        Reload();dialog.Content=panel;dialog.ShowDialog();
    }

    async void PickFolder(object sender,RoutedEventArgs e){var d=new OpenFolderDialog();if(d.ShowDialog(this)==true)await Import([d.FolderName]);}
    async void PickFiles(object sender,RoutedEventArgs e){var d=new OpenFileDialog{Multiselect=true};if(d.ShowDialog(this)==true)await Import(d.FileNames);}
    async void Dropped(object sender,DragEventArgs e){if(e.Data.GetData(DataFormats.FileDrop) is string[] paths)await Import(paths);}
    async void WindowKeys(object sender,KeyEventArgs e){
        if(busy||loading)return;
        if(e.Key==Key.V&&Keyboard.Modifiers==ModifierKeys.Control&&Clipboard.ContainsFileDropList()){
            e.Handled=true;await Import(Clipboard.GetFileDropList().Cast<string>().ToArray());
        }else if(e.Key==Key.Enter&&Keyboard.Modifiers==ModifierKeys.Control){e.Handled=true;Start(sender,e);}
    }
    async Task Import(string[] paths){
        if(busy||loading)return;
        loading=true;Config.IsEnabled=HistoryButton.IsEnabled=StartButton.IsEnabled=false;
        try{
            var all=await Task.Run(()=>files.Concat(CommandRunner.Collect(paths)).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(Engine.SortKey,StringComparer.OrdinalIgnoreCase).ToArray());
            files.Clear();files.AddRange(all);Fill();
            Status.Text=files.Count==0?"未找到支持的视频":"已添加 "+files.Count+" 个文件，执行时按当前顺序生成序号";
        }catch(Exception ex){Status.Text=ex.Message;}
        finally{loading=false;Config.IsEnabled=HistoryButton.IsEnabled=StartButton.IsEnabled=true;}
    }
    void ClearList(object sender,RoutedEventArgs e){files.Clear();Fill();Status.Text="队列已清空";}
    void Fill(){
        Table.ItemsSource=null;rows.Clear();Log.Clear();
        rows.AddRange(files.Select((p,i)=>new Row(p,i+1)));Table.ItemsSource=rows;
        Empty.Visibility=rows.Count==0?Visibility.Visible:Visibility.Collapsed;
        Bar.Value=0;Count();
    }
    void Count(){
        Summary.Text=$"成功 {rows.Count(r=>r.State=="成功")}   剩余 {rows.Count(r=>r.State=="等待")}   失败 {rows.Count(r=>r.State=="失败")}   取消 {rows.Count(r=>r.State=="已取消")}";
    }
    void InspectRow(object sender,SelectionChangedEventArgs e){if(Log!=null)Log.Text=Verbose;}
    void LocatePath(string path){
        if(!File.Exists(path))throw new IOException("文件不存在："+path);
        Process.Start(new ProcessStartInfo("explorer.exe","/select,\""+path+"\""){UseShellExecute=true});
    }
    void Locate(object sender,MouseButtonEventArgs e){
        if(Table.SelectedItem is not Row r)return;
        if(r.State=="失败"){Details.IsExpanded=true;Log.Text=Verbose;return;}
        try{LocatePath(r.State=="成功"&&File.Exists(r.Result)?r.Result:r.FilePath);}catch(Exception ex){Status.Text=ex.Message;}
    }

    void Tick(){
        if(item==null)return;
        var time=watch.Elapsed;
        var ratio=seconds>0?Math.Clamp(elapsed/seconds,0,.999):0;
        Bar.IsIndeterminate=ratio==0&&!runner.Paused;Bar.Value=ratio;
        TaskbarItemInfo.ProgressValue=ratio;
        var eta=ratio>.0001&&time.TotalSeconds/ratio<8640000?TimeSpan.FromSeconds(time.TotalSeconds*(1/ratio-1)).ToString(@"hh\:mm\:ss"):"—";
        Stats.Text=$"{ratio:P0}     已用 {time:hh\\:mm\\:ss}     剩余约 {eta}     FPS {fps}     速度 {speed}";
        if(Details.IsExpanded&&Table.SelectedItem==item){Log.Text=Verbose;Log.ScrollToEnd();}
    }
    static void Append(Row row,string line){
        row.LogLines.Enqueue(line);
        if(row.LogLines.Count>250)row.LogLines.Dequeue();
    }
    async void Start(object sender,RoutedEventArgs e){
        if(busy||loading)return;
        string[] args;
        try{
            args=CommandRunner.Parse(Code.Text);
            if(CommandRunner.NeedsFile(args)&&files.Count==0)throw new IOException("此模板需要先添加文件");
            if(files.Count>1&&!args.Any(a=>a.Contains("{input}")))throw new IOException("批量命令应包含 {input}，避免反复处理同一文件");
        }catch(Exception ex){Status.Text=ex.Message;return;}
        Suggestions.IsOpen=false;
        Fill();
        if(rows.Count==0){rows.Add(new Row("",1));Table.Items.Refresh();Empty.Visibility=Visibility.Collapsed;}
        busy=true;Config.IsEnabled=HistoryButton.IsEnabled=StartButton.IsEnabled=false;
        TaskbarItemInfo.ProgressState=TaskbarItemProgressState.Normal;
        string? storageWarning=null;
        try{
            foreach(var row in rows){
                if(exiting)break;
                using var stop=new CancellationTokenSource();current=stop;
                item=row;row.State="执行中";Table.Items.Refresh();Table.SelectedItem=row;Table.ScrollIntoView(row);Count();
                seconds=elapsed=0;fps=speed="—";watch.Restart();timer.Start();
                CancelButton.IsEnabled=true;Status.Text=row.Index+"   "+row.Label;
                try{
                    if(row.FilePath!=""){
                        try{seconds=(await Engine.ReadMedia(row.FilePath,stop.Token)).Seconds;}catch(IOException){}
                    }
                    PauseButton.IsEnabled=true;
                    var progress=new Progress<CommandTick>(tick=>{
                        if(tick.Key=="log"){Append(row,tick.Value);return;}
                        if(tick.Key=="command"){row.Command=tick.Value;Append(row,tick.Value);return;}
                        if(item!=row)return;
                        if(tick.Key=="out_time_us"&&long.TryParse(tick.Value,out var us))elapsed=us/1000000d;
                        if(tick.Key=="fps")fps=tick.Value;
                        if(tick.Key=="speed")speed=tick.Value;
                    });
                    var done=await runner.Execute(args,row.FilePath,int.Parse(row.Index),stop.Token,progress,
                        prompt=>Dispatcher.InvokeAsync(()=>!exiting&&MessageBox.Show(this,prompt,"覆盖手写输出文件？",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes).Task);
                    row.State="成功";row.Result=string.Join("  ",done.Outputs);
                    library.History.Add(done);
                }catch(OperationCanceledException){row.State="已取消";}
                catch(Exception ex){row.State="失败";row.Result=ex.Message;Append(row,ex.Message);}
                finally{
                    if(row.State!="成功"&&row.Command!=null)library.History.Add(new(row.Command,row.FilePath,[]));
                    timer.Stop();watch.Stop();Tick();item=null;current=null;
                    PauseButton.Content="暂停";PauseButton.IsEnabled=CancelButton.IsEnabled=false;
                    Table.Items.Refresh();Count();Log.Text=Verbose;
                }
            }
            try{await Task.Run(SaveLibrary);}catch(Exception ex){storageWarning=ex.Message;}
        }finally{
            busy=false;Config.IsEnabled=HistoryButton.IsEnabled=StartButton.IsEnabled=true;
            TaskbarItemInfo.ProgressState=TaskbarItemProgressState.None;
            Bar.IsIndeterminate=false;Bar.Value=1;
            Status.Text=storageWarning==null?"队列已结束 · "+Summary.Text:"历史未保存："+storageWarning;
            Stats.Text="双击成功项定位文件，双击失败项查看日志";
            if(exiting)Close();
        }
    }
    void Pause(object sender,RoutedEventArgs e){
        try{
            var paused=runner.Toggle();
            if(paused)watch.Stop();else watch.Start();
            if(item!=null)item.State=paused?"暂停":"执行中";
            PauseButton.Content=paused?"继续":"暂停";Table.Items.Refresh();
            TaskbarItemInfo.ProgressState=paused?TaskbarItemProgressState.Paused:TaskbarItemProgressState.Normal;
        }catch(Exception ex){Status.Text=ex.Message;}
    }
    void Cancel(object sender,RoutedEventArgs e){current?.Cancel();PauseButton.IsEnabled=CancelButton.IsEnabled=false;}
    void Leave(object? sender,System.ComponentModel.CancelEventArgs e){
        if(!busy)return;
        e.Cancel=true;
        if(MessageBox.Show(this,"终止当前任务并退出队列？","命令模式",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes){
            exiting=true;current?.Cancel();if(!busy)e.Cancel=false;
        }
    }
}
