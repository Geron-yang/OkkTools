using System.IO;
using OkkTools;
using System.Diagnostics;
class Smoke {
 [STAThread]
 static int Main(string[] args){
    var app=new App();
    app.InitializeComponent();
    Appearance.Apply("Light");
    if(args is ["--themes"]){
        var root=Directory.CreateDirectory(".build").FullName;
        var file=Path.Combine(root,"theme-smoke.json");
        var settings=new Preferences("Dark",true,false,10,false,1);
        settings.Save(file);
        if(Preferences.Read(file)!=settings)throw new Exception("settings round trip failed");
        var home=new MainWindow();
        var settingsPanel=new SettingsWindow();
        var cmd=new CommandWindow([]);
        var windows=new System.Windows.Window[]{home,settingsPanel,cmd,new Composer([]),new MuxWindow([]),new Editor(new Source("sample.mp4",10,[]),true),new PresetWindow(new Job("compress")),new MiniWindow()};
        foreach(var mode in new[]{"Dark","Light"}){
            var choices=(System.Windows.Controls.Panel)settingsPanel.FindName("Choices");
            var themeButton=(System.Windows.Controls.Button)choices.Children[mode=="Dark"?2:1];
            themeButton.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            if(Appearance.Dark!=(mode=="Dark"))throw new Exception("Theme preview failed");
            foreach(var window in windows){
                var panel=(System.Windows.FrameworkElement)window.Content;
                var size=new System.Windows.Size(window.Width-16,window.Height-40);
                panel.Measure(size);panel.Arrange(new System.Windows.Rect(size));panel.UpdateLayout();
                var drawing=new System.Windows.Media.DrawingVisual();
                using(var ctx=drawing.RenderOpen()){
                    ctx.DrawRectangle(window.Background,null,new System.Windows.Rect(size));
                    ctx.DrawRectangle(new System.Windows.Media.VisualBrush(panel){Stretch=System.Windows.Media.Stretch.None},null,new System.Windows.Rect(size));
                }
                var bmp=new System.Windows.Media.Imaging.RenderTargetBitmap((int)size.Width,(int)size.Height,96,96,System.Windows.Media.PixelFormats.Pbgra32);
                bmp.Render(drawing);
                using var stream=File.Create(".build/"+window.GetType().Name+mode+".png");
                var png=new System.Windows.Media.Imaging.PngBitmapEncoder();
                png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));png.Save(stream);
            }
        }
        Console.WriteLine("PASS settings round trip and 16 theme layouts");
        return 0;
    }
    if(args is ["--queue"])return WindowQueue();
    if(args is ["--layout"]){
        var panel=(System.Windows.FrameworkElement)new CommandWindow([]).Content;
        var size=new System.Windows.Size(1120,770);
        panel.Measure(size);panel.Arrange(new System.Windows.Rect(size));panel.UpdateLayout();
        var bmp=new System.Windows.Media.Imaging.RenderTargetBitmap(1120,770,96,96,System.Windows.Media.PixelFormats.Pbgra32);
        bmp.Render(panel);
        using var stream=File.Create(".build/commands.png");
        var png=new System.Windows.Media.Imaging.PngBitmapEncoder();
        png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));png.Save(stream);return 0;
    }
    if(args.Length==2)return VerifyFrames(args[0],args[1]).GetAwaiter().GetResult();
    var main=new MainWindow();
    var editor=new Editor(new Source("sample.mp4",10,[]),true);
    _=new MuxWindow([]);
    _=new Composer([]);
    _=new CommandWindow([]);
    _=new PresetWindow(new Job("compress"));
    _=new MiniWindow();
    Console.WriteLine("WPF initialized");
    return Test().GetAwaiter().GetResult();
 }
 static int WindowQueue(){
    var source=Directory.EnumerateDirectories(".build","smoke *").Select(d=>Path.Combine(d,"测试 素材.mkv")).First(File.Exists);
    var folder=Directory.CreateDirectory(Path.Combine(".build","queue "+Guid.NewGuid())).FullName;
    File.Copy(source,Path.Combine(folder,"10.mkv"));File.Copy(source,Path.Combine(folder,"1.mkv"));
    File.WriteAllText(Path.Combine(folder,"2.mkv"),"broken");
    var store=Path.Combine(folder,"history.json");
    var w=new CommandWindow([folder],store);
    var run=(System.Windows.Controls.Button)w.FindName("StartButton");
    var summary=(System.Windows.Controls.TextBlock)w.FindName("Summary");
    var loop=new System.Windows.Threading.DispatcherFrame();
    var timer=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMilliseconds(100)};
    var watch=Stopwatch.StartNew();bool started=false;
    timer.Tick+=(_,_)=>{
        if(watch.Elapsed.TotalSeconds>25){loop.Continue=false;return;}
        if(!run.IsEnabled)return;
        if(!started){
            started=true;
            run.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        }else loop.Continue=false;
    };
    w.Dispatcher.InvokeAsync(()=>w.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.FrameworkElement.LoadedEvent)));
    timer.Start();System.Windows.Threading.Dispatcher.PushFrame(loop);timer.Stop();
    Console.WriteLine("Queue UI: "+summary.Text);
    var records=CommandLibrary.Load(store).History;
    if(records.Count!=3||!summary.Text.Contains("成功 2")||!summary.Text.Contains("失败 1")||
       !File.Exists(Path.Combine(folder,"10_001.mkv"))||!File.Exists(Path.Combine(folder,"1_001.mkv")))return 1;
    return 0;
 }
 static async Task<int> VerifyFrames(string path,string destination){
    var s=await Engine.Probe(path);
    var folder=await Engine.Execute(s,new Job("frames","jpg"),default,outputDirectory:destination);
    int count=0;
    foreach(var frame in Directory.GetFiles(folder,"*.jpg").OrderBy(f=>f)){
        if(Path.GetFileName(frame)!=(++count).ToString("000000")+".jpg"||new FileInfo(frame).Length==0)
            throw new IOException("Invalid frame: "+frame);
    }
    Console.WriteLine($"{folder} : {count} sequential frames");
    return 0;
 }
 static async Task<int> Test(){
    var root=Directory.CreateDirectory(Path.Combine(Environment.CurrentDirectory,".build","smoke "+Guid.NewGuid())).FullName;
    var prefs=new Presets();
    var presetPath=Path.Combine(root,"presets.json");
    prefs.Named["无损图片"]=new Job("frames","png");
    prefs.Fixed["frames"]="无损图片";
    prefs.Last["frames"]=new Job("frames","jpg");
    prefs.Quick["frames"]=prefs.Named["无损图片"];
    prefs.Save(presetPath);
    var reloaded=System.Text.Json.JsonSerializer.Deserialize<Presets>(File.ReadAllText(presetPath))!;
    if(reloaded.Resolve("frames").Format!="png")throw new Exception("fixed default");
    reloaded.Remove("无损图片");
    if(reloaded.Resolve("frames").Format!="jpg"||reloaded.Shortcut("frames").Format!="png"||reloaded.Resolve("compress").Encoder!="h264_nvenc")throw new Exception("preset isolation");
    if(new ShellRequest("open",Path.Combine(root,"test.txt")).Valid()||new ShellRequest("unknown",Path.Combine(root,"sample.mp4")).Valid())throw new Exception("shell validation");
    Console.WriteLine("PASS preset priority, persistence, independent quick settings and request validation");
    var sub=Path.Combine(root,"text.srt");
    File.WriteAllText(sub,"1\n00:00:00,000 --> 00:00:00,800\nTest\n");
    var path=Path.Combine(root,"测试 素材.mkv");
    var psi=new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory,"Media","ffmpeg.exe")){UseShellExecute=false};
    foreach(var a in new[]{"-v","error","-f","lavfi","-i","testsrc2=size=320x240:rate=30:duration=1","-f","lavfi","-i","sine=duration=1","-i",sub,"-c:v","libx264","-c:a","aac","-c:s","srt",path})psi.ArgumentList.Add(a);
    using var p=Process.Start(psi)!;await p.WaitForExitAsync();
    var s=await Engine.Probe(path);
    await TestCommands(path,root);
    int failures=0;
    foreach(var j in new Job[]{new("remux","mkv"),new("compress","","libx264"),new("audio"),new("subtitle"),new("frames","jpg"),new("frames","png"),new("compress"),new("compress","","hevc_nvenc"),new("compress","","av1_nvenc")}){
        try{
            var dest=await Engine.Execute(s,j,default);
            if(j.Mode=="frames" && Directory.GetFiles(dest).Length!=30)throw new Exception("frame count");
            if(j.Mode is "remux" or "compress" && (await Engine.Probe(dest)).Tracks.Length!=3)throw new Exception("track count");
            if(dest==path)throw new Exception("collision");
            Console.WriteLine("PASS "+j.Mode+" "+Path.GetFileName(dest));
        }catch(Exception ex){Console.WriteLine("FAIL "+j.Mode+" "+j.Encoder+" "+ex.Message);failures++;}
    }
    var existing=Directory.GetDirectories(root);
    var frame=Path.Combine(root,"测试 素材","000001.jpg");
    var before=File.ReadAllBytes(frame);
    var repeats=await Task.WhenAll(Enumerable.Range(0,2).Select(_=>Engine.Execute(s,new Job("frames","jpg"),default)));
    if(repeats.Distinct().Count()!=2||repeats.Any(d=>Directory.GetFiles(d).Length!=30)||!before.SequenceEqual(File.ReadAllBytes(frame)))throw new Exception("collision");
    Console.WriteLine("PASS concurrent unique frame directories");
    using var stop=new CancellationTokenSource();
    var task=Engine.Execute(s,new Job("frames","png"),stop.Token);
    stop.Cancel();
    try{await task;throw new Exception("not cancelled");}catch(OperationCanceledException){}
    if(Directory.GetDirectories(root,".okk-*").Length>0||Directory.GetDirectories(root).Length!=existing.Length+2)throw new Exception("unclean");
    Console.WriteLine("PASS cancellation cleanup");
    await TestCuts(root);
    return failures;
 }
 static async Task TestCommands(string source,string root){
    var dir=Directory.CreateDirectory(Path.Combine(root,"批量 测试")).FullName;
    var input=Path.Combine(dir,"片段 1 & '片名'.mkv");
    File.Copy(source,input);
    var bad=Path.Combine(dir,"片段 2.mp4");
    File.WriteAllText(bad,"invalid");
    File.Copy(source,Path.Combine(dir,"片段 10.mkv"));
    Directory.CreateDirectory(Path.Combine(dir,"nested"));
    File.Copy(source,Path.Combine(dir,"nested","ignored.mkv"));
    var files=CommandRunner.Collect([dir]).OrderBy(Engine.SortKey).ToArray();
    if(files.Length!=3||files[1]!=bad)throw new Exception("folder order");
    var runner=new CommandRunner();
    var text="ffmpeg -y -i \"{input}\" -map 0 -c copy \"{output}\"";
    var args=CommandRunner.Parse(text);
    var store=new CommandLibrary();store.Templates.Add("复制",text);
    foreach(var (file,index) in files.Select((f,i)=>(f,i+1))){
        try{store.History.Add(await runner.Execute(args,file,index,default));}
        catch(IOException)when(file==bad){}
    }
    var fileName=Path.Combine(dir,"settings.json");
    store.Save(fileName);
    var restored=CommandLibrary.Load(fileName);
    if(restored.History.Count!=2||restored.Templates["复制"]!=text||!restored.History[0].Outputs[0].EndsWith("_001.mkv"))
        throw new Exception("history or collision");
    if(CommandRunner.Expand(@"{input_dir}\{name}_{index}.{ext}",input,2)!=Path.Combine(dir,"片段 1 & '片名'_002.mkv"))
        throw new Exception("variables");
    var dual=CommandRunner.Parse("ffmpeg -i {input} -map 0:v:0 -c copy {output:mp4} -map 0:a:0 -c copy {output:m4a}");
    var done=await runner.Execute(dual,input,1,default);
    if(done.Outputs.Length!=2||!done.Outputs.All(File.Exists))throw new Exception("multiple outputs");
    foreach(var invalid in new[]{"cmd /c echo","ffprobe x","ffmpeg -i https://example.invalid/x out.mp4","ffmpeg -version && dir"}){
        try{CommandRunner.Parse(invalid);throw new Exception("invalid accepted");}catch(ArgumentException){}
    }
    var manual=Path.Combine(dir,"manual.mkv");
    File.WriteAllText(manual,"keep");
    var overwrite=CommandRunner.Parse("ffmpeg -i {input} -c copy manual.mkv");
    bool asked=false;
    using var guard=new CancellationTokenSource(TimeSpan.FromSeconds(15));
    try{await runner.Execute(overwrite,input,1,guard.Token,null,p=>{asked=true;return Task.FromResult(false);});throw new Exception("overwrite");}
    catch(IOException)when(asked){}
    if(File.ReadAllText(manual)!="keep")throw new Exception("original removed");
    var slow=CommandRunner.Parse("ffmpeg -re -i {input} -c copy {output:mkv}");
    var task=runner.Execute(slow,input,1,guard.Token);
    await Task.Delay(170);
    if(!runner.Toggle())throw new Exception("pause");
    await Task.Delay(1300);
    if(task.IsCompleted||runner.Toggle())throw new Exception("resume");
    await task;
    var gpu=CommandRunner.Parse("ffmpeg -re -i {input} -map 0:v:0 -c:v h264_nvenc -cq 23 -fps_mode passthrough {output:mp4}");
    var encode=runner.Execute(gpu,input,1,guard.Token);
    await Task.Delay(350);
    if(!runner.Toggle())throw new Exception("GPU pause");
    await Task.Delay(1100);
    if(encode.IsCompleted||runner.Toggle())throw new Exception("GPU resume");
    var encoded=await encode;
    if((await Engine.Times(await Engine.Probe(encoded.Outputs[0]),default)).Length!=30)throw new Exception("GPU frame loss");
    Console.WriteLine("PASS NVENC pause/resume, 30 frames");
    using var stop=new CancellationTokenSource();
    var interrupted=runner.Execute(slow,input,2,stop.Token);
    await Task.Delay(160);runner.Toggle();stop.Cancel();
    try{await interrupted;throw new Exception("cancel ignored");}catch(OperationCanceledException){}
    if(Directory.EnumerateDirectories(dir,".okk-command-*").Any())throw new Exception("stale output");
    Console.WriteLine("PASS command variables, sorting, templates, history, error skip, dual outputs, overwrite prompt, pause/resume and cancellation");
 }
 static async Task TestMux(string root,string original){
    async Task<string> FF(params string[] args){
        var psi=new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory,"Media","ffmpeg.exe")){
            UseShellExecute=false,RedirectStandardOutput=true};
        foreach(var arg in new[]{"-v","error","-nostdin","-n"}.Concat(args))psi.ArgumentList.Add(arg);
        using var p=Process.Start(psi)!;
        var data=await p.StandardOutput.ReadToEndAsync();await p.WaitForExitAsync();
        if(p.ExitCode!=0)throw new Exception("mux test fixture failed");
        return data;
    }
    var video=Path.Combine(root,"画面 #01's.m4s");
    var audio=Path.Combine(root,"独立声音.m4s");
    await FF("-i",original,"-map","0:v:0","-c","copy","-movflags","frag_keyframe+empty_moov","-f","mp4",video);
    await FF("-f","lavfi","-i","sine=frequency=880:duration=10","-c:a","aac","-movflags","frag_keyframe+empty_moov","-f","mp4",audio);
    var sound=await Engine.ReadMedia(audio);
    if(Engine.HasPicture(sound)||!Engine.HasSound(sound)||Engine.HasSound(await Engine.Probe(video)))throw new Exception("stream detection");
    Task<string> Hash(string file,string map)=>FF("-i",file,"-map",map,"-c","copy","-f","hash","-hash","sha256","-");
    var vh=await Hash(video,"0:v:0");var ah=await Hash(audio,"0:a:0");
    var dest=await Engine.Mux(video,audio,"mp4",default);
    await Engine.Mux(video,audio,"mkv",default);
    var repeat=await Engine.Mux(video,audio,"mp4",default);
    var replaced=await Engine.Mux(original,audio,"mp4",default);
    if(repeat==dest||!File.Exists(video)||!File.Exists(audio)||!File.Exists(dest)||
        await Hash(dest,"0:v:0")!=vh||await Hash(dest,"0:a:0")!=ah||await Hash(replaced,"0:a:0")!=ah||
        await Hash(original,"0:a:0")==ah)throw new Exception("stream copy or audio mapping");
    try{await Engine.Mux(video,video,"mp4",default);throw new Exception("same file");}catch(IOException){}
    try{await Engine.Mux(original,video,"mp4",default);throw new Exception("no sound");}catch(InvalidOperationException){}
    Console.WriteLine("PASS separate M4S, MP4/MKV, original stream hashes, audio replacement, collision, same-file and missing audio");
 }
 static async Task TestCuts(string root){
    var file=Path.Combine(root,"带帧号 测试.mp4");
    var info=new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory,"Media","ffmpeg.exe")){UseShellExecute=false};
    foreach(var arg in new[]{"-v","error","-f","lavfi","-i","testsrc2=size=320x180:rate=30:duration=10","-f","lavfi","-i","sine=duration=10",
        "-vf","drawtext=fontfile=arial.ttf:text='%{n}':fontsize=28:fontcolor=white:x=10:y=10","-c:v","libx264","-g","30","-c:a","aac",file})info.ArgumentList.Add(arg);
    info.WorkingDirectory=Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
    using var p=Process.Start(info)!;await p.WaitForExitAsync();
    if(p.ExitCode!=0)throw new Exception("sample generation failed");
    var s=await Engine.Probe(file);
    var times=await Engine.Times(s,default);
    if(times.Length!=300||times[180]!=6)throw new Exception("frame index");
    Segment[] cuts=[new(6,8),new(1,2)];
    var files=await Engine.Cut(s,cuts,true,false,default);
    async Task Check(string dest,int count){
        var video=await Engine.Probe(dest);
        var frames=await Engine.Times(video,default);
        if(frames.Length!=count||video.Select("audio").codec_name!="aac")throw new Exception($"expected {count}, actual {frames.Length}");
    }
    await Check(files[0],60);await Check(files[1],30);
    var combined=await Engine.Cut(s,cuts,true,true,default);
    await Check(combined.Single(),90);
    var output=await Engine.Probe(combined[0]);
    async Task<byte[]> Pixels(Source src,double at){
        var bmp=await Engine.Picture(src,at,160,default);
        var stride=(bmp.PixelWidth*bmp.Format.BitsPerPixel+7)/8;
        var pixels=new byte[stride*bmp.PixelHeight];bmp.CopyPixels(pixels,stride,0);return pixels;
    }
    foreach(var (input,at) in new[]{(6d,0d),(1d,2d)}){
        var a=await Pixels(s,input);var b=await Pixels(output,at);
        if(a.Zip(b,(x,y)=>Math.Abs(x-y)).Average()>6)throw new Exception("wrong frame order");
    }
    var copy=await Engine.Cut(s,cuts,false,true,default);
    var joined=await Engine.Probe(copy.Single());
    if(joined.Video.codec_name!=s.Video.codec_name||joined.Seconds<2.8)throw new Exception("copy");
    Console.WriteLine("PASS thumbnails, 300 timestamps, precise 60+30 frames, order, audio and stream copy");
    await TestMux(root,file);
    var dir=Directory.CreateDirectory(Path.Combine(root,"相册 100%")).FullName;
    foreach(var n in new[]{1,2,10}){
        File.Copy(Path.Combine(root,"测试 素材",$"{n:000000}.jpg"),Path.Combine(dir,$"A{n}.jpg"));
        File.Copy(Path.Combine(root,"测试 素材_001",$"{n:000000}.png"),Path.Combine(dir,$"B{n:000}.png"));
    }
    var groups=Engine.Groups([dir],false,default);
    if(groups.Length!=2||!groups[0].Files.Last().EndsWith("A10.jpg"))throw new Exception("group order");
    if(Engine.Groups([groups[1].Files[1]],true,default).Single().Files.Length!=2)throw new Exception("first frame");
    foreach(var encoder in new[]{"libx264","h264_nvenc","hevc_nvenc","av1_nvenc"}){
        var set=groups[encoder is "libx264" or "hevc_nvenc"?0:1];
        var movie=await Engine.Sequence(set,new Job("sequence","mp4",encoder,23,"30"),default);
        var media=await Engine.Probe(movie);
        if((await Engine.Times(media,default)).Length!=3||media.Tracks.Length!=1||media.Video.avg_frame_rate!="30/1")throw new Exception("sequence");
        Console.WriteLine("PASS "+encoder+" "+Path.GetFileName(movie));
    }
    var images=await Engine.Execute(s,new Job("frames","jpg"),default);
    var large=Engine.Groups([images],false,default).Single();
    var movie300=await Engine.Sequence(large,new Job("sequence","mkv","libx264",21,"24000/1001"),default);
    var movieData=await Engine.Probe(movie300);
    if((await Engine.Times(movieData,default)).Length!=300||Math.Abs(movieData.Seconds-12.5125)>.06)
        throw new Exception("300-frame fractional FPS sequence");
    using var cancel=new CancellationTokenSource();
    var interrupted=Engine.Sequence(large,new Job("sequence","mov","libx264",20,"25"),cancel.Token);
    cancel.Cancel();
    try{await interrupted;throw new Exception("cancel ignored");}catch(OperationCanceledException){}
    if(Directory.GetDirectories(images,".okk-render-*").Length!=0)throw new Exception("unclean stage");
    Console.WriteLine("PASS 300 frames in MKV, fractional FPS and cancellation");
    var bad=new FrameSet("bad",[groups[0].Files[0],Path.Combine(images,"000001.jpg")]);
    try{await Engine.Sequence(bad,new Job("sequence","mp4","libx264",23,"30"),default);throw new Exception("mixed sizes accepted");}
    catch(IOException ex)when(ex.Message.Contains("尺寸不一致")){}
    Console.WriteLine("PASS image groups, first frame and resolution mismatch");
 }
}
