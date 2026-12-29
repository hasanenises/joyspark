using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using System.Text;
class JoyWallpaperTrigger:ApplicationContext {
 const int WM_HOTKEY=0x312, WM_CLOSE=0x10, WM_OPEN=0x8001, ID=4201;
 [DllImport("user32.dll",SetLastError=true)]static extern bool RegisterHotKey(IntPtr h,int id,uint mod,uint key);
 [DllImport("user32.dll")]static extern bool UnregisterHotKey(IntPtr h,int id);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string cls,string title);
 [DllImport("user32.dll")]static extern bool PostMessage(IntPtr h,int msg,IntPtr w,IntPtr l);
 delegate bool EnumProc(IntPtr h,IntPtr l);
 [DllImport("user32.dll")]static extern bool EnumWindows(EnumProc e,IntPtr l);
 [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr h,out uint p);
 [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr h);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetWindowText(IntPtr h,StringBuilder b,int n);
 class Host:NativeWindow {Action toggle;public Host(Action a){toggle=a;CreateHandle(new CreateParams{Caption="JoyWallpaperHotkey",Parent=new IntPtr(-3)});}protected override void WndProc(ref Message m){if(m.Msg==WM_OPEN||(m.Msg==WM_HOTKEY&&m.WParam.ToInt32()==ID)){toggle();return;}base.WndProc(ref m);}}
 string root=AppDomain.CurrentDomain.BaseDirectory;Host host;NotifyIcon tray;Process child,background;System.Windows.Forms.Timer bootTimer,autoTimer; SlideshowSettings slideshow; DateTime due; bool pendingOpen,pendingRestore,exitPending; ToolStripMenuItem slideshowMenu,intervalMenu,changeNow;
 void Log(string text){try{File.AppendAllText(Path.Combine(root,"trigger.log"),DateTime.Now.ToString("s")+" "+text+Environment.NewLine);}catch{}}
 const uint ALT_W=0x0001, CTRL_ALT_W=0x0003, ALT_SHIFT_W=0x0005, NO_REPEAT=0x4000;
 uint activeMod; bool hotkeyRegistered; ToolStripMenuItem shortcutMenu;
 string KeyName(uint mod){return mod==ALT_W?"Alt+W":mod==CTRL_ALT_W?"Ctrl+Alt+W":"Alt+Shift+W";}
 uint ReadShortcut(){try{uint n;if(uint.TryParse(File.ReadAllText(Path.Combine(root,"shortcut.txt")),out n)&&(n==ALT_W||n==CTRL_ALT_W||n==ALT_SHIFT_W))return n;}catch{}return ALT_W;}
 bool BindShortcut(uint mod){uint old=activeMod;bool was=hotkeyRegistered;if(was)UnregisterHotKey(host.Handle,ID);hotkeyRegistered=RegisterHotKey(host.Handle,ID,mod|NO_REPEAT,0x57);if(hotkeyRegistered)activeMod=mod;else if(was){hotkeyRegistered=RegisterHotKey(host.Handle,ID,old|NO_REPEAT,0x57);activeMod=old;}return hotkeyRegistered&&activeMod==mod;}
 void RefreshShortcut(){if(tray!=null)tray.Text=hotkeyRegistered?"JoySpark ("+KeyName(activeMod)+")":"JoySpark (tray)";if(shortcutMenu!=null)foreach(ToolStripMenuItem item in shortcutMenu.DropDownItems)item.Checked=hotkeyRegistered&&(uint)item.Tag==activeMod;}
 void SetShortcut(uint mod){if(!BindShortcut(mod)){MessageBox.Show("That shortcut is already in use. Choose another one.","JoySpark",MessageBoxButtons.OK,MessageBoxIcon.Information);RefreshShortcut();return;}try{File.WriteAllText(Path.Combine(root,"shortcut.txt"),mod.ToString());}catch(Exception e){Log(e.Message);}RefreshShortcut();Log("Shortcut: "+KeyName(mod));}
 public JoyWallpaperTrigger(){host=new Host(Toggle);uint wanted=ReadShortcut();if(!BindShortcut(wanted)&&wanted!=CTRL_ALT_W)BindShortcut(CTRL_ALT_W);
 tray=new NotifyIcon{Icon=System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath),Text="JoySpark",Visible=true};var m=new ContextMenuStrip();m.Items.Add("Choose wallpaper",null,(s,e)=>Toggle());shortcutMenu=new ToolStripMenuItem("Keyboard shortcut");foreach(uint n in new uint[]{ALT_W,CTRL_ALT_W,ALT_SHIFT_W}){var item=new ToolStripMenuItem(KeyName(n));item.Tag=n;uint choice=n;item.Click+=(s,e)=>SetShortcut(choice);shortcutMenu.DropDownItems.Add(item);}m.Items.Add(shortcutMenu);m.Items.Add(CreateSlideshowMenu());m.Items.Add("Restore previous wallpaper",null,(s,e)=>RequestRestore());m.Items.Add("Exit JoySpark",null,(s,e)=>RequestExit());tray.ContextMenuStrip=m;tray.DoubleClick+=(s,e)=>Toggle();RefreshShortcut();Log(hotkeyRegistered?"Ready: "+KeyName(activeMod):"Ready: tray only");bootTimer=new System.Windows.Forms.Timer{Interval=2500};bootTimer.Tick+=(s,e)=>{bootTimer.Stop();if(!Busy()){StartBackground("--resume-selected");}};bootTimer.Start();autoTimer=new System.Windows.Forms.Timer{Interval=1000};autoTimer.Tick+=(s,e)=>Tick();slideshow=SlideshowSettings.Load(root);ResetDue();RefreshSlideshowMenu();UpdateTimer();}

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
 void Balloon(string text){try{tray.ShowBalloonTip(2200,"JoySpark",text,ToolTipIcon.Info);}catch{}}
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
 void OpenSelector(){
  if(child!=null){child.Dispose();child=null;}child=Run("--selector");if(child!=null)Log("Open PID "+child.Id);ResetDue();UpdateTimer();
 }
 void Tick(){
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
 void Toggle(){if(exitPending)return;if(bootTimer!=null)bootTimer.Stop();if(child!=null&&!child.HasExited){CloseOwnWindow();return;}if(background!=null&&!background.HasExited){pendingOpen=!pendingOpen;UpdateTimer();return;}OpenSelector();}
 void RequestRestore(){if(exitPending)return;if(bootTimer!=null)bootTimer.Stop();slideshow.Mode="off";SaveSchedule();pendingRestore=true;pendingOpen=false;CloseOwnWindow();Tick();}
 void RequestExit(){if(bootTimer!=null)bootTimer.Stop();exitPending=true;pendingOpen=false;pendingRestore=false;CloseOwnWindow();if(Busy())Balloon("Finishing the current wallpaper action.");Tick();}
 protected override void ExitThreadCore(){if(autoTimer!=null){autoTimer.Stop();autoTimer.Dispose();}if(bootTimer!=null){bootTimer.Stop();bootTimer.Dispose();}CloseOwnWindow();if(File.Exists(Path.Combine(root,"live-owned.txt")))Run("--stop-motion");if(hotkeyRegistered)UnregisterHotKey(host.Handle,ID);host.DestroyHandle();tray.Visible=false;tray.Dispose();Log("Stopped");base.ExitThreadCore();}
 [STAThread] static void Main(string[] args){bool open=Array.IndexOf(args,"--open")>=0;bool first;using(var mutex=new Mutex(true,"Local\\JoyWallpaperTriggerV1",out first)){if(!first){if(open){IntPtr h=FindWindowEx(new IntPtr(-3),IntPtr.Zero,null,"JoyWallpaperHotkey");if(h!=IntPtr.Zero)PostMessage(h,WM_OPEN,IntPtr.Zero,IntPtr.Zero);}return;}Application.EnableVisualStyles();var app=new JoyWallpaperTrigger();if(open)app.Toggle();Application.Run(app);}}
}
