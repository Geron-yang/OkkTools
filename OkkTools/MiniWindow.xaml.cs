using System.IO;
using System.Windows;
using System.Windows.Shell;
using System.Windows.Threading;
namespace OkkTools;
public partial class MiniWindow:Window
{
    readonly CommandRunner control=new();
    readonly DispatcherTimer timeout=new(){Interval=TimeSpan.FromSeconds(Preferences.Current.CloseDelay)};
    CancellationTokenSource? current;
    int success,errors,cancelled,waiting;
    bool finished;
    public MiniWindow(){
        InitializeComponent();TaskbarItemInfo=new TaskbarItemInfo();
        timeout.Tick+=(_,_)=>{timeout.Stop();if(finished)Close();};
    }
    void Count()=>Counts.Text=$"成功 {success}    等待 {waiting}    失败 {errors}    取消 {cancelled}";
    public void Waiting(int n){
        timeout.Stop();finished=false;waiting=n;Count();
        if(current==null){
            TitleLine.Text="已加入队列，等待当前任务完成";
            Cancel.IsEnabled=Hold.IsEnabled=false;Stats.Text="等待中";
        }
    }
    public async Task ProcessItem(string path,Job job){
        using var token=new CancellationTokenSource();current=token;
        waiting=Math.Max(0,waiting-1);Count();
        TitleLine.Text=(Presets.Modes.GetValueOrDefault(job.Mode)??(job.Mode=="audio"?"提取音频":"提取字幕"))+"   ·   "+Path.GetFileName(path);
        Stats.Text="读取素材…";Hold.Content="暂停";Hold.IsEnabled=false;Cancel.IsEnabled=true;
        Bar.Value=0;Bar.IsIndeterminate=true;TaskbarItemInfo.ProgressState=TaskbarItemProgressState.Indeterminate;
        try{
            var media=await Engine.Probe(path,token.Token);
            var speed="—";
            var progress=new Progress<string>(line=>{
                if(current!=token)return;
                if(line.StartsWith("speed="))speed=line[6..].Trim();
                if(line.StartsWith("out_time_us=")&&long.TryParse(line[12..],out long us)&&media.Seconds>0){
                    Bar.IsIndeterminate=false;Bar.Value=Math.Clamp(us/1e6/media.Seconds,0,.999);
                    TaskbarItemInfo.ProgressValue=Bar.Value;
                    TaskbarItemInfo.ProgressState=control.Paused?TaskbarItemProgressState.Paused:TaskbarItemProgressState.Normal;
                }
                Stats.Text=$"{Bar.Value:P0}    速度 {speed}";
            });
            Hold.IsEnabled=true;
            await Engine.Execute(media,job,token.Token,progress,control:control);
            success++;Bar.Value=1;Stats.Text="已完成";
        }catch(OperationCanceledException){cancelled++;Stats.Text="已取消";}
        catch(Exception ex){errors++;Issues.AppendText(Path.GetFileName(path)+"  "+ex.Message+Environment.NewLine);Stats.Text="处理失败";}
        finally{current=null;Bar.IsIndeterminate=false;Cancel.IsEnabled=Hold.IsEnabled=false;Count();}
    }
    void Pause(object sender,RoutedEventArgs e){
        try{var paused=control.Toggle();Hold.Content=paused?"继续":"暂停";TaskbarItemInfo.ProgressState=paused?TaskbarItemProgressState.Paused:TaskbarItemProgressState.Normal;}
        catch(Exception ex){Issues.AppendText(ex.Message);}
    }
    void CancelClick(object sender,RoutedEventArgs e)=>current?.Cancel();
    public void Complete(){
        finished=true;waiting=0;Count();
        TaskbarItemInfo.ProgressState=errors>0?TaskbarItemProgressState.Error:TaskbarItemProgressState.None;
        TitleLine.Text="快捷任务结束";
        if(errors+cancelled==0){Stats.Text=$"全部完成，{Preferences.Current.CloseDelay} 秒后关闭";timeout.Start();}
        else Stats.Text="请查看结果后关闭";
    }
    void Leave(object? sender,System.ComponentModel.CancelEventArgs e){
        if(!finished){e.Cancel=true;Stats.Text="请等待完成或取消当前项";}
        else timeout.Stop();
    }
}
