using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using System.Text;
class JoyWallpaperTrigger:ApplicationContext {
 const int WM_HOTKEY=0x312, WM_CLOSE=0x10, ID=4201;
 [DllImport("user32.dll",SetLastError=true)]static extern bool RegisterHotKey(IntPtr h,int id,uint mod,uint key);
 [DllImport("user32.dll")]static extern bool UnregisterHotKey(IntPtr h,int id);
 [DllImport("user32.dll")]static extern bool PostMessage(IntPtr h,int msg,IntPtr w,IntPtr l);
 delegate bool EnumProc(IntPtr h,IntPtr l);
 [DllImport("user32.dll")]static extern bool EnumWindows(EnumProc e,IntPtr l);
 [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr h,out uint p);
 [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr h);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetWindowText(IntPtr h,StringBuilder b,int n);
 class Host:NativeWindow {Action toggle;public Host(Action a){toggle=a;CreateHandle(new CreateParams{Caption="JoyWallpaperHotkey",Parent=new IntPtr(-3)});}protected override void WndProc(ref Message m){if(m.Msg==WM_HOTKEY&&m.WParam.ToInt32()==ID){toggle();return;}base.WndProc(ref m);}}
 string root=AppDomain.CurrentDomain.BaseDirectory;Host host;NotifyIcon tray;Process child;System.Windows.Forms.Timer bootTimer;
 void Log(string text){try{File.AppendAllText(Path.Combine(root,"trigger.log"),DateTime.Now.ToString("s")+" "+text+Environment.NewLine);}catch{}}
 public JoyWallpaperTrigger(){host=new Host(Toggle);if(!RegisterHotKey(host.Handle,ID,0x0001|0x0002|0x4000,0x57)){Log("hotkey unavailable");host.DestroyHandle();MessageBox.Show("Ctrl+Alt+W is already used by another application.");Environment.Exit(2);return;}
 tray=new NotifyIcon{Icon=System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath),Text="JoySpark (Ctrl+Alt+W)",Visible=true};var m=new ContextMenuStrip();m.Items.Add("Choose wallpaper",null,(s,e)=>Toggle());m.Items.Add("Restore previous wallpaper",null,(s,e)=>Run("--restore"));m.Items.Add("Exit JoySpark",null,(s,e)=>ExitThread());tray.ContextMenuStrip=m;tray.DoubleClick+=(s,e)=>Toggle();Log("Ready: Ctrl+Alt+W");bootTimer=new System.Windows.Forms.Timer{Interval=2500};bootTimer.Tick+=(s,e)=>{bootTimer.Stop();if(child==null){Run("--resume-selected");}};bootTimer.Start();}
 Process Run(string cmd){try{return Process.Start(new ProcessStartInfo(Path.Combine(root,"JoyWallpaperUI.exe"),cmd){UseShellExecute=false,CreateNoWindow=true});}catch(Exception e){Log(e.Message);return null;}}
 void CloseOwnWindow(){if(child==null||child.HasExited)return;uint pid=(uint)child.Id;EnumWindows(delegate(IntPtr h,IntPtr l){uint p;GetWindowThreadProcessId(h,out p);if(p==pid&&IsWindowVisible(h)){var b=new StringBuilder(256);GetWindowText(h,b,256);if((b.ToString().StartsWith("JoySpark",StringComparison.Ordinal)||b.ToString().StartsWith("Joy Duvar",StringComparison.Ordinal)))PostMessage(h,WM_CLOSE,IntPtr.Zero,IntPtr.Zero);}return true;},IntPtr.Zero);}
 void Toggle(){if(bootTimer!=null)bootTimer.Stop();if(child!=null&&!child.HasExited){CloseOwnWindow();return;}if(child!=null)child.Dispose();child=Run("--selector");if(child!=null)Log("Open PID "+child.Id);}
 protected override void ExitThreadCore(){if(bootTimer!=null){bootTimer.Stop();bootTimer.Dispose();}CloseOwnWindow();if(File.Exists(Path.Combine(root,"live-owned.txt")))Run("--stop-motion");UnregisterHotKey(host.Handle,ID);host.DestroyHandle();tray.Visible=false;tray.Dispose();Log("Stopped");base.ExitThreadCore();}
 [STAThread] static void Main(){bool first;using(var mutex=new Mutex(true,"Local\\JoyWallpaperTriggerV1",out first)){if(!first)return;Application.EnableVisualStyles();Application.Run(new JoyWallpaperTrigger());}}
}
