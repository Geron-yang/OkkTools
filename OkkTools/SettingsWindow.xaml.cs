using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace OkkTools;

public partial class SettingsWindow:Window
{
    static readonly string[] Modes=["System","Light","Dark"];
    static readonly int[] Delays=[3,5,10];
    string selected="System";
    public SettingsWindow(){
        InitializeComponent();
        StartPage.ItemsSource=new[]{"格式转换","视频压缩","提取序列帧","提取音频","提取字幕","视频剪切"};
        Delay.ItemsSource=Delays.Select(s=>s+" 秒").ToArray();
        string[] names=["跟随系统","浅色","深色"];
        for(int i=0;i<Modes.Length;i++){
            var mode=Modes[i];
            var sample=new System.Windows.Controls.Primitives.UniformGrid{Columns=2};
            sample.Children.Add(Swatch(i==2));sample.Children.Add(Swatch(i!=1));
            var stack=new StackPanel();
            stack.Children.Add(sample);
            stack.Children.Add(new TextBlock{Text=names[i],FontWeight=FontWeights.SemiBold,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,6,0,0)});
            var button=new Button{Content=stack,Margin=new Thickness(5,0,5,0),Padding=new Thickness(8),HorizontalContentAlignment=HorizontalAlignment.Stretch};
            button.Click+=(_,_)=>Select(mode);
            Choices.Children.Add(button);
        }
        Load(Preferences.Current);
        Feedback.Text=Preferences.Error??"";
        Closed+=(_,_)=>Appearance.Apply(Preferences.Current.Theme);
    }
    static Border Swatch(bool dark){
        var bg=dark?Color.FromRgb(27,36,51):Color.FromRgb(230,237,249);
        var panel=new StackPanel{Margin=new Thickness(9)};
        panel.Children.Add(new Border{Height=5,CornerRadius=new CornerRadius(2),Width=27,Background=Brushes.CornflowerBlue,HorizontalAlignment=HorizontalAlignment.Left});
        panel.Children.Add(new Border{Height=12,CornerRadius=new CornerRadius(3),Margin=new Thickness(0,6,0,0),Background=dark?Brushes.SlateGray:Brushes.White});
        return new Border{Background=new SolidColorBrush(bg),Child=panel};
    }
    void Select(string mode){
        selected=mode;Appearance.Apply(mode);
        for(int i=0;i<Modes.Length;i++){
            var b=(Button)Choices.Children[i];
            b.SetResourceReference(BackgroundProperty,Modes[i]==mode?"Tint":"Panel");
            b.SetResourceReference(BorderBrushProperty,Modes[i]==mode?"Accent":"Line");
        }
        ThemeInfo.Text=(mode=="System"?"随 Windows 应用模式自动切换":"实时预览，取消时恢复原主题")+"   ·   当前为"+(Appearance.Dark?"深色":"浅色");
    }
    void Load(Preferences p){
        Select(p.Theme);StartPage.SelectedIndex=p.StartPage;
        Delay.SelectedIndex=Array.IndexOf(Delays,p.CloseDelay);
        Remember.IsChecked=p.Remember;Logs.IsChecked=p.Logs;Poster.IsChecked=p.Thumbnails;
    }
    void Save(object sender,RoutedEventArgs e){
        try{
            new Preferences(selected,Logs.IsChecked==true,Poster.IsChecked==true,Delays[Delay.SelectedIndex],Remember.IsChecked==true,StartPage.SelectedIndex).Save(Preferences.Location);
            Close();
        }catch(Exception ex){Feedback.Text=ex.Message;}
    }
    void Reset(object sender,RoutedEventArgs e)=>Load(new());
    void Cancel(object sender,RoutedEventArgs e)=>Close();
    void Manage(object sender,RoutedEventArgs e)=>new PresetWindow(null){Owner=this}.ShowDialog();
    void InstallFolder(object sender,RoutedEventArgs e){
        try{Process.Start(new ProcessStartInfo(AppContext.BaseDirectory){UseShellExecute=true});}
        catch(Exception ex){Feedback.Text=ex.Message;}
    }
    void DirectoryClick(object sender,RoutedEventArgs e){
        try{
            Directory.CreateDirectory(Presets.Root);
            Process.Start(new ProcessStartInfo(Presets.Root){UseShellExecute=true});
        }catch(Exception ex){Feedback.Text=ex.Message;}
    }
}
