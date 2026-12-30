using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace OkkTools;

public partial class CommandWindow
{
    static readonly string[] Options=("-i -map -map_metadata -map_chapters -metadata -c -c:v -c:a -c:s -codec -vcodec -acodec -an -vn -sn -dn -ss -t -to -s -r -fps_mode -vsync -frames:v -frame_limit -vf -af -filter_complex -filter:v -filter:a -pix_fmt -preset -profile:v -level:v -tune -crf -cq -rc -b:v -b:a -maxrate -bufsize -q:v -q:a -ar -ac -sample_fmt -f -movflags -y -n -hide_banner -loglevel -v -threads -hwaccel -hwaccel_output_format -shortest -stream_loop -itsoffset -copyts -start_at_zero -avoid_negative_ts -force_key_frames -g -bf -refs -tag:v -disposition -pass -passlogfile -start_number -framerate -color_range -colorspace -aspect -attach -dump_attachment -bsf:v -bsf:a -readrate -re -version -encoders -formats -filters -h").Replace(" -frame_limit","").Split(' ');
    static readonly string[] Names=["{input}","{name}","{ext}","{input_dir}","{output}","{output:mp4}","{output:mkv}","{index}"];
    int replaceAt;
    void Edited(object sender,TextChangedEventArgs e){
        if(Colors==null)return;
        Colors.Inlines.Clear();
        var code=Code.Text;
        var tokens=Regex.Matches(code,@"\{[^}\s]*\}|(?<!\S)ffmpeg(?:\.exe)?|(?<!\S)-[A-Za-z0-9_:.-]+|[^\s{}]+|\s+|.");
        bool quoted=false;
        foreach(Match token in tokens){
            var s=token.Value;
            var brush=s.StartsWith('{')?Brushes.Aquamarine:s.StartsWith("ffmpeg")?Brushes.LightSkyBlue:
                quoted||s.StartsWith('"')?Brushes.PeachPuff:s.StartsWith('-')?Brushes.Plum:Brushes.WhiteSmoke;
            if(s.Count(c=>c=='"')%2!=0)quoted=!quoted;
            Colors.Inlines.Add(new System.Windows.Documents.Run(s){Foreground=brush});
        }
        if(Code.IsKeyboardFocused)Dispatcher.InvokeAsync(()=>Suggest(false));
    }
    void Scrolled(object sender,ScrollChangedEventArgs e)=>Colors.RenderTransform=new TranslateTransform(-e.HorizontalOffset,0);
    void Suggest(bool explicitRequest){
        if(!Code.IsKeyboardFocused)return;
        int end=Code.CaretIndex;
        var prefix=Regex.Match(Code.Text[..end],@"(?:^|\s|"")(?<word>-[\w:.-]*|\{[\w:]*)$");
        if(!prefix.Success&&!explicitRequest){Suggestions.IsOpen=false;return;}
        var word=prefix.Groups["word"].Value;
        replaceAt=end-word.Length;
        var choices=(word.StartsWith('{')?Names:Options).Where(x=>x.StartsWith(word,StringComparison.OrdinalIgnoreCase)&&x!=word).Take(18).ToList();
        Choices.ItemsSource=choices;
        if(choices.Count==0){Suggestions.IsOpen=false;return;}
        Choices.SelectedIndex=0;
        Suggestions.HorizontalOffset=Math.Max(0,Math.Min(Code.ActualWidth-290,Code.GetRectFromCharacterIndex(replaceAt).X));
        Suggestions.IsOpen=true;
    }
    void InsertChoice(){
        if(Choices.SelectedItem is not string text)return;
        int end=Code.CaretIndex;
        if(replaceAt>end)return;
        Code.Select(replaceAt,end-replaceAt);
        Code.SelectedText=text;
        Code.CaretIndex=replaceAt+text.Length;
        Suggestions.IsOpen=false;
    }
    void EditKey(object sender,KeyEventArgs e){
        if(e.Key==Key.Space&&Keyboard.Modifiers==ModifierKeys.Control){e.Handled=true;Suggest(true);return;}
        if(!Suggestions.IsOpen||Keyboard.Modifiers!=ModifierKeys.None)return;
        if(e.Key==Key.Escape){Suggestions.IsOpen=false;e.Handled=true;}
        if(e.Key is Key.Enter or Key.Tab){InsertChoice();e.Handled=true;}
        if(e.Key is Key.Down or Key.Up){
            Choices.SelectedIndex=Math.Clamp(Choices.SelectedIndex+(e.Key==Key.Down?1:-1),0,Choices.Items.Count-1);
            Choices.ScrollIntoView(Choices.SelectedItem);e.Handled=true;
        }
        if(e.Key is Key.Left or Key.Right or Key.Home or Key.End)Suggestions.IsOpen=false;
    }
    void ClickChoice(object sender,MouseButtonEventArgs e){
        if(ItemsControl.ContainerFromElement(Choices,(DependencyObject)e.OriginalSource) is ListBoxItem item){
            Choices.SelectedItem=item.DataContext;InsertChoice();e.Handled=true;
        }
    }
    void EditBlur(object sender,KeyboardFocusChangedEventArgs e){if(!Suggestions.IsMouseOver)Suggestions.IsOpen=false;}
}
