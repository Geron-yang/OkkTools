using Microsoft.Win32;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace OkkTools;

public record Preferences(string Theme="System",bool Logs=false,bool Thumbnails=true,int CloseDelay=3,bool Remember=true,int StartPage=0)
{
    public static string Location=>Path.Combine(Presets.Root,"settings.json");
    public static Preferences Current{get;private set;}=Read(Location);
    public static string? Error{get;private set;}
    public static Preferences Read(string file){
        try{
            var p=File.Exists(file)?JsonSerializer.Deserialize<Preferences>(File.ReadAllText(file)):null;
            if(p!=null&&p.Theme is "System" or "Light" or "Dark" && p.CloseDelay is 3 or 5 or 10 && p.StartPage is >=0 and <=5)return p;
        }catch(Exception ex){Error=ex.Message;}
        return new();
    }
    public void Save(string file){
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var tmp=file+"."+Guid.NewGuid().ToString("N");
        try{File.WriteAllText(tmp,JsonSerializer.Serialize(this));File.Move(tmp,file,true);}
        finally{File.Delete(tmp);}
        if(file==Location){Current=this;Error=null;}
    }
}

public static class Appearance
{
    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd,int key,ref int value,int count);
    public static bool Dark{get;private set;}
    static string theme="System";
    static readonly Dictionary<string,(string Light,string Dark)> palette=new(){
        ["CanvasBrush"]=("#F3F6FA","#11161F"),["Panel"]=("#FFFFFF","#1C2431"),
        ["Text"]=("#19263A","#EDF2F9"),["Muted"]=("#56677F","#ABBAD1"),
        ["Line"]=("#DBE3EF","#364257"),["Accent"]=("#245ADB","#88AEFF"),
        ["Primary"]=("#2358D2","#385FC7"),["Tint"]=("#E9F0FF","#243959"),
        ["Field"]=("#F7F9FC","#151D29"),["Warn"]=("#86551E","#F4BD79"),
        ["Error"]=("#AB292D","#FF959B"),["Hover"]=("#EDF3FF","#293B55"),
        ["Shadow"]=("#110E254B","#33000000")
    };
    public static void Start(){
        EventManager.RegisterClassHandler(typeof(Window),FrameworkElement.LoadedEvent,new RoutedEventHandler(WindowLoaded));
        Apply(Preferences.Current.Theme);
        SystemEvents.UserPreferenceChanged+=Changed;
    }
    public static void Stop()=>SystemEvents.UserPreferenceChanged-=Changed;
    static void Changed(object sender,UserPreferenceChangedEventArgs e){
        Application.Current?.Dispatcher.InvokeAsync(()=>{if(theme=="System"&&Dark!=SystemDark())Apply(theme);});
    }
    static bool SystemDark(){
        try{return (int?)Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","AppsUseLightTheme",1)==0;}
        catch{return false;}
    }
    static void WindowLoaded(object sender,RoutedEventArgs e){
        if(sender is Window w && ReferenceEquals(e.OriginalSource,w))Title(w);
    }
    static void Title(Window w){
        var handle=new WindowInteropHelper(w).Handle;
        if(handle==IntPtr.Zero)return;
        int value=Dark?1:0;
        DwmSetWindowAttribute(handle,20,ref value,4);
    }
    public static void Apply(string choice){
        theme=choice;
        Dark=choice=="Dark"||choice=="System"&&SystemDark();
        var app=Application.Current;
        if(app==null)return;
        foreach(var (key,pair) in palette){
            var brush=new SolidColorBrush((Color)ColorConverter.ConvertFromString(Dark?pair.Dark:pair.Light));
            brush.Freeze();app.Resources[key]=brush;
        }
        foreach(Window w in app.Windows)Title(w);
    }
}
