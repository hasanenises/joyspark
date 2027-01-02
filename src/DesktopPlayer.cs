using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
namespace JoyWallpaper {
 class Entry {public string Path,Name,Thumb,PreviewPath;public bool Motion,Project;}
 static class ShellSurface {
  [StructLayout(LayoutKind.Sequential)]public struct Rect {public int L,T,R,B;}
  public delegate bool EnumProc(IntPtr h,IntPtr l);
  [DllImport("user32.dll")]public static extern bool EnumWindows(EnumProc e,IntPtr l);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)]public static extern IntPtr FindWindowEx(IntPtr h,IntPtr after,string cls,string title);
  [DllImport("user32.dll")]public static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")]public static extern bool GetWindowRect(IntPtr h,out Rect r);
  [DllImport("user32.dll")]public static extern IntPtr GetParent(IntPtr h);
  [DllImport("user32.dll")]public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")]public static extern bool IsWindow(IntPtr h);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)]public static extern int GetClassName(IntPtr h,StringBuilder cls,int n);
  public static string ClassName(IntPtr h){var b=new StringBuilder(256);GetClassName(h,b,256);return b.ToString();}

  static uint ShellPid(IntPtr prog){
   if(prog==IntPtr.Zero||!IsWindowVisible(prog))return 0;
   uint pid;GetWindowThreadProcessId(prog,out pid);try{using(var proc=System.Diagnostics.Process.GetProcessById((int)pid))return String.Equals(proc.ProcessName,"explorer",StringComparison.OrdinalIgnoreCase)?pid:0;}catch{return 0;}
  }
  static bool Owned(IntPtr h,uint pid){uint actual;GetWindowThreadProcessId(h,out actual);return actual==pid;}
  public static IntPtr FindHost(){
   IntPtr result=IntPtr.Zero;uint pid=ShellPid(FindWindow("Progman",null));if(pid==0)return IntPtr.Zero;
   EnumWindows(delegate(IntPtr h,IntPtr l){
    string cls=ClassName(h);if(!Owned(h,pid)||!IsWindowVisible(h)||(cls!="WorkerW"&&cls!="Progman"))return true;
    if(FindWindowEx(h,IntPtr.Zero,"SHELLDLL_DefView",null)==IntPtr.Zero)return true;
    Rect icons;if(!GetWindowRect(h,out icons))return true;
    IntPtr candidate=h;
    for(int i=0;i<12;i++){
     candidate=FindWindowEx(IntPtr.Zero,candidate,"WorkerW",null);if(candidate==IntPtr.Zero)break;
     Rect bounds;if(!Owned(candidate,pid)||!IsWindowVisible(candidate)||FindWindowEx(candidate,IntPtr.Zero,"SHELLDLL_DefView",null)!=IntPtr.Zero||!GetWindowRect(candidate,out bounds))continue;
     if(bounds.R-bounds.L>=640&&bounds.B-bounds.T>=480&&bounds.L<=icons.L+8&&bounds.T<=icons.T+8&&bounds.R>=icons.R-8&&bounds.B>=icons.B-8){result=candidate;return false;}
    }return true;
   },IntPtr.Zero);return result;
  }
  [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr FindWindow(string cls,string title);
  [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);
  [DllImport("user32.dll",SetLastError=true)]static extern IntPtr SendMessageTimeout(IntPtr h,uint msg,IntPtr w,IntPtr l,uint flags,uint timeout,out IntPtr result);
  // Modern Explorer may use a layered icon view and a wallpaper child within Progman.
  // Only accept this layout when both children belong to the verified Explorer process.
  [DllImport("user32.dll",EntryPoint="GetWindowLongW")]static extern int WindowStyle(IntPtr h,int index);
  [DllImport("user32.dll")]static extern bool GetClientRect(IntPtr h,out Rect r);
  [DllImport("user32.dll",SetLastError=true)]static extern bool SetLayeredWindowAttributes(IntPtr h,uint key,byte alpha,uint flags);
  [DllImport("user32.dll",SetLastError=true)]static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int w,int hgt,uint flags);
  [DllImport("user32.dll")]static extern IntPtr GetWindow(IntPtr h,uint command);
  static IntPtr FindCompatibleHost(out IntPtr icons){
   icons=IntPtr.Zero;IntPtr prog=FindWindow("Progman",null);uint pid=ShellPid(prog);
   if(pid!=0&&(WindowStyle(prog,-20)&0x00200000)!=0){
    IntPtr view=FindWindowEx(prog,IntPtr.Zero,"SHELLDLL_DefView",null);
    if(view!=IntPtr.Zero&&Owned(view,pid)){
     IntPtr worker=FindWindowEx(prog,view,"WorkerW",null);Rect bounds;
     if(worker!=IntPtr.Zero&&Owned(worker,pid)&&GetClientRect(prog,out bounds)&&bounds.R-bounds.L>=640&&bounds.B-bounds.T>=480){
      icons=view;return prog;
     }
    }
    // A raised desktop without its verified icon/backdrop pair is not safe to cover.
    return IntPtr.Zero;
   }
   return FindHost();
  }
  public static bool GetSurfaceSize(IntPtr h,out Rect r){return GetClientRect(h,out r)&&r.R>r.L&&r.B>r.T;}
  [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
  static extern IntPtr CreateWindowEx(uint ex,string cls,string title,uint style,int x,int y,int w,int h,IntPtr parent,IntPtr menu,IntPtr instance,IntPtr param);
  [DllImport("user32.dll")]public static extern bool DestroyWindow(IntPtr window);
  public static IntPtr CreateWallpaperLayer(IntPtr parent,IntPtr icons,int w,int h){
   uint pid=ShellPid(parent);
   if(pid==0||GetParent(icons)!=parent||!Owned(icons,pid))throw new InvalidOperationException("Desktop icon host changed.");
   // WPF strips WS_EX_LAYERED from opaque HwndSource windows. Put the WPF
   // surface and its native video children inside our own layered container.
   const uint WS_EX_LAYERED=0x80000, WS_EX_NOACTIVATE=0x08000000, WS_EX_TRANSPARENT=0x20;
   const uint WS_CHILD=0x40000000, WS_CLIPCHILDREN=0x02000000, WS_CLIPSIBLINGS=0x04000000;
   IntPtr own=CreateWindowEx(WS_EX_LAYERED|WS_EX_NOACTIVATE|WS_EX_TRANSPARENT,"STATIC",null,
    WS_CHILD|WS_CLIPCHILDREN|WS_CLIPSIBLINGS,0,0,w,h,parent,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
   if(own==IntPtr.Zero)throw new System.ComponentModel.Win32Exception();
   try{
    if(!SetLayeredWindowAttributes(own,0,255,2))throw new System.ComponentModel.Win32Exception();
    // Place the container below the verified icons before showing it. Never move Explorer windows.
    if(!SetWindowPos(own,icons,0,0,w,h,0x0010))throw new System.ComponentModel.Win32Exception();
    if(GetParent(own)!=parent||GetWindow(icons,2)!=own)throw new InvalidOperationException("Could not place wallpaper below desktop icons.");
    if(!SetWindowPos(own,IntPtr.Zero,0,0,w,h,0x0010|0x0004|0x0040))throw new System.ComponentModel.Win32Exception();
    return own;
   }catch{DestroyWindow(own);throw;}
  }
  public static IntPtr EnsureHost(out IntPtr icons){
   var host=FindCompatibleHost(out icons);if(host!=IntPtr.Zero)return host;
   IntPtr prog=IntPtr.Zero;for(int i=0;i<8;i++){prog=FindWindow("Progman",null);if(ShellPid(prog)!=0)break;Thread.Sleep(250);}
   if(ShellPid(prog)==0)return IntPtr.Zero;
   // No public native video-wallpaper API. Ask Explorer for its temporary backdrop.
   // Windows 10 may need the two-phase 0xD request after a cold start.
   IntPtr ignored;SendMessageTimeout(prog,0x052C,new IntPtr(0xD),IntPtr.Zero,2,700,out ignored);Thread.Sleep(180);
   if(ShellPid(prog)==0)return IntPtr.Zero;
   SendMessageTimeout(prog,0x052C,new IntPtr(0xD),new IntPtr(1),2,700,out ignored);
   for(int i=0;i<12;i++){host=FindCompatibleHost(out icons);if(host!=IntPtr.Zero)return host;Thread.Sleep(180);}
   if(ShellPid(prog)==0)return IntPtr.Zero;
   SendMessageTimeout(prog,0x052C,IntPtr.Zero,IntPtr.Zero,2,700,out ignored);
   for(int i=0;i<8;i++){host=FindCompatibleHost(out icons);if(host!=IntPtr.Zero)return host;Thread.Sleep(150);}
   return IntPtr.Zero;
  }

 }
 class DesktopPlayer {
  readonly string root,selected,log,status;readonly bool test;
  System.Windows.Application app;HwndSource window;Grid grid;IntPtr parent,layer;BufferedLoop media;DirectGpuLoop gpu;WebView2 web;DispatcherTimer pulse;EventWaitHandle stop;bool ready;DateTime start;int checks,screenWidth,screenHeight;
  public DesktopPlayer(string r,string file,bool demo){root=r;selected=file;test=demo;log=Path.Combine(root,"independent.log");status=Path.Combine(root,"independent-state.txt");}
  void Log(string s){try{File.AppendAllText(log,DateTime.Now.ToString("s")+" "+s+Environment.NewLine);}catch{}}
  void State(string s){try{File.WriteAllText(status,s+"\n"+selected+"\n"+System.Diagnostics.Process.GetCurrentProcess().Id);}catch{}Log(s);}
  static bool Under(string path,string parent){return String.Equals(Path.GetDirectoryName(Path.GetFullPath(path)),Path.GetFullPath(parent).TrimEnd('\\'),StringComparison.OrdinalIgnoreCase);}
  void EnsureAllowed(){if(File.Exists(selected)){if(!Under(selected,Path.Combine(root,"Motion"))||!LivelyProjects.MotionExtension(Path.GetExtension(selected))||(File.GetAttributes(selected)&FileAttributes.ReparsePoint)!=0)throw new IOException("Video outside owned collection.");}
   else if(Directory.Exists(selected)){if(!Under(selected,Path.Combine(root,"Projects"))||(File.GetAttributes(selected)&FileAttributes.ReparsePoint)!=0)throw new IOException("Project outside owned collection.");LivelyProjects.ReadProject(selected);}
   else throw new FileNotFoundException();}
  public int Run(){try{
   EnsureAllowed();start=DateTime.UtcNow;stop=new EventWaitHandle(false,EventResetMode.ManualReset,InstallationLifecycle.PlayerStopName(root));stop.Reset();app=new System.Windows.Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
   app.DispatcherUnhandledException+=(s,e)=>{State("ERROR "+e.Exception.Message);e.Handled=true;Close();};
   IntPtr icons;parent=ShellSurface.EnsureHost(out icons);if(parent==IntPtr.Zero){State("ERROR Could not find a compatible Windows desktop wallpaper surface.");return 2;}
   ShellSurface.Rect r;if(!ShellSurface.GetSurfaceSize(parent,out r)){State("ERROR Desktop wallpaper surface has an invalid size.");return 2;}int w=r.R-r.L,h=r.B-r.T;screenWidth=w;screenHeight=h;
   if(icons!=IntPtr.Zero)layer=ShellSurface.CreateWallpaperLayer(parent,icons,w,h);
   IntPtr host=layer!=IntPtr.Zero?layer:parent;
   var param=new HwndSourceParameters("JoyWallpaper Independent"){ParentWindow=host,PositionX=0,PositionY=0,Width=w,Height=h,WindowStyle=unchecked((int)0x50000000),ExtendedWindowStyle=0x080000A0};
   window=new HwndSource(param);grid=new Grid{Background=Brushes.Black};window.RootVisual=grid;
   if(ShellSurface.GetParent(window.Handle)!=host||!ShellSurface.IsWindowVisible(window.Handle)){State("ERROR Desktop background surface could not be placed below the icons.");Close();return 3;}
   Log(icons==IntPtr.Zero?"Classic desktop layout":"Raised desktop layout");
   Log("Child "+window.Handle+" parent "+parent+" size "+w+"x"+h);
   app.Dispatcher.BeginInvoke(new Action(()=>{if(Directory.Exists(selected)){var e=LivelyProjects.ReadProject(selected);if(String.IsNullOrWhiteSpace(e.PreviewPath))StartWeb(selected,null);else StartMedia(e.PreviewPath);}else StartMedia(selected);}),DispatcherPriority.ApplicationIdle);
   pulse=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(500)};pulse.Tick+=(s,e)=>Check();pulse.Start();app.Run();return ready?0:4;
  }catch(Exception e){State("ERROR "+e.Message);Close();return 5;}}
  void MarkReady(string msg){if(ready)return;ready=true;State("READY "+msg);}
  void StartMedia(string path){
   string ext=Path.GetExtension(path);
   if(ext.Equals(".gif",StringComparison.OrdinalIgnoreCase)||ext.Equals(".webm",StringComparison.OrdinalIgnoreCase)||ext.Equals(".ogv",StringComparison.OrdinalIgnoreCase)){StartWeb(Path.GetDirectoryName(path),path);return;}
   // Retain the cached poster below both native decks as a safe non-black fallback.
   try{
    string poster=Directory.Exists(selected)?LivelyProjects.ReadProject(selected).Thumb:Path.Combine(root,"Thumbs",Path.GetFileNameWithoutExtension(path)+".jpg");
    if(File.Exists(poster)){
     var b=new System.Windows.Media.Imaging.BitmapImage();b.BeginInit();b.CacheOption=System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;b.UriSource=new Uri(poster);b.EndInit();b.Freeze();
     grid.Children.Add(new Image{Source=b,Stretch=Stretch.UniformToFill,IsHitTestVisible=false});
    }
   }catch(Exception e){Log("Poster fallback: "+e.Message);}
   long knownPeriod,knownBlend;
   BufferedLoop.KnownSmart(path,out knownPeriod,out knownBlend);
   {
    try{
     gpu=new DirectGpuLoop(window.Handle,app.Dispatcher,path,screenWidth,screenHeight,knownPeriod,knownBlend,
      (w,h)=>MarkReady("direct GPU video "+w+"x"+h),
      err=>{Log("Direct GPU fallback: "+err.Message);if(gpu!=null){gpu.Dispose();gpu=null;}StartBuffered(path);},Log);
     gpu.Start();return;
    }catch(Exception ex){Log("Direct GPU setup fallback: "+ex.Message);if(gpu!=null){gpu.Dispose();gpu=null;}}
   }
   StartBuffered(path);
  }
  void StartBuffered(string path){
   media=new BufferedLoop(grid,path,(w,h)=>MarkReady("video "+w+"x"+h),err=>{Log("Media fallback: "+err.Message);media=null;StartWeb(Path.GetDirectoryName(path),path);},Log,screenWidth,screenHeight);
   media.Start();
  }
  async void StartWeb(string folder,string video){try{
   web=new WebView2{DefaultBackgroundColor=System.Drawing.Color.Black};grid.Children.Add(web);
   var environment=await CoreWebView2Environment.CreateAsync(null,Path.Combine(root,"Independent","WebCache"),null);
   await web.EnsureCoreWebView2Async(environment);
   var c=web.CoreWebView2;c.Settings.AreDevToolsEnabled=false;c.Settings.AreDefaultContextMenusEnabled=false;c.Settings.AreHostObjectsAllowed=false;c.Settings.IsWebMessageEnabled=false;c.Settings.IsStatusBarEnabled=false;
   c.SetVirtualHostNameToFolderMapping("joywallpaper.example",folder,CoreWebView2HostResourceAccessKind.DenyCors);
   c.AddWebResourceRequestedFilter("*",CoreWebView2WebResourceContext.All);
   // Wallpaper HTML must remain inside the local, virtual HTTPS origin and may never open another program.
   Func<string,bool> localUri=raw=>{Uri u;return Uri.TryCreate(raw,UriKind.Absolute,out u)&&((u.Scheme=="https"&&u.Host=="joywallpaper.example"&&u.IsDefaultPort&&String.IsNullOrEmpty(u.UserInfo))||u.Scheme=="data"||u.Scheme=="blob"||u.Scheme=="about");};
   c.WebResourceRequested+=(s,e)=>{if(!localUri(e.Request.Uri))e.Response=environment.CreateWebResourceResponse(null,403,"Blocked external resource","Content-Type: text/plain");};
   c.NavigationStarting+=(s,e)=>{if(!localUri(e.Uri))e.Cancel=true;};
   c.FrameNavigationStarting+=(s,e)=>{if(!localUri(e.Uri))e.Cancel=true;};
   c.LaunchingExternalUriScheme+=(s,e)=>e.Cancel=true;
   c.PermissionRequested+=(s,e)=>e.State=CoreWebView2PermissionState.Deny;c.NewWindowRequested+=(s,e)=>e.Handled=true;c.DownloadStarting+=(s,e)=>e.Cancel=true;
   c.NavigationCompleted+=async (s,e)=>{
    if(!e.IsSuccess){State("ERROR Web navigation "+e.WebErrorStatus);Close();return;}
    if(video==null){
     MarkReady("local web project");
     if(test)try{
      await System.Threading.Tasks.Task.Delay(1000);
      Log("Web content "+await c.ExecuteScriptAsync("JSON.stringify({state:document.readyState,canvas:document.querySelectorAll('canvas').length})"));
      using(var f=File.Create(Path.Combine(root,"Independent","test-web-1.png")))await c.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,f);
      await System.Threading.Tasks.Task.Delay(2000);
      using(var f=File.Create(Path.Combine(root,"Independent","test-web-2.png")))await c.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,f);
      Log("Captured two local web project frames");
     }catch(Exception ex){Log("Web capture "+ex.Message);}
    }
   };
   if(video!=null){
    // No untrusted content is inserted into HTML except an escaped filename URL.
    string url="https://joywallpaper.example/"+Uri.EscapeDataString(Path.GetFileName(video));bool gif=Path.GetExtension(video).Equals(".gif",StringComparison.OrdinalIgnoreCase);
    string element=gif?"<img id='asset' src='"+url+"'>":"<video id='asset' src='"+url+"' autoplay muted loop playsinline></video>";
    c.Settings.IsWebMessageEnabled=true;
    c.WebMessageReceived+=(s,e)=>{try{string msg=e.TryGetWebMessageAsString();if(msg=="ready")MarkReady(gif?"gif":"web video");else if(msg=="error"){State("ERROR Media format did not decode");Close();}}catch{}};
    c.NavigateToString("<!doctype html><meta charset='utf-8'><style>body{margin:0;background:#000;overflow:hidden}#asset{width:100vw;height:100vh;object-fit:cover}</style>"+element+"<script>let a=document.getElementById('asset');function run(){chrome.webview.postMessage('ready')}a.addEventListener('"+(gif?"load":"playing")+"',run);a.addEventListener('error',()=>chrome.webview.postMessage('error'));if("+(gif?"a.complete&&a.naturalWidth>0":"a.readyState>=3&&!a.paused")+")run();</script>");
   }else{
    // Only self-contained local Lively-format project; never read/execute a browser extension or native executable.
    var serializer=new System.Web.Script.Serialization.JavaScriptSerializer();
    var info=serializer.Deserialize<System.Collections.Generic.Dictionary<string,object>>(File.ReadAllText(Path.Combine(folder,"LivelyInfo.json")));
    string name=(string)info["FileName"];string rel=String.Join("/",name.Replace('\\','/').Split('/').Select(Uri.EscapeDataString));
    c.Navigate("https://joywallpaper.example/"+rel);
   }
  }catch(Exception e){State("ERROR WebView2 "+e.Message);Close();}}
  void Check(){
   if(stop.WaitOne(0)||!ShellSurface.IsWindow(parent)||!ShellSurface.IsWindowVisible(parent)){Close();return;}
   var elapsed=(DateTime.UtcNow-start).TotalSeconds;
   if(test&&elapsed>14){Log("Test completed");Close();return;}
   if(!ready&&elapsed>18){State("ERROR Wallpaper did not become ready");Close();return;}
   if(ready&&checks++<8){if(gpu!=null)Log("GPU video position "+gpu.Position.TotalMilliseconds.ToString("0"));else if(media!=null)Log("Video position "+media.Position.TotalMilliseconds.ToString("0"));}
   // Selected animated wallpaper keeps playing behind foreground windows; static selection stops the process.

  }
  void Close(){try{if(pulse!=null)pulse.Stop();if(gpu!=null){gpu.Dispose();gpu=null;}if(media!=null){media.Dispose();media=null;}if(web!=null){web.Dispose();web=null;}if(window!=null){window.Dispose();window=null;}if(layer!=IntPtr.Zero){ShellSurface.DestroyWindow(layer);layer=IntPtr.Zero;}if(stop!=null){stop.Dispose();stop=null;}Log("Independent host stopped");if(app!=null)app.Shutdown();}catch{}}
 }
 static class IndependentMain {
  [STAThread]static int Main(string[] args){if(args.Length<1)return 1;string root=Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,".."));
   if(InstallationLifecycle.SetupInProgress(root))return 6;
   bool first;using(var gate=new Mutex(true,InstallationLifecycle.PlayerMutexName(root),out first)){if(!first)return 7;try{return new DesktopPlayer(root,Path.GetFullPath(args[0]),args.Contains("--test")).Run();}finally{gate.ReleaseMutex();}}
  }
 }
}





