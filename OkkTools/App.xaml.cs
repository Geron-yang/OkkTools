using System.Windows;
using System.IO;
using System.IO.Pipes;
using System.Text.Json;
using System.Diagnostics;
using System.Windows.Threading;

namespace OkkTools;

public record ShellRequest(string Verb,string File)
{
    public bool Valid()=>Verb=="activate"&&File==""||
        (Verb is "open" or "compress" or "frames" or "audio" or "subtitle" or "mp4" or "mov" or "mkv")&&
        Path.IsPathFullyQualified(File)&&!File.StartsWith(@"\\")&&CommandRunner.Extensions.Contains(Path.GetExtension(File),StringComparer.OrdinalIgnoreCase);
}
public partial class App:Application
{
    static readonly string Channel="OkkTools.Quick.984af91e."+Process.GetCurrentProcess().SessionId;
    EventWaitHandle? signal;
    readonly CancellationTokenSource stop=new();
    readonly Queue<(ShellRequest Request,Job? Settings)> pending=new();
    readonly DispatcherTimer dispatch=new(){Interval=TimeSpan.FromMilliseconds(180)};
    MainWindow? home;
    MiniWindow? mini;
    bool working;
    protected override void OnStartup(StartupEventArgs e){
        ShutdownMode=ShutdownMode.OnExplicitShutdown;
        if(e.Args is ["--export-jpg",var input]){_=ExportAsync(input);return;}
        if(e.Args is ["--check-output",var parent]){
            int result=0;
            foreach(var entry in new[]{(parent,1),(Engine.LocalOutput,2)}){
                try{Engine.CheckWrite(entry.Item1);}
                catch(OutputDeniedException){result|=entry.Item2;}
                catch(Exception){result|=entry.Item2*4;}
            }
            Shutdown(result);return;
        }
        var request=e.Args is ["--quick",var verb,var path]?new ShellRequest(verb,path):new ShellRequest("activate","");
        if(!request.Valid()){Shutdown(2);return;}
        signal=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\"+Channel,out var first);
        if(!first){_=Forward(request);return;}
        base.OnStartup(e);
        Appearance.Start();
        dispatch.Tick+=(_,_)=>Pump();
        _=Listen();Receive(request);
    }
    async Task Forward(ShellRequest request){
        try{
            using var pipe=new NamedPipeClientStream(".",Channel,PipeDirection.InOut,PipeOptions.Asynchronous|PipeOptions.CurrentUserOnly);
            await pipe.ConnectAsync(5000);
            using var writer=new StreamWriter(pipe,leaveOpen:true){AutoFlush=true};
            await writer.WriteLineAsync(JsonSerializer.Serialize(request));
            using var reader=new StreamReader(pipe);
            if(await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(8))!="ok")throw new IOException("未能提交任务");
            Shutdown();
        }catch(Exception ex){MessageBox.Show("现有实例未接收任务："+ex.Message,"Okk Tools");Shutdown(1);}
    }
    async Task Listen(){
        while(!stop.IsCancellationRequested){
            try{
                using var pipe=new NamedPipeServerStream(Channel,PipeDirection.InOut,1,PipeTransmissionMode.Byte,PipeOptions.Asynchronous|PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync(stop.Token);
                using var read=new StreamReader(pipe,leaveOpen:true);
                var line=await read.ReadLineAsync(stop.Token).AsTask().WaitAsync(TimeSpan.FromSeconds(5));
                if(line!=null&&line.Length<=200000&&JsonSerializer.Deserialize<ShellRequest>(line) is {} r&&r.Valid()){
                    Receive(r);
                    using var writer=new StreamWriter(pipe,leaveOpen:true){AutoFlush=true};
                    await writer.WriteLineAsync("ok");
                }
            }catch(OperationCanceledException){return;}
            catch(Exception){await Task.Delay(150);}
        }
    }
    void OpenHome(){
        if(home==null){
            home=new MainWindow();
            MainWindow=home;
            home.Closed+=(_,_)=>{home=null;Finish();};
            home.Show();
            if(working)home.IsEnabled=false;
        }
        if(home.WindowState==WindowState.Minimized)home.WindowState=WindowState.Normal;
        home.Activate();
    }
    void Receive(ShellRequest request){
        if(request.Verb=="activate"){OpenHome();return;}
        bool opening=request.Verb=="open";
        if(opening)OpenHome();
        pending.Enqueue((request,opening?null:Presets.Current.Shortcut(request.Verb)));
        if(!opening){
            if(mini==null){
                mini=new MiniWindow();
                mini.Closed+=(_,_)=>{mini=null;Finish();};
                mini.Show();
            }
            mini.Waiting(pending.Count);
        }
        dispatch.Start();Pump();
    }
    async void Pump(){
        if(working)return;
        if(pending.Count==0){dispatch.Stop();Finish();return;}
        if(home?.Busy==true||Windows.Cast<Window>().Any(w=>w switch{
            CommandWindow c=>c.Busy,Editor ed=>ed.Busy,Composer c=>c.Busy,MuxWindow m=>m.Busy,_=>false}))return;
        var next=pending.Peek();
        if(next.Settings==null&&home is {IsEnabled:false})return;
        pending.Dequeue();
        if(next.Settings==null){OpenHome();home!.ImportFile(next.Request.File);if(pending.Count==0)mini?.Complete();return;}
        working=true;
        var locked=Windows.Cast<Window>().Where(w=>w!=mini&&w.IsEnabled).ToArray();
        foreach(var w in locked)w.IsEnabled=false;
        try{await mini!.ProcessItem(next.Request.File,next.Settings);}
        finally{
            foreach(var w in locked)if(w.IsVisible)w.IsEnabled=true;
            if(home!=null&&!locked.Contains(home)&&home.OwnedWindows.Count==0)home.IsEnabled=true;
            working=false;
            if(pending.Count==0)mini?.Complete();
            else mini?.Waiting(pending.Count);
        }
    }
    void Finish(){if(home==null&&mini==null&&!working&&pending.Count==0)Shutdown();}
    async Task ExportAsync(string input){
        try{var source=await Engine.Probe(input);await Engine.Execute(source,new Job("frames","jpg"),default);Shutdown(0);}
        catch(OutputDeniedException){Shutdown(5);}catch(Exception){Shutdown(1);}
    }
    protected override void OnExit(ExitEventArgs e){
        Appearance.Stop();dispatch.Stop();stop.Cancel();signal?.Dispose();base.OnExit(e);
    }
}
