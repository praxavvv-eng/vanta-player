using System.Windows;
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
 using var file=File.Create("artifacts/logs/V3-"+name+".png");enc.Save(file);
 }finally{SelectObject(mem,prev);DeleteObject(bmp);DeleteDC(mem);ReleaseDC(IntPtr.Zero,dc);}
 }
 async void RunPlaybackCheck(Window win){
 void Note(string s)=>File.AppendAllText("artifacts/logs/playback.txt",s+"\n");
 void Require(bool ok,string label){if(!ok) throw new InvalidOperationException(label);}
 try{
 win.Width=960; win.Height=620; win.Left=24; win.Top=28; win.Activate(); await Task.Delay(1100);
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

 Capture(layer,"Windowed");
 foreach(string name in new[]{"Audio","Subtitles","Speed"}){
 p.OpenFlyoutCommand.Execute(name);await Task.Delay(440);Capture(layer,name);p.CloseFlyout();await Task.Delay(230);
 }
 p.ToggleFullscreenCommand.Execute(null);await Task.Delay(700);Note($"fullscreen {p.IsFullscreen} {p.State}");
 Capture(layer,"Fullscreen");
 Require(p.IsFullscreen && !p.IsPlaying,"Fullscreen pause");
 Note($"before size {p.Engine.CurrentAudioId} {p.Engine.CurrentSubtitleId} {p.Engine.TimeMs}");
 await p.ResizeCaptions(50);await Task.Delay(1000);
 Require(!p.IsPlaying && Math.Abs(p.Engine.TimeMs-6000)<500,"Caption reload");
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
 p.BeginHold();await Task.Delay(430);
 Require(p.Engine.Rate==2 && Opacity()==0,"Hold");
 Capture(layer,"Hold");
 Note($"hold {p.Engine.Rate} controls {((FrameworkElement)view.FindName("ControlsLayer")).Opacity}");
 p.EndHold();await Task.Delay(350);Note($"restored {p.Engine.Rate}");
 Require(p.Engine.Rate==1.25f,"Restore");
 Note("PASS");
 }catch(Exception ex){Note(ex.ToString());}finally{win.Close();}
 }
}
