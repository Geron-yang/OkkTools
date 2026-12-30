using System.Windows;
using System.Windows.Controls;
namespace OkkTools;
public partial class PresetWindow:Window
{
    record Choice(string Title,Job Job,string? Name=null){
        public string Details=>Presets.Describe(Job);
    }
    readonly Presets store=Presets.Current;
    readonly Job? current;
    string Key=>(string)Mode.SelectedValue;
    Choice? Entry=>Items.SelectedItem as Choice;
    public Job? Result{get;private set;}
    public PresetWindow(Job? job){
        current=job;
        InitializeComponent();
        Mode.ItemsSource=Presets.Modes;Mode.SelectedValue=job?.Mode??"compress";
        Info.Text=Presets.Error??"固定默认优先于上次使用。右键专用参数为独立副本，不随主界面变动。";
    }
    void Changed(object sender,SelectionChangedEventArgs e){if(Mode.SelectedValue!=null)Refresh();}
    void Refresh(string? name=null){
        string key=Key;var init=Presets.Default(key);
        var list=new List<Choice>();
        if(current?.Mode==key)list.Add(new("当前页面",current));
        list.Add(new("内置默认",init));
        if(key=="compress")list.Add(new("内置 · H.264 软件压缩",init with {Encoder="libx264"}));
        if(key=="frames")list.Add(new("内置 · PNG",init with {Format="png"}));
        if(key=="remux")foreach(var ext in new[]{"mkv","mov"})list.Add(new("内置 · "+ext.ToUpperInvariant(),new(key,ext)));
        if(store.Last.TryGetValue(key,out var last))list.Add(new("上次使用",last));
        bool quick=key is "frames" or "compress";
        if(quick)list.Add(new("右键专用",store.Shortcut(key)));
        UseQuick.Visibility=quick?Visibility.Visible:Visibility.Collapsed;
        foreach(var pair in store.Named.Where(x=>x.Value.Mode==key))
            list.Add(new(pair.Key+(store.Fixed.GetValueOrDefault(key)==pair.Key?"    ·    固定默认":""),pair.Value,pair.Key));
        Rule.Text="打开页面时使用："+(store.Fixed.GetValueOrDefault(key)??(Preferences.Current.Remember&&store.Last.ContainsKey(key)?"上次使用的参数":"内置默认"))+"      ·      "+Presets.Describe(store.Resolve(key));
        Items.ItemsSource=list;
        Items.SelectedItem=list.FirstOrDefault(x=>name!=null&&x.Name==name)??list[0];
        Items.ScrollIntoView(Items.SelectedItem);
    }
    void Selected(object sender,SelectionChangedEventArgs e){
        var row=Entry;
        Label.Text=row?.Name??"";
        Snapshot.Text=row==null?"":"将保存选中参数    "+row.Details;
        Delete.IsEnabled=row?.Name!=null;
        Apply.IsEnabled=current!=null&&row?.Job.Mode==current.Mode;
        SetDefault.IsEnabled=row!=null;
    }
    void Change(System.Action action,string message,string? name=null){
        try{action();store.Commit();Refresh(name);Info.Text=message;}
        catch(Exception ex){Info.Text=ex.Message;}
    }
    void Save(object sender,RoutedEventArgs e){
        if(Entry is not {} entry)return;
        string name=Label.Text.Trim();
        if(name.Length==0){Info.Text="请输入预设名称";return;}
        if(store.Named.TryGetValue(name,out var old)){
            if(old.Mode!=Key){Info.Text="该名称已被其他功能使用";return;}
            if(MessageBox.Show(this,"覆盖预设「"+name+"」？","保存预设",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
        }
        Change(()=>{Presets.Validate(entry.Job);store.Named[name]=entry.Job;},"已保存 "+name,name);
    }
    void Pin(object sender,RoutedEventArgs e){
        if(Entry is not {} entry)return;
        var name=entry.Name??Label.Text.Trim();
        if(name.Length==0){Info.Text="请先为这组参数命名，再设为固定默认";return;}
        if(entry.Name==null&&store.Named.ContainsKey(name)){Info.Text="名称已使用，请改名或选中已保存的预设";return;}
        Change(()=>{Presets.Validate(entry.Job);store.Named[name]=entry.Job;store.Fixed[Key]=name;},"下次打开该功能时自动使用 "+name,name);
    }
    void Unpin(object sender,RoutedEventArgs e)=>Change(()=>store.Fixed.Remove(Key),"已恢复上次使用的参数优先");
    void Quick(object sender,RoutedEventArgs e){
        if(Entry is {} entry)Change(()=>{Presets.Validate(entry.Job);store.Quick[Key]=entry.Job;},"右键专用参数已更新");
    }
    void Remove(object sender,RoutedEventArgs e){
        if(Entry?.Name is string name&&MessageBox.Show(this,"删除预设「"+name+"」？","删除预设",MessageBoxButton.YesNo)==MessageBoxResult.Yes)
            Change(()=>store.Remove(name),"预设已删除");
    }
    void Use(object sender,RoutedEventArgs e){Result=Entry?.Job;Close();}
}
