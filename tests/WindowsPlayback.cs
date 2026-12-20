using System.Windows;
using System.Windows.Controls;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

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
 [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
 [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(long point);
 [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
 [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd,IntPtr dc);
 [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
 [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleBitmap(IntPtr dc,int w,int h);
 [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
 [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
 [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
 [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr dst,int dx,int dy,int w,int h,IntPtr src,int sx,int sy,uint mode);
 static bool Mine(IntPtr wnd){GetWindowThreadProcessId(wnd,out var pid);return pid==Environment.ProcessId;}
 static void Capture(FrameworkElement v,string name){
 if (Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT") != "github-hosted") return;
 var pt=v.PointToScreen(new Point(0,0));var end=v.PointToScreen(new Point(v.ActualWidth,v.ActualHeight));
 int x=(int)pt.X,y=(int)pt.Y,w=(int)end.X-x,h=(int)end.Y-y;
 for(int i=x+8;i<x+w-6;i+=24)for(int j=y+8;j<y+h-6;j+=24)
 if(!Mine(WindowFromPoint(((long)j<<32)|(uint)i))){File.AppendAllText("artifacts/logs/playback.txt",$"occluded {i},{j} {name}\n");return;}
 var dc=GetDC(IntPtr.Zero);var mem=CreateCompatibleDC(dc);var bmp=CreateCompatibleBitmap(dc,w,h);var prev=SelectObject(mem,bmp);
 try{
 if(!BitBlt(mem,0,0,w,h,dc,x,y,0x40CC0020))return;
 var src=Imaging.CreateBitmapSourceFromHBitmap(bmp,IntPtr.Zero,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
 var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(src));
 using var file=File.Create("artifacts/logs/Aven-"+name+".png");enc.Save(file);
 }finally{SelectObject(mem,prev);DeleteObject(bmp);DeleteDC(mem);ReleaseDC(IntPtr.Zero,dc);}
 }
 [DllImport("user32.dll")] static extern bool SetCursorPos(int x,int y);
 [DllImport("user32.dll")] static extern void mouse_event(uint flags,uint x,uint y,uint data,UIntPtr extra);
 static IEnumerable<DependencyObject> Children(DependencyObject parent) {
 for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++){
 var child=VisualTreeHelper.GetChild(parent,i);yield return child;
 foreach(var c in Children(child))yield return c;
 }}
 static async Task Pointer(FrameworkElement element,double fraction,double? drag=null) {
 if(Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT")!="github-hosted") throw new InvalidOperationException("Hosted Windows only");
 void Move(double x){
 var pt=element.PointToScreen(new Point(element.ActualWidth*x,element.ActualHeight/2));
 if(!Mine(WindowFromPoint(((long)(int)pt.Y<<32)|(uint)(int)pt.X)))throw new InvalidOperationException("Obstructed control");
 SetCursorPos((int)pt.X,(int)pt.Y);
 }
 Move(fraction);
 await Task.Delay(45);
 mouse_event(2,0,0,0,UIntPtr.Zero);
 try {await Task.Delay(42); if(drag.HasValue){Move(drag.Value);await Task.Delay(85);}}
 finally {mouse_event(4,0,0,0,UIntPtr.Zero);}
 await Task.Delay(55);
 }
 async void RunPlaybackCheck(Window win){
 void Note(string s)=>File.AppendAllText("artifacts/logs/playback.txt",s+"\n");
 void Require(bool ok,string label){if(!ok) throw new InvalidOperationException(label);}
 try{
 win.Width=960; win.Height=620; win.Left=24; win.Top=28; win.Activate(); await Task.Delay(1100);
 Capture(win,"Home");
 var vm=Services.GetRequiredService<MainViewModel>();
 vm.Home.OpenSettingsCommand.Execute(null);await Task.Delay(700);
 var settings=Services.GetRequiredService<SettingsViewModel>();
 var controls=Children(win).OfType<RadioButton>().Where(b=>b.GroupName=="SettingsNav").ToList();
 Require(controls.Count==6,"Missing categories");
 foreach(var name in new[]{"Audio","Appearance","Playback","Subtitles","Keyboard","Application","Appearance","Playback"}){
 var radio=controls.Single(b=>b.Content?.ToString()==name);
 await Pointer(radio,0.45);
 var seen=Children(win).OfType<StackPanel>().Where(c=>c.Name.StartsWith("Sec") && c.IsVisible).Select(c=>c.Name).ToArray();
 Note($"category {name} -> {string.Join(",",seen)}");
 Require(settings.Category==name && seen.SequenceEqual(new[]{"Sec"+name}) && radio.IsChecked==true,"Category switch");
 }
 await Task.Delay(250);
 Capture(win,"Settings");
 settings.SeekSeconds=11;
 var store=Services.GetRequiredService<SettingsService>();
 store.Flush();
 Require(Services.GetRequiredService<VantaPlayer.Data.SettingsRepository>().Load().SeekSeconds==11,"Persist interval");
 settings.SeekSeconds=5;
 store.Flush();
 var started=Environment.TickCount64;
 await Services.GetRequiredService<MediaOpener>().OpenPathsAsync(new[]{Path.GetFullPath("tests/Media/Orbit.mp4"), Path.GetFullPath("tests/Media/Orbit.srt")});
 var p=vm.Player;
 for(int i=0;i<100 && !p.IsPlaying;i++) await Task.Delay(400);
 Note($"playing observed {Environment.TickCount64-started}ms working set {Environment.WorkingSet/1048576}MiB");
 await Task.Delay(800);
 Require(p.IsPlaying && p.DurationMs>28000 && p.CanSeek,"Video did not start");
 Note($"playing {p.IsPlaying} {p.DurationMs} seekable {p.CanSeek}");
 var view=FindPlayer(win)!;
 var layer=(FrameworkElement)view.FindName("Overlay");
 p.TogglePlay(); await Task.Delay(450);
 var rail=(Slider)view.FindName("SeekSlider");
 await Pointer(rail,.5);await Task.Delay(450);
 Note($"click {p.Engine.TimeMs}");
 Require(Math.Abs(p.Engine.TimeMs-p.DurationMs/2)<600,"Native click");
 await Pointer(rail,.5,.2);await Task.Delay(450);
 Note($"drag {p.Engine.TimeMs}");
 Require(Math.Abs(p.Engine.TimeMs-p.DurationMs/5)<600,"Native drag");
 view.ShowPreview(rail.ActualWidth*.45);
 var frame=(System.Windows.Controls.Image)view.FindName("PreviewFrame");
 for(int n=0;n<50 && frame.Source==null;n++)await Task.Delay(100);
 Require(frame.Source!=null && !p.IsPlaying,"Missing thumbnail");
 await Task.Delay(200); Capture(layer,"Preview");
 view.ToggleMini(); await Task.Delay(500);
 Require(win.Width<500 && !p.IsPlaying && p.Engine.TimeMs>5000,"Mini");
 Capture(layer,"Mini");
 view.ToggleMini(); await Task.Delay(500);
 Require(win.Width==960 && !p.IsPlaying,"Restore window");
 Note("preview and mini passed");
 foreach(int x in new[]{10,50,90,20}){
 if(!p.Timeline.Begin(p.DurationMs,p.CanSeek))throw new Exception("not seekable");
 p.IsScrubbing=true;p.PreviewScrub(p.Timeline.Preview(x,100));p.IsScrubbing=false;
 long ms=p.Timeline.Finish(x,100)!.Value;p.SeekTo(ms);await Task.Delay(300);
 Require(p.State.ToString()=="Paused" && Math.Abs(p.Engine.TimeMs-ms)<500,"Paused seek");
 Note($"requested {ms} actual {p.Engine.TimeMs} state {p.State}");
 }

 Capture(layer,"Windowed");
 foreach(string name in new[]{"Audio","Subtitles","Speed"}){
 p.OpenFlyoutCommand.Execute(name);await Task.Delay(440);Capture(layer,name);p.CloseFlyout();await Task.Delay(230);
 }
 p.ToggleFullscreenCommand.Execute(null);await Task.Delay(700);Note($"fullscreen {p.IsFullscreen} {p.State}");
 Capture(layer,"Fullscreen");
 Require(p.IsFullscreen && !p.IsPlaying,"Fullscreen pause");
 Note($"before size {p.Engine.CurrentAudioId} {p.Engine.CurrentSubtitleId} {p.Engine.TimeMs}");
 await p.ResizeCaptions(50);await Task.Delay(1000);
 Require(!p.IsPlaying && Math.Abs(p.Engine.TimeMs-6000)<500 && p.Engine.CurrentSubtitleId>=0,"Caption reload");
 Capture(layer,"Resized");
 Note($"after size {p.Engine.CurrentAudioId} {p.Engine.CurrentSubtitleId} {p.Engine.TimeMs} {p.State}");
 p.TogglePlay();await Task.Delay(1300);Capture(layer,"PlayingResized");p.SetSpeed(1.25f);await Task.Delay(4500);
 double Opacity()=>((FrameworkElement)view.FindName("ControlsLayer")).Opacity;
 long before=p.Engine.TimeMs;
 Note($"controls {((FrameworkElement)view.FindName("ControlsLayer")).Opacity}");
 void KeyPress(System.Windows.Input.Key k) {
 var e=new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice,PresentationSource.FromVisual(layer),Environment.TickCount,k){RoutedEvent=System.Windows.Input.Keyboard.PreviewKeyDownEvent};
 layer.RaiseEvent(e);
 }
 KeyPress(System.Windows.Input.Key.Right);KeyPress(System.Windows.Input.Key.Right);await Task.Delay(300);
  Require(p.Engine.TimeMs>before+8000 && Opacity()==0,"Forward shortcut");
 Capture(layer,"Jump");
 long jumped=p.Engine.TimeMs;
 Note($"jump {p.Engine.TimeMs} {p.SeekFeedback} opacity {((FrameworkElement)view.FindName("ControlsLayer")).Opacity}");
 KeyPress(System.Windows.Input.Key.Left);await Task.Delay(800);
 Require(p.Engine.TimeMs<jumped-2500 && Opacity()==0,"Backward shortcut");
 Note($"back {p.Engine.TimeMs} opacity {((FrameworkElement)view.FindName("ControlsLayer")).Opacity}");
 var center = layer.PointToScreen(new Point(layer.ActualWidth/2,layer.ActualHeight/2));
 Require(Mine(WindowFromPoint(((long)(int)center.Y<<32)|(uint)(int)center.X)),"Picture obscured");
 SetCursorPos((int)center.X,(int)center.Y);
 await Task.Delay(100);
 mouse_event(2,0,0,0,UIntPtr.Zero);
 try {
 await Task.Delay(570);
 Require(p.Engine.Rate==2 && Opacity()==0,"Hold");
 Capture(layer,"Hold");
 Note($"hold {p.Engine.Rate} controls {((FrameworkElement)view.FindName("ControlsLayer")).Opacity}");
 } finally { mouse_event(4,0,0,0,UIntPtr.Zero); }
 await Task.Delay(350);Note($"restored {p.Engine.Rate}");
 Require(p.Engine.Rate==1.25f,"Restore");
 p.ToggleFullscreenCommand.Execute(null);
 await Task.Delay(500);
 var clip=Path.GetFullPath("tests/Media/Orbit.mp4");
 var second=Path.GetFullPath("artifacts/Orbit S01E02.mp4");
 File.Copy(clip,second,true);
 p.OpenQueueAndStart(new[]{clip,second},0);
 await p.NextAsync();
 for(int n=0;n<60 && (!p.IsPlaying || p.Engine.CurrentPath!=second);n++)await Task.Delay(100);
 Require(p.CurrentPath==second && p.Engine.CurrentPath==second && p.IsPlaying,"Next episode");
 await Task.Delay(350);
 await p.PreviousAsync();
 for(int n=0;n<60 && (!p.IsPlaying || p.Engine.CurrentPath!=clip);n++)await Task.Delay(100);
 Require(p.CurrentPath==clip && p.Engine.CurrentPath==clip && p.IsPlaying,"Previous episode");
 Note("Rapid switch and next/previous passed");
 Note("PASS");
 }catch(Exception ex){Note(ex.ToString());}finally{win.Close();}
 }
}
