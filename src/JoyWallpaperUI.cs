using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Forms=System.Windows.Forms;
using Win32=Microsoft.Win32;

namespace JoyWallpaper {
 static class Native {
  [DllImport("user32.dll", SetLastError=true)] public static extern bool RegisterHotKey(IntPtr h,int id,uint mod,uint vk);
  [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h,int id);
  [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)] public static extern bool SystemParametersInfo(uint action,uint param,string value,uint flags);
  [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true,EntryPoint="SystemParametersInfoW")] static extern bool GetSystemParametersInfo(uint action,uint param,StringBuilder value,uint flags);
  public static string CurrentWallpaper(){var s=new StringBuilder(32768);return GetSystemParametersInfo(0x73,(uint)s.Capacity,s,0)?s.ToString():"";}
  public static bool SetWallpaper(string p){return File.Exists(p)&&SystemParametersInfo(0x14,0,p,3);}
 }

 static class VideoThumb {
  [StructLayout(LayoutKind.Sequential)] struct SIZE {public int cx,cy;public SIZE(int x,int y){cx=x;cy=y;}}
  [ComImport,Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
  interface IShellItemImageFactory{[PreserveSig]int GetImage(SIZE size,int flags,out IntPtr bmp);}
  [DllImport("shell32.dll",CharSet=CharSet.Unicode,PreserveSig=true)]static extern int SHCreateItemFromParsingName(string path,IntPtr bind,ref Guid riid,[MarshalAs(UnmanagedType.Interface)]out IShellItemImageFactory f);
  [DllImport("gdi32.dll")]static extern bool DeleteObject(IntPtr h);
  public static bool TryCreate(string path,string thumb){
   IShellItemImageFactory f=null;IntPtr bmp=IntPtr.Zero;string temp=null;
   try{
    if(!File.Exists(path)||String.IsNullOrEmpty(thumb))return false;
    if(File.Exists(thumb))return true;
    var dir=Path.GetDirectoryName(thumb);Directory.CreateDirectory(dir);
    if((File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)return false;
    var id=typeof(IShellItemImageFactory).GUID;int hr=SHCreateItemFromParsingName(path,IntPtr.Zero,ref id,out f);if(hr<0)return false;
    hr=f.GetImage(new SIZE(480,270),0x8,out bmp);if(hr<0||bmp==IntPtr.Zero)return false;
    var b=Imaging.CreateBitmapSourceFromHBitmap(bmp,IntPtr.Zero,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
    var enc=new JpegBitmapEncoder{QualityLevel=88};enc.Frames.Add(BitmapFrame.Create(b));temp=thumb+"."+Guid.NewGuid().ToString("N")+".tmp";
    using(var fs=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))enc.Save(fs);
    if(!File.Exists(path))return false;
    if(!File.Exists(thumb))File.Move(temp,thumb);
    return File.Exists(thumb);
   }catch(Exception ex){Manager.Log("Video thumbnail: "+ex.Message);return false;}finally{
    if(bmp!=IntPtr.Zero)DeleteObject(bmp);if(f!=null)Marshal.ReleaseComObject(f);
    try{if(temp!=null&&File.Exists(temp))File.Delete(temp);}catch{}
   }
  }
 }
 class Entry {
  public string Path,Name,Thumb,PreviewPath;public bool Motion,Project;public Border Card;public Grid Content;public ScaleTransform Scale;public TranslateTransform Translate;public BitmapSource Bitmap;
 }
 static class Manager {
  public static string Root=AppDomain.CurrentDomain.BaseDirectory, ActiveFile=Path.Combine(Root,"selected.txt"), OriginalFile=Path.Combine(Root,"original-wallpaper.txt"), MotorFile=Path.Combine(Root,"lively-path.txt"), OwnerFile=Path.Combine(Root,"live-owned.txt");
  public static List<Entry>[] Groups=new[]{new List<Entry>(),new List<Entry>()};public static string LogPath=Path.Combine(Root,"status.log");
  public static void Log(string msg){try{File.AppendAllText(LogPath,DateTime.Now.ToString("s")+" "+msg+Environment.NewLine);}catch{}}
  public static BitmapSource LoadImage(string p,int width){var b=new BitmapImage();b.BeginInit();b.CacheOption=BitmapCacheOption.OnLoad;b.DecodePixelWidth=width;b.UriSource=new Uri(p,UriKind.Absolute);b.EndInit();b.Freeze();return b;}
  static string Display(string p){var n=Path.GetFileNameWithoutExtension(p);n=System.Text.RegularExpressions.Regex.Replace(n,"-[0-9a-fA-F]{6}$","");n=System.Text.RegularExpressions.Regex.Replace(n,@"^\d{2}-","");return n.Replace('-',' ');}
  public static void Load(){for(int g=0;g<2;g++){Groups[g].Clear();var dir=Path.Combine(Root,g==0?"Static":"Motion");Directory.CreateDirectory(dir);
   foreach(var p in Directory.GetFiles(dir).OrderBy(x=>x,StringComparer.OrdinalIgnoreCase)){
    var ex=Path.GetExtension(p).ToLowerInvariant();
    if(g==0&&!(ex==".jpg"||ex==".jpeg"||ex==".png"||ex==".bmp"||ex==".webp"))continue;
    if(g==1&&!LivelyProjects.MotionExtension(ex))continue;
    string thumb=g==0?p:Path.Combine(Root,"Thumbs",Path.GetFileNameWithoutExtension(p)+".jpg");
    
    Groups[g].Add(new Entry{Path=p,Name=Display(p),Motion=g==1,Thumb=thumb});
   }
  }
   string projects=Path.Combine(Root,"Projects");Directory.CreateDirectory(projects);
   foreach(var dir in Directory.GetDirectories(projects).OrderBy(x=>x,StringComparer.OrdinalIgnoreCase)){try{Groups[1].Add(LivelyProjects.ReadProject(dir));}catch(Exception e){Log("Skipped project: "+e.Message);}}
  }
  public static string Selected(){try{return File.ReadAllText(ActiveFile).Trim();}catch{return Native.CurrentWallpaper();}}
  static string PlayerPath(){return Path.Combine(Root,"Independent","JoyWallpaperPlayer.exe");}
  static Process[] Players(){return Process.GetProcessesByName("JoyWallpaperPlayer").Where(p=>{try{return String.Equals(p.MainModule.FileName,PlayerPath(),StringComparison.OrdinalIgnoreCase);}catch{return false;}}).ToArray();}
  public static bool StopMotor(){
   var players=Players();if(players.Length==0){try{if(File.Exists(OwnerFile))File.Delete(OwnerFile);}catch{}return true;}
   try{using(var signal=EventWaitHandle.OpenExisting("Local\\JoyIndependentWallpaperStopV1"))signal.Set();}catch{}
   foreach(var p in players){try{if(!p.WaitForExit(4500)){Log("Player did not exit");return false;}}catch{if(!p.HasExited)return false;}finally{p.Dispose();}}
   try{if(File.Exists(OwnerFile))File.Delete(OwnerFile);}catch{}Log("Independent player closed");return true;
  }
  static bool StartIndependent(string path,out string error){
   error=null;if(!File.Exists(PlayerPath())){error="JoyWallpaper player not installed.";return false;}
   if(!StopMotor()){error="Previous player could not close.";return false;}
   string state=Path.Combine(Root,"independent-state.txt");File.WriteAllText(state,"STARTING");
   Process proc=null;try{
    proc=Process.Start(new ProcessStartInfo(PlayerPath(),"\""+path+"\""){UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden});
    // The player permits an 18-second cold start; allow it to report its own diagnosis first.
    var startupDeadline=Stopwatch.StartNew();
    while(startupDeadline.Elapsed<TimeSpan.FromSeconds(23)){
     Thread.Sleep(125);string[] lines;try{lines=File.ReadAllLines(state);}catch{continue;}
     if(lines.Length>=3&&lines[2].Trim()==proc.Id.ToString()&&String.Equals(lines[1],path,StringComparison.OrdinalIgnoreCase)){
      if(lines[0].StartsWith("READY ")){File.WriteAllText(OwnerFile,"1");Log("Independent playing "+Path.GetFileName(path));return true;}
      if(lines[0].StartsWith("ERROR ")){error=lines[0].Substring(6);return false;}
     }
     if(proc.HasExited){error="Wallpaper player exited; the existing static wallpaper is kept.";return false;}
    }
    error="Wallpaper did not start in time.";StopMotor();return false;
   }catch(Exception e){error=e.Message;return false;}finally{if(proc!=null)proc.Dispose();}
  }  public static bool Apply(Entry entry,out string error){error=null;if(!(entry.Project?Directory.Exists(entry.Path):File.Exists(entry.Path))){error="File not found.";return false;}
   if(entry.Motion){
    if(!StartIndependent(entry.Path,out error))return false;   }else{
    if(!StopMotor()){error="The live wallpaper player did not stop; the current wallpaper was kept.";return false;}
    if(!Native.SetWallpaper(entry.Path)){error="Windows could not change the wallpaper.";return false;}
    Log("Static applied "+entry.Name);
   }
   File.WriteAllText(ActiveFile,entry.Path);return true;
  }
  public static int SlideshowCount(string mode){
   Load();var selection=SlideshowSettings.ReadSelection(Root);
   return Groups.SelectMany(g=>g).Count(e=>SlideshowSettings.Includes(mode,e.Motion,e.Project,selection.Contains(e.Path)));
  }
  public static bool AutoCycle(string mode){
   try{
    Load();var selection=SlideshowSettings.ReadSelection(Root);string current=Selected();
    var available=Groups.SelectMany(g=>g).Where(e=>SlideshowSettings.Includes(mode,e.Motion,e.Project,selection.Contains(e.Path))).Where(e=>{try{CheckedPath(e,false);return File.Exists(e.Path);}catch{return false;}}).ToList();
    var next=SlideshowSettings.Pick(available,e=>e.Path,current,new Random());
    if(next==null){Log("Slideshow skipped: no other matching wallpaper.");return true;}
    if(!File.Exists(OriginalFile)){string original=Native.CurrentWallpaper();if(!String.IsNullOrWhiteSpace(original)&&File.Exists(original))File.WriteAllText(OriginalFile,original);}
    string error;
    if(Apply(next,out error)){Log("Slideshow applied "+next.Name);return true;}
    Log("Slideshow skipped "+next.Name+": "+error);
    var previous=Groups[1].FirstOrDefault(e=>SlideshowSettings.SameFile(e.Path,current));
    if(previous!=null&&Players().Length==0&&SlideshowSettings.SameFile(Selected(),current)){string restoreError;if(!Apply(previous,out restoreError))Log("Slideshow could not resume previous live wallpaper: "+restoreError);}
    return false;
   }catch(Exception e){Log("Slideshow: "+e.Message);return false;}
  }
  public static void Restore(){if(!StopMotor()){MessageBox.Show("Could not stop the live wallpaper player.","JoySpark");return;}
   try{var original=File.ReadAllText(OriginalFile).Trim();if(Native.SetWallpaper(original)){File.WriteAllText(ActiveFile,original);Log("Original restored");}else MessageBox.Show("The previous wallpaper file was not found.","JoySpark");}catch(Exception e){MessageBox.Show(e.Message,"JoySpark");}
  }
  public static void ResumeSelected(){
   try{
    if(Players().Length>0)return;string current=Selected();Load();
    var entry=Groups[1].FirstOrDefault(x=>SamePath(x.Path,current));
    if(entry==null||!SamePath(Selected(),current)||Players().Length>0)return;
    string error;if(!Apply(entry,out error))Log("Startup wallpaper resume: "+error);else Log("Startup motion resumed");
   }catch(Exception e){Log("Startup resume: "+e.Message);}
  }
  static bool SamePath(string a,string b){try{return String.Equals(Path.GetFullPath(a),Path.GetFullPath(b),StringComparison.OrdinalIgnoreCase);}catch{return false;}}
  public static bool IsActive(Entry e){return SamePath(e.Path,Selected())||SamePath(e.Path,Native.CurrentWallpaper());}
  public static bool RemoveEntry(Entry e,out string error){
   error=null;
   try{
    string kind=e.Project?"Projects":e.Motion?"Motion":"Static";string folder=Path.Combine(Root,kind),path=CheckedPath(e,false);
    if(!SamePath(Path.GetDirectoryName(path),folder))throw new IOException("Only files in the JoySpark collection can be removed.");
    if(IsActive(e))throw new IOException("Choose a different wallpaper first.");
    var archive=Path.Combine(Root,"Removed",kind);Directory.CreateDirectory(archive);NoLink(Path.Combine(Root,"Removed"));NoLink(archive);
    string target=Path.Combine(archive,Path.GetFileName(path));if(File.Exists(target)||Directory.Exists(target))target=Path.Combine(archive,Guid.NewGuid().ToString("N").Substring(0,6)+"-"+Path.GetFileName(path));
    if(e.Project){SafeTree(path);LivelyProjects.ReadProject(path);Directory.Move(path,target);}else File.Move(path,target);Log("Moved to recoverable collection "+e.Name);return true;
   }catch(Exception ex){error=ex.Message;return false;}
  }

  // All destructive paths are direct children of the app collection or archive.
  static string CheckedPath(Entry e,bool archived){
   string kind=e.Project?"Projects":e.Motion?"Motion":"Static";
   string folder=Path.GetFullPath(archived?Path.Combine(Root,"Removed",kind):Path.Combine(Root,kind));
   string path=Path.GetFullPath(e.Path);
   if(!SamePath(Path.GetDirectoryName(path),folder))throw new IOException("Only application copies can be removed.");
   NoLink(Path.GetFullPath(Root));if(archived)NoLink(Path.Combine(Root,"Removed"));NoLink(folder);NoLink(path);
   return path;
  }
  static void NoLink(string p){if((File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)throw new IOException("Linked path protected.");}
  static void SafeTree(string p){
   NoLink(p);if(!Directory.Exists(p))return;
   var todo=new Stack<string>();todo.Push(p);
   while(todo.Count>0){var current=todo.Pop();foreach(var it in Directory.GetFileSystemEntries(current)){
    if(!SamePath(Path.GetDirectoryName(Path.GetFullPath(it)),current))throw new IOException("Outside project.");
    NoLink(it);if(Directory.Exists(it))todo.Push(it);
   }}
  }
  static void RemoveThumbnailIfUnused(Entry e){
   if(!e.Motion||e.Project)return;
   string stem=Path.GetFileNameWithoutExtension(e.Path);
   foreach(var d in new[]{Path.Combine(Root,"Motion"),Path.Combine(Root,"Removed","Motion")}){
    if(Directory.Exists(d)&&Directory.GetFiles(d).Any(p=>String.Equals(Path.GetFileNameWithoutExtension(p),stem,StringComparison.OrdinalIgnoreCase)))return;
   }
   string dir=Path.Combine(Root,"Thumbs"),thumb=Path.Combine(dir,stem+".jpg");
   if(File.Exists(thumb)){NoLink(dir);NoLink(thumb);File.Delete(thumb);}
  }
  public static bool DeleteCopy(Entry e,bool archived,out string error){
   error=null;
   try{
    string path=CheckedPath(e,archived);if(IsActive(e))throw new IOException("Active wallpaper protected.");
    if(e.Project){SafeTree(path);Directory.Delete(path,true);}else File.Delete(path);
    try{RemoveThumbnailIfUnused(e);}catch(Exception ex){Log("Thumbnail cleanup: "+ex.Message);}
    Log("Permanently removed application copy "+e.Name);return true;
   }catch(Exception ex){error=ex.Message;return false;}
  }
  public static List<Entry> ArchiveEntries(){
   var result=new List<Entry>();
   foreach(var kind in new[]{"Static","Motion","Projects"}){
    string dir=Path.Combine(Root,"Removed",kind);if(!Directory.Exists(dir))continue;
    try{NoLink(Path.Combine(Root,"Removed"));NoLink(dir);
     foreach(var p in kind=="Projects"?Directory.GetDirectories(dir):Directory.GetFiles(dir)){
      try{NoLink(p);if(kind=="Projects"){
       Entry e;try{e=LivelyProjects.ReadProject(p);}catch{e=new Entry{Path=p,Name=Display(p),Motion=true,Project=true};}
       result.Add(e);
      }else result.Add(new Entry{Path=p,Name=Display(p),Motion=kind=="Motion"});
     }catch{}
    }}catch(Exception ex){Log("Archive read: "+ex.Message);}
   }return result;
  }
  public static bool RestoreOne(Entry e,out string error){
   error=null;try{
    string source=CheckedPath(e,true);string kind=e.Project?"Projects":e.Motion?"Motion":"Static";
    string dir=Path.Combine(Root,kind);Directory.CreateDirectory(dir);NoLink(dir);
    if(e.Project){SafeTree(source);LivelyProjects.ReadProject(source);}
    string target=Path.Combine(dir,Path.GetFileName(source));
    if(File.Exists(target)||Directory.Exists(target))target=Path.Combine(dir,Guid.NewGuid().ToString("N").Substring(0,6)+"-"+Path.GetFileName(source));
    if(e.Project)Directory.Move(source,target);else File.Move(source,target);return true;
   }catch(Exception ex){error=ex.Message;return false;}
  }
  public static bool DeleteEntryConfirmed(Entry entry,out string error){
   error=null;try{CheckedPath(entry,false);}catch(Exception e){error=e.Message;return false;}
   if(!PrepareRemoval(entry,out error))return false;
   return DeleteCopy(entry,false,out error);
  }
  // Active wallpaper is reset before either confirmed removal operation.
  public static bool RemoveEntryConfirmed(Entry entry,out string error){
   error=null;try{CheckedPath(entry,false);}catch(Exception e){error=e.Message;return false;}
   if(!PrepareRemoval(entry,out error))return false;
   return RemoveEntry(entry,out error);
  }
  static bool PrepareRemoval(Entry entry,out string error){
   error=null;
   if(IsActive(entry)){
    string original="";try{original=File.ReadAllText(OriginalFile).Trim();}catch{}
    string fallback=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"Web","Wallpaper","Windows","img0.jpg");
    string chosen=new[]{original,fallback}.FirstOrDefault(p=>!String.IsNullOrWhiteSpace(p)&&File.Exists(p)&&!SamePath(p,entry.Path));
    if(chosen==null){error="No safe fallback wallpaper was found. The file was kept.";return false;}
    if(!Apply(new Entry{Path=chosen,Name="Windows",Motion=false,Project=false},out error))return false;
    if(IsActive(entry)){error="Windows did not change the wallpaper; the file was kept.";return false;}
   }
   return true;
  }
  public static int RestoreRemoved(){
   int n=0;foreach(var g in new[]{"Static","Motion","Projects"}){
    string dir=Path.Combine(Root,"Removed",g),dst=Path.Combine(Root,g);if(!Directory.Exists(dir))continue;
    Directory.CreateDirectory(dst);
    if(g=="Projects"){foreach(var p in Directory.GetDirectories(dir)){try{if(!SamePath(Path.GetDirectoryName(Path.GetFullPath(p)),dir))continue;LivelyProjects.ReadProject(p);string dest=Path.Combine(dst,Path.GetFileName(p));if(Directory.Exists(dest)||File.Exists(dest))dest=Path.Combine(dst,Guid.NewGuid().ToString("N").Substring(0,6)+"-"+Path.GetFileName(p));Directory.Move(p,dest);n++;}catch{}}}
    else foreach(var p in Directory.GetFiles(dir)){try{var dest=Path.Combine(dst,Path.GetFileName(p));if(File.Exists(dest))dest=Path.Combine(dst,Guid.NewGuid().ToString("N").Substring(0,6)+"-"+Path.GetFileName(p));File.Move(p,dest);n++;}catch{}}
   }return n;
  }  public static bool Import(string file,out int group,out Entry entry,out string error){group=0;entry=null;error=null;try{
   string ext=Path.GetExtension(file).ToLowerInvariant();if(ext==".zip"){entry=LivelyProjects.ImportZip(file,Root);group=1;Groups[1].Add(entry);return true;}bool video=LivelyProjects.MotionExtension(ext);
   bool image=ext==".jpg"||ext==".jpeg"||ext==".png"||ext==".bmp"||ext==".webp";if(!video&&!image)throw new IOException("Unsupported file.");
   var info=new FileInfo(file);if(info.Length<=0)throw new IOException("The file is empty.");long maxMb=video?512L:25L;if(info.Length>maxMb*1024*1024)throw new IOException("File size limit exceeded (maximum "+maxMb+" MB).");
   group=video?1:0;string safe=String.Concat(Path.GetFileNameWithoutExtension(file).Take(70));string dst=Path.Combine(Root,video?"Motion":"Static",safe+"-"+Guid.NewGuid().ToString("N").Substring(0,6)+(video?ext:".jpg"));
   if(video)File.Copy(file,dst,false);else{
    var bitmap=LoadImage(file,1920);var enc=new JpegBitmapEncoder{QualityLevel=90};enc.Frames.Add(BitmapFrame.Create(bitmap));using(var stream=File.Create(dst))enc.Save(stream);
   }
   entry=new Entry{Path=dst,Name=Display(dst),Motion=video,Thumb=video?Path.Combine(Root,"Thumbs",Path.GetFileNameWithoutExtension(dst)+".jpg"):dst};Groups[group].Add(entry);return true;
  }catch(Exception e){error=e.Message;return false;}}
 }
 // A single mapping keeps pointer and keyboard navigation consistent.
 enum NavigationAction { None, Previous, Next, Live, Static }
 static class SelectorNavigation {
  internal static NavigationAction ForKey(Key key) {
   switch(key) {
    case Key.Left: case Key.A: return NavigationAction.Previous;
    case Key.Right: case Key.D: return NavigationAction.Next;
    case Key.Up: case Key.W: return NavigationAction.Live;
    case Key.Down: case Key.S: return NavigationAction.Static;
    default: return NavigationAction.None;
   }
  }
  internal static int Wrap(int index,int count,int delta){return count<=0?0:(index+delta+count)%count;}
  internal const int BrowseMs=230, CategoryMs=270;
  // The center card uses 90% of the work area, leaving a 5% gutter on each side.
  internal const double CenterScale=.90;
  internal static double Gutter(double width){return Math.Max(0,width*(1-CenterScale)/2);}
  internal static double ArrowSize(double width){return Math.Max(0,Math.Min(36,Gutter(width)-8));}
  internal static bool CanBrowse(bool overview,int count){return overview&&count>1;}
  internal static bool SelfTest(){
   return ForKey(Key.A)==ForKey(Key.Left)&&ForKey(Key.D)==ForKey(Key.Right)
    &&ForKey(Key.W)==ForKey(Key.Up)&&ForKey(Key.S)==ForKey(Key.Down)
    &&ForKey(Key.A)==NavigationAction.Previous&&ForKey(Key.D)==NavigationAction.Next
    &&ForKey(Key.W)==NavigationAction.Live&&ForKey(Key.S)==NavigationAction.Static
    &&ForKey(Key.Enter)==NavigationAction.None&&ForKey(Key.Escape)==NavigationAction.None
    &&Wrap(0,3,-1)==2&&Wrap(2,3,1)==0&&Wrap(0,0,1)==0&&Wrap(0,1,1)==0
    &&CanBrowse(true,2)&&!CanBrowse(true,1)&&!CanBrowse(true,0)&&!CanBrowse(false,3)
    &&Math.Abs(Gutter(1366)-68.3)<.01&&ArrowSize(640)<=Gutter(640)&&ArrowSize(800)<=Gutter(800)&&ArrowSize(1920)<=Gutter(1920)&&ArrowSize(1366)==36;
  }
 }
 class Selector:Window {
  Canvas field;TextBlock caption,indicator,status;Button category,add,manage,slideshowToggle;Grid previousNav,nextNav;Border slideshowPanel; Action refreshSlideshow,previewShowCustom,previewSelectSamples;Grid ui;double W,H;int group,selected;int[] last={0,0};bool closing,importing,applying;Entry playing;IDisposable media;Action closed;
  Brush BrushOf(string s){return (Brush)new BrushConverter().ConvertFromString(s);}
  public Selector(Action end){closed=end;WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;ShowInTaskbar=false;Topmost=true;AllowsTransparency=true;Background=Brushes.Transparent;Title="JoySpark";
   Rect r=SystemParameters.WorkArea;Left=r.Left;Top=r.Top;Width=r.Width;Height=r.Height;W=r.Width;H=r.Height;overviewClip=new RectangleGeometry(new Rect(0,0,W,H),16,16);overviewClip.Freeze();fullClip=new RectangleGeometry(new Rect(0,0,W,H));fullClip.Freeze();
   Manager.Load();string current=Manager.Selected();
   for(int g=0;g<2;g++){int at=Manager.Groups[g].FindIndex(e=>String.Equals(e.Path,current,StringComparison.OrdinalIgnoreCase));if(at>=0){group=g;selected=at;last[g]=at;}}
   ui=new Grid();Content=ui;field=new Canvas{ClipToBounds=true,Background=Brushes.Transparent};ui.Children.Add(field);
   previousNav=CreateNavigationArrow(-1);nextNav=CreateNavigationArrow(1);ui.Children.Add(previousNav);ui.Children.Add(nextNav);

   caption=new TextBlock{Foreground=Brushes.White,FontSize=23,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Bottom,Margin=new Thickness(0,0,0,H*.105),IsHitTestVisible=false};ui.Children.Add(caption);
   indicator=new TextBlock{Foreground=BrushOf("#b7cce1"),FontSize=12,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Bottom,Margin=new Thickness(0,0,0,H*.055),IsHitTestVisible=false};ui.Children.Add(indicator);
   status=new TextBlock{Foreground=BrushOf("#ffd69c"),FontSize=13,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Bottom,Margin=new Thickness(0,0,0,12),IsHitTestVisible=false};ui.Children.Add(status);
   // Keep status and empty-state text readable over light wallpapers without dimming the desktop.
   foreach(var label in new[]{caption,indicator,status})label.Effect=new System.Windows.Media.Effects.DropShadowEffect{Color=Colors.Black,ShadowDepth=0,BlurRadius=8,Opacity=.9};
   category=CompactButton(MakeButton("\u2191 Live"));category.VerticalAlignment=VerticalAlignment.Top;category.HorizontalAlignment=HorizontalAlignment.Center;category.Margin=new Thickness(0,12,0,0);category.ToolTip="Switch between static and live wallpapers";category.Click+=(s,e)=>Switch(1-group);ui.Children.Add(category);
   add=CompactButton(StyledButton("+ Add","#facc15","#142031","#facc15",false));add.VerticalAlignment=VerticalAlignment.Top;add.HorizontalAlignment=HorizontalAlignment.Right;add.Margin=new Thickness(0,12,16,0);add.ToolTip="Add wallpaper";add.Click+=(s,e)=>Import();ui.Children.Add(add);
   var toolbarLeft=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(16,12,0,0)};ui.Children.Add(toolbarLeft);
   manage=CompactButton(MakeButton("\u2630 Manage"));manage.ToolTip="Library and archive";manage.Click+=(s,e)=>Manage();toolbarLeft.Children.Add(manage);
   slideshowToggle=CompactButton(MakeButton("Slideshow"));slideshowToggle.Margin=new Thickness(7,0,0,0);slideshowToggle.ToolTip="Automatic wallpaper rotation";toolbarLeft.Children.Add(slideshowToggle);CreateSlideshowPanel();
   info=CompactButton(MakeButton("\u24d8"));info.Width=32;info.Padding=new Thickness(0);info.FontSize=16;info.Margin=new Thickness(7,0,0,0);info.ToolTip="JoySpark controls";System.Windows.Automation.AutomationProperties.SetName(info,"Controls");toolbarLeft.Children.Add(info);
   helpPanel=new Border{Background=BrushOf("#f0162334"),BorderBrush=BrushOf("#7388a1"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(14),Padding=new Thickness(16,13,16,13),Width=322,HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(16,50,0,0),Visibility=Visibility.Collapsed};
   var hints=new StackPanel();hints.Children.Add(MenuText("CONTROLS",12,"#facc15",true));foreach(string line in new[]{"Alt + W (default)     Change in tray menu","\u2190 / A   \u2192 / D     Browse wallpapers","\u2191 / W   \u2193 / S     Switch static / live","Mouse     Hover over card sides for arrows","Enter     Apply selected wallpaper","Esc     Cancel","Delete     Remove selected copy"}){var hint=MenuText(line,13,"#e4edf8");hint.Margin=new Thickness(0,8,0,0);hints.Children.Add(hint);}helpPanel.Child=hints;Panel.SetZIndex(helpPanel,100);ui.Children.Add(helpPanel);
   info.Click+=(s,e)=>{slideshowPanel.Visibility=Visibility.Collapsed;helpPanel.Visibility=helpPanel.Visibility==Visibility.Visible?Visibility.Collapsed:Visibility.Visible;};
   slideshowToggle.Click+=(s,e)=>{helpPanel.Visibility=Visibility.Collapsed;refreshSlideshow();slideshowPanel.Visibility=slideshowPanel.Visibility==Visibility.Visible?Visibility.Collapsed:Visibility.Visible;};

   PreviewKeyDown+=OnKey;Closing+=(s,e)=>{if(applying){e.Cancel=true;return;}if(!closing&&!importing){e.Cancel=true;Cancel();}};Deactivated+=(s,e)=>{if(!importing&&!closing&&!applying)Cancel();};Closed+=(s,e)=>{StopPreview();lock(imageLock){loadClosed=true;imageJobs.Clear();}bitmapCache.Clear();bitmapLru.Clear();foreach(var a in Manager.Groups)foreach(var ent in a){ent.Bitmap=null;ent.Card=null;ent.Content=null;ent.Scale=null;ent.Translate=null;}closed();};
   Position(false,0);Loaded+=(s,e)=>{Activate();Focus();Dispatcher.BeginInvoke(new Action(()=>Position(true,300)),DispatcherPriority.ApplicationIdle);};
  }
  void CreateSlideshowPanel(){
   slideshowPanel=new Border{Background=BrushOf("#f0162334"),BorderBrush=BrushOf("#7388a1"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(14),Padding=new Thickness(14),Width=310,HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(16,50,0,0),Visibility=Visibility.Collapsed};
   var panel=new StackPanel();panel.Children.Add(MenuText("SLIDESHOW",12,"#facc15",true));var summary=MenuText("",12,"#b7cce1");summary.Margin=new Thickness(0,5,0,10);panel.Children.Add(summary);
   var modes=new WrapPanel();panel.Children.Add(modes);var modeButtons=new Dictionary<string,Button>();
   panel.Children.Add(new Border{Height=1,Background=BrushOf("#40556f"),Margin=new Thickness(0,5,0,9)});
   panel.Children.Add(MenuText("CHANGE EVERY",12,"#facc15",true));var times=new WrapPanel{Margin=new Thickness(0,8,0,0)};panel.Children.Add(times);var intervalButtons=new Dictionary<int,Button>();
   foreach(int n in SlideshowSettings.Intervals){int minutes=n;var b=CompactButton(MakeButton(n+" min"));b.Margin=new Thickness(0,0,6,6);intervalButtons[n]=b;times.Children.Add(b);b.Click+=(s,e)=>{try{var cfg=SlideshowSettings.Load(Manager.Root);cfg.Minutes=minutes;cfg.Save(Manager.Root);refreshSlideshow();}catch(Exception ex){summary.Text=ex.Message;}};}
   var custom=new StackPanel{Visibility=Visibility.Collapsed,Margin=new Thickness(0,10,0,0)};panel.Children.Add(custom);
   custom.Children.Add(MenuText("Choose your wallpapers",16,"#eff6ff",true));
   var customHint=MenuText("Select any static or live wallpaper, then save.",11,"#9eafc3");customHint.Margin=new Thickness(0,4,0,8);custom.Children.Add(customHint);
   var toolbar=new StackPanel{Orientation=Orientation.Horizontal};custom.Children.Add(toolbar);
   var filters=new[]{CompactButton(MakeButton("All")),CompactButton(MakeButton("Static")),CompactButton(MakeButton("Live"))};
   foreach(var b in filters){b.Margin=new Thickness(0,0,6,6);toolbar.Children.Add(b);}
   var board=new WrapPanel{Orientation=Orientation.Horizontal};
   var scroll=new ScrollViewer{Content=board,Height=Math.Min(260,Math.Max(120,H-350)),VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};custom.Children.Add(scroll);
   var footer=new Grid{Margin=new Thickness(0,9,0,2)};footer.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});footer.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});custom.Children.Add(footer);
   var chosenText=MenuText("0 selected",12,"#b7cce1",true);chosenText.VerticalAlignment=VerticalAlignment.Center;footer.Children.Add(chosenText);
   var save=CompactButton(StyledButton("Save","#facc15","#142031","#facc15",true));Grid.SetColumn(save,1);footer.Children.Add(save);
   var note=MenuText("Rotation starts after you close the selector.",11,"#9eafc3");note.TextWrapping=TextWrapping.Wrap;note.Margin=new Thickness(0,6,0,0);panel.Children.Add(note);

   bool editing=false,adding=false;int filter=0,at=0;var staged=new HashSet<string>(StringComparer.OrdinalIgnoreCase);var candidates=new List<Entry>();
   var work=new Queue<Tuple<Entry,Image>>();var workLock=new object();bool workerRunning=false;
   Action updateCount=delegate{chosenText.Text=staged.Count+" selected";save.IsEnabled=staged.Count>0;};
   Action<Entry,Image> queueThumb=delegate(Entry entry,Image image){
    if(String.IsNullOrEmpty(entry.Thumb))return;
    lock(workLock){work.Enqueue(Tuple.Create(entry,image));if(workerRunning)return;workerRunning=true;}
    var worker=new Thread(delegate(){while(true){
     Tuple<Entry,Image> task;lock(workLock){if(work.Count==0){workerRunning=false;return;}task=work.Dequeue();}
     try{if(!File.Exists(task.Item1.Thumb))VideoThumb.TryCreate(task.Item1.Path,task.Item1.Thumb);if(File.Exists(task.Item1.Thumb)){var bitmap=Manager.LoadImage(task.Item1.Thumb,220);Dispatcher.BeginInvoke(new Action(delegate{if(!closing&&editing)task.Item2.Source=bitmap;}),DispatcherPriority.Background);}}catch{}
    }});worker.IsBackground=true;worker.SetApartmentState(ApartmentState.STA);worker.Start();
   };
   Action appendCards=delegate{
    if(adding||!editing)return;adding=true;
    try{
     int end=Math.Min(at+12,candidates.Count);
     for(;at<end;at++){
      var entry=candidates[at];var tile=new System.Windows.Controls.Primitives.ToggleButton{Content=null,Width=202,Height=119,Margin=new Thickness(0,0,8,8),Padding=new Thickness(0),BorderThickness=new Thickness(0),Background=Brushes.Transparent,FocusVisualStyle=null,IsChecked=staged.Contains(entry.Path),Cursor=Cursors.Hand,ToolTip=entry.Name};System.Windows.Automation.AutomationProperties.SetName(tile,entry.Name);
      var edge=new Border{Background=BrushOf("#172638"),CornerRadius=new CornerRadius(9),BorderThickness=new Thickness(2),Padding=new Thickness(2)};tile.Content=edge;var pic=new Grid{ClipToBounds=true};edge.Child=pic;
      var art=new Image{Stretch=Stretch.UniformToFill};pic.Children.Add(art);
      string thumbnail=entry.Motion?entry.Thumb:entry.Path;try{if(!String.IsNullOrEmpty(thumbnail)&&File.Exists(thumbnail))art.Source=Manager.LoadImage(thumbnail,220);else if(entry.Motion)queueThumb(entry,art);}catch{}
      var shade=new Border{Background=BrushOf("#bb08121f"),Height=29,VerticalAlignment=VerticalAlignment.Bottom,IsHitTestVisible=false};pic.Children.Add(shade);
      var label=MenuText((entry.Motion?"▶ ":"")+entry.Name,10,"#eff6ff",true);label.TextTrimming=TextTrimming.CharacterEllipsis;label.VerticalAlignment=VerticalAlignment.Bottom;label.Margin=new Thickness(7,0,7,7);label.IsHitTestVisible=false;pic.Children.Add(label);
      var badge=MenuText("✓",15,"#facc15",true);badge.VerticalAlignment=VerticalAlignment.Top;badge.HorizontalAlignment=HorizontalAlignment.Right;badge.Margin=new Thickness(5);badge.IsHitTestVisible=false;pic.Children.Add(badge);
      Action paint=delegate{bool on=tile.IsChecked==true;edge.BorderBrush=BrushOf(on?"#facc15":"#40546e");badge.Visibility=on?Visibility.Visible:Visibility.Collapsed;};
      tile.Checked+=(sender,args)=>{staged.Add(entry.Path);paint();updateCount();};tile.Unchecked+=(sender,args)=>{staged.Remove(entry.Path);paint();updateCount();};paint();board.Children.Add(tile);
     }
    }finally{adding=false;}
   };
   Action renderGallery=delegate{
    lock(workLock){work.Clear();}
    candidates=Manager.Groups.SelectMany(g=>g).Where(e=>!e.Project&&(filter==0||(filter==1&&!e.Motion)||(filter==2&&e.Motion))).ToList();at=0;board.Children.Clear();
    for(int k=0;k<filters.Length;k++){filters[k].Background=BrushOf(k==filter?"#facc15":"#233449");filters[k].Foreground=BrushOf(k==filter?"#142031":"#eaf0f8");}
    appendCards();scroll.ScrollToTop();updateCount();
   };
   scroll.ScrollChanged+=(s,e)=>{if(editing&&scroll.VerticalOffset+scroll.ViewportHeight>=scroll.ExtentHeight-150&&at<candidates.Count)appendCards();};
   for(int k=0;k<filters.Length;k++){int f=k;filters[k].Click+=(s,e)=>{filter=f;renderGallery();};}
   Action hideCustom=delegate{editing=false;custom.Visibility=Visibility.Collapsed;slideshowPanel.Width=310;lock(workLock){work.Clear();}};
   Action showCustom=delegate{
    if(editing)return;editing=true;slideshowPanel.Width=480;custom.Visibility=Visibility.Visible;filter=0;
    var saved=SlideshowSettings.ReadSelection(Manager.Root);staged=new HashSet<string>(Manager.Groups.SelectMany(g=>g).Where(e=>!e.Project&&saved.Contains(e.Path)).Select(e=>e.Path),StringComparer.OrdinalIgnoreCase);
    renderGallery();refreshSlideshow();
   };
   string[] labels={"Off","Static","Live","Mixed","Custom"};
   for(int i=0;i<SlideshowSettings.Modes.Length;i++){
    string mode=SlideshowSettings.Modes[i];var b=CompactButton(MakeButton(labels[i]));b.Margin=new Thickness(0,0,6,6);modeButtons[mode]=b;modes.Children.Add(b);
    b.Click+=(s,e)=>{if(mode=="selected"){showCustom();return;}hideCustom();try{var cfg=SlideshowSettings.Load(Manager.Root);cfg.Mode=mode;cfg.Save(Manager.Root);refreshSlideshow();}catch(Exception ex){summary.Text=ex.Message;}};
   }
   save.Click+=(s,e)=>{if(staged.Count==0)return;try{SlideshowSettings.SaveSelection(Manager.Root,staged);var cfg=SlideshowSettings.Load(Manager.Root);cfg.Mode="selected";cfg.Save(Manager.Root);hideCustom();refreshSlideshow();}catch(Exception ex){summary.Text=ex.Message;}};
   slideshowPanel.IsVisibleChanged+=(s,e)=>{if(!slideshowPanel.IsVisible&&editing)hideCustom();};
   refreshSlideshow=delegate{
    var cfg=SlideshowSettings.Load(Manager.Root);var saved=SlideshowSettings.ReadSelection(Manager.Root);int count=Manager.Groups.SelectMany(g=>g).Count(e=>!e.Project&&saved.Contains(e.Path));
    summary.Text=editing?"Choose wallpapers and save your Custom list.":cfg.Mode=="off"?"Automatic rotation is off.":cfg.Mode=="selected"?count+" selected · every "+cfg.Minutes+" min":cfg.Mode+" · every "+cfg.Minutes+" min";
    slideshowToggle.Content=cfg.Mode=="off"?"Slideshow":"Slideshow •";string lit=editing?"selected":cfg.Mode;
    foreach(var pair in modeButtons){pair.Value.Background=BrushOf(pair.Key==lit?"#facc15":"#233449");pair.Value.Foreground=BrushOf(pair.Key==lit?"#142031":"#eaf0f8");}
    foreach(var pair in intervalButtons){pair.Value.Background=BrushOf(pair.Key==cfg.Minutes?"#facc15":"#233449");pair.Value.Foreground=BrushOf(pair.Key==cfg.Minutes?"#142031":"#eaf0f8");}
   };
   previewShowCustom=showCustom;previewSelectSamples=delegate{var tiles=board.Children.OfType<System.Windows.Controls.Primitives.ToggleButton>().ToList();if(tiles.Count>0)tiles[0].IsChecked=true;if(tiles.Count>1)tiles[tiles.Count-1].IsChecked=true;};
   slideshowPanel.Child=panel;Panel.SetZIndex(slideshowPanel,100);ui.Children.Add(slideshowPanel);refreshSlideshow();
  }
  public void SaveSlideshowPreviewImages(string directory){
   Directory.CreateDirectory(directory);slideshowPanel.Visibility=Visibility.Visible;
   renderSlideshowImage(Path.Combine(directory,"01-Slideshow.png"));
   previewShowCustom();previewSelectSamples();renderSlideshowImage(Path.Combine(directory,"02-Custom.png"));
  }
  public void SaveNavigationPreviewImages(string directory){
   Directory.CreateDirectory(directory);Position(true,0);StopPreview();
   foreach(var entry in realized.ToArray())if(entry.Content!=null&&!String.IsNullOrEmpty(entry.Thumb)&&File.Exists(entry.Thumb)){
    try{SetCardBitmap(entry,Manager.LoadImage(entry.Thumb,(int)Math.Min(W,1240)));}catch{}
   }
   FadeNavigation(previousNav,false,0);FadeNavigation(nextNav,false,0);
   renderSlideshowImage(Path.Combine(directory,"01-Default.png"));
   if(Count()>1){FadeNavigation(previousNav,true,0);FadeNavigation(nextNav,true,0);renderSlideshowImage(Path.Combine(directory,"02-Hover-controls.png"));}
  }
  void renderSlideshowImage(string path){
   int width=Math.Max(800,(int)W),height=Math.Max(600,(int)H);ui.Measure(new Size(width,height));ui.Arrange(new Rect(0,0,width,height));ui.UpdateLayout();
   var layer=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);layer.Render(ui);
   var drawing=new DrawingVisual();using(var dc=drawing.RenderOpen()){
    dc.DrawRectangle(BrushOf("#13233b"),null,new Rect(0,0,width,height));
    if(Manager.Groups[0].Count>0){try{var bg=Manager.LoadImage(Manager.Groups[0][0].Path,width);dc.DrawImage(bg,new Rect(0,0,width,height));}catch{}}
    dc.DrawImage(layer,new Rect(0,0,width,height));
   }
   var full=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);full.Render(drawing);
   var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(full));using(var f=File.Create(path))encoder.Save(f);
  }
  Grid CreateNavigationArrow(int delta){
   double gutter=SelectorNavigation.Gutter(W),size=SelectorNavigation.ArrowSize(W);
   // A stationary hover target sits entirely outside the selected card, even at scaled DPI.
   var zone=new Grid{Width=gutter,Height=Math.Max(64,size+22),Background=Brushes.Transparent,
    HorizontalAlignment=delta<0?HorizontalAlignment.Left:HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Center,
    Margin=new Thickness(0,H*.054,0,0),Visibility=Visibility.Collapsed,IsHitTestVisible=false};
   var arrow=new Button{Width=size,Height=size,MinHeight=0,MinWidth=0,Padding=new Thickness(0),
    HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,Focusable=false,Cursor=Cursors.Hand,
    Background=BrushOf("#b51b2938"),BorderBrush=BrushOf("#6990a5c0"),BorderThickness=new Thickness(.8),Opacity=0,
    RenderTransformOrigin=new Point(.5,.5),RenderTransform=new ScaleTransform(.88,.88)};
   arrow.Content=new System.Windows.Shapes.Path{Data=Geometry.Parse(delta<0?"M 9,2 L 3,8 L 9,14":"M 3,2 L 9,8 L 3,14"),
    Stroke=BrushOf("#edf4ff"),StrokeThickness=2.0,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,
    StrokeLineJoin=PenLineJoin.Round,Stretch=Stretch.Uniform,Width=Math.Min(10,size*.29),Height=Math.Min(16,size*.46),IsHitTestVisible=false};
   var tpl=new ControlTemplate(typeof(Button));var frame=new FrameworkElementFactory(typeof(Border));frame.Name="NavFrame";
   frame.SetValue(Border.CornerRadiusProperty,new CornerRadius(size/2));
   frame.SetBinding(Border.BackgroundProperty,new System.Windows.Data.Binding("Background"){RelativeSource=System.Windows.Data.RelativeSource.TemplatedParent});
   frame.SetBinding(Border.BorderBrushProperty,new System.Windows.Data.Binding("BorderBrush"){RelativeSource=System.Windows.Data.RelativeSource.TemplatedParent});
   frame.SetBinding(Border.BorderThicknessProperty,new System.Windows.Data.Binding("BorderThickness"){RelativeSource=System.Windows.Data.RelativeSource.TemplatedParent});
   var glyph=new FrameworkElementFactory(typeof(ContentPresenter));glyph.SetValue(ContentPresenter.ContentSourceProperty,"Content");
   glyph.SetValue(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Center);glyph.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);
   frame.AppendChild(glyph);tpl.VisualTree=frame;
   var hover=new Trigger{Property=UIElement.IsMouseOverProperty,Value=true};
   hover.Setters.Add(new Setter(Border.BackgroundProperty,BrushOf("#d9243549"),"NavFrame"));hover.Setters.Add(new Setter(Border.BorderBrushProperty,BrushOf("#a7bacce0"),"NavFrame"));tpl.Triggers.Add(hover);
   var pressed=new Trigger{Property=Button.IsPressedProperty,Value=true};
   pressed.Setters.Add(new Setter(Border.BackgroundProperty,BrushOf("#e632455d"),"NavFrame"));pressed.Setters.Add(new Setter(Border.BorderBrushProperty,BrushOf("#facc15"),"NavFrame"));tpl.Triggers.Add(pressed);
   arrow.Template=tpl;zone.Children.Add(arrow);
   arrow.ToolTip=delta<0?"Previous wallpaper (Left / A)":"Next wallpaper (Right / D)";
   System.Windows.Automation.AutomationProperties.SetName(arrow,delta<0?"Previous wallpaper":"Next wallpaper");
   zone.MouseEnter+=(s,e)=>{if(zone.IsVisible)FadeNavigation(zone,true,150);};
   zone.MouseLeave+=(s,e)=>FadeNavigation(zone,false,190);
   arrow.Click+=(s,e)=>{e.Handled=true;if(!closing&&!importing&&!applying)Move(delta);};
   Panel.SetZIndex(zone,40);return zone;
  }
  void FadeNavigation(Grid zone,bool show,int ms){
   var arrow=(Button)zone.Children[0];var scale=(ScaleTransform)arrow.RenderTransform;
   Animate(arrow,OpacityProperty,show?1:0,ms);
   Animate(scale,ScaleTransform.ScaleXProperty,show?1:.88,ms);Animate(scale,ScaleTransform.ScaleYProperty,show?1:.88,ms);
  }
  void UpdateNavigationArrows(bool overview){
   bool show=SelectorNavigation.CanBrowse(overview,Count());
   foreach(var zone in new[]{previousNav,nextNav}){
    bool wasVisible=zone.Visibility==Visibility.Visible;zone.IsHitTestVisible=show;
    if(show){
     zone.Visibility=Visibility.Visible;
     if(!wasVisible)FadeNavigation(zone,zone.IsMouseOver,0);
    }else{FadeNavigation(zone,false,0);zone.Visibility=Visibility.Collapsed;}
   }
  }
  Button CompactButton(Button b){b.MinHeight=32;b.Height=32;b.FontSize=12;b.Padding=new Thickness(10,4,10,4);return b;}
  Button MakeButton(string t){return StyledButton(t,"#233449","#eaf0f8","#40556f",false);}
  Button StyledButton(string text,string bg,string fg,string stroke,bool focus){
   var b=new Button{Content=text,FontFamily=new FontFamily("Segoe UI"),FontSize=13,FontWeight=FontWeights.SemiBold,MinHeight=40,Padding=new Thickness(16,8,16,8),Foreground=BrushOf(fg),Background=BrushOf(bg),BorderBrush=BrushOf(stroke),BorderThickness=new Thickness(1),Focusable=focus,Cursor=Cursors.Hand};
   var tpl=new ControlTemplate(typeof(Button));var frame=new FrameworkElementFactory(typeof(Border));frame.Name="ButtonFrame";frame.SetValue(Border.CornerRadiusProperty,new CornerRadius(11));frame.SetBinding(Border.BackgroundProperty,new System.Windows.Data.Binding("Background"){RelativeSource=System.Windows.Data.RelativeSource.TemplatedParent});frame.SetBinding(Border.BorderBrushProperty,new System.Windows.Data.Binding("BorderBrush"){RelativeSource=System.Windows.Data.RelativeSource.TemplatedParent});frame.SetBinding(Border.BorderThicknessProperty,new System.Windows.Data.Binding("BorderThickness"){RelativeSource=System.Windows.Data.RelativeSource.TemplatedParent});frame.SetBinding(Border.PaddingProperty,new System.Windows.Data.Binding("Padding"){RelativeSource=System.Windows.Data.RelativeSource.TemplatedParent});
   var cp=new FrameworkElementFactory(typeof(ContentPresenter));cp.SetValue(ContentPresenter.ContentSourceProperty,"Content");cp.SetValue(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Center);cp.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);frame.AppendChild(cp);tpl.VisualTree=frame;
   var hover=new Trigger{Property=UIElement.IsMouseOverProperty,Value=true};hover.Setters.Add(new Setter(UIElement.OpacityProperty,.84,"ButtonFrame"));tpl.Triggers.Add(hover);
   var press=new Trigger{Property=Button.IsPressedProperty,Value=true};press.Setters.Add(new Setter(UIElement.OpacityProperty,.62,"ButtonFrame"));tpl.Triggers.Add(press);
   var disabled=new Trigger{Property=UIElement.IsEnabledProperty,Value=false};disabled.Setters.Add(new Setter(UIElement.OpacityProperty,.38,"ButtonFrame"));tpl.Triggers.Add(disabled);
   var focused=new Trigger{Property=UIElement.IsKeyboardFocusedProperty,Value=true};focused.Setters.Add(new Setter(Border.BorderBrushProperty,BrushOf("#facc15"),"ButtonFrame"));tpl.Triggers.Add(focused);
   b.Template=tpl;return b;
  }
  TextBlock MenuText(string text,double size,string color,bool bold=false){return new TextBlock{Text=text,FontFamily=new FontFamily("Segoe UI"),FontSize=size,Foreground=BrushOf(color),FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,TextTrimming=TextTrimming.CharacterEllipsis};}
  string ItemMeta(Entry item){try{if(item.Project)return "WEB / HTML";var bytes=new FileInfo(item.Path).Length;return Path.GetExtension(item.Path).TrimStart('.').ToUpperInvariant()+"  \u00b7  "+(bytes>=1048576?(bytes/1048576d).ToString("0.0")+" MB":(bytes/1024d).ToString("0")+" KB");}catch{return item.Motion?"Video":"Image";}}

  readonly HashSet<Entry> realized=new HashSet<Entry>();
  readonly Dictionary<string,BitmapSource> bitmapCache=new Dictionary<string,BitmapSource>(StringComparer.OrdinalIgnoreCase);
  readonly LinkedList<string> bitmapLru=new LinkedList<string>();
  readonly LinkedList<Entry> imageJobs=new LinkedList<Entry>();readonly HashSet<Entry> imageInFlight=new HashSet<Entry>();
  readonly object imageLock=new object();HashSet<string> wantedPaths=new HashSet<string>(StringComparer.OrdinalIgnoreCase);bool imageWorker,loadClosed;
  int renderedGroup=-1,renderedIndex=0;
  Button info;Border helpPanel;
  void CacheBitmap(string p,BitmapSource img){
   bitmapCache[p]=img;bitmapLru.Remove(p);bitmapLru.AddFirst(p);
   while(bitmapLru.Count>10){string tail=bitmapLru.Last.Value;bitmapLru.RemoveLast();bitmapCache.Remove(tail);}
  }
  void SetCardBitmap(Entry e,BitmapSource img){
   if(e.Content==null)return;e.Bitmap=img;
   if(e.Content.Children.Count>0&&e.Content.Children[0] is Image){((Image)e.Content.Children[0]).Source=img;return;}
   if(e.Content.Children.Count>0&&e.Content.Children[0] is TextBlock)e.Content.Children.RemoveAt(0);
   e.Content.Children.Insert(0,new Image{Source=img,Stretch=Stretch.UniformToFill});
  }
  void QueueCardImage(Entry e,bool priority){
   if(e.Content==null||e.Bitmap!=null||String.IsNullOrEmpty(e.Thumb))return;
   BitmapSource cached;if(bitmapCache.TryGetValue(e.Thumb,out cached)){CacheBitmap(e.Thumb,cached);SetCardBitmap(e,cached);return;}
   lock(imageLock){
    if(loadClosed||imageInFlight.Contains(e))return;var prior=imageJobs.Find(e);if(prior!=null){if(priority){imageJobs.Remove(prior);imageJobs.AddFirst(e);}return;}
    if(priority)imageJobs.AddFirst(e);else imageJobs.AddLast(e);
    if(imageWorker)return;imageWorker=true;
   }
   var th=new Thread(delegate(){while(true){
    Entry job;bool wanted;lock(imageLock){if(loadClosed||imageJobs.Count==0){imageWorker=false;return;}job=imageJobs.First.Value;imageJobs.RemoveFirst();wanted=wantedPaths.Contains(job.Path);if(wanted)imageInFlight.Add(job);}
    if(!wanted)continue;
    BitmapSource img=null;
    try{if(!File.Exists(job.Thumb)&&job.Motion&&!job.Project)VideoThumb.TryCreate(job.Path,job.Thumb);if(File.Exists(job.Thumb))img=Manager.LoadImage(job.Thumb,job.Motion?480:(int)Math.Min(W,1240));}catch{}
    BitmapSource finished=img;
    try{Dispatcher.BeginInvoke(new Action(delegate(){
     lock(imageLock){imageInFlight.Remove(job);}if(closing||loadClosed||finished==null)return;CacheBitmap(job.Thumb,finished);
     if(job.Content!=null&&realized.Contains(job))SetCardBitmap(job,finished);
    }),DispatcherPriority.Background);}catch{lock(imageLock){imageInFlight.Remove(job);}}
   }});
   th.IsBackground=true;th.SetApartmentState(ApartmentState.STA);th.Start();
  }
  void ReleaseCard(Entry e){if(e.Card!=null)field.Children.Remove(e.Card);realized.Remove(e);e.Card=null;e.Content=null;e.Scale=null;e.Translate=null;e.Bitmap=null;}
  bool WasNear(Entry e){
   if(renderedGroup<0)return false;var list=Manager.Groups[renderedGroup];int at=list.IndexOf(e);
   return at>=0&&Math.Abs(Slot(at,list.Count,Math.Min(renderedIndex,Math.Max(0,list.Count-1))))<=1;
  }
  HashSet<Entry> Nearby(){
   var result=new HashSet<Entry>();var list=Manager.Groups[group];if(list.Count==0)return result;
   foreach(int k in new[]{0,-1,1,-2,2})result.Add(list[(selected+k+list.Count*2)%list.Count]);return result;
  }
  void EnsureNearby(){
   var wanted=Nearby();lock(imageLock){wantedPaths=new HashSet<string>(wanted.Select(x=>x.Path),StringComparer.OrdinalIgnoreCase);}
   foreach(var old in realized.ToArray())if(!wanted.Contains(old)&&(!WasNear(old)||old.Card.Opacity<=.02))ReleaseCard(old);
   if(Count()==0)return;
   var list=Manager.Groups[group];foreach(int offset in new[]{0,-1,1,-2,2}){
    var e=list[(selected+offset+list.Count*2)%list.Count];
    if(e.Card==null){CreateCard(e);if(renderedGroup>=0){
     int previous=renderedGroup==group?Slot(list.IndexOf(e),list.Count,Math.Min(renderedIndex,list.Count-1)):0;int n=Math.Abs(previous);
     e.Translate.X=renderedGroup==group?Math.Sign(previous)*(n==1?.445:n>=2?.68:0)*W:0;e.Translate.Y=renderedGroup==group?H*.027:(group==1?-H:H);e.Scale.ScaleX=e.Scale.ScaleY=n==0?.90:n==1?.54:.36;
    }}
    if(offset==0&&e.Motion&&e.Bitmap==null&&!String.IsNullOrEmpty(e.Thumb)&&File.Exists(e.Thumb)){
     try{var poster=Manager.LoadImage(e.Thumb,480);CacheBitmap(e.Thumb,poster);SetCardBitmap(e,poster);}catch{}
    }
    QueueCardImage(e,offset==0);
   }
  }
  void TrimNearby(){var wanted=Nearby();foreach(var e in realized.ToArray())if(!wanted.Contains(e))ReleaseCard(e);}
  void CreateCard(Entry e){
   if(e.Card!=null)return;var border=new Border{Width=W,Height=H,Background=BrushOf("#15263c"),RenderTransformOrigin=new Point(.5,.5),Opacity=0,CornerRadius=new CornerRadius(16),ClipToBounds=true};
   var grid=new Grid();border.Child=grid;e.Content=grid;var transforms=new TransformGroup();e.Scale=new ScaleTransform(.64,.64);e.Translate=new TranslateTransform();transforms.Children.Add(e.Scale);transforms.Children.Add(e.Translate);border.RenderTransform=transforms;e.Card=border;
   var placeholder=new TextBlock{Text="Loading preview",Foreground=BrushOf("#c8d9ed"),FontSize=22,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};grid.Children.Add(placeholder);
   realized.Add(e);field.Children.Add(border);
   BitmapSource cached;if(!String.IsNullOrEmpty(e.Thumb)&&bitmapCache.TryGetValue(e.Thumb,out cached)){CacheBitmap(e.Thumb,cached);SetCardBitmap(e,cached);}
   else if(renderedGroup<0&&Count()>0&&Object.ReferenceEquals(e,Manager.Groups[group][selected])&&!String.IsNullOrEmpty(e.Thumb)&&File.Exists(e.Thumb)){
    try{var img=Manager.LoadImage(e.Thumb,e.Motion?480:(int)Math.Min(W,1240));CacheBitmap(e.Thumb,img);SetCardBitmap(e,img);}catch{}
   }
   border.MouseLeftButtonUp+=(s,args)=>{if(closing)return;int g=e.Motion?1:0;if(g!=group)return;int i=Manager.Groups[g].IndexOf(e);if(i<0)return;if(i==selected)Commit();else{selected=i;Position(true,SelectorNavigation.BrowseMs);}};
  }

  int Count(){return Manager.Groups[group].Count;}
  int Slot(int i,int n,int at){if(n==0)return 0;int d=(i-at+n)%n;return d>n/2?d-n:d;}
  void Animate(DependencyObject target,DependencyProperty dp,double goal,int ms){
   if(target is Animatable){var a=(Animatable)target;double from=(double)a.GetValue(dp);a.BeginAnimation(dp,null);a.SetValue(dp,goal);if(ms>0&&Math.Abs(from-goal)>.0005)a.BeginAnimation(dp,new DoubleAnimation(from,goal,TimeSpan.FromMilliseconds(ms)){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop});}
   else if(target is UIElement){var a=(UIElement)target;double from=(double)a.GetValue(dp);a.BeginAnimation(dp,null);a.SetValue(dp,goal);if(ms>0&&Math.Abs(from-goal)>.0005)a.BeginAnimation(dp,new DoubleAnimation(from,goal,TimeSpan.FromMilliseconds(ms)){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop});}
  }
  void Position(bool overview,int ms){
   last[group]=selected;EnsureNearby();
   for(int g=0;g<2;g++){var list=Manager.Groups[g];for(int i=0;i<list.Count;i++){var e=list[i];if(e.Card==null)continue;int d=Slot(i,list.Count,last[g]),n=Math.Abs(d);bool active=g==group;
    double x=active&&overview?Math.Sign(d)*(n==1?.445:n>=2?.68:0)*W:d*.16*W;
    double y=active?(overview?H*.027:0):(g==1?-H:H);
    double scale=active&&overview?(n==0?SelectorNavigation.CenterScale:n==1?.54:.36):active&&i==selected?1:.74;
    double opacity=active&&overview?(n==0?1:n==1?.78:0):active&&i==selected?1:0;
    int z=(active?30:0)-n;if(Panel.GetZIndex(e.Card)!=z)Panel.SetZIndex(e.Card,z);e.Card.IsHitTestVisible=active&&overview&&n<=1;if(RenderOptions.GetBitmapScalingMode(e.Card)!=BitmapScalingMode.LowQuality)RenderOptions.SetBitmapScalingMode(e.Card,BitmapScalingMode.LowQuality);
    var clip=overview?overviewClip:fullClip;if(!Object.ReferenceEquals(e.Card.Clip,clip))e.Card.Clip=clip;
    Animate(e.Scale,ScaleTransform.ScaleXProperty,scale,ms);Animate(e.Scale,ScaleTransform.ScaleYProperty,scale,ms);Animate(e.Translate,TranslateTransform.XProperty,x,ms);Animate(e.Translate,TranslateTransform.YProperty,y,ms);Animate(e.Card,OpacityProperty,opacity,ms);
   }}
   caption.Text=Count()>0?Manager.Groups[group][selected].Name:"No wallpapers in this category yet";
   indicator.Text=(group==1?"LIVE":"STATIC")+(Count()>0?" · "+(selected+1)+" / "+Count():"")+"    \u2191 \u2193 Category    \u2190 \u2192 Browse    Enter Apply    Esc Cancel";
   category.Content=group==0?"\u2191 Live":"\u2193 Static";
   category.Visibility=add.Visibility=manage.Visibility=info.Visibility=overview?Visibility.Visible:Visibility.Collapsed;UpdateNavigationArrows(overview);indicator.Visibility=Visibility.Collapsed;helpPanel.Visibility=Visibility.Collapsed;caption.Visibility=overview&&Count()==0?Visibility.Visible:Visibility.Collapsed;renderedGroup=group;renderedIndex=selected;
   if(overview)SchedulePreview(ms);else StopPreview();
  }
  DispatcherTimer settleTimer;RectangleGeometry overviewClip,fullClip;
  void SchedulePreview(int duration){
   if(closing)return;
   if(settleTimer!=null)settleTimer.Stop();
   Entry target=group==1&&Count()>0?Manager.Groups[1][selected]:null;
   if(playing!=null&&playing!=target)StopPreview();
   if(settleTimer==null){settleTimer=new DispatcherTimer(DispatcherPriority.Background);settleTimer.Tick+=(s,e)=>{
    settleTimer.Stop();if(closing||importing)return;TrimNearby();
    if(group==0&&Count()>0&&Manager.Groups[0][selected].Card!=null)RenderOptions.SetBitmapScalingMode(Manager.Groups[0][selected].Card,BitmapScalingMode.HighQuality);
    if(group==1)StartPreview();
   };}
   settleTimer.Interval=TimeSpan.FromMilliseconds(Math.Max(110,duration+45));settleTimer.Start();
  }

  void StartPreview(){if(group!=1||Count()==0){StopPreview();return;}var e=Manager.Groups[1][selected];if(playing==e)return;StopPreview();playing=e;
   if(e.Project&&String.IsNullOrEmpty(e.PreviewPath)){status.Text="Web animation - press Enter to apply";return;}
   var path=e.Project?e.PreviewPath:e.Path;
   // Every preview begins with the poster visible. Native decoding supplies an actual
   // frame before a movie surface is added, so opening a codec never flashes black.
   var runner=new CardPreview(e.Content,path,(int)Math.Min(1240,W*.90),(int)Math.Min(720,H*.90),(w,h)=>{},
    err=>{if(playing==e)status.Text="Preview unavailable - press Enter to apply";});
   media=runner;runner.Start();
  }
  void StopPreview(){if(settleTimer!=null)settleTimer.Stop();if(media!=null){media.Dispose();media=null;}playing=null;}
  void Switch(int next){if(closing||next==group)return;last[group]=selected;group=next;selected=Math.Min(last[group],Math.Max(0,Count()-1));status.Text="";Position(true,SelectorNavigation.CategoryMs);}
  void Move(int delta){if(closing||Count()==0)return;selected=SelectorNavigation.Wrap(selected,Count(),delta);status.Text="";Position(true,SelectorNavigation.BrowseMs);}
  void Import(){if(closing||importing)return;importing=true;StopPreview();
   var d=new Win32.OpenFileDialog{Title="JoySpark - choose an image, video, GIF or ZIP",Filter="Wallpapers|*.jpg;*.jpeg;*.png;*.bmp;*.webp;*.mp4;*.wmv;*.m4v;*.webm;*.gif;*.mov;*.mkv;*.avi;*.mpeg;*.mpg;*.m2ts;*.ogv;*.ts;*.zip",Multiselect=true};
   try{if(d.ShowDialog(this)==true){int ok=0;string error=null;foreach(string f in d.FileNames){Entry e;int g;string err;if(Manager.Import(f,out g,out e,out err)){group=g;selected=Manager.Groups[g].Count-1;ok++;}else error=err;}Position(true,200);status.Text=ok+" file(s) added"+(error==null?"":" · "+error);}}
   finally{importing=false;if(refreshSlideshow!=null)refreshSlideshow();Activate();Focus();SchedulePreview(170);}
  }
  void RefreshAfterChange(){
   StopPreview();foreach(var ent in realized.ToArray())ReleaseCard(ent);field.Children.Clear();renderedGroup=-1;bitmapCache.Clear();bitmapLru.Clear();lock(imageLock){wantedPaths.Clear();imageJobs.Clear();}
   Manager.Load();
   for(int g=0;g<2;g++){last[g]=Math.Max(0,Math.Min(last[g],Manager.Groups[g].Count-1));}
   selected=Math.Max(0,Math.Min(selected,Count()-1));Position(true,170);
  }

  void RemoveCurrent(){
   if(closing||Count()==0)return;Entry chosen=Manager.Groups[group][selected];
   importing=true;try{
    if(MessageBox.Show(this,chosen.Name+" will be permanently deleted from JoySpark. The original file is kept; this copy cannot be recovered. Continue?","Delete permanently",MessageBoxButton.YesNo,MessageBoxImage.Warning)==MessageBoxResult.Yes){
     StopPreview();string err;if(Manager.DeleteEntryConfirmed(chosen,out err)){RefreshAfterChange();status.Text="Application copy deleted.";}else{status.Text=err;StartPreview();}
    }
   }finally{importing=false;Activate();Focus();SchedulePreview(170);}
  }
  void CollectionDialog(Window owner,bool archived){
   var area=SystemParameters.WorkArea;
   var dlg=new Window{Owner=owner,Title="JoySpark | Library",Width=Math.Min(900,area.Width-38),Height=Math.Min(660,area.Height-38),WindowStartupLocation=WindowStartupLocation.CenterOwner,ResizeMode=ResizeMode.NoResize,WindowStyle=WindowStyle.None,AllowsTransparency=true,Background=Brushes.Transparent,Topmost=true,ShowInTaskbar=false,FontFamily=new FontFamily("Segoe UI")};
   var outer=new Border{Background=BrushOf("#e1101b2a"),BorderBrush=BrushOf("#3b5068"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(18),Padding=new Thickness(24)};dlg.Content=outer;
   bool dialogClosing=false;Action closeAnimated=delegate{
    if(dialogClosing)return;dialogClosing=true;var zoom=new ScaleTransform(1,1);outer.RenderTransformOrigin=new Point(.5,.5);outer.RenderTransform=zoom;
    var fade=new DoubleAnimation(1,0,TimeSpan.FromMilliseconds(190)){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}};
    var small=new DoubleAnimation(1,.975,TimeSpan.FromMilliseconds(190));zoom.BeginAnimation(ScaleTransform.ScaleXProperty,small);zoom.BeginAnimation(ScaleTransform.ScaleYProperty,small);
    fade.Completed+=(s,e)=>dlg.Close();outer.BeginAnimation(UIElement.OpacityProperty,fade);
   };

   var panel=new DockPanel();outer.Child=panel;panel.Resources.MergedDictionaries.Add((ResourceDictionary)System.Windows.Markup.XamlReader.Parse(@"<ResourceDictionary xmlns=""http://schemas.microsoft.com/winfx/2006/xaml/presentation"" xmlns:x=""http://schemas.microsoft.com/winfx/2006/xaml"">
<Style TargetType=""{x:Type CheckBox}"">
<Setter Property=""Template""><Setter.Value><ControlTemplate TargetType=""{x:Type CheckBox}"">
<Grid><Grid.ColumnDefinitions><ColumnDefinition Width=""22""/><ColumnDefinition Width=""*""/></Grid.ColumnDefinitions>
<Border x:Name=""Box"" Width=""19"" Height=""19"" CornerRadius=""5"" Background=""#0C1522"" BorderBrush=""#59708B"" BorderThickness=""1"" HorizontalAlignment=""Center"" VerticalAlignment=""Center"">
<Path x:Name=""Tick"" Data=""M 1,6 L 6,11 L 14,1"" Stroke=""#152138"" StrokeThickness=""2.2"" StrokeStartLineCap=""Round"" StrokeEndLineCap=""Round"" Visibility=""Collapsed"" HorizontalAlignment=""Center"" VerticalAlignment=""Center"" Width=""13"" Height=""11"" Stretch=""Uniform""/>
</Border><ContentPresenter Grid.Column=""1"" Margin=""4,0,0,0"" VerticalAlignment=""Center"" HorizontalAlignment=""Stretch""/>
</Grid>
<ControlTemplate.Triggers><Trigger Property=""IsChecked"" Value=""True""><Setter TargetName=""Box"" Property=""Background"" Value=""#FACC15""/><Setter TargetName=""Box"" Property=""BorderBrush"" Value=""#FACC15""/><Setter TargetName=""Tick"" Property=""Visibility"" Value=""Visible""/></Trigger><Trigger Property=""IsMouseOver"" Value=""True""><Setter TargetName=""Box"" Property=""BorderBrush"" Value=""#FACC15""/></Trigger><Trigger Property=""IsKeyboardFocused"" Value=""True""><Setter TargetName=""Box"" Property=""BorderBrush"" Value=""#FACC15""/></Trigger></ControlTemplate.Triggers>
</ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType=""{x:Type ScrollBar}""><Setter Property=""Width"" Value=""10""/><Setter Property=""Background"" Value=""#101B2A""/><Setter Property=""Template""><Setter.Value><ControlTemplate TargetType=""{x:Type ScrollBar}"">
<Grid Background=""#101B2A""><Track x:Name=""PART_Track"" Orientation=""Vertical"" IsDirectionReversed=""True"" Minimum=""{TemplateBinding Minimum}"" Maximum=""{TemplateBinding Maximum}"" ViewportSize=""{TemplateBinding ViewportSize}"" Value=""{Binding Value, RelativeSource={RelativeSource TemplatedParent}, Mode=TwoWay}"">
<Track.DecreaseRepeatButton><RepeatButton Command=""{x:Static ScrollBar.PageUpCommand}"" Opacity=""0"" Focusable=""False""/></Track.DecreaseRepeatButton>
<Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType=""{x:Type Thumb}""><Border Background=""#526781"" CornerRadius=""4"" Margin=""2,1,2,1""/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
<Track.IncreaseRepeatButton><RepeatButton Command=""{x:Static ScrollBar.PageDownCommand}"" Opacity=""0"" Focusable=""False""/></Track.IncreaseRepeatButton>
</Track></Grid></ControlTemplate></Setter.Value></Setter></Style>
</ResourceDictionary>"));
   var header=new Grid{Margin=new Thickness(0,0,0,20)};header.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});header.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});DockPanel.SetDock(header,Dock.Top);panel.Children.Add(header);
   var brand=new StackPanel();var word=MenuText("\u26a1  JOYSPARK  /  LIBRARY",12,"#facc15",true);brand.Children.Add(word);var title=MenuText("Your wallpapers",25,"#eff6ff",true);title.Margin=new Thickness(0,4,0,3);brand.Children.Add(title);var desc=MenuText("Select, organize and archive your collection.",13,"#9eafc3");brand.Children.Add(desc);header.Children.Add(brand);
   var exit=StyledButton("\u2715","#202e40","#d6e0ec","#34465b",true);exit.Width=42;exit.Height=42;exit.Padding=new Thickness(0);exit.VerticalAlignment=VerticalAlignment.Top;Grid.SetColumn(exit,1);header.Children.Add(exit);exit.Click+=(s,e)=>closeAnimated();
   var tabs=new Grid{Margin=new Thickness(0,0,0,12)};tabs.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});tabs.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});tabs.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});DockPanel.SetDock(tabs,Dock.Top);panel.Children.Add(tabs);
   var library=StyledButton("Library","#facc15","#142031","#facc15",true);var archive=StyledButton("Archive","#202e40","#eaf0f8","#34465b",true);library.Margin=new Thickness(0,0,8,0);Grid.SetColumn(archive,1);tabs.Children.Add(library);tabs.Children.Add(archive);var total=MenuText("",13,"#a8bcd0");total.HorizontalAlignment=HorizontalAlignment.Right;total.VerticalAlignment=VerticalAlignment.Center;Grid.SetColumn(total,2);tabs.Children.Add(total);
   var filterBar=new Grid{Margin=new Thickness(0,0,0,12)};filterBar.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});filterBar.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});DockPanel.SetDock(filterBar,Dock.Top);panel.Children.Add(filterBar);
   var searchWrap=new Border{Background=BrushOf("#0c1522"),BorderBrush=BrushOf("#34465b"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(10),Margin=new Thickness(0,0,12,0),Padding=new Thickness(12,7,12,7)};
   var searchArea=new Grid();searchArea.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});searchArea.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});var searchLabel=MenuText("Search",12,"#9eafc3",true);searchLabel.VerticalAlignment=VerticalAlignment.Center;searchLabel.Margin=new Thickness(0,0,10,0);searchArea.Children.Add(searchLabel);var search=new TextBox{Background=Brushes.Transparent,Foreground=BrushOf("#eff6ff"),CaretBrush=BrushOf("#facc15"),BorderThickness=new Thickness(0),FontSize=14,MinWidth=70,VerticalContentAlignment=VerticalAlignment.Center};Grid.SetColumn(search,1);searchArea.Children.Add(search);searchWrap.Child=searchArea;filterBar.Children.Add(searchWrap);
   var filters=new StackPanel{Orientation=Orientation.Horizontal};Grid.SetColumn(filters,1);filterBar.Children.Add(filters);
   var kinds=new[]{StyledButton("All","#334862","#ffffff","#526781",true),StyledButton("Static","#202e40","#d6e0ec","#34465b",true),StyledButton("Live","#202e40","#d6e0ec","#34465b",true)};foreach(var k in kinds){k.MinHeight=38;k.Padding=new Thickness(12,7,12,7);k.Margin=new Thickness(5,0,0,0);filters.Children.Add(k);}
   var foot=new StackPanel{Margin=new Thickness(0,14,0,0)};DockPanel.SetDock(foot,Dock.Bottom);panel.Children.Add(foot);
   var notice=MenuText("",12,"#a8bcd0");notice.TextWrapping=TextWrapping.Wrap;notice.Margin=new Thickness(0,0,0,12);foot.Children.Add(notice);
   var actions=new Grid();actions.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});actions.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});foot.Children.Add(actions);
   var left=new StackPanel{Orientation=Orientation.Horizontal};actions.Children.Add(left);var selectAll=StyledButton("Select visible","#202e40","#d6e0ec","#34465b",true);left.Children.Add(selectAll);var count=MenuText("0 selected",12,"#9eafc3",true);count.VerticalAlignment=VerticalAlignment.Center;count.Margin=new Thickness(12,0,0,0);left.Children.Add(count);
   var right=new StackPanel{Orientation=Orientation.Horizontal};Grid.SetColumn(right,1);actions.Children.Add(right);var action=StyledButton("Archive","#facc15","#172233","#facc15",true);right.Children.Add(action);var slideshowButton=StyledButton("Slideshow","#283d52","#d6e0ec","#526781",true);slideshowButton.ToolTip="Use selected static and local live wallpapers in slideshow";slideshowButton.Margin=new Thickness(8,0,0,0);right.Children.Add(slideshowButton);var delete=StyledButton("Delete permanently","#361f2a","#ffacb6","#74424f",true);delete.Margin=new Thickness(8,0,0,0);right.Children.Add(delete);
   var list=new WrapPanel{Orientation=Orientation.Horizontal};var scroll=new ScrollViewer{Content=list,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};panel.Children.Add(scroll);
   bool inArchive=archived;int kind=0;var selectedPaths=new HashSet<string>(StringComparer.OrdinalIgnoreCase);var rows=new List<Entry>();var visible=new List<Entry>();bool rendering=false;
   var imageCache=new Dictionary<string,BitmapSource>(StringComparer.OrdinalIgnoreCase);
   var displayedImages=new Dictionary<string,Image>(StringComparer.OrdinalIgnoreCase);
   var work=new Queue<Tuple<string,string>>();var queued=new HashSet<string>(StringComparer.OrdinalIgnoreCase);var workLock=new object();bool workRunning=false,dialogAlive=true;
   dlg.Closed+=(s,e)=>{lock(workLock){dialogAlive=false;work.Clear();}displayedImages.Clear();imageCache.Clear();};
   Action<string,string> queueImage=delegate(string path,string thumb){
    lock(workLock){if(!dialogAlive||!queued.Add(path))return;work.Enqueue(Tuple.Create(path,thumb));if(workRunning)return;workRunning=true;}
    var worker=new Thread(delegate(){while(true){
     Tuple<string,string> job;lock(workLock){if(!dialogAlive||work.Count==0){workRunning=false;return;}job=work.Dequeue();}
     bool ok=VideoThumb.TryCreate(job.Item1,job.Item2);
     if(ok){try{dlg.Dispatcher.BeginInvoke(new Action(delegate(){if(!dialogAlive)return;Image shown;if(!displayedImages.TryGetValue(job.Item1,out shown))return;try{var img=Manager.LoadImage(job.Item2,360);if(imageCache.Count<96)imageCache[job.Item2]=img;shown.Source=img;}catch{}}),DispatcherPriority.Background);}catch{}}
    }});worker.IsBackground=true;worker.SetApartmentState(ApartmentState.STA);worker.Start();
   };
   double tileWidth=Math.Floor((dlg.Width-48-32-28)/3.0);double tileHeight=Math.Round(tileWidth*9/16.0);
   var tileTemplate=new ControlTemplate(typeof(System.Windows.Controls.Primitives.ToggleButton));var tileHost=new FrameworkElementFactory(typeof(ContentPresenter));tileHost.SetValue(ContentPresenter.ContentSourceProperty,"Content");tileHost.SetValue(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Stretch);tileHost.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Stretch);tileTemplate.VisualTree=tileHost;

   Action update=delegate{count.Text=selectedPaths.Count+" selected";action.IsEnabled=delete.IsEnabled=selectedPaths.Count>0;slideshowButton.Visibility=inArchive?Visibility.Collapsed:Visibility.Visible;slideshowButton.IsEnabled=!inArchive&&rows.Any(x=>!x.Project&&selectedPaths.Contains(x.Path));selectAll.IsEnabled=visible.Count>0;selectAll.Content=visible.Count>0&&visible.All(v=>selectedPaths.Contains(v.Path))?"Clear selection":"Select visible";};
   Action render=delegate{
    rendering=true;try{
     library.Background=BrushOf(inArchive?"#202e40":"#facc15");library.Foreground=BrushOf(inArchive?"#eaf0f8":"#142031");library.BorderBrush=BrushOf(inArchive?"#34465b":"#facc15");
     archive.Background=BrushOf(inArchive?"#facc15":"#202e40");archive.Foreground=BrushOf(inArchive?"#142031":"#eaf0f8");archive.BorderBrush=BrushOf(inArchive?"#facc15":"#34465b");
     for(int i=0;i<kinds.Length;i++){kinds[i].Background=BrushOf(i==kind?"#334862":"#202e40");kinds[i].BorderBrush=BrushOf(i==kind?"#7894b3":"#34465b");}
     action.Content=inArchive?"Restore":"Archive";notice.Text=inArchive?"Archived wallpapers stay in the archive until you restore them.":"Archiving is reversible. Permanent deletion affects only the app copy; the original file is kept.";
     rows=inArchive?Manager.ArchiveEntries():Manager.Groups.SelectMany(g=>g).ToList();
     selectedPaths.RemoveWhere(p=>!rows.Any(x=>String.Equals(x.Path,p,StringComparison.OrdinalIgnoreCase)));
     var term=search.Text.Trim();visible=rows.Where(x=>(kind==0||(kind==1&&!x.Motion)||(kind==2&&x.Motion))&&(term.Length==0||x.Name.IndexOf(term,StringComparison.CurrentCultureIgnoreCase)>=0)).OrderBy(x=>x.Motion).ThenBy(x=>x.Name).ToList();total.Text=visible.Count+" / "+rows.Count+" file(s)";
     list.Children.Clear();if(visible.Count==0){var empty=MenuText("No wallpapers to display.",18,"#a8bcd0",true);empty.Width=Math.Max(200,dlg.Width-80);empty.TextAlignment=TextAlignment.Center;empty.HorizontalAlignment=HorizontalAlignment.Center;empty.Margin=new Thickness(0,44,0,0);list.Children.Add(empty);}
     displayedImages.Clear();
     foreach(var item in visible){
      bool active=!inArchive&&Manager.IsActive(item);
      var tile=new System.Windows.Controls.Primitives.ToggleButton{Tag=item,IsChecked=selectedPaths.Contains(item.Path),Template=tileTemplate,Width=tileWidth,Height=tileHeight,Margin=new Thickness(0,0,8,8),Focusable=true,Cursor=Cursors.Hand,ToolTip=item.Name+"  \u00b7  "+ItemMeta(item),Background=Brushes.Transparent,BorderThickness=new Thickness(0),Padding=new Thickness(0)};
      System.Windows.Automation.AutomationProperties.SetName(tile,item.Name+" "+(item.Motion?"live":"static"));
      var card=new Border{Background=BrushOf("#172638"),BorderBrush=BrushOf("#40546e"),BorderThickness=new Thickness(2),CornerRadius=new CornerRadius(12),Padding=new Thickness(2)};
      var content=new Grid{Clip=new RectangleGeometry(new Rect(0,0,tileWidth-8,tileHeight-8),8,8),Background=BrushOf("#192b40")};card.Child=content;tile.Content=card;
      var placeholder=new StackPanel{HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};var icon=MenuText(item.Motion?"\u25b6":"\u25a7",27,"#a6c6ef",true);icon.HorizontalAlignment=HorizontalAlignment.Center;placeholder.Children.Add(icon);var label=MenuText("Loading preview",11,"#a8bcd0");placeholder.Children.Add(label);content.Children.Add(placeholder);
      var artwork=new Image{Stretch=Stretch.UniformToFill};content.Children.Add(artwork);displayedImages[item.Path]=artwork;
      string thumb=item.Motion?(item.Project?item.Thumb:Path.Combine(Manager.Root,"Thumbs",Path.GetFileNameWithoutExtension(item.Path)+".jpg")):item.Path;
      if(!String.IsNullOrEmpty(thumb)&&File.Exists(thumb)){
       try{BitmapSource img;if(!imageCache.TryGetValue(thumb,out img)){img=Manager.LoadImage(thumb,360);if(imageCache.Count<96)imageCache[thumb]=img;}artwork.Source=img;}catch{label.Text="No preview";}
      }else if(item.Motion&&!item.Project&&!String.IsNullOrEmpty(thumb))queueImage(item.Path,thumb);else label.Text="No preview";
      var shade=new Border{Background=new LinearGradientBrush(Color.FromArgb(0,5,10,20),Color.FromArgb(210,5,10,20),90),VerticalAlignment=VerticalAlignment.Bottom,Height=45,IsHitTestVisible=false};content.Children.Add(shade);
      var badge=MenuText(active?"\u25cf ACTIVE":item.Motion?"\u25b6 LIVE":"\u25a7 STATIC",11,active?"#a8efbf":"#edf4ff",true);badge.Margin=new Thickness(10,0,0,9);badge.VerticalAlignment=VerticalAlignment.Bottom;badge.HorizontalAlignment=HorizontalAlignment.Left;badge.IsHitTestVisible=false;content.Children.Add(badge);
      var overlay=new Border{Background=BrushOf("#26facc15"),Visibility=Visibility.Collapsed,IsHitTestVisible=false};content.Children.Add(overlay);
      var selectedBadge=new Border{Background=BrushOf("#facc15"),CornerRadius=new CornerRadius(8),Padding=new Thickness(8,5,8,5),HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(7),Visibility=Visibility.Collapsed,IsHitTestVisible=false};selectedBadge.Child=MenuText("\u2713  SELECTED",11,"#172233",true);content.Children.Add(selectedBadge);
      Action paint=delegate{bool yes=tile.IsChecked==true;card.BorderBrush=BrushOf(yes?"#facc15":tile.IsMouseOver||tile.IsKeyboardFocused?"#8ea5bf":"#40546e");overlay.Visibility=selectedBadge.Visibility=yes?Visibility.Visible:Visibility.Collapsed;};
      tile.Checked+=(s,e)=>{paint();if(rendering)return;selectedPaths.Add(item.Path);update();};
      tile.Unchecked+=(s,e)=>{paint();if(rendering)return;selectedPaths.Remove(item.Path);update();};
      tile.MouseEnter+=(s,e)=>paint();tile.MouseLeave+=(s,e)=>paint();tile.GotKeyboardFocus+=(s,e)=>paint();tile.LostKeyboardFocus+=(s,e)=>paint();paint();
      list.Children.Add(tile);
     }

    }finally{rendering=false;}update();
   };
   library.Click+=(s,e)=>{if(!inArchive)return;inArchive=false;selectedPaths.Clear();kind=0;render();};archive.Click+=(s,e)=>{if(inArchive)return;inArchive=true;selectedPaths.Clear();kind=0;render();};
   for(int i=0;i<kinds.Length;i++){int k=i;kinds[i].Click+=(s,e)=>{kind=k;render();};}
   search.TextChanged+=(s,e)=>render();
   selectAll.Click+=(s,e)=>{bool all=visible.Count>0&&visible.All(v=>selectedPaths.Contains(v.Path));if(all)selectedPaths.Clear();else foreach(var entry in visible)selectedPaths.Add(entry.Path);render();};
   Action<bool> perform=delegate(bool permanent){
    var chosen=rows.Where(x=>selectedPaths.Contains(x.Path)).ToList();if(chosen.Count==0)return;
    var heading=permanent?"Delete permanently":inArchive?"Restore":"Archive";
    var prompt=permanent?chosen.Count+" app copy/copies will be permanently deleted. External originals are kept; these copies cannot be recovered. Continue?":chosen.Count+(inArchive?" copy/copies will be restored. Continue?":" copy/copies will be archived. Continue?");if(!inArchive&&chosen.Any(x=>Manager.IsActive(x)))prompt+=" The active wallpaper will be replaced by a static wallpaper.";
    if(MessageBox.Show(dlg,prompt,heading,MessageBoxButton.YesNo,permanent?MessageBoxImage.Warning:MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
    int done=0;string err=null;foreach(var ent in chosen){string problem;bool ok=permanent?(inArchive?Manager.DeleteCopy(ent,true,out problem):Manager.DeleteEntryConfirmed(ent,out problem)):(inArchive?Manager.RestoreOne(ent,out problem):Manager.RemoveEntryConfirmed(ent,out problem));if(ok)done++;else err=problem;}
    status.Text=done+" copy/copies "+(permanent?"permanently deleted.":inArchive?"restored.":"archived.")+(err==null?"":" "+err);selectedPaths.Clear();Manager.Load();render();notice.Text=status.Text;notice.Foreground=BrushOf(err==null?"#9ce3c7":"#ffacb6");
   };
   slideshowButton.Click+=(s,e)=>{
    var chosen=rows.Where(x=>!inArchive&&!x.Project&&selectedPaths.Contains(x.Path)).Select(x=>x.Path).ToList();if(chosen.Count==0)return;
    try{SlideshowSettings.SaveSelection(Manager.Root,chosen);var cfg=SlideshowSettings.Load(Manager.Root);cfg.Mode="selected";cfg.Save(Manager.Root);notice.Text="Slideshow uses "+chosen.Count+" selected wallpaper(s), every "+cfg.Minutes+" min. Change the interval from the JoySpark tray menu.";notice.Foreground=BrushOf("#9ce3c7");}
    catch(Exception ex){notice.Text="Could not save slideshow: "+ex.Message;notice.Foreground=BrushOf("#ffacb6");}
   };
   action.Click+=(s,e)=>perform(false);delete.Click+=(s,e)=>perform(true);
   dlg.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape){e.Handled=true;closeAnimated();}};
   header.MouseLeftButtonDown+=(s,e)=>{if(e.Source==header||e.Source is TextBlock)try{dlg.DragMove();}catch{}};
   render();dlg.ShowDialog();
  }

  void Manage(){
   if(closing||importing)return;importing=true;StopPreview();
   try{CollectionDialog(this,false);RefreshAfterChange();}finally{importing=false;Activate();Focus();SchedulePreview(170);}
  }
  void OnKey(object s,KeyEventArgs e){if(applying){e.Handled=true;return;}if(closing)return;if(slideshowPanel!=null&&slideshowPanel.Visibility==Visibility.Visible){if(e.Key==Key.Escape){slideshowPanel.Visibility=Visibility.Collapsed;e.Handled=true;}return;}if((Keyboard.Modifiers&(ModifierKeys.Control|ModifierKeys.Alt|ModifierKeys.Windows))==ModifierKeys.None){
    switch(SelectorNavigation.ForKey(e.Key)){
     case NavigationAction.Previous:Move(-1);e.Handled=true;return;
     case NavigationAction.Next:Move(1);e.Handled=true;return;
     case NavigationAction.Live:Switch(1);e.Handled=true;return;
     case NavigationAction.Static:Switch(0);e.Handled=true;return;
    }
   }
   switch(e.Key){case Key.Enter:Commit();break;case Key.Escape:Cancel();break;case Key.Delete:RemoveCurrent();break;default:return;}e.Handled=true;}
  async void Commit(){if(closing||importing||applying||Count()==0)return;StopPreview();
   Entry chosen=Manager.Groups[group][selected];applying=true;ui.IsHitTestVisible=false;status.Text="Applying wallpaper…";
   bool ok=false;string error=null;
   try{
    if(chosen.Motion){
     var result=await System.Threading.Tasks.Task.Run(()=>{string problem;bool resultOk=Manager.Apply(chosen,out problem);return Tuple.Create(resultOk,problem);});
     ok=result.Item1;error=result.Item2;
    }else ok=Manager.Apply(chosen,out error);
   }catch(Exception ex){error=ex.Message;Manager.Log("Apply failed: "+error);}
   finally{applying=false;ui.IsHitTestVisible=true;}
   if(!ok){status.Text=String.IsNullOrWhiteSpace(error)?"Wallpaper could not be applied.":error;StartPreview();return;}
   closing=true;status.Text="";Position(false,280);var t=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(320)};t.Tick+=(s,e)=>{t.Stop();Close();};t.Start();
  }
  public void Cancel(){
   if(closing||applying)return;closing=true;if(settleTimer!=null)settleTimer.Stop();ui.IsHitTestVisible=false;
   var scale=new ScaleTransform(1,1);ui.RenderTransformOrigin=new Point(.5,.5);ui.RenderTransform=scale;
   var ease=new CubicEase{EasingMode=EasingMode.EaseOut};var fade=new DoubleAnimation(ui.Opacity,0,TimeSpan.FromMilliseconds(230)){EasingFunction=ease};
   var shrink=new DoubleAnimation(1,.965,TimeSpan.FromMilliseconds(230)){EasingFunction=ease};scale.BeginAnimation(ScaleTransform.ScaleXProperty,shrink);scale.BeginAnimation(ScaleTransform.ScaleYProperty,shrink);
   bool done=false;var fallback=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(315)};
   Action finish=delegate{if(done)return;done=true;fallback.Stop();Close();};
   Closed+=(s,e)=>{done=true;fallback.Stop();};fallback.Tick+=(s,e)=>finish();fade.Completed+=(s,e)=>finish();fallback.Start();ui.BeginAnimation(UIElement.OpacityProperty,fade);
  }
 }
 static class Program {
  static Selector window;static HwndSource source;static Forms.NotifyIcon tray;static System.Windows.Application app;static Mutex mutex;
  [STAThread] static void Main(string[] args){
   try{
    if(args.Contains("--self-test")){Manager.Load();int loaded=0;foreach(var e in Manager.Groups[0]){if(Manager.LoadImage(e.Path,320).PixelWidth>0)loaded++;}int vids=Manager.Groups[1].Count;File.WriteAllText(Path.Combine(Manager.Root,"self-test.txt"),"images="+loaded+" motion="+vids+"\n"+(loaded==Manager.Groups[0].Count?"PASS - current collection decoded":"FAIL"));return;}
    if(args.Contains("--resume-selected")){Manager.ResumeSelected();return;}
    if(args.Length>=2&&args[0]=="--auto-cycle"){Environment.ExitCode=Manager.AutoCycle(args[1])?0:2;return;}
    if(args.Contains("--navigation-check")){Environment.ExitCode=SelectorNavigation.SelfTest()?0:1;return;}
    if(args.Contains("--slideshow-check")){Environment.ExitCode=Manager.SlideshowCount("static")>0&&Manager.SlideshowCount("live")>0?0:1;return;}
    if(args.Length>=2&&args[0]=="--navigation-preview-images"){try{app=new System.Windows.Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};var demo=new Selector(()=>{});demo.SaveNavigationPreviewImages(args[1]);Environment.ExitCode=0;}catch(Exception e){Manager.Log("Navigation preview: "+e.ToString());Environment.ExitCode=1;}return;}
    if(args.Length>=2&&args[0]=="--slideshow-preview-images"){try{app=new System.Windows.Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};var demo=new Selector(()=>{});demo.SaveSlideshowPreviewImages(args[1]);Environment.ExitCode=0;}catch(Exception e){Manager.Log("Preview capture: "+e.ToString());Environment.ExitCode=1;}return;}
    if(args.Contains("--restore")){Manager.Restore();return;}
    if(args.Contains("--stop-motion")){Manager.StopMotor();return;}
    if(args.Contains("--selector")){
     app=new System.Windows.Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
     app.DispatcherUnhandledException+=(s,e)=>{Manager.Log("Selector error "+e.Exception.ToString());e.Handled=true;app.Shutdown();};
     window=new Selector(()=>{window=null;Manager.Log("Selector closed");app.Shutdown();});window.Show();Manager.Log("Selector opened");app.Run();return;
    }
    bool first;mutex=new Mutex(true,"Local\\JoyWallpaperSelectorV1",out first);if(!first)return;
    if(!File.Exists(Manager.OriginalFile))File.WriteAllText(Manager.OriginalFile,Native.CurrentWallpaper());
    app=new System.Windows.Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};app.DispatcherUnhandledException+=(s,e)=>{Manager.Log("Exception "+e.Exception.Message);MessageBox.Show(e.Exception.Message,"JoySpark");e.Handled=true;};
    var p=new HwndSourceParameters("JoyWallpaperHotkey"){ParentWindow=new IntPtr(-3),Width=0,Height=0,WindowStyle=0};source=new HwndSource(p);source.AddHook(Hook);
    if(!Native.RegisterHotKey(source.Handle,4201,0x0001|0x4000,0x57)){Manager.Log("Hotkey unavailable");MessageBox.Show("Alt + W is already used by another application.","JoySpark");source.Dispose();return;}
    Manager.Log("Ready: Alt+W");
    tray=new Forms.NotifyIcon{Icon=System.Drawing.Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location),Text="JoySpark (Alt+W)",Visible=true};
    var menu=new Forms.ContextMenuStrip();menu.Items.Add("Choose wallpaper",null,(s,e)=>app.Dispatcher.BeginInvoke(new Action(Toggle)));menu.Items.Add("Restore previous wallpaper",null,(s,e)=>app.Dispatcher.BeginInvoke(new Action(Manager.Restore)));menu.Items.Add("Exit JoySpark",null,(s,e)=>app.Dispatcher.BeginInvoke(new Action(Exit)));tray.ContextMenuStrip=menu;tray.DoubleClick+=(s,e)=>app.Dispatcher.BeginInvoke(new Action(Toggle));app.Run();
   }catch(Exception e){Manager.Log("Fatal "+e.ToString());}
  }
  static IntPtr Hook(IntPtr hwnd,int msg,IntPtr w,IntPtr l,ref bool handled){if(msg==0x0312&&w.ToInt32()==4201){handled=true;app.Dispatcher.BeginInvoke(new Action(Toggle));}return IntPtr.Zero;}
  static void Toggle(){if(window!=null){window.Cancel();return;}window=new Selector(()=>window=null);window.Show();}
  static void Exit(){if(window!=null)window.Cancel();Native.UnregisterHotKey(source.Handle,4201);source.Dispose();tray.Visible=false;tray.Dispose();try{Manager.StopMotor();}catch{}Manager.Log("Stopped");app.Shutdown();}
 }
}







