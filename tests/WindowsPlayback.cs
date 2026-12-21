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
 if(name=="LibraryMax"){
 var area=SystemParameters.WorkArea;
 int right=Math.Min(x+w,(int)area.Right), bottom=Math.Min(y+h,(int)area.Bottom);
 x=Math.Max(x,(int)area.Left);y=Math.Max(y,(int)area.Top);w=right-x;h=bottom-y;
 }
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
 [DllImport("gdi32.dll")] static extern uint GetPixel(IntPtr dc,int x,int y);
 static uint Pixel(FrameworkElement element,double fx=.45,double fy=.45)
 {
 var pt=element.PointToScreen(new Point(element.ActualWidth*fx,element.ActualHeight*fy));
 int x=(int)pt.X,y=(int)pt.Y;
 if(!Mine(WindowFromPoint(((long)y<<32)|(uint)x)))return 0;
 var dc=GetDC(IntPtr.Zero);
 try{return GetPixel(dc,x,y)&0xFFFFFF;}finally{ReleaseDC(IntPtr.Zero,dc);}
 }
 async void RunPlaybackCheck(Window win){
 void Note(string s)=>File.AppendAllText("artifacts/logs/playback.txt",s+"\n");
 void Require(bool ok,string label){if(!ok) throw new InvalidOperationException(label);}
 try{
 win.Width=960; win.Height=620; win.Left=24; win.Top=28; win.Activate(); await Task.Delay(1100);
 Capture(win,"Home");
 var vm=Services.GetRequiredService<MainViewModel>();
 var library=Services.GetRequiredService<VantaPlayer.Data.LibraryRepository>();
 for(int i=1;i<=6;i++){
 var path=Path.GetFullPath($"artifacts/Along the Coast — A Very Long Episode Name Season 2 Episode {i} - Restored Edition.mp4");
 if(i!=3) File.Copy("tests/Media/Orbit.mp4",path,true);
 library.UpsertItem(path);library.RecordPlayStart(path);library.SaveProgress(path,i*325000,3600000,false);
 }
 await vm.Home.RefreshLastAsync();await Task.Delay(200);Capture(win,"Continue");
 var title=Children(win).OfType<TextBlock>().First(t=>t.IsVisible && t.Text.StartsWith("S02E"));
 Require(title.Foreground is SolidColorBrush brush && brush.Color.R>150 && title.ActualWidth>160,"Readable resume title");
 var libraryButton=Children(win).OfType<Button>().Single(b=>b.Name=="LibraryButton");
 await Pointer(libraryButton,.5); await Task.Delay(550);
 Require(vm.Home.ContinueItems.Count==6,"History");
 Require(vm.Home.ContinueItems.Select(t=>t.CardTitle.Substring(0,6)).Distinct().Count()==6,"Distinct episodes");
 Capture(win,"Library");
 win.WindowState=WindowState.Maximized;await Task.Delay(400);Capture(win,"LibraryMax");
 win.WindowState=WindowState.Normal;await Task.Delay(350);
 await Pointer(libraryButton,.5);

 vm.Home.OpenSettingsCommand.Execute(null);await Task.Delay(700);
 var settings=Services.GetRequiredService<SettingsViewModel>();
 var controls=Children(win).OfType<RadioButton>().Where(b=>b.GroupName=="SettingsNav").ToList();
 Require(controls.Count==6,"Missing categories");
 foreach(var name in new[]{"Audio","Appearance","Playback","Subtitles","Keyboard","Application","Appearance","Playback"}){
 var radio=controls.Single(b=>b.Content?.ToString()==name);
 long categoryStart=Environment.TickCount64;
 await Pointer(radio,0.45);
 Note($"input cycle incl. pointer waits {Environment.TickCount64-categoryStart}ms");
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
 for(int i=0;i<400 && !p.IsPlaying;i++) await Task.Delay(50);
 Require(win.WindowState==WindowState.Maximized,"Maximized open");
 var surface=(FrameworkElement)FindPlayer(win)!.FindName("Overlay");
 bool Colored(uint pixel)=>pixel>0x040404 && pixel<0xfafafa;
 bool VideoVisible(){
 // The generated gradient has distinct colors across the picture. Reject gray startup chrome.
 static bool Tint(uint pixel) {
 int r=(int)(pixel&255),g=(int)(pixel>>8&255),b=(int)(pixel>>16&255);
 return Math.Max(r,Math.Max(g,b))-Math.Min(r,Math.Min(g,b))>12;
 }
 var a=Pixel(surface,.33,.32);var b=Pixel(surface,.62,.63);
 return Tint(a)&&Tint(b)&&a!=b;
 }
 for(int i=0;i<160&&!VideoVisible();i++)await Task.Delay(25);
 Require(VideoVisible(),"Missing video pixels");
 Note($"first colored sample {Environment.TickCount64-started}ms");
 var edge=surface.PointToScreen(new Point(surface.ActualWidth,surface.ActualHeight));
 Note($"maximized video extent {edge} work area {SystemParameters.WorkArea}");
 Require(edge.Y<=SystemParameters.WorkArea.Bottom+1 && edge.X<=SystemParameters.WorkArea.Right+1,"Video crossed taskbar");
 Capture(surface,"Maximized");
 Note($"playing observed {Environment.TickCount64-started}ms working set {Environment.WorkingSet/1048576}MiB");
 await Task.Delay(800);
 Require(p.IsPlaying && p.DurationMs>28000 && p.CanSeek,"Video did not start");
 Note($"playing {p.IsPlaying} {p.DurationMs} seekable {p.CanSeek}");
 var view=FindPlayer(win)!;
 var layer=(FrameworkElement)view.FindName("Overlay");
 var picture=(FrameworkElement)view.FindName("Surface");
 await Pointer(picture,.5); await Task.Delay(750);
 Require(!p.IsPlaying,"Single click pause");
 await Pointer(picture,.5); await Pointer(picture,.5);await Task.Delay(700);
 Require(p.IsFullscreen&&!p.IsPlaying,"Double click fullscreen");
 await Pointer(picture,.5); await Pointer(picture,.5);await Task.Delay(700);
 Require(!p.IsFullscreen && win.WindowState==WindowState.Maximized && !p.IsPlaying,"Double click restore");
 win.WindowState=WindowState.Normal; await Task.Delay(500);
 Note("Single and double clicks passed");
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
 async Task Resize(int delta){
 var watch=System.Diagnostics.Stopwatch.StartNew();
 var resize=p.ResizeCaptions(delta);int samples=0, blank=0;
 while(!resize.IsCompleted && watch.ElapsedMilliseconds<12000){
 if(!Colored(Pixel(layer)))blank++;
 samples++;
 await Task.Delay(20);
 }
 await resize;
 Note($"subtitle transition {watch.ElapsedMilliseconds}ms samples {samples} blank {blank}");
 Require(samples>0 && blank==0,"Blank frame during caption change");
 }
 await Resize(50);await Task.Delay(350);
 Require(!p.IsPlaying && Math.Abs(p.Engine.TimeMs-6000)<500 && p.Engine.CurrentSubtitleId>=0,"Caption reload");
 Capture(layer,"Resized");
 Note($"after size {p.Engine.CurrentAudioId} {p.Engine.CurrentSubtitleId} {p.Engine.TimeMs} {p.State}");
 p.TogglePlay();await Task.Delay(900);Capture(layer,"PlayingResized");
 await Resize(-25);
 Require(p.IsPlaying,"Playing appearance restore");
 var approach=layer.PointToScreen(new Point(layer.ActualWidth*.35,layer.ActualHeight*.68));
 SetCursorPos((int)approach.X,(int)approach.Y);
 for(int n=0;n<40 && (!p.CanSeek || !rail.IsHitTestVisible);n++)await Task.Delay(20);
 Require(p.CanSeek && rail.IsHitTestVisible,"Timeline unavailable after renderer change");
 foreach(double fraction in new[]{.15,.55,.75}){
 var hover=rail.PointToScreen(new Point(rail.ActualWidth*fraction,rail.ActualHeight*.5));
 SetCursorPos((int)hover.X,(int)hover.Y);
 await Task.Delay(35);
 }
 for(int n=0;n<80 && frame.Source==null;n++) await Task.Delay(25);
 Note($"active preview {frame.Source!=null} playing {p.IsPlaying} seek {p.CanSeek} hover {rail.IsMouseOver} duration {p.DurationMs}");
 Require(frame.Source!=null && p.IsPlaying,"Active preview");
 p.SeekTo(1000);

 double Opacity()=>((FrameworkElement)view.FindName("ControlsLayer")).Opacity;
 async Task Hidden(){
 for(int n=0;n<180 && Opacity()!=0;n++) await Task.Delay(25);
 Require(Opacity()==0,"Auto-hide");
 }
 foreach(var (fx,fy) in new[]{(.5,.5),(.4,.04),(.03,.45),(.97,.5),(.55,.96),(.5,.5)}){
 await Hidden();
 var pt=layer.PointToScreen(new Point(layer.ActualWidth*fx,layer.ActualHeight*fy));
 var watch=System.Diagnostics.Stopwatch.StartNew();
 SetCursorPos((int)pt.X,(int)pt.Y);
 while(Opacity()<.9 && watch.ElapsedMilliseconds<900)await Task.Delay(10);
 Note($"reveal {fx},{fy} {watch.ElapsedMilliseconds}ms");
 Require(Opacity()>=.9,"Pointer reveal");
 }
 p.SeekTo(4000);
 p.SetSpeed(1.25f);
 await Hidden();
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
 var release=System.Diagnostics.Stopwatch.StartNew();
 while(p.Engine.Rate!=1.25f && release.ElapsedMilliseconds<350)await Task.Delay(1);
 Note($"restored {p.Engine.Rate} after {release.Elapsed.TotalMilliseconds:F1}ms");
 var previousPixel=Pixel(layer);
 while(Pixel(layer)==previousPixel && release.ElapsedMilliseconds<1000) await Task.Delay(10);
 Note($"post-release pixel change {release.ElapsedMilliseconds}ms changed {Pixel(layer)!=previousPixel}");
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
 var bad=Path.GetFullPath("artifacts/Unreadable movie.mp4");
 File.WriteAllText(bad,"corrupt media fixture");
 p.OpenQueueAndStart(new[]{bad,clip},0);
 for(int n=0;n<100&&!p.HasError;n++)await Task.Delay(50);
 Require(p.HasError && p.CurrentPath==bad && !p.IsPlaying,"Unreadable file must not complete or advance");
 await p.NextAsync();
 for(int n=0;n<100&&(!p.IsPlaying || p.Engine.CurrentPath!=clip || p.Engine.TimeMs<200);n++)await Task.Delay(50);
 Require(p.IsPlaying && p.Engine.CurrentPath==clip && !p.HasError && p.Engine.TimeMs>=200,"Recover after invalid media");
 Note("Invalid input and recovery passed");
 store.Current.AutoPlayNext=true;
 p.OpenQueueAndStart(new[]{second,clip},0);
 for(int n=0;n<100&&(!p.IsPlaying||p.Engine.CurrentPath!=second||!p.CanSeek);n++)await Task.Delay(50);
 Require(p.Engine.CurrentPath==second && p.IsPlaying && p.CanSeek,"Auto-advance setup");
 p.SeekTo(p.DurationMs-1400);
 for(int n=0;n<140&&(!p.IsPlaying||p.Engine.CurrentPath!=clip||p.Engine.TimeMs<200);n++)await Task.Delay(50);
 Require(p.Engine.CurrentPath==clip && p.IsPlaying && !p.HasError,"Normal episode did not advance");
 Note("Automatic episode advance passed");
 Note("PASS");
 }catch(Exception ex){Note(ex.ToString());}finally{win.Close();}
 }
}
