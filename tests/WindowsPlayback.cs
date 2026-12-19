using System.Windows;

using System.Windows.Media;

using Microsoft.Extensions.DependencyInjection;
using VantaPlayer.Desktop.Views;
using VantaPlayer.Desktop.Services;
using VantaPlayer.Desktop.ViewModels;
using System.IO;
namespace VantaPlayer.Desktop;
public partial class App {
 static PlayerView? FindPlayer(DependencyObject obj){
 if(obj is PlayerView v)return v;
 for(int i=0;i<VisualTreeHelper.GetChildrenCount(obj);i++){
 var found=FindPlayer(VisualTreeHelper.GetChild(obj,i)); if(found!=null)return found;
 }
 return null;
 }
 async void RunPlaybackCheck(Window win){
 void Note(string s)=>File.AppendAllText("artifacts/logs/playback.txt",s+"\n");
 void Require(bool ok,string label){if(!ok) throw new InvalidOperationException(label);}
 try{
 win.Activate(); await Task.Delay(1100); 
 var vm=Services.GetRequiredService<MainViewModel>();
 vm.Home.OpenSettingsCommand.Execute(null);await Task.Delay(700);
 await Services.GetRequiredService<MediaOpener>().OpenPathsAsync(new[]{Path.GetFullPath("tests/Media/Orbit.mp4")});
 var p=vm.Player;
 for(int i=0;i<100 && !p.IsPlaying;i++) await Task.Delay(400);
 await Task.Delay(800);
 Require(p.IsPlaying && p.DurationMs>28000 && p.CanSeek,"Video did not start");
 Note($"playing {p.IsPlaying} {p.DurationMs} seekable {p.CanSeek}");
 var view=FindPlayer(win)!;
 var layer=(FrameworkElement)view.FindName("Overlay");
 p.TogglePlay(); await Task.Delay(450);
 foreach(int x in new[]{10,50,90,20}){
 if(!p.Timeline.Begin(p.DurationMs,p.CanSeek))throw new Exception("not seekable");
 p.IsScrubbing=true;p.PreviewScrub(p.Timeline.Preview(x,100));p.IsScrubbing=false;
 long ms=p.Timeline.Finish(x,100)!.Value;p.SeekTo(ms);await Task.Delay(300);
 Require(p.State.ToString()=="Paused" && Math.Abs(p.Engine.TimeMs-ms)<500,"Paused seek");
 Note($"requested {ms} actual {p.Engine.TimeMs} state {p.State}");
 }
 
 foreach(string name in new[]{"Audio","Subtitles","Speed"}){
 p.OpenFlyoutCommand.Execute(name);await Task.Delay(440);p.CloseFlyout();await Task.Delay(230);
 }
 p.ToggleFullscreenCommand.Execute(null);await Task.Delay(700);Note($"fullscreen {p.IsFullscreen} {p.State}");
 Require(p.IsFullscreen && !p.IsPlaying,"Fullscreen pause");
 Note($"before size {p.Engine.CurrentAudioId} {p.Engine.CurrentSubtitleId} {p.Engine.TimeMs}");
 await p.ResizeCaptions(25);await Task.Delay(1000);
 Require(!p.IsPlaying && Math.Abs(p.Engine.TimeMs-6000)<500,"Caption reload");
 Note($"after size {p.Engine.CurrentAudioId} {p.Engine.CurrentSubtitleId} {p.Engine.TimeMs} {p.State}");
 p.TogglePlay();await Task.Delay(700);p.SetSpeed(1.25f);await Task.Delay(4500);
 double Opacity()=>((FrameworkElement)view.FindName("ControlsLayer")).Opacity;
 long before=p.Engine.TimeMs;
 Note($"controls {((FrameworkElement)view.FindName("ControlsLayer")).Opacity}");
 void KeyPress(System.Windows.Input.Key k) {
 var e=new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice,PresentationSource.FromVisual(layer),Environment.TickCount,k){RoutedEvent=System.Windows.Input.Keyboard.PreviewKeyDownEvent};
 layer.RaiseEvent(e);
 }
 KeyPress(System.Windows.Input.Key.Right);KeyPress(System.Windows.Input.Key.Right);await Task.Delay(300);
  Require(p.Engine.TimeMs>before+8000 && Opacity()==0,"Forward shortcut");
 long jumped=p.Engine.TimeMs;
 Note($"jump {p.Engine.TimeMs} {p.SeekFeedback} opacity {((FrameworkElement)view.FindName("ControlsLayer")).Opacity}");
 KeyPress(System.Windows.Input.Key.Left);await Task.Delay(800);
 Require(p.Engine.TimeMs<jumped-2500 && Opacity()==0,"Backward shortcut");
 Note($"back {p.Engine.TimeMs} opacity {((FrameworkElement)view.FindName("ControlsLayer")).Opacity}");
 p.BeginHold();await Task.Delay(430);
 Require(p.Engine.Rate==2 && Opacity()==0,"Hold");
 Note($"hold {p.Engine.Rate} controls {((FrameworkElement)view.FindName("ControlsLayer")).Opacity}");
 p.EndHold();await Task.Delay(350);Note($"restored {p.Engine.Rate}");
 Require(p.Engine.Rate==1.25f,"Restore");
 Note("PASS");
 }catch(Exception ex){Note(ex.ToString());}finally{win.Close();}
 }
}
