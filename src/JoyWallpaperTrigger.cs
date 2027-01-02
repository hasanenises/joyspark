using System;
using System.Diagnostics;
using System.Reflection;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using System.Text;
[assembly: AssemblyProduct("JoySpark")]
[assembly: AssemblyTitle("JoySpark")]
[assembly: AssemblyDescription("JoySpark Live Wallpaper Manager")]
[assembly: AssemblyVersion("0.2.7.0")]
[assembly: AssemblyFileVersion("0.2.7.0")]
class JoyWallpaperTrigger:ApplicationContext {
 const int WM_HOTKEY=0x312, WM_CLOSE=0x10, WM_OPEN=0x8001, WM_PREPARE_UPDATE=0x8002, ID=4201;
 [DllImport("user32.dll",SetLastError=true)]static extern bool RegisterHotKey(IntPtr h,int id,uint mod,uint key);
 [DllImport("user32.dll")]static extern bool UnregisterHotKey(IntPtr h,int id);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string cls,string title);
 [DllImport("user32.dll")]static extern bool PostMessage(IntPtr h,int msg,IntPtr w,IntPtr l);
 delegate bool EnumProc(IntPtr h,IntPtr l);
 [DllImport("user32.dll")]static extern bool EnumWindows(EnumProc e,IntPtr l);
 [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr h,out uint p);
 [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr h);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetWindowText(IntPtr h,StringBuilder b,int n);
 class Host:NativeWindow {Action toggle,prepareUpdate;public Host(Action a,Action update){toggle=a;prepareUpdate=update;CreateHandle(new CreateParams{Caption="JoyWallpaperHotkey",Parent=new IntPtr(-3)});}protected override void WndProc(ref Message m){if(m.Msg==WM_PREPARE_UPDATE){prepareUpdate();return;}if(m.Msg==WM_OPEN||(m.Msg==WM_HOTKEY&&m.WParam.ToInt32()==ID)){toggle();return;}base.WndProc(ref m);}}
 string root=AppDomain.CurrentDomain.BaseDirectory;Host host;NotifyIcon tray;Process child,background;System.Windows.Forms.Timer bootTimer,autoTimer; SlideshowSettings slideshow; DateTime due; bool pendingOpen,pendingRestore,exitPending; ToolStripMenuItem slideshowMenu,intervalMenu,changeNow;
 void Log(string text){try{File.AppendAllText(Path.Combine(root,"trigger.log"),DateTime.Now.ToString("s")+" "+text+Environment.NewLine);}catch{}}
 const uint ALT_W=0x0001, CTRL_ALT_W=0x0003, ALT_SHIFT_W=0x0005, NO_REPEAT=0x4000;
 uint activeMod; bool hotkeyRegistered; ToolStripMenuItem shortcutMenu;
 string KeyName(uint mod){return mod==ALT_W?"Alt+W":mod==CTRL_ALT_W?"Ctrl+Alt+W":"Alt+Shift+W";}
 uint ReadShortcut(){try{uint n;if(uint.TryParse(File.ReadAllText(Path.Combine(root,"shortcut.txt")),out n)&&(n==ALT_W||n==CTRL_ALT_W||n==ALT_SHIFT_W))return n;}catch{}return ALT_W;}
 bool BindShortcut(uint mod){uint old=activeMod;bool was=hotkeyRegistered;if(was)UnregisterHotKey(host.Handle,ID);hotkeyRegistered=RegisterHotKey(host.Handle,ID,mod|NO_REPEAT,0x57);if(hotkeyRegistered)activeMod=mod;else if(was){hotkeyRegistered=RegisterHotKey(host.Handle,ID,old|NO_REPEAT,0x57);activeMod=old;}return hotkeyRegistered&&activeMod==mod;}
 void RefreshShortcut(){if(tray!=null)tray.Text=hotkeyRegistered?"JoySpark ("+KeyName(activeMod)+")":"JoySpark (tray)";if(shortcutMenu!=null)foreach(ToolStripMenuItem item in shortcutMenu.DropDownItems)item.Checked=hotkeyRegistered&&(uint)item.Tag==activeMod;}
 void SetShortcut(uint mod){if(!BindShortcut(mod)){MessageBox.Show("That shortcut is already in use. Choose another one.","JoySpark",MessageBoxButtons.OK,MessageBoxIcon.Information);RefreshShortcut();return;}try{File.WriteAllText(Path.Combine(root,"shortcut.txt"),mod.ToString());}catch(Exception e){Log(e.Message);}RefreshShortcut();Log("Shortcut: "+KeyName(mod));}
 public JoyWallpaperTrigger(){host=new Host(Toggle,RequestExit);uint wanted=ReadShortcut();if(!BindShortcut(wanted)&&wanted!=CTRL_ALT_W)BindShortcut(CTRL_ALT_W);
 tray=new NotifyIcon{Icon=System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath),Text="JoySpark",Visible=true};var m=new ContextMenuStrip();m.Items.Add("Choose wallpaper",null,(s,e)=>Toggle());shortcutMenu=new ToolStripMenuItem("Keyboard shortcut");foreach(uint n in new uint[]{ALT_W,CTRL_ALT_W,ALT_SHIFT_W}){var item=new ToolStripMenuItem(KeyName(n));item.Tag=n;uint choice=n;item.Click+=(s,e)=>SetShortcut(choice);shortcutMenu.DropDownItems.Add(item);}m.Items.Add(shortcutMenu);m.Items.Add(CreateSlideshowMenu());SetupUpdates(m);m.Items.Add("Stop live / restore previous wallpaper",null,(s,e)=>RequestRestore());m.Items.Add("Exit JoySpark (keep wallpaper)",null,(s,e)=>RequestExit());tray.ContextMenuStrip=m;tray.DoubleClick+=(s,e)=>Toggle();RefreshShortcut();Log(hotkeyRegistered?"Ready: "+KeyName(activeMod):"Ready: tray only");bootTimer=new System.Windows.Forms.Timer{Interval=2500};bootTimer.Tick+=(s,e)=>{bootTimer.Stop();if(!Busy()){StartBackground("--resume-selected");}};bootTimer.Start();autoTimer=new System.Windows.Forms.Timer{Interval=1000};autoTimer.Tick+=(s,e)=>Tick();slideshow=SlideshowSettings.Load(root);ResetDue();RefreshSlideshowMenu();UpdateTimer();}

 Process Run(string cmd){try{return Process.Start(new ProcessStartInfo(Path.Combine(root,"JoyWallpaperUI.exe"),cmd){UseShellExecute=false,CreateNoWindow=true});}catch(Exception e){Log(e.Message);return null;}}
 void CloseOwnWindow(){if(child==null||child.HasExited)return;uint pid=(uint)child.Id;EnumWindows(delegate(IntPtr h,IntPtr l){uint p;GetWindowThreadProcessId(h,out p);if(p==pid&&IsWindowVisible(h)){var b=new StringBuilder(256);GetWindowText(h,b,256);if((b.ToString().StartsWith("JoySpark",StringComparison.Ordinal)||b.ToString().StartsWith("Joy Duvar",StringComparison.Ordinal)))PostMessage(h,WM_CLOSE,IntPtr.Zero,IntPtr.Zero);}return true;},IntPtr.Zero);}
 ToolStripMenuItem CreateSlideshowMenu(){
  slideshowMenu=new ToolStripMenuItem("Slideshow");
  string[] labels={"Off","Static","Live","Mixed","Custom wallpapers"};
  for(int i=0;i<SlideshowSettings.Modes.Length;i++){string mode=SlideshowSettings.Modes[i];var item=new ToolStripMenuItem(labels[i]);item.Tag=mode;item.Click+=(s,e)=>SetMode(mode);slideshowMenu.DropDownItems.Add(item);}
  slideshowMenu.DropDownItems.Add(new ToolStripSeparator());intervalMenu=new ToolStripMenuItem("Change every");
  foreach(int n in SlideshowSettings.Intervals){int minutes=n;var item=new ToolStripMenuItem(n+" min");item.Tag=n;item.Click+=(s,e)=>SetInterval(minutes);intervalMenu.DropDownItems.Add(item);}
  slideshowMenu.DropDownItems.Add(intervalMenu);changeNow=new ToolStripMenuItem("Change now");changeNow.Click+=(s,e)=>{if(slideshow.Mode=="selected"&&SlideshowSettings.ReadSelection(root).Count==0){Balloon("Choose and save wallpapers in Slideshow → Custom first.");return;}due=DateTime.UtcNow;Tick();};slideshowMenu.DropDownItems.Add(changeNow);return slideshowMenu;
 }
 ToolStripMenuItem updateMenu,autoCheckMenu; System.Windows.Forms.Timer updateTimer,updatePoll,installerPoll; Process installerProcess;
 Thread updateWorker; bool updateDownload,updateManual,updateBalloon,workerRetryable;int updateFailures;
 JoySparkUpdateInfo offer,workerOffer,readyOffer; string workerPath,workerError,readyPath;
 string UpdatesOffPath{get{return Path.Combine(root,"update-checks-off.txt");}}
 string UpdateNotifiedPath{get{return Path.Combine(root,"update-notified.txt");}}
 void SetupUpdates(ContextMenuStrip menu){
  updateMenu=new ToolStripMenuItem("Check for updates"); updateMenu.Click+=(s,e)=>UpdateAction(); menu.Items.Add(updateMenu);
  autoCheckMenu=new ToolStripMenuItem("Check for updates automatically"){Checked=!File.Exists(UpdatesOffPath)};
  autoCheckMenu.Click+=(s,e)=>ToggleAutomaticUpdates();menu.Items.Add(autoCheckMenu);
  updatePoll=new System.Windows.Forms.Timer{Interval=300};updatePoll.Tick+=(s,e)=>FinishUpdateWork();
  updateTimer=new System.Windows.Forms.Timer{Interval=10000};updateTimer.Tick+=(s,e)=>{updateTimer.Stop();updateTimer.Interval=24*60*60*1000;if(autoCheckMenu.Checked){StartUpdateCheck(false);updateTimer.Start();}};
  if(autoCheckMenu.Checked)updateTimer.Start();
  tray.BalloonTipClicked+=(s,e)=>{if(updateBalloon){updateBalloon=false;UpdateAction();}};
 }
 void ToggleAutomaticUpdates(){
  bool next=!autoCheckMenu.Checked;
  try{if(next){if(File.Exists(UpdatesOffPath))File.Delete(UpdatesOffPath);}else File.WriteAllText(UpdatesOffPath,"off");}
  catch(Exception e){Log("Update preference: "+e.Message);Balloon("Could not save update preference.");return;}
  autoCheckMenu.Checked=next;updateTimer.Stop();if(next){updateTimer.Interval=10000;updateTimer.Start();}
 }
 void RefreshUpdateMenu(){
  updateMenu.Enabled=!exitPending&&updateWorker==null&&installerProcess==null;
  if(updateWorker!=null) updateMenu.Text=updateDownload?"Downloading update...":"Checking for updates...";
  else if(readyPath!=null) updateMenu.Text="Install downloaded update "+readyOffer.Version;
  else if(offer!=null) updateMenu.Text="Update available: "+offer.Version;
  else updateMenu.Text="Check for updates";
 }
 void StartUpdateCheck(bool manual){
  if(exitPending||updateWorker!=null||readyPath!=null||installerProcess!=null)return;
  var installed=JoySparkUpdater.InstalledVersion(root);
  if(installed==null){if(manual)Balloon("Installed version information is unavailable.");return;}
  workerOffer=null;workerPath=null;workerError=null;workerRetryable=false;updateDownload=false;updateManual=manual;
  updateWorker=new Thread(()=>{try{workerOffer=JoySparkUpdater.Check(installed);}catch(Exception e){RecordUpdateFailure(e);}}){IsBackground=true};
  updateWorker.Start();updatePoll.Start();RefreshUpdateMenu();
 }
 void UpdateAction(){
  if(exitPending||updateWorker!=null||installerProcess!=null)return;
  if(readyPath!=null){ConfirmLaunchUpdate();return;}
  if(offer==null){StartUpdateCheck(true);return;}
  var selected=offer;
  if(MessageBox.Show("JoySpark "+selected.Version+" is available. Download its verified installer now? You will confirm before opening Setup.","JoySpark",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
  workerOffer=null;workerPath=null;workerError=null;workerRetryable=false;updateDownload=true;updateManual=true;
  updateWorker=new Thread(()=>{try{
    var current=JoySparkUpdater.Check(JoySparkUpdater.InstalledVersion(root));
    if(current==null||!current.Version.Equals(selected.Version)||current.Sha256!=selected.Sha256||current.Size!=selected.Size||current.Url!=selected.Url)throw new IOException("Release changed. Check again.");
    workerOffer=current;workerPath=JoySparkUpdater.Download(current);
  }catch(Exception e){RecordUpdateFailure(e);}}){IsBackground=true};
  updateWorker.Start();updatePoll.Start();RefreshUpdateMenu();
 }
 void RecordUpdateFailure(Exception failure){
  workerRetryable=JoySparkUpdater.CanRetry(failure);
  workerError=JoySparkUpdater.FailureMessage(failure);
  Log("Update detail: "+failure.GetType().Name+": "+failure.Message);
 }
 void ScheduleUpdateAfterFailure(){
  if(updateDownload||!workerRetryable||!autoCheckMenu.Checked||exitPending)return;
  // Recover when network/DNS was unavailable at login, without repeated
  // popups or a 24-hour wait. Stop quick retries after three failed checks.
  int[] minutes={2,5,15};updateTimer.Stop();
  updateTimer.Interval=updateFailures<minutes.Length?minutes[updateFailures++]*60*1000:24*60*60*1000;
  updateTimer.Start();
 }
 void FinishUpdateWork(){
  if(updateWorker==null||updateWorker.IsAlive)return;
  updateWorker.Join(); updateWorker=null;updatePoll.Stop();
  if(exitPending){JoySparkUpdater.Cleanup(workerPath);return;}
  if(workerError!=null){Log("Update: "+workerError);if(updateDownload)offer=null;ScheduleUpdateAfterFailure();RefreshUpdateMenu();if(updateManual)Balloon(workerError);return;}
  updateFailures=0;
  if(autoCheckMenu.Checked&&!updateDownload){updateTimer.Stop();updateTimer.Interval=24*60*60*1000;updateTimer.Start();}
  if(updateDownload){readyPath=workerPath;readyOffer=workerOffer;RefreshUpdateMenu();ConfirmLaunchUpdate();return;}
  offer=workerOffer;Log(offer==null?"Update: check succeeded; no verified newer stable release.":"Update: check succeeded; verified release "+offer.Version+" available.");RefreshUpdateMenu();
  if(offer==null){if(updateManual)Balloon("No verified newer stable release is available.");return;}
  if(!autoCheckMenu.Checked&&!updateManual)return;
  string version=offer.Version.ToString();bool notify=true;try{notify=File.ReadAllText(UpdateNotifiedPath).Trim()!=version;}catch{}
  if(notify||updateManual){Balloon("JoySpark "+version+" is available. Click here or use the tray menu to update.");updateBalloon=true;try{File.WriteAllText(UpdateNotifiedPath,version);}catch{}}
 }
 void ConfirmLaunchUpdate(){
  if(readyPath==null||exitPending||installerProcess!=null)return;
  if(!JoySparkUpdater.Verify(readyPath,readyOffer)){JoySparkUpdater.Cleanup(readyPath);readyPath=null;readyOffer=null;offer=null;RefreshUpdateMenu();Balloon("Installer verification failed. Check for updates again.");return;}
  if(MessageBox.Show("Download verified. Open the installer? JoySpark and the wallpaper will keep running until you confirm Update.","JoySpark",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
  try{
   // Launch only the verified downloaded installer. The interactive Update
   // button (not opening/cancelling Setup) is responsible for the shutdown.
   installerProcess=Process.Start(new ProcessStartInfo(readyPath){UseShellExecute=true});
   if(installerProcess==null)throw new IOException("Installer did not start.");
   installerPoll=new System.Windows.Forms.Timer{Interval=500};installerPoll.Tick+=(s,e)=>{
    if(installerProcess==null||!installerProcess.HasExited)return;
    installerPoll.Stop();installerPoll.Dispose();installerPoll=null;installerProcess.Dispose();installerProcess=null;
    JoySparkUpdater.Cleanup(readyPath);readyPath=null;readyOffer=null;offer=null;RefreshUpdateMenu();
   };installerPoll.Start();RefreshUpdateMenu();
  }catch(Exception e){Log("Update launch: "+e.Message);Balloon("Could not open the verified installer. Try again.");}
 }
 void FinishUpdateExit(){
  if(updateTimer!=null){updateTimer.Stop();updateTimer.Dispose();}
  if(updatePoll!=null){updatePoll.Stop();updatePoll.Dispose();}
  if(installerPoll!=null){installerPoll.Stop();installerPoll.Dispose();}
  if(installerProcess!=null){bool finished=false;try{finished=installerProcess.HasExited;}catch{}installerProcess.Dispose();if(finished)JoySparkUpdater.Cleanup(readyPath);}
  else if(readyPath!=null)JoySparkUpdater.Cleanup(readyPath);
 }

 void Balloon(string text){updateBalloon=false;try{tray.ShowBalloonTip(2200,"JoySpark",text,ToolTipIcon.Info);}catch{}}
 bool Busy(){return (child!=null&&!child.HasExited)||(background!=null&&!background.HasExited);}
 void ResetDue(){due=DateTime.UtcNow.AddMinutes(slideshow.Minutes);}
 void RefreshSlideshowMenu(){
  slideshowMenu.Text=slideshow.Mode=="off"?"Slideshow (off)":"Slideshow ("+slideshow.Minutes+" min)";
  foreach(ToolStripItem item in slideshowMenu.DropDownItems){var m=item as ToolStripMenuItem;if(m!=null&&m.Tag is string)m.Checked=(string)m.Tag==slideshow.Mode;}
  foreach(ToolStripMenuItem m in intervalMenu.DropDownItems)m.Checked=(int)m.Tag==slideshow.Minutes;
  changeNow.Enabled=slideshow.Mode!="off";
 }
 void UpdateTimer(){if(autoTimer==null)return;autoTimer.Enabled=slideshow.Mode!="off"||child!=null||background!=null||pendingOpen||pendingRestore||exitPending;}
 void SaveSchedule(){try{slideshow.Save(root);}catch(Exception e){Log("Slideshow settings: "+e.Message);Balloon("Could not save slideshow settings.");}RefreshSlideshowMenu();ResetDue();UpdateTimer();}
 void SetMode(string mode){if(mode=="selected"&&SlideshowSettings.ReadSelection(root).Count==0){Balloon("Choose and save wallpapers in Slideshow → Custom first.");return;}slideshow.Mode=mode;SaveSchedule();}
 void SetInterval(int minutes){slideshow.Minutes=minutes;SaveSchedule();}
 void StartBackground(string command){if(Busy())return;if(background!=null){background.Dispose();background=null;}background=Run(command);UpdateTimer();}
 void ResumeNow(){if(bootTimer!=null)bootTimer.Stop();if(!Busy())StartBackground("--resume-selected");}
 void OpenSelector(){
  if(child!=null){child.Dispose();child=null;}child=Run("--selector");if(child!=null)Log("Open PID "+child.Id);ResetDue();UpdateTimer();
 }
 void Tick(){
  if(exitPending)CloseOwnWindow();
  if(child!=null&&child.HasExited){child.Dispose();child=null;slideshow=SlideshowSettings.Load(root);RefreshSlideshowMenu();ResetDue();}
  if(background!=null&&background.HasExited){try{if(background.ExitCode!=0)Log("Background action exit "+background.ExitCode);}catch{}background.Dispose();background=null;ResetDue();}
  if(!Busy()){
   if(exitPending){ExitThread();return;}
   if(pendingRestore){pendingRestore=false;slideshow.Mode="off";SaveSchedule();StartBackground("--restore");return;}
   if(pendingOpen){pendingOpen=false;OpenSelector();return;}
   if(SlideshowSettings.IsDue(slideshow.Mode,DateTime.UtcNow,due,false)){ResetDue();StartBackground("--auto-cycle "+slideshow.Mode);}
  }
  UpdateTimer();
 }
 void Toggle(){if(exitPending||InstallationLifecycle.SetupInProgress(root))return;if(bootTimer!=null)bootTimer.Stop();if(child!=null&&!child.HasExited){CloseOwnWindow();return;}if(background!=null&&!background.HasExited){pendingOpen=!pendingOpen;UpdateTimer();return;}OpenSelector();}
 void RequestRestore(){if(exitPending||InstallationLifecycle.SetupInProgress(root))return;if(bootTimer!=null)bootTimer.Stop();slideshow.Mode="off";SaveSchedule();pendingRestore=true;pendingOpen=false;CloseOwnWindow();Tick();}
 void RequestExit(){if(bootTimer!=null)bootTimer.Stop();exitPending=true;pendingOpen=false;pendingRestore=false;CloseOwnWindow();if(Busy())Balloon("Finishing the current wallpaper action.");Tick();}
 protected override void ExitThreadCore(){if(autoTimer!=null){autoTimer.Stop();autoTimer.Dispose();}if(bootTimer!=null){bootTimer.Stop();bootTimer.Dispose();}CloseOwnWindow();FinishUpdateExit();if(hotkeyRegistered)UnregisterHotKey(host.Handle,ID);host.DestroyHandle();tray.Visible=false;tray.Dispose();Log("Tray exited; active wallpaper retained");base.ExitThreadCore();}
 [STAThread] static void Main(string[] args){if(InstallationLifecycle.SetupInProgress(AppDomain.CurrentDomain.BaseDirectory))return;bool open=Array.IndexOf(args,"--open")>=0,resume=Array.IndexOf(args,"--resume-now")>=0;bool first;using(var mutex=new Mutex(true,"Local\\JoyWallpaperTriggerV1",out first)){if(!first){if(open){IntPtr h=FindWindowEx(new IntPtr(-3),IntPtr.Zero,null,"JoyWallpaperHotkey");if(h!=IntPtr.Zero)PostMessage(h,WM_OPEN,IntPtr.Zero,IntPtr.Zero);}return;}Application.EnableVisualStyles();var app=new JoyWallpaperTrigger();if(resume)app.ResumeNow();if(open)app.Toggle();Application.Run(app);}}
}
