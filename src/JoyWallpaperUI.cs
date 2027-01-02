using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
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
  public string Path,Name,Thumb,PreviewPath;public bool Motion,Project,ImageSettled;public long VisualSlot;public int VisualGroup,VisualIndex;public Border Card;public Grid Content;public ScaleTransform Scale;public TranslateTransform Translate;public BitmapSource Bitmap;
 }
 static class Manager {
  public static string Root=AppDomain.CurrentDomain.BaseDirectory, ActiveFile=Path.Combine(Root,"selected.txt"), OriginalFile=Path.Combine(Root,"original-wallpaper.txt"), MotorFile=Path.Combine(Root,"lively-path.txt"), OwnerFile=Path.Combine(Root,"live-owned.txt");
  public static List<Entry>[] Groups=new[]{new List<Entry>(),new List<Entry>()};public static string LogPath=Path.Combine(Root,"status.log");
  public static void Log(string msg){try{File.AppendAllText(LogPath,DateTime.Now.ToString("s")+" "+msg+Environment.NewLine);}catch{}}
  public static BitmapSource LoadImage(string p,int width){var b=new BitmapImage();b.BeginInit();b.CacheOption=BitmapCacheOption.OnLoad;b.DecodePixelWidth=width;b.UriSource=new Uri(p,UriKind.Absolute);b.EndInit();b.Freeze();return b;}
  static string Display(string p){var n=Path.GetFileNameWithoutExtension(p);n=System.Text.RegularExpressions.Regex.Replace(n,"-[0-9a-fA-F]{6}$","");n=System.Text.RegularExpressions.Regex.Replace(n,@"^\d{2}-","");return n.Replace('-',' ');}
  public static List<Entry>[] ReadCollections(){var result=new[]{new List<Entry>(),new List<Entry>()};for(int g=0;g<2;g++){var dir=Path.Combine(Root,g==0?"Static":"Motion");Directory.CreateDirectory(dir);
   foreach(var p in Directory.GetFiles(dir).OrderBy(x=>x,StringComparer.OrdinalIgnoreCase)){
    var ex=Path.GetExtension(p).ToLowerInvariant();
    if(g==0&&!(ex==".jpg"||ex==".jpeg"||ex==".png"||ex==".bmp"||ex==".webp"))continue;
    if(g==1&&!LivelyProjects.MotionExtension(ex))continue;
    string thumb=g==0?p:Path.Combine(Root,"Thumbs",Path.GetFileNameWithoutExtension(p)+".jpg");
    
    result[g].Add(new Entry{Path=p,Name=Display(p),Motion=g==1,Thumb=thumb});
   }
  }
   string projects=Path.Combine(Root,"Projects");Directory.CreateDirectory(projects);
   foreach(var dir in Directory.GetDirectories(projects).OrderBy(x=>x,StringComparer.OrdinalIgnoreCase)){try{result[1].Add(LivelyProjects.ReadProject(dir));}catch(Exception e){Log("Skipped project: "+e.Message);}}
   return result;
  }
  public static void Load(){Groups=ReadCollections();}
  public static string Selected(){try{return File.ReadAllText(ActiveFile).Trim();}catch{return Native.CurrentWallpaper();}}
  static string PlayerPath(){return Path.Combine(Root,"Independent","JoyWallpaperPlayer.exe");}
  static Process[] Players(){return InstallationLifecycle.Owned(Root,"player");}
  static bool HasPlayer(){var players=Players();try{return players.Length>0;}finally{foreach(var p in players)p.Dispose();}}
  static bool IsReadyPlayer(string path){
   var players=Players();try{
    if(players.Length!=1)return false;
    var lines=File.ReadAllLines(Path.Combine(Root,"independent-state.txt"));
    return !players[0].HasExited&&lines.Length>=3&&lines[0].StartsWith("READY ",StringComparison.Ordinal)&&SamePath(lines[1],path)&&lines[2].Trim()==players[0].Id.ToString();
   }catch{return false;}finally{foreach(var p in players)p.Dispose();}
  }
  public static bool StopMotor(){
   string error;if(!InstallationLifecycle.StopPlayer(Root,8000,out error)){Log("Player stop: "+error);return false;}
   try{if(File.Exists(OwnerFile))File.Delete(OwnerFile);}catch{}Log("Independent player closed");return true;
  }
  static bool StartIndependent(string path,out string error){
   error=null;if(!File.Exists(PlayerPath())){error="JoyWallpaper player not installed.";return false;}
   if(InstallationLifecycle.SetupInProgress(Root)){error="JoySpark is updating.";return false;}
   if(IsReadyPlayer(path)){File.WriteAllText(OwnerFile,"1");Log("Reusing selected live player");return true;}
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
  }  public static bool Apply(Entry entry,out string error){error=null;if(InstallationLifecycle.SetupInProgress(Root)){error="JoySpark is updating.";return false;}if(!(entry.Project?Directory.Exists(entry.Path):File.Exists(entry.Path))){error="File not found.";return false;}
   if(entry.Motion){
    if(!StartIndependent(entry.Path,out error)){
     // If startup failed after the previous live player stopped, restore the last selection where possible.
     string previous=Selected();if(!SamePath(previous,entry.Path)&&!HasPlayer()){try{var restored=ReadCollections()[1].FirstOrDefault(x=>SamePath(x.Path,previous));if(restored!=null){string restoreError;if(!StartIndependent(restored.Path,out restoreError))Log("Previous live restore: "+restoreError);}}catch(Exception ex){Log("Previous live restore: "+ex.Message);}}
     return false;
    }   }else{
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
    if(previous!=null&&!HasPlayer()&&SlideshowSettings.SameFile(Selected(),current)){string restoreError;if(!Apply(previous,out restoreError))Log("Slideshow could not resume previous live wallpaper: "+restoreError);}
    return false;
   }catch(Exception e){Log("Slideshow: "+e.Message);return false;}
  }
  public static void Restore(){
   if(InstallationLifecycle.SetupInProgress(Root))return;
   string original="";try{original=File.ReadAllText(OriginalFile).Trim();}catch{}
   string fallback=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"Web","Wallpaper","Windows","img0.jpg");
   string chosen=new[]{original,fallback}.FirstOrDefault(p=>!String.IsNullOrWhiteSpace(p)&&File.Exists(p));
   if(chosen==null){MessageBox.Show("No previous static wallpaper was found. Choose a static wallpaper to stop live playback.","JoySpark");return;}
   string error;if(!Apply(new Entry{Path=chosen,Name="Windows"},out error))MessageBox.Show(error,"JoySpark");else Log("Original wallpaper restored; live playback stopped");
  }
  public static void ResumeSelected(){
   try{
    if(HasPlayer())return;string current=Selected();Load();
    var entry=Groups[1].FirstOrDefault(x=>SamePath(x.Path,current));
    if(entry==null||!SamePath(Selected(),current)||HasPlayer())return;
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
   string ext=Path.GetExtension(file).ToLowerInvariant();if(ext==".zip"){entry=LivelyProjects.ImportZip(file,Root);group=1;return true;}bool video=LivelyProjects.MotionExtension(ext);
   bool image=ext==".jpg"||ext==".jpeg"||ext==".png"||ext==".bmp"||ext==".webp";if(!video&&!image)throw new IOException("Unsupported file.");
   var info=new FileInfo(file);if(info.Length<=0)throw new IOException("The file is empty.");long maxMb=video?512L:25L;if(info.Length>maxMb*1024*1024)throw new IOException("File size limit exceeded (maximum "+maxMb+" MB).");
   group=video?1:0;string safe=String.Concat(Path.GetFileNameWithoutExtension(file).Take(70));string dst=Path.Combine(Root,video?"Motion":"Static",safe+"-"+Guid.NewGuid().ToString("N").Substring(0,6)+(video?ext:".jpg"));
   if(video)File.Copy(file,dst,false);else{
    var bitmap=LoadImage(file,1920);var enc=new JpegBitmapEncoder{QualityLevel=90};enc.Frames.Add(BitmapFrame.Create(bitmap));using(var stream=File.Create(dst))enc.Save(stream);
   }
   entry=new Entry{Path=dst,Name=Display(dst),Motion=video,Thumb=video?Path.Combine(Root,"Thumbs",Path.GetFileNameWithoutExtension(dst)+".jpg"):dst};return true;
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
  internal const int BrowseMs=125, CategoryMs=190;
  internal const double CardSpacing=.805, SideScale=.72;
  internal static double ScaleAt(double distance){return CenterScale-(CenterScale-SideScale)*Math.Min(1,Math.Abs(distance));}
  internal static int IndexAt(long slot,int count){if(count<=0)return 0;long mod=slot%count;return (int)(mod<0?mod+count:mod);}
  // A continuous separated track: adjacent half-widths total at most .79 W. The .805 W pitch always leaves a positive gap.
  internal const double CenterScale=.86;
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
    &&Math.Abs(Gutter(1366)-95.62)<.01&&CardSpacing>(CenterScale+SideScale)/2&&ArrowSize(640)<=Gutter(640)&&ArrowSize(800)<=Gutter(800)&&ArrowSize(1920)<=Gutter(1920)&&ArrowSize(1366)==36;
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
   category=ToolbarButton(MakeButton("\u2191 Live"));category.VerticalAlignment=VerticalAlignment.Top;category.HorizontalAlignment=HorizontalAlignment.Center;category.Margin=new Thickness(0,12,0,0);category.ToolTip="Switch between static and live wallpapers";category.Click+=(s,e)=>Switch(1-group);ui.Children.Add(category);
   add=ToolbarButton(StyledButton("+ Add","#facc15","#142031","#facc15",false));add.VerticalAlignment=VerticalAlignment.Top;add.HorizontalAlignment=HorizontalAlignment.Right;add.Margin=new Thickness(0,12,16,0);add.ToolTip="Add wallpaper";add.Click+=(s,e)=>Import();ui.Children.Add(add);
   var toolbarLeft=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(16,12,0,0)};ui.Children.Add(toolbarLeft);
   manage=ToolbarButton(MakeButton("\u2630 Manage"));manage.ToolTip="Library and archive";manage.Click+=(s,e)=>Manage();toolbarLeft.Children.Add(manage);
   slideshowToggle=ToolbarButton(MakeButton("Slideshow"));slideshowToggle.Margin=new Thickness(7,0,0,0);slideshowToggle.ToolTip="Automatic wallpaper rotation";toolbarLeft.Children.Add(slideshowToggle);CreateSlideshowPanel();
   info=ToolbarButton(MakeButton("\u24d8"));info.Width=26;info.Padding=new Thickness(0);info.FontSize=14;info.Margin=new Thickness(7,0,0,0);info.ToolTip="JoySpark controls";System.Windows.Automation.AutomationProperties.SetName(info,"Controls");toolbarLeft.Children.Add(info);
   helpPanel=new Border{Background=BrushOf("#f0162334"),BorderBrush=BrushOf("#7388a1"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(14),Padding=new Thickness(16,13,16,13),Width=322,HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(16,50,0,0),Visibility=Visibility.Collapsed};
   var hints=new StackPanel();hints.Children.Add(MenuText("CONTROLS",12,"#facc15",true));foreach(string line in new[]{"Alt + W (default)     Change in tray menu","\u2190 / A   \u2192 / D     Browse wallpapers","\u2191 / W   \u2193 / S     Switch static / live","Mouse     Hover over card sides for arrows","Enter     Apply selected wallpaper","Esc     Cancel","Delete     Remove selected copy"}){var hint=MenuText(line,13,"#e4edf8");hint.Margin=new Thickness(0,8,0,0);hints.Children.Add(hint);}helpPanel.Child=hints;Panel.SetZIndex(helpPanel,100);ui.Children.Add(helpPanel);
   info.Click+=(s,e)=>{slideshowPanel.Visibility=Visibility.Collapsed;helpPanel.Visibility=helpPanel.Visibility==Visibility.Visible?Visibility.Collapsed:Visibility.Visible;};
   slideshowToggle.Click+=(s,e)=>{helpPanel.Visibility=Visibility.Collapsed;refreshSlideshow();slideshowPanel.Visibility=slideshowPanel.Visibility==Visibility.Visible?Visibility.Collapsed:Visibility.Visible;};

   PreviewKeyDown+=OnKey;PreviewKeyUp+=OnKeyUp;Closing+=(s,e)=>{if(applying||importing){e.Cancel=true;return;}if(!closing){e.Cancel=true;Cancel();}};Deactivated+=(s,e)=>{if(!importing&&!closing&&!applying)Cancel();};Closed+=(s,e)=>{InterruptNavigation(false);StopPreview();lock(imageLock){loadClosed=true;imageJobs.Clear();}bitmapCache.Clear();bitmapLru.Clear();foreach(var ent in realized.ToArray())ReleaseCard(ent);closed();};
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
     try{if(task.Item1.Motion&&!task.Item1.Project&&!File.Exists(task.Item1.Thumb))VideoThumb.TryCreate(task.Item1.Path,task.Item1.Thumb);if(File.Exists(task.Item1.Thumb)){var bitmap=Manager.LoadImage(task.Item1.Thumb,220);Dispatcher.BeginInvoke(new Action(delegate{if(!closing&&editing)task.Item2.Source=bitmap;}),DispatcherPriority.Background);}}catch{}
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
      queueThumb(entry,art);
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
  public bool CarouselStressCheck(){
   manualNavigationClock=true;previewSuppressed=true;StopPreview();
   var watch=Stopwatch.StartNew();int totalSteps=0,totalFrames=0,verticalFrames=0;
   int width=Math.Max(1,(int)W),height=Math.Max(1,(int)H);
   ui.Measure(new Size(width,height));ui.Arrange(new Rect(0,0,width,height));ui.UpdateLayout();
   var raster=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
   Action preload=delegate{
    foreach(var item in Manager.Groups[group])if(!String.IsNullOrEmpty(item.Thumb)&&File.Exists(item.Thumb)){var picture=Manager.LoadImage(item.Thumb,item.Motion?480:(int)Math.Min(W,1240));CacheBitmap(item.Thumb,picture);}
    EnsureNearby();foreach(var visual in slots.Values){BitmapSource cached;if(bitmapCache.TryGetValue(visual.Thumb,out cached))SetCardBitmap(visual,cached);}
   };
   Func<bool> unique=delegate{return realized.Select(card=>card.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count()==realized.Count;};
   // Synthetic wallpapers have a unique central stripe and a contrasting
   // border. Inspect the actual raster, not only card indices/transforms.
   var patterns=new Dictionary<string,BitmapSource>();
   var colors=new Dictionary<string,int>();var intervals=new List<long>();var row=new byte[width*4];int patternFrames=0;
   for(int id=0;id<25;id++){
    int red=44+(id%5)*42,green=60+(id/5)*36,blue=180;int key=(red<<16)|(green<<8)|blue;
    var data=new byte[64*64*4];for(int y=0;y<64;y++)for(int x=0;x<64;x++){
     int off=(y*64+x)*4;bool stripe=y>=12&&y<52;data[off]=(byte)(stripe?blue:24);data[off+1]=(byte)(stripe?green:28);data[off+2]=(byte)(stripe?red:36);data[off+3]=255;
    }
    string name="fixture-"+id;var art=BitmapSource.Create(64,64,96,96,PixelFormats.Bgra32,null,data,64*4);art.Freeze();patterns.Add(name,art);colors.Add(name,key);
   }
   Action showPatterns=delegate{foreach(var card in realized){BitmapSource art;if(card.Bitmap==null&&patterns.TryGetValue(card.Path,out art))SetCardBitmap(card,art);}};
   Func<bool> rasterize=delegate{
    showPatterns();ui.UpdateLayout();raster.Clear();raster.Render(ui);
    int y=Math.Min(height-1,(int)(H*.527));raster.CopyPixels(new Int32Rect(0,y,width,1),row,width*4,0);
    if(!unique())return false;
    foreach(var hidden in realized.Where(c=>c.VisualGroup==group&&c.Card.Visibility==Visibility.Hidden)){
     double distance=hidden.VisualSlot-visualPosition;if(Math.Abs(distance*SelectorNavigation.CardSpacing*W)-W*SelectorNavigation.ScaleAt(distance)*.5<W*.5)return false;
    }
    var ordered=realized.Where(c=>c.VisualGroup==group&&c.Card.Visibility==Visibility.Visible).OrderBy(c=>c.Translate.X).ToArray();
    double edge=Double.NegativeInfinity;
    var visible=new Dictionary<int,Tuple<double,double>>();
    foreach(var card in ordered){
     double left=W*.5+card.Translate.X-W*card.Scale.ScaleX*.5,right=left+W*card.Scale.ScaleX;
     if(left<edge+W*.012)return false;edge=right;
     int key;if(colors.TryGetValue(card.Path,out key)&&right>0&&left<width)visible.Add(key,Tuple.Create(Math.Max(0,left),Math.Min(width,right)));
    }
    if(visible.Count==0)return false;
    var runs=new Dictionary<int,int>();var lengths=new Dictionary<int,int>();int previous=-1;
    for(int x=0;x<width;x++){
     int off=x*4,key=(row[off+2]<<16)|(row[off+1]<<8)|row[off];
     if(row[off+3]!=255||!colors.ContainsValue(key)){previous=-1;continue;}
     if(!visible.ContainsKey(key))return false;
     if(key!=previous){int count;runs.TryGetValue(key,out count);runs[key]=count+1;}
     int pixels;lengths.TryGetValue(key,out pixels);lengths[key]=pixels+1;previous=key;
    }
    foreach(var pair in visible){
     double expected=pair.Value.Item2-pair.Value.Item1;int got;lengths.TryGetValue(pair.Key,out got);
     int count;runs.TryGetValue(pair.Key,out count);
     if(expected>5&&(Math.Abs(got-expected)>5||count!=1))return false;
    }
    patternFrames++;return true;
   };
   Func<int,bool> vertical=delegate(int wanted){
    Switch(wanted);if(!verticalActive)return group==wanted;
    bool good=true,sawBoth=false,sawProgress=false;int frames=0;long prev=watch.ElapsedMilliseconds,begin=prev;
    var frame=new DispatcherFrame();var timer=new DispatcherTimer(DispatcherPriority.Render){Interval=TimeSpan.FromMilliseconds(15)};
    timer.Tick+=(s,e)=>{
     try{long now=watch.ElapsedMilliseconds;AdvanceNavigationFrame(Math.Max(1,now-prev));prev=now;frames++;
      ui.UpdateLayout();raster.Clear();raster.Render(ui);if(!unique())good=false;
      if(verticalActive&&verticalOutgoing.Count>0&&slots.Count>0){
       sawBoth=true;
       if(verticalProgress>0&&verticalProgress<1&&slots.Values.All(v=>Math.Abs(v.Translate.Y-H*.027)>.01)&&verticalOutgoing.All(v=>Math.Abs(v.Translate.Y-H*.027)>.01))sawProgress=true;
      }
      if(!Navigating||!good||now-begin>5000){timer.Stop();frame.Continue=false;}
     }catch(Exception ex){Manager.Log("Vertical carousel error: "+ex);good=false;timer.Stop();frame.Continue=false;}
    };
    timer.Start();Dispatcher.PushFrame(frame);timer.Stop();verticalFrames+=frames;
    return good&&sawBoth&&sawProgress&&frames>=4&&group==wanted&&!verticalActive&&verticalOutgoing.Count==0&&realized.All(v=>v.VisualGroup==group);
   };
   Func<int,int,bool> run=delegate(int count,int direction){
    int expected=selected,presented=0,frameCount=0;bool good=true;long prev=watch.ElapsedMilliseconds;
    var frame=new DispatcherFrame();var timer=new DispatcherTimer(DispatcherPriority.Render){Interval=TimeSpan.FromMilliseconds(15)};
    long begin=watch.ElapsedMilliseconds;int oldSteps=completedSteps;
    timer.Tick+=(s,e)=>{
     try{
      long now=watch.ElapsedMilliseconds;intervals.Add(Math.Max(1,now-prev));showPatterns();AdvanceNavigationFrame(Math.Max(1,now-prev));prev=now;frameCount++;
      if(!rasterize()||realized.Count>Math.Min(Count(),6))good=false;
      foreach(var card in realized){if(card.Card.Opacity<.999||card.Scale.ScaleX<SelectorNavigation.SideScale-.001||card.Scale.ScaleX>SelectorNavigation.CenterScale+.001)good=false;}
      if(selected!=expected){expected=SelectorNavigation.Wrap(expected,Count(),direction);presented++;if(selected!=expected)good=false;
       Entry shown;if(!slots.TryGetValue(presentedSlot,out shown)||shown.Bitmap==null||Math.Abs(shown.Translate.X)>SelectorNavigation.CardSpacing*W*.51)good=false;
      }
      if(!Navigating||!good||now-begin>12000){timer.Stop();frame.Continue=false;}
     }catch(Exception ex){Manager.Log("Rendered carousel error: "+ex);good=false;timer.Stop();frame.Continue=false;}
    };
    timer.Start();Dispatcher.PushFrame(frame);timer.Stop();totalFrames+=frameCount;totalSteps+=completedSteps-oldSteps;
    return good&&presented==count&&completedSteps-oldSteps==count&&frameCount>=count*4;
   };
   Position(true,0);preload();
   if(group!=0&&!vertical(0))return false;preload();
   if(!vertical(1))return false;preload();if(!vertical(0))return false;
   var original=Manager.Groups[0];
   var fixture=patterns.Keys.Select(path=>new Entry{Path=path,Name=path}).ToList();
   FadeNavigation(previousNav,false,0);FadeNavigation(nextNav,false,0);
   foreach(int n in new[]{1,2,3,5,25}){
    Manager.Groups[0]=fixture.Take(n).ToList();selected=0;ResetSlots();Position(true,0);showPatterns();if(!unique()||!rasterize())return false;
    if(n==1){Move(1);if(Navigating||selected!=0||realized.Count!=1)return false;continue;}
    int first=selected;for(int i=0;i<5;i++)Move(1);if(selected!=first||!run(5,1))return false;
    for(int i=0;i<7;i++)Move(-1);if(!run(7,-1))return false;
    for(int i=0;i<40;i++)Move(-1,true);if(!run(1,-1))return false;
    for(int i=0;i<40;i++)Move(1,true);Move(-1);if(!run(1,-1))return false;
    Move(1);Move(1);AdvanceNavigationFrame(20);AdvanceNavigationFrame(45);AdvanceNavigationFrame(45);
    int visible=selected;long position=presentedSlot;InterruptNavigation(false);
    if(selected!=visible||centerSlot!=position||Navigating)return false;Position(true,0);
   }
   Manager.Groups[0]=original;selected=0;ResetSlots();Position(true,0);
   intervals.Sort();Manager.Log("PASS rendered unique carousel: "+totalSteps+" horizontal steps, "+totalFrames+" horizontal rasterized frames, "+patternFrames+" validated stripe frames, "+verticalFrames+" vertical frames, 1/2/3/5/25-item wrap/hold/reversal/centered Enter; elapsed "+watch.ElapsedMilliseconds+" ms; offscreen raster tick median "+intervals[intervals.Count/2]+" ms, p95 "+intervals[(int)((intervals.Count-1)*.95)]+" ms (not monitor FPS)");StopPreview();
   return true;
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
  Button ToolbarButton(Button b){b.MinHeight=26;b.Height=26;b.FontSize=10.5;b.Padding=new Thickness(8,2,8,2);b.Opacity=.79;return b;}
  Button CompactButton(Button b){b.MinHeight=29;b.Height=29;b.FontSize=11;b.Padding=new Thickness(9,3,9,3);return b;}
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
  readonly LinkedList<Entry> imageJobs=new LinkedList<Entry>();readonly HashSet<string> imageInFlight=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
  readonly object imageLock=new object();HashSet<string> wantedPaths=new HashSet<string>(StringComparer.OrdinalIgnoreCase);bool imageWorker,loadClosed;
  int renderedGroup=-1;
  bool renderedOverview;
  readonly Dictionary<long,Entry> slots=new Dictionary<long,Entry>();
  int slotGroup=-1,slotCount=-1;long centerSlot,presentedSlot;double visualPosition;
  // Explicit key presses accumulate a signed travel target (constant memory), while auto-repeat retains only one pending step.
  int pendingTaps,pendingRepeat,stepDirection;double stepProgress,waitForPosterMs,stepDuration;bool navigationHook,manualNavigationClock,previewSuppressed;
  TimeSpan lastRenderTime;int completedSteps,renderedFrames;
  bool verticalActive;double verticalProgress;int verticalDirection,verticalFromGroup,verticalFromSelected,pendingCategory=-1;long verticalFromSlot;
  readonly List<Entry> verticalOutgoing=new List<Entry>();
  bool Navigating{get{return verticalActive||stepDirection!=0||pendingTaps!=0||pendingRepeat!=0||navigationHook;}}
  Button info;Border helpPanel;
  void CacheBitmap(string p,BitmapSource img){
   bitmapCache[p]=img;bitmapLru.Remove(p);bitmapLru.AddFirst(p);
   while(bitmapLru.Count>10){string tail=bitmapLru.Last.Value;bitmapLru.RemoveLast();bitmapCache.Remove(tail);}
  }
  void SetCardBitmap(Entry e,BitmapSource img){
   if(e.Content==null)return;e.Bitmap=img;e.ImageSettled=true;
   if(e.Content.Children.Count>0&&e.Content.Children[0] is Image){((Image)e.Content.Children[0]).Source=img;return;}
   if(e.Content.Children.Count>0&&e.Content.Children[0] is TextBlock)e.Content.Children.RemoveAt(0);
   e.Content.Children.Insert(0,new Image{Source=img,Stretch=Stretch.UniformToFill});
  }
  void QueueCardImage(Entry e,bool priority){
   if(e.Content==null||e.ImageSettled||e.Bitmap!=null)return;
   if(String.IsNullOrEmpty(e.Thumb)){e.ImageSettled=true;return;}
   BitmapSource cached;if(bitmapCache.TryGetValue(e.Thumb,out cached)){CacheBitmap(e.Thumb,cached);SetCardBitmap(e,cached);return;}
   lock(imageLock){
    if(loadClosed||imageInFlight.Contains(e.Thumb))return;var prior=imageJobs.First;while(prior!=null&&!String.Equals(prior.Value.Thumb,e.Thumb,StringComparison.OrdinalIgnoreCase))prior=prior.Next;
    if(prior!=null){if(priority){imageJobs.Remove(prior);imageJobs.AddFirst(e);}return;}
    if(priority)imageJobs.AddFirst(e);else imageJobs.AddLast(e);
    if(imageWorker)return;imageWorker=true;
   }
   var th=new Thread(delegate(){while(true){
    Entry job;bool wanted;lock(imageLock){if(loadClosed||imageJobs.Count==0){imageWorker=false;return;}job=imageJobs.First.Value;imageJobs.RemoveFirst();wanted=wantedPaths.Contains(job.Path);if(wanted)imageInFlight.Add(job.Thumb);}
    if(!wanted)continue;
    BitmapSource img=null;
    try{if(!File.Exists(job.Thumb)&&job.Motion&&!job.Project)VideoThumb.TryCreate(job.Path,job.Thumb);if(File.Exists(job.Thumb))img=Manager.LoadImage(job.Thumb,job.Motion?480:(int)Math.Min(W,1240));}catch{}
    BitmapSource finished=img;
    try{Dispatcher.BeginInvoke(new Action(delegate(){
     lock(imageLock){imageInFlight.Remove(job.Thumb);}if(closing||loadClosed)return;if(finished!=null)CacheBitmap(job.Thumb,finished);
     foreach(var shown in realized.Where(v=>String.Equals(v.Thumb,job.Thumb,StringComparison.OrdinalIgnoreCase)).ToArray()){
      if(finished!=null)SetCardBitmap(shown,finished);else shown.ImageSettled=true;
     }
    }),DispatcherPriority.Background);}catch{lock(imageLock){imageInFlight.Remove(job.Thumb);}}
   }});
   th.IsBackground=true;th.SetApartmentState(ApartmentState.STA);th.Start();
  }
  void ReleaseCard(Entry e){
   if(e.Card!=null)field.Children.Remove(e.Card);realized.Remove(e);Entry old;if(slots.TryGetValue(e.VisualSlot,out old)&&Object.ReferenceEquals(old,e))slots.Remove(e.VisualSlot);
   e.Card=null;e.Content=null;e.Scale=null;e.Translate=null;e.Bitmap=null;
  }
  int Count(){return Manager.Groups[group].Count;}
  Entry CenterVisual(){Entry e;return slots.TryGetValue(centerSlot,out e)?e:null;}
  void ResetSlots(){
   foreach(var e in realized.ToArray())ReleaseCard(e);slots.Clear();centerSlot=presentedSlot=selected;visualPosition=centerSlot;slotGroup=group;slotCount=Count();
  }
  void EnsureSlots(long center,int direction){
   int count=Count();var current=realized.Where(v=>v.VisualGroup==group).ToArray();
   if(count==0){foreach(var e in current)ReleaseCard(e);return;}
   // Each asset owns exactly one card. Choose its closest unwrapped slot.
   // On a three/four/five item wrap, the recycled card switches slots ONLY
   // when both positions are beyond the visible viewport.
   var desired=new List<long>();var used=new HashSet<int>();
   Action<long> add=slot=>{if(used.Add(SelectorNavigation.IndexAt(slot,count)))desired.Add(slot);};
   add(center);if(direction!=0)add(center+direction);
   if(count==2&&direction==0){
    var former=current.FirstOrDefault(v=>v.VisualSlot!=center);
    int side=former==null?1:Math.Sign(former.VisualSlot-center);add(center+(side==0?1:side));
   }else if(count>1){
    var candidates=Enumerable.Range(-3,7).Select(x=>center+x).OrderBy(x=>Math.Abs(x-visualPosition))
     .ThenBy(x=>direction<0?x:-x);
    int limit=Math.Min(count,direction==0?5:6);
    foreach(var candidate in candidates){if(desired.Count>=limit)break;add(candidate);}
   }
   foreach(var visual in current)if(!used.Contains(visual.VisualIndex))ReleaseCard(visual);
   var byIndex=realized.Where(v=>v.VisualGroup==group).ToDictionary(v=>v.VisualIndex,v=>v);
   slots.Clear();
   foreach(long slot in desired){
    int index=SelectorNavigation.IndexAt(slot,count);Entry visual;
    if(!byIndex.TryGetValue(index,out visual)){
     var item=Manager.Groups[group][index];
     visual=new Entry{Path=item.Path,Name=item.Name,Thumb=item.Thumb,PreviewPath=item.PreviewPath,Motion=item.Motion,Project=item.Project,VisualSlot=slot,VisualGroup=group,VisualIndex=index};
     CreateCard(visual);
     visual.Translate.Y=H*.027+(verticalActive?verticalDirection*(1-VerticalEase(verticalProgress))*H:0);
     visual.Translate.X=(slot-visualPosition)*SelectorNavigation.CardSpacing*W;
     visual.Scale.ScaleX=visual.Scale.ScaleY=SelectorNavigation.ScaleAt(slot-visualPosition);
    }else if(visual.VisualSlot!=slot){
     // Same asset, same visual and bitmap; retarget only outside the visible
     // region. With two assets the visible side is chosen for the identical
     // previous/next destination, so even this short collection never jumps.
     visual.VisualSlot=slot;visual.Translate.X=(slot-visualPosition)*SelectorNavigation.CardSpacing*W;
     visual.Scale.ScaleX=visual.Scale.ScaleY=SelectorNavigation.ScaleAt(slot-visualPosition);
    }
    slots.Add(slot,visual);
   }
   lock(imageLock){wantedPaths=new HashSet<string>(realized.Select(v=>v.Path),StringComparer.OrdinalIgnoreCase);}
   Entry focus;if(slots.TryGetValue(center+direction,out focus))QueueCardImage(focus,true);
   foreach(var visual in slots.Values.OrderBy(v=>Math.Abs(v.VisualSlot-center)))QueueCardImage(visual,false);
  }
  void EnsureNearby(){
   if(slotGroup!=group||slotCount!=Count()||SelectorNavigation.IndexAt(centerSlot,Count())!=selected)ResetSlots();
   EnsureSlots(centerSlot,0);
  }
  void TrimNearby(){if(!Navigating)EnsureSlots(centerSlot,0);}
  void CreateCard(Entry e){
   if(e.Card!=null)return;var border=new Border{Width=W,Height=H,Background=BrushOf("#15263c"),RenderTransformOrigin=new Point(.5,.5),Opacity=1,CornerRadius=new CornerRadius(16),ClipToBounds=true,Clip=overviewClip};
   RenderOptions.SetBitmapScalingMode(border,BitmapScalingMode.HighQuality);
   var grid=new Grid();border.Child=grid;e.Content=grid;var transforms=new TransformGroup();
   e.Scale=new ScaleTransform(SelectorNavigation.SideScale,SelectorNavigation.SideScale);e.Translate=new TranslateTransform();transforms.Children.Add(e.Scale);transforms.Children.Add(e.Translate);border.RenderTransform=transforms;e.Card=border;
   var placeholder=new TextBlock{Text="Loading preview",Foreground=BrushOf("#c8d9ed"),FontSize=22,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};grid.Children.Add(placeholder);
   realized.Add(e);field.Children.Add(border);
   BitmapSource cached;if(!String.IsNullOrEmpty(e.Thumb)&&bitmapCache.TryGetValue(e.Thumb,out cached)){CacheBitmap(e.Thumb,cached);SetCardBitmap(e,cached);}
   border.MouseLeftButtonUp+=(s,args)=>{if(closing||importing||applying||verticalActive||e.VisualGroup!=group)return;
    long delta=e.VisualSlot-presentedSlot;if(delta==0)Commit();else Move(delta<0?-1:1);
   };
  }
  void UpdateIndicator(){
   caption.Text=Count()>0?Manager.Groups[group][selected].Name:"No wallpapers in this category yet";
   indicator.Text=(group==1?"LIVE":"STATIC")+(Count()>0?"  •  "+(selected+1)+" / "+Count():"");
   last[group]=selected;
  }
  void RenderCarousel(double position){
   visualPosition=position;renderedFrames++;
   foreach(var visual in slots.Values){
    double distance=visual.VisualSlot-position,d=Math.Abs(distance);
    double x=distance*SelectorNavigation.CardSpacing*W,scale=SelectorNavigation.ScaleAt(distance);
    // Cards fully beyond the clipped field need no composition or hit testing.
    // Keep them realized (poster prefetched), update their pose before revealing.
    bool onScreen=Math.Abs(x)-W*scale*.5<W*.5+2;
    if(!onScreen&&visual.Card.Visibility!=Visibility.Hidden)visual.Card.Visibility=Visibility.Hidden;
    if(onScreen||visual.Card.Visibility!=Visibility.Hidden||Math.Abs(visual.Translate.X)-W*visual.Scale.ScaleX*.5<W*.5+2){
     if(Math.Abs(visual.Translate.X-x)>.01)visual.Translate.X=x;
     if(Math.Abs(visual.Scale.ScaleX-scale)>.00005)visual.Scale.ScaleX=visual.Scale.ScaleY=scale;
    }
    if(onScreen&&visual.Card.Visibility!=Visibility.Visible)visual.Card.Visibility=Visibility.Visible;
    // Horizontal track never overlaps: maintain a fixed draw order rather than repainting/reordering the visual tree every frame.
    bool clickable=onScreen&&d<=1.15;if(visual.Card.IsHitTestVisible!=clickable)visual.Card.IsHitTestVisible=clickable;
   }
   // Index follows the card nearest the actual visual center, never the input queue.
   long visible=(long)Math.Floor(position+.5);
   if(visible!=presentedSlot){presentedSlot=visible;selected=SelectorNavigation.IndexAt(visible,Count());UpdateIndicator();
    if(stepDirection!=0&&Count()>=3)EnsureSlots(centerSlot,stepDirection);
   }
  }
  void AttachNavigationClock(){
   if(navigationHook)return;navigationHook=true;lastRenderTime=TimeSpan.Zero;
   if(!manualNavigationClock)CompositionTarget.Rendering+=OnNavigationRendering;
  }
  void DetachNavigationClock(){
   if(!navigationHook)return;navigationHook=false;CompositionTarget.Rendering-=OnNavigationRendering;
  }
  void OnNavigationRendering(object sender,EventArgs args){
   var ev=args as RenderingEventArgs;if(ev==null)return;
   if(lastRenderTime==ev.RenderingTime)return;double elapsed=lastRenderTime==TimeSpan.Zero?16.67:(ev.RenderingTime-lastRenderTime).TotalMilliseconds;
   lastRenderTime=ev.RenderingTime;AdvanceNavigationFrame(elapsed);
  }
  void AdvanceNavigationFrame(double elapsed){
   if(closing||importing||applying){InterruptNavigation(false);return;}
   if(verticalActive){AdvanceVertical(elapsed);return;}
   if(stepDirection==0){
    if(pendingTaps==0&&pendingRepeat==0){DetachNavigationClock();TrimNearby();if(!previewSuppressed)SchedulePreview(100);return;}
    bool repeating=pendingTaps==0;
    if(pendingTaps!=0){stepDirection=Math.Sign(pendingTaps);pendingTaps-=stepDirection;}else{stepDirection=pendingRepeat;pendingRepeat=0;}
    // With only two wallpapers left/right resolve to the same asset.
    // Move toward the currently visible unique neighbor instead of cloning or teleporting it.
    if(Count()==2){var neighbor=slots.Values.FirstOrDefault(v=>v.VisualSlot!=centerSlot);if(neighbor!=null)stepDirection=Math.Sign(neighbor.VisualSlot-centerSlot);}
    stepProgress=0;waitForPosterMs=0;
    stepDuration=(repeating||pendingTaps!=0||pendingRepeat!=0)?96:126;
    EnsureSlots(centerSlot,stepDirection);
   }
   Entry target;
   if(stepProgress==0&&slots.TryGetValue(centerSlot+stepDirection,out target)&&!target.ImageSettled&&target.Bitmap==null&&waitForPosterMs<550){
    // Never skip a card just because disk/codec work hasn't completed yet.
    waitForPosterMs+=Math.Max(0,Math.Min(80,elapsed));return;
   }
   // Use one render clock with a bounded distance per callback. Normal 60 Hz
   // advances continuously; a slow/blocked dispatcher cannot teleport a card.
   stepProgress=Math.Min(1,stepProgress+Math.Max(.001,Math.Min(.19,elapsed/stepDuration)));
   double p=stepProgress;
   // Gentle easing without the old hard ease-in/out hesitation. Long bursts
   // remain linear across boundaries, preserving input speed.
   if(stepDuration>110)p=p*.70+.30*p*p*(3-2*p);
   RenderCarousel(centerSlot+stepDirection*p);
   if(stepProgress>=1){centerSlot+=stepDirection;presentedSlot=centerSlot;selected=SelectorNavigation.IndexAt(centerSlot,Count());UpdateIndicator();completedSteps++;stepDirection=0;EnsureSlots(centerSlot,0);}
  }
  static double VerticalEase(double p){return p*p*(3-2*p);}
  void AdvanceVertical(double elapsed){
   verticalProgress=Math.Min(1,verticalProgress+Math.Max(.001,Math.Min(.27,elapsed/SelectorNavigation.CategoryMs)));
   double p=VerticalEase(verticalProgress);
   foreach(var visual in verticalOutgoing)if(visual.Card!=null)visual.Translate.Y=H*.027-verticalDirection*p*H;
   foreach(var visual in slots.Values)visual.Translate.Y=H*.027+verticalDirection*(1-p)*H;
   renderedFrames++;
   if(verticalProgress>=.5){UpdateIndicator();category.Content=group==0?"↑ Live":"↓ Static";}
   if(verticalProgress>=1){CompleteVertical(true,true);int next=pendingCategory;pendingCategory=-1;if(next>=0&&next!=group){Switch(next);return;}}
  }
  void CompleteVertical(bool incoming,bool align){
   if(!verticalActive)return;
   verticalActive=false;
   if(incoming){
    foreach(var old in verticalOutgoing.ToArray())ReleaseCard(old);
   }else{
    foreach(var item in slots.Values.ToArray())ReleaseCard(item);slots.Clear();
    group=verticalFromGroup;selected=verticalFromSelected;centerSlot=presentedSlot=verticalFromSlot;visualPosition=centerSlot;
    slotGroup=group;slotCount=Count();foreach(var old in verticalOutgoing)if(old.Card!=null)slots.Add(old.VisualSlot,old);
   }
   verticalOutgoing.Clear();renderedGroup=group;
   foreach(var item in slots.Values){if(align)item.Translate.Y=H*.027;item.Card.IsHitTestVisible=Math.Abs(item.VisualSlot-centerSlot)<=1;}
   UpdateIndicator();category.Content=group==0?"↑ Live":"↓ Static";UpdateNavigationArrows(true);
  }
  void InterruptNavigation(bool align){
   bool moving=Navigating;
   if(verticalActive)CompleteVertical(verticalProgress>=.5,align);
   DetachNavigationClock();pendingCategory=-1;pendingTaps=pendingRepeat=stepDirection=0;stepProgress=0;
   if(!moving)return;
   centerSlot=presentedSlot;selected=SelectorNavigation.IndexAt(centerSlot,Count());
   if(align&&renderedOverview){RenderCarousel(centerSlot);EnsureSlots(centerSlot,0);}
  }
  void Animate(DependencyObject target,DependencyProperty dp,double goal,int ms){
   var a=target as Animatable;var e=target as UIElement;
   if(a==null&&e==null)return;
   var basis=(double)(a!=null?a.GetAnimationBaseValue(dp):e.GetAnimationBaseValue(dp));
   // Same target means the already-running transition is correct; do not restart it on key repeat.
   if(Math.Abs(basis-goal)<.0005&&(ms>0||Math.Abs((double)target.GetValue(dp)-goal)<.0005))return;
   double from=(double)target.GetValue(dp);
   if(a!=null)a.BeginAnimation(dp,null);else e.BeginAnimation(dp,null);
   target.SetValue(dp,goal);
   if(ms<=0||Math.Abs(from-goal)<.0005)return;
   var anim=new DoubleAnimation(from,goal,TimeSpan.FromMilliseconds(ms)){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop};
   if(a!=null)a.BeginAnimation(dp,anim,HandoffBehavior.SnapshotAndReplace);else e.BeginAnimation(dp,anim,HandoffBehavior.SnapshotAndReplace);
  }
  void Position(bool overview,int ms,bool holdPreview=false){
   last[group]=selected;EnsureNearby();
   foreach(var visual in slots.Values){
    double d=visual.VisualSlot-centerSlot,n=Math.Abs(d);
    double x=overview?d*SelectorNavigation.CardSpacing*W:d*.94*W,y=overview?H*.027:0;
    double scale=overview?SelectorNavigation.ScaleAt(d):(d==0?1:SelectorNavigation.SideScale);
    if(visual.Card.Visibility==Visibility.Hidden){
     // Rehydrate offscreen pose before handing control back to the existing
     // vertical or fullscreen animations; do not change those transitions.
     double distance=visual.VisualSlot-visualPosition;
     visual.Translate.X=distance*SelectorNavigation.CardSpacing*W;
     visual.Scale.ScaleX=visual.Scale.ScaleY=SelectorNavigation.ScaleAt(distance);
     visual.Card.Visibility=Visibility.Visible;
    }
    double opacity=overview||d==0?1:0;
    int z=50-(int)Math.Min(100,n*12);if(Panel.GetZIndex(visual.Card)!=z)Panel.SetZIndex(visual.Card,z);
    visual.Card.IsHitTestVisible=overview&&n<=1.15;var clip=overview?overviewClip:fullClip;if(!Object.ReferenceEquals(visual.Card.Clip,clip))visual.Card.Clip=clip;
    Animate(visual.Scale,ScaleTransform.ScaleXProperty,scale,ms);Animate(visual.Scale,ScaleTransform.ScaleYProperty,scale,ms);
    Animate(visual.Translate,TranslateTransform.XProperty,x,ms);Animate(visual.Translate,TranslateTransform.YProperty,y,ms);Animate(visual.Card,OpacityProperty,opacity,ms);
   }
   visualPosition=centerSlot;presentedSlot=centerSlot;UpdateIndicator();
   category.Content=group==0?"↑ Live":"↓ Static";
   category.Visibility=add.Visibility=manage.Visibility=info.Visibility=slideshowToggle.Visibility=overview?Visibility.Visible:Visibility.Collapsed;UpdateNavigationArrows(overview);
   indicator.Visibility=overview&&Count()>0?Visibility.Visible:Visibility.Collapsed;helpPanel.Visibility=Visibility.Collapsed;slideshowPanel.Visibility=Visibility.Collapsed;caption.Visibility=overview&&Count()==0?Visibility.Visible:Visibility.Collapsed;
   renderedGroup=group;renderedOverview=overview;
   if(overview){if(!previewSuppressed)SchedulePreview(ms);}else if(!holdPreview)StopPreview();
  }
  DispatcherTimer settleTimer;RectangleGeometry overviewClip,fullClip;
  void SchedulePreview(int duration){
   if(closing||Navigating||previewSuppressed)return;
   if(settleTimer!=null)settleTimer.Stop();
   Entry target=group==1&&Count()>0?CenterVisual():null;
   if(playing!=null&&playing!=target)StopPreview();
   if(settleTimer==null){settleTimer=new DispatcherTimer(DispatcherPriority.Background);settleTimer.Tick+=(s,e)=>{
    settleTimer.Stop();if(closing||importing||Navigating)return;TrimNearby();
    if(group==1)StartPreview();
   };}
   settleTimer.Interval=TimeSpan.FromMilliseconds(Math.Max(110,duration+45));settleTimer.Start();
  }

  void StartPreview(){if(group!=1||Count()==0||Navigating||previewSuppressed){StopPreview();return;}var e=CenterVisual();if(e==null)return;if(playing==e)return;StopPreview();playing=e;
   if(e.Project&&String.IsNullOrEmpty(e.PreviewPath)){status.Text="Web animation - press Enter to apply";return;}
   var path=e.Project?e.PreviewPath:e.Path;
   // Every preview begins with the poster visible. Native decoding supplies an actual
   // frame before a movie surface is added, so opening a codec never flashes black.
   var runner=new CardPreview(e.Content,path,(int)Math.Min(1240,W*.90),(int)Math.Min(720,H*.90),(w,h)=>{},
    err=>{if(playing==e)status.Text="Preview unavailable - press Enter to apply";});
   media=runner;runner.Start();
  }
  void StopPreview(){if(settleTimer!=null)settleTimer.Stop();if(media!=null){media.Dispose();media=null;}playing=null;}
  void Switch(int next){
   if(closing||importing||applying)return;
   if(verticalActive){pendingCategory=next==group?-1:next;return;}if(next==group)return;
   InterruptNavigation(true);StopPreview();
   if(!renderedOverview||realized.Count==0){last[group]=selected;group=next;selected=Math.Min(last[group],Math.Max(0,Count()-1));Position(true,SelectorNavigation.CategoryMs);return;}
   Position(true,0);StopPreview();last[group]=selected;verticalFromGroup=group;verticalFromSelected=selected;verticalFromSlot=centerSlot;
   verticalOutgoing.Clear();verticalOutgoing.AddRange(slots.Values);
   foreach(var outgoing in verticalOutgoing){outgoing.Card.IsHitTestVisible=false;outgoing.Card.Opacity=1;}
   slots.Clear();group=next;selected=Math.Min(last[group],Math.Max(0,Count()-1));centerSlot=presentedSlot=selected;visualPosition=centerSlot;
   slotGroup=group;slotCount=Count();verticalDirection=next==1?-1:1;verticalProgress=0;verticalActive=true;
   EnsureSlots(centerSlot,0);
   foreach(var item in slots.Values){item.Card.IsHitTestVisible=false;item.Translate.Y=H*.027+verticalDirection*H;int z=50-(int)Math.Abs(item.VisualSlot-centerSlot)*12;Panel.SetZIndex(item.Card,z);}
   status.Text="";slideshowPanel.Visibility=helpPanel.Visibility=Visibility.Collapsed;
   AttachNavigationClock();
  }
  void Move(int delta,bool repeat=false){if(closing||importing||applying||Count()<2||!renderedOverview)return;delta=Math.Sign(delta);if(delta==0)return;
   if(!Navigating){StopPreview();Position(true,0);StopPreview();status.Text="";}
   if(repeat){pendingRepeat=delta;}else{pendingRepeat=0;pendingTaps+=delta;}
   AttachNavigationClock();
  }
  void OnKeyUp(object sender,KeyEventArgs e){var action=SelectorNavigation.ForKey(e.Key);if((action==NavigationAction.Previous&&pendingRepeat<0)||(action==NavigationAction.Next&&pendingRepeat>0))pendingRepeat=0;}
  void FinishModal(){
   importing=false;ui.IsHitTestVisible=true;if(closing)return;
   Activate();Focus();InvalidateVisual();field.InvalidateVisual();
   Dispatcher.BeginInvoke(new Action(()=>{if(!closing&&!importing){InvalidateVisual();field.InvalidateVisual();SchedulePreview(150);}}),DispatcherPriority.Render);
  }
  async void Import(){if(closing||importing||applying)return;InterruptNavigation(true);importing=true;StopPreview();
   var d=new Win32.OpenFileDialog{Title="JoySpark - choose an image, video, GIF or ZIP",Filter="Wallpapers|*.jpg;*.jpeg;*.png;*.bmp;*.webp;*.mp4;*.wmv;*.m4v;*.webm;*.gif;*.mov;*.mkv;*.avi;*.mpeg;*.mpg;*.m2ts;*.ogv;*.ts;*.zip",Multiselect=true};
   try{if(d.ShowDialog(this)==true){
    ui.IsHitTestVisible=false;status.Text="Adding wallpapers…";var files=d.FileNames;
    var data=await Task.Run(()=>{var items=new List<Tuple<int,Entry>>();string error=null;foreach(string f in files){Entry e;int g;string err;if(Manager.Import(f,out g,out e,out err))items.Add(Tuple.Create(g,e));else error=err;}return Tuple.Create(items,error);});
    foreach(var item in data.Item1){group=item.Item1;Manager.Groups[group].Add(item.Item2);selected=Manager.Groups[group].Count-1;}
    Position(true,170);status.Text=data.Item1.Count+" file(s) added"+(data.Item2==null?"":" • "+data.Item2);
   }}
   catch(Exception ex){status.Text="Could not add wallpaper: "+ex.Message;}
   finally{if(refreshSlideshow!=null)refreshSlideshow();FinishModal();}
  }
  async Task RefreshAfterChange(){
   StopPreview();var current=selected>=0&&selected<Count()?Manager.Groups[group][selected].Path:null;
   var fresh=await Task.Run(()=>Manager.ReadCollections());
   foreach(var ent in realized.ToArray())ReleaseCard(ent);field.Children.Clear();renderedGroup=-1;slotGroup=-1;renderedOverview=false;
   lock(imageLock){wantedPaths.Clear();imageJobs.Clear();}
   Manager.Groups=fresh;
   for(int g=0;g<2;g++){last[g]=Math.Max(0,Math.Min(last[g],Manager.Groups[g].Count-1));}
   int restored=current==null?-1:Manager.Groups[group].FindIndex(x=>SlideshowSettings.SameFile(x.Path,current));
   selected=restored>=0?restored:Math.Max(0,Math.Min(selected,Count()-1));Position(true,0);
   if(refreshSlideshow!=null)refreshSlideshow();
  }
  async void RemoveCurrent(){
   if(closing||importing||applying||Count()==0)return;InterruptNavigation(true);Entry chosen=Manager.Groups[group][selected];
   importing=true;try{
    if(MessageBox.Show(this,chosen.Name+" will be permanently deleted from JoySpark. The original file is kept; this copy cannot be recovered. Continue?","Delete permanently",MessageBoxButton.YesNo,MessageBoxImage.Warning)==MessageBoxResult.Yes){
     StopPreview();ui.IsHitTestVisible=false;status.Text="Removing wallpaper…";
     var result=await Task.Run(()=>{string err;bool ok=Manager.DeleteEntryConfirmed(chosen,out err);return Tuple.Create(ok,err);});
     if(result.Item1){await RefreshAfterChange();status.Text="Application copy deleted.";}else status.Text=result.Item2;
    }
   }catch(Exception ex){status.Text=ex.Message;}finally{FinishModal();}
  }
  void CollectionDialog(Window owner,bool archived){
   var area=SystemParameters.WorkArea;
   var dlg=new Window{Owner=owner,Title="JoySpark | Library",Width=Math.Min(900,area.Width-38),Height=Math.Min(660,area.Height-38),WindowStartupLocation=WindowStartupLocation.CenterOwner,ResizeMode=ResizeMode.NoResize,WindowStyle=WindowStyle.None,AllowsTransparency=true,Background=Brushes.Transparent,Topmost=true,ShowInTaskbar=false,FontFamily=new FontFamily("Segoe UI")};
   var outer=new Border{Background=BrushOf("#e1101b2a"),BorderBrush=BrushOf("#3b5068"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(18),Padding=new Thickness(24)};dlg.Content=outer;
   bool dialogClosing=false,operationBusy=false;dlg.Closing+=(s,e)=>{if(operationBusy)e.Cancel=true;};Action closeAnimated=delegate{
    if(dialogClosing||operationBusy)return;dialogClosing=true;var zoom=new ScaleTransform(1,1);outer.RenderTransformOrigin=new Point(.5,.5);outer.RenderTransform=zoom;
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
   bool inArchive=archived;int kind=0;var selectedPaths=new HashSet<string>(StringComparer.OrdinalIgnoreCase);var rows=new List<Entry>();var visible=new List<Entry>();bool rendering=false;int renderGeneration=0;
   var imageCache=new Dictionary<string,BitmapSource>(StringComparer.OrdinalIgnoreCase);
   var displayedImages=new Dictionary<string,Image>(StringComparer.OrdinalIgnoreCase);
   var work=new Queue<Tuple<string,string>>();var queued=new HashSet<string>(StringComparer.OrdinalIgnoreCase);var workLock=new object();bool workRunning=false,dialogAlive=true;
   dlg.Closed+=(s,e)=>{lock(workLock){dialogAlive=false;work.Clear();}displayedImages.Clear();imageCache.Clear();};
   Action<string,string> queueImage=delegate(string path,string thumb){
    lock(workLock){if(!dialogAlive||!queued.Add(path))return;work.Enqueue(Tuple.Create(path,thumb));if(workRunning)return;workRunning=true;}
    var worker=new Thread(delegate(){while(true){
     Tuple<string,string> job;lock(workLock){if(!dialogAlive||work.Count==0){workRunning=false;return;}job=work.Dequeue();}
     BitmapSource img=null;try{if(File.Exists(job.Item2)||VideoThumb.TryCreate(job.Item1,job.Item2))img=Manager.LoadImage(job.Item2,360);}catch{}
     var decoded=img;try{dlg.Dispatcher.BeginInvoke(new Action(delegate(){if(!dialogAlive)return;lock(workLock){queued.Remove(job.Item1);}if(decoded==null)return;
      if(imageCache.Count<96)imageCache[job.Item2]=decoded;Image shown;if(displayedImages.TryGetValue(job.Item1,out shown))shown.Source=decoded;
     }),DispatcherPriority.Background);}catch{}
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
     var activePath=Manager.Selected();var nativePath=Native.CurrentWallpaper();
     selectedPaths.RemoveWhere(p=>!rows.Any(x=>String.Equals(x.Path,p,StringComparison.OrdinalIgnoreCase)));
     var term=search.Text.Trim();visible=rows.Where(x=>(kind==0||(kind==1&&!x.Motion)||(kind==2&&x.Motion))&&(term.Length==0||x.Name.IndexOf(term,StringComparison.CurrentCultureIgnoreCase)>=0)).OrderBy(x=>x.Motion).ThenBy(x=>x.Name).ToList();total.Text=visible.Count+" / "+rows.Count+" file(s)";
     list.Children.Clear();if(visible.Count==0){var empty=MenuText("No wallpapers to display.",18,"#a8bcd0",true);empty.Width=Math.Max(200,dlg.Width-80);empty.TextAlignment=TextAlignment.Center;empty.HorizontalAlignment=HorizontalAlignment.Center;empty.Margin=new Thickness(0,44,0,0);list.Children.Add(empty);}
     displayedImages.Clear();int generation=++renderGeneration;var snapshot=visible.ToArray();int first=0;
     Action batch=null;batch=delegate{
      if(!dialogAlive||generation!=renderGeneration)return;
      rendering=true;try{int end=Math.Min(first+18,snapshot.Length);for(;first<end;first++){var item=snapshot[first];
      bool active=!inArchive&&(SlideshowSettings.SameFile(item.Path,activePath)||SlideshowSettings.SameFile(item.Path,nativePath));
      var tile=new System.Windows.Controls.Primitives.ToggleButton{Tag=item,IsChecked=selectedPaths.Contains(item.Path),Template=tileTemplate,Width=tileWidth,Height=tileHeight,Margin=new Thickness(0,0,8,8),Focusable=true,Cursor=Cursors.Hand,ToolTip=item.Name+"  \u00b7  "+ItemMeta(item),Background=Brushes.Transparent,BorderThickness=new Thickness(0),Padding=new Thickness(0)};
      System.Windows.Automation.AutomationProperties.SetName(tile,item.Name+" "+(item.Motion?"live":"static"));
      var card=new Border{Background=BrushOf("#172638"),BorderBrush=BrushOf("#40546e"),BorderThickness=new Thickness(2),CornerRadius=new CornerRadius(12),Padding=new Thickness(2)};
      var content=new Grid{Clip=new RectangleGeometry(new Rect(0,0,tileWidth-8,tileHeight-8),8,8),Background=BrushOf("#192b40")};card.Child=content;tile.Content=card;
      var placeholder=new StackPanel{HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};var icon=MenuText(item.Motion?"\u25b6":"\u25a7",27,"#a6c6ef",true);icon.HorizontalAlignment=HorizontalAlignment.Center;placeholder.Children.Add(icon);var label=MenuText("Loading preview",11,"#a8bcd0");placeholder.Children.Add(label);content.Children.Add(placeholder);
      var artwork=new Image{Stretch=Stretch.UniformToFill};content.Children.Add(artwork);displayedImages[item.Path]=artwork;
      string thumb=item.Motion?(item.Project?item.Thumb:Path.Combine(Manager.Root,"Thumbs",Path.GetFileNameWithoutExtension(item.Path)+".jpg")):item.Path;
      if(!String.IsNullOrEmpty(thumb)){
       BitmapSource img;if(imageCache.TryGetValue(thumb,out img))artwork.Source=img;else if(!item.Project||File.Exists(thumb))queueImage(item.Path,thumb);else label.Text="No preview";
      }else label.Text="No preview";
      var shade=new Border{Background=new LinearGradientBrush(Color.FromArgb(0,5,10,20),Color.FromArgb(210,5,10,20),90),VerticalAlignment=VerticalAlignment.Bottom,Height=45,IsHitTestVisible=false};content.Children.Add(shade);
      var badge=MenuText(active?"\u25cf ACTIVE":item.Motion?"\u25b6 LIVE":"\u25a7 STATIC",11,active?"#a8efbf":"#edf4ff",true);badge.Margin=new Thickness(10,0,0,9);badge.VerticalAlignment=VerticalAlignment.Bottom;badge.HorizontalAlignment=HorizontalAlignment.Left;badge.IsHitTestVisible=false;content.Children.Add(badge);
      var overlay=new Border{Background=BrushOf("#26facc15"),Visibility=Visibility.Collapsed,IsHitTestVisible=false};content.Children.Add(overlay);
      var selectedBadge=new Border{Background=BrushOf("#facc15"),CornerRadius=new CornerRadius(8),Padding=new Thickness(8,5,8,5),HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(7),Visibility=Visibility.Collapsed,IsHitTestVisible=false};selectedBadge.Child=MenuText("\u2713  SELECTED",11,"#172233",true);content.Children.Add(selectedBadge);
      Action paint=delegate{bool yes=tile.IsChecked==true;card.BorderBrush=BrushOf(yes?"#facc15":tile.IsMouseOver||tile.IsKeyboardFocused?"#8ea5bf":"#40546e");overlay.Visibility=selectedBadge.Visibility=yes?Visibility.Visible:Visibility.Collapsed;};
      tile.Checked+=(s,e)=>{paint();if(rendering)return;selectedPaths.Add(item.Path);update();};
      tile.Unchecked+=(s,e)=>{paint();if(rendering)return;selectedPaths.Remove(item.Path);update();};
      tile.MouseEnter+=(s,e)=>paint();tile.MouseLeave+=(s,e)=>paint();tile.GotKeyboardFocus+=(s,e)=>paint();tile.LostKeyboardFocus+=(s,e)=>paint();paint();
      list.Children.Add(tile);
     }}finally{rendering=false;}
      update();if(first<snapshot.Length)dlg.Dispatcher.BeginInvoke(batch,DispatcherPriority.Background);
     };batch();
    }finally{rendering=false;}update();
   };
   library.Click+=(s,e)=>{if(!inArchive)return;inArchive=false;selectedPaths.Clear();kind=0;render();};archive.Click+=(s,e)=>{if(inArchive)return;inArchive=true;selectedPaths.Clear();kind=0;render();};
   for(int i=0;i<kinds.Length;i++){int k=i;kinds[i].Click+=(s,e)=>{kind=k;render();};}
   var searchDebounce=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(150)};searchDebounce.Tick+=(s,e)=>{searchDebounce.Stop();if(!operationBusy&&!dialogClosing)render();};search.TextChanged+=(s,e)=>{searchDebounce.Stop();searchDebounce.Start();};dlg.Closed+=(s,e)=>searchDebounce.Stop();
   selectAll.Click+=(s,e)=>{bool all=visible.Count>0&&visible.All(v=>selectedPaths.Contains(v.Path));if(all)selectedPaths.Clear();else foreach(var entry in visible)selectedPaths.Add(entry.Path);rendering=true;try{foreach(var tile in list.Children.OfType<System.Windows.Controls.Primitives.ToggleButton>()){var ent=tile.Tag as Entry;if(ent!=null)tile.IsChecked=selectedPaths.Contains(ent.Path);}}finally{rendering=false;}update();};
   Action<bool> perform=async delegate(bool permanent){
    if(operationBusy||dialogClosing)return;
    var chosen=rows.Where(x=>selectedPaths.Contains(x.Path)).ToList();if(chosen.Count==0)return;
    var heading=permanent?"Delete permanently":inArchive?"Restore":"Archive";
    var prompt=permanent?chosen.Count+" app copy/copies will be permanently deleted. External originals are kept; these copies cannot be recovered. Continue?":chosen.Count+(inArchive?" copy/copies will be restored. Continue?":" copy/copies will be archived. Continue?");if(!inArchive&&chosen.Any(x=>Manager.IsActive(x)))prompt+=" The active wallpaper will be replaced by a static wallpaper.";
    if(MessageBox.Show(dlg,prompt,heading,MessageBoxButton.YesNo,permanent?MessageBoxImage.Warning:MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
    operationBusy=true;panel.IsEnabled=false;notice.Text="Updating collection…";
    bool wasArchive=inArchive;
    try{
     var result=await Task.Run(()=>{int done=0;string err=null;foreach(var ent in chosen){string problem;bool ok=permanent?(wasArchive?Manager.DeleteCopy(ent,true,out problem):Manager.DeleteEntryConfirmed(ent,out problem)):(wasArchive?Manager.RestoreOne(ent,out problem):Manager.RemoveEntryConfirmed(ent,out problem));if(ok)done++;else err=problem;}
      return Tuple.Create(done,err,Manager.ReadCollections());});
     string failure=result.Item2;Manager.Groups=result.Item3;
     status.Text=result.Item1+" copy/copies "+(permanent?"permanently deleted.":wasArchive?"restored.":"archived.")+(failure==null?"":" "+failure);selectedPaths.Clear();render();notice.Text=status.Text;notice.Foreground=BrushOf(failure==null?"#9ce3c7":"#ffacb6");
    }catch(Exception ex){notice.Text=ex.Message;notice.Foreground=BrushOf("#ffacb6");}
    finally{operationBusy=false;panel.IsEnabled=true;dlg.InvalidateVisual();dlg.Activate();}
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

  async void Manage(){
   if(closing||importing||applying)return;InterruptNavigation(true);importing=true;StopPreview();
   try{CollectionDialog(this,false);ui.IsHitTestVisible=false;await RefreshAfterChange();}catch(Exception ex){status.Text=ex.Message;}finally{FinishModal();}
  }
  void OnKey(object s,KeyEventArgs e){if(applying||importing){e.Handled=true;return;}if(closing)return;if(slideshowPanel!=null&&slideshowPanel.Visibility==Visibility.Visible){if(e.Key==Key.Escape){slideshowPanel.Visibility=Visibility.Collapsed;e.Handled=true;}return;}if((Keyboard.Modifiers&(ModifierKeys.Control|ModifierKeys.Alt|ModifierKeys.Windows))==ModifierKeys.None){
    switch(SelectorNavigation.ForKey(e.Key)){
     case NavigationAction.Previous:Move(-1,e.IsRepeat);e.Handled=true;return;
     case NavigationAction.Next:Move(1,e.IsRepeat);e.Handled=true;return;
     case NavigationAction.Live:Switch(1);e.Handled=true;return;
     case NavigationAction.Static:Switch(0);e.Handled=true;return;
    }
   }
   switch(e.Key){case Key.Enter:Commit();break;case Key.Escape:Cancel();break;case Key.Delete:RemoveCurrent();break;default:return;}e.Handled=true;}
  async void Commit(){if(closing||importing||applying)return;
   InterruptNavigation(false);if(Count()==0)return;
   Entry chosen=Manager.Groups[group][selected];applying=true;ui.IsHitTestVisible=false;
   if(settleTimer!=null)settleTimer.Stop();
   bool ok=false;string error=null;
   try{
    // Leave the currently applied desktop alone while the chosen card fills the selector.
    // The selector remains the visual cover until Windows/the live engine confirms the switch.
    status.Text="";Position(false,240,true);
    await Task.Delay(255);
    if(media is CardPreview)((CardPreview)media).HoldFrame();else StopPreview();
    // Only expose a small, delayed, truthful busy indicator if the actual engine is still preparing.
    var applyingWork=Task.Run(()=>{string problem;bool resultOk=Manager.Apply(chosen,out problem);return Tuple.Create(resultOk,problem);});
    var delayed=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(700)};
    delayed.Tick+=(s,e)=>{delayed.Stop();if(applying&&!applyingWork.IsCompleted)status.Text="⋯";};delayed.Start();
    Tuple<bool,string> result;
    try{result=await applyingWork;}finally{delayed.Stop();status.Text="";}
    ok=result.Item1;error=result.Item2;
   }catch(Exception ex){error=ex.Message;Manager.Log("Apply failed: "+error);}
   finally{applying=false;ui.IsHitTestVisible=true;}
   if(!ok){StopPreview();status.Text=String.IsNullOrWhiteSpace(error)?"Wallpaper could not be applied.":error;Position(true,200);return;}
   closing=true;status.Text="";Close();
  }
  public void Cancel(){
   if(closing||applying||importing)return;InterruptNavigation(false);closing=true;if(settleTimer!=null)settleTimer.Stop();ui.IsHitTestVisible=false;
   var scale=new ScaleTransform(1,1);ui.RenderTransformOrigin=new Point(.5,.5);ui.RenderTransform=scale;
   var ease=new CubicEase{EasingMode=EasingMode.EaseOut};var fade=new DoubleAnimation(ui.Opacity,0,TimeSpan.FromMilliseconds(230)){EasingFunction=ease};
   var shrink=new DoubleAnimation(1,.965,TimeSpan.FromMilliseconds(230)){EasingFunction=ease};scale.BeginAnimation(ScaleTransform.ScaleXProperty,shrink);scale.BeginAnimation(ScaleTransform.ScaleYProperty,shrink);
   bool done=false;var fallback=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(315)};
   Action finish=delegate{if(done)return;done=true;fallback.Stop();Close();};
   Closed+=(s,e)=>{done=true;fallback.Stop();};fallback.Tick+=(s,e)=>finish();fade.Completed+=(s,e)=>finish();fallback.Start();ui.BeginAnimation(UIElement.OpacityProperty,fade);
  }
 }
 static class Program {
  static Selector window;static HwndSource source;static Forms.NotifyIcon tray;static System.Windows.Application app;static Mutex mutex;static bool standaloneExit;static DispatcherTimer standaloneExitTimer;
  [STAThread] static void Main(string[] args){
   try{
    if(InstallationLifecycle.SetupInProgress(Manager.Root))return;
    if(args.Contains("--self-test")){Manager.Load();int loaded=0;foreach(var e in Manager.Groups[0]){if(Manager.LoadImage(e.Path,320).PixelWidth>0)loaded++;}int vids=Manager.Groups[1].Count;File.WriteAllText(Path.Combine(Manager.Root,"self-test.txt"),"images="+loaded+" motion="+vids+"\n"+(loaded==Manager.Groups[0].Count?"PASS - current collection decoded":"FAIL"));return;}
    if(args.Contains("--resume-selected")){Manager.ResumeSelected();return;}
    if(args.Length>=2&&args[0]=="--auto-cycle"){Environment.ExitCode=Manager.AutoCycle(args[1])?0:2;return;}
    if(args.Contains("--navigation-check")){Environment.ExitCode=SelectorNavigation.SelfTest()?0:1;return;}
    if(args.Contains("--carousel-stress-check")){try{app=new System.Windows.Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};var demo=new Selector(()=>{});Environment.ExitCode=demo.CarouselStressCheck()?0:1;}catch(Exception e){Manager.Log("Carousel stress: "+e.ToString());Environment.ExitCode=2;}return;}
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
    var menu=new Forms.ContextMenuStrip();menu.Items.Add("Choose wallpaper",null,(s,e)=>app.Dispatcher.BeginInvoke(new Action(Toggle)));menu.Items.Add("Stop live / restore previous wallpaper",null,(s,e)=>app.Dispatcher.BeginInvoke(new Action(Manager.Restore)));menu.Items.Add("Exit JoySpark (keep wallpaper)",null,(s,e)=>app.Dispatcher.BeginInvoke(new Action(Exit)));tray.ContextMenuStrip=menu;tray.DoubleClick+=(s,e)=>app.Dispatcher.BeginInvoke(new Action(Toggle));app.Run();
   }catch(Exception e){Manager.Log("Fatal "+e.ToString());}
  }
  static IntPtr Hook(IntPtr hwnd,int msg,IntPtr w,IntPtr l,ref bool handled){if(msg==0x8002){handled=true;app.Dispatcher.BeginInvoke(new Action(Exit));}else if(msg==0x0312&&w.ToInt32()==4201){handled=true;app.Dispatcher.BeginInvoke(new Action(Toggle));}return IntPtr.Zero;}
  static void Toggle(){if(standaloneExit||InstallationLifecycle.SetupInProgress(Manager.Root))return;if(window!=null){window.Cancel();return;}window=new Selector(()=>window=null);window.Show();}
  static void Exit(){if(standaloneExit)return;standaloneExit=true;
   Action finish=delegate{if(window!=null){window.Cancel();return;}if(standaloneExitTimer!=null)standaloneExitTimer.Stop();Native.UnregisterHotKey(source.Handle,4201);source.Dispose();tray.Visible=false;tray.Dispose();Manager.Log("Selector and tray exited; active wallpaper retained");app.Shutdown();};
   standaloneExitTimer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(250)};standaloneExitTimer.Tick+=(s,e)=>finish();standaloneExitTimer.Start();finish();
  }
 }
}







