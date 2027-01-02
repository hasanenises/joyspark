using System;
using System.IO;
using System.Threading;
using System.Diagnostics;
using System.Reflection;
using System.Windows.Forms;
[assembly: AssemblyVersion("0.2.4.0")]
[assembly: AssemblyFileVersion("0.2.4.0")]

internal static class InstallationLifecycleTests {
    static void Require(bool condition,string message){if(!condition)throw new Exception(message);}
    sealed class FixtureHost:NativeWindow {
        readonly bool legacy;
        public FixtureHost(string caption,bool old){legacy=old;CreateHandle(new CreateParams{Caption=caption,Parent=new IntPtr(-3)});}
        protected override void WndProc(ref Message m){if(m.Msg==(int)InstallationLifecycle.UpdateShutdownMessage&&!legacy){Application.ExitThread();return;}base.WndProc(ref m);}
    }
    static string ExitEvent(string root){return InstallationLifecycle.PlayerStopName(root)+"-fixture-exit";}
    static int Fixture(string[] args){
        string kind=args[0],root=args[1];string ready=Path.Combine(root,kind+".ready");
        if(kind=="player"){using(var ev=new EventWaitHandle(false,EventResetMode.ManualReset,InstallationLifecycle.PlayerStopName(root))){File.WriteAllText(ready,"ready");return ev.WaitOne(20000)?0:2;}}
        if(kind=="busy"){using(var ev=new EventWaitHandle(false,EventResetMode.ManualReset,ExitEvent(root))){File.WriteAllText(ready,"ready");return ev.WaitOne(12000)?0:2;}}
        var host=new FixtureHost(args[2],kind=="legacy-tray");File.WriteAllText(ready,"ready");using(var timer=new System.Windows.Forms.Timer{Interval=15000}){timer.Tick+=(s,e)=>Application.ExitThread();timer.Start();Application.Run(new ApplicationContext());timer.Stop();}host.DestroyHandle();return 0;
    }
    static Process LaunchFixture(string root,string role,string kind,string caption){
        string target=InstallationLifecycle.ExpectedPath(root,role);Directory.CreateDirectory(Path.GetDirectoryName(target));File.Copy(Assembly.GetExecutingAssembly().Location,target,true);
        var p=Process.Start(new ProcessStartInfo(target,kind+" \""+root+"\" \""+caption+"\""){UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden});
        var watch=Stopwatch.StartNew();while(!File.Exists(Path.Combine(root,kind+".ready"))&&!p.HasExited&&watch.ElapsedMilliseconds<5000)Thread.Sleep(50);
        Require(!p.HasExited&&File.Exists(Path.Combine(root,kind+".ready")),"Fixture did not start: "+kind);return p;
    }
    static void RunProcessFixtures(string root,string another){
        string caption="JoySparkLifecycleFixture-"+Guid.NewGuid().ToString("N");
        Process tray=null,player=null,foreign=null,busy=null,legacy=null;
        try{
            tray=LaunchFixture(root,"trigger","new-tray",caption);player=LaunchFixture(root,"player","player",caption);foreign=LaunchFixture(another,"player","player",caption);
            using(var gate=new Mutex(true,InstallationLifecycle.SetupGateName(root))){
                string error;Require(InstallationLifecycle.StopForUpdateCore(root,7000,out error,caption),error??"Cooperative shutdown failed");
                gate.ReleaseMutex();
            }
            Require(tray.WaitForExit(2000)&&player.WaitForExit(2000)&&!foreign.HasExited,"Shutdown leaked outside exact fixture installation.");
            legacy=LaunchFixture(root,"trigger","legacy-tray",caption);
            using(var gate=new Mutex(true,InstallationLifecycle.SetupGateName(root))){
                string error;Require(InstallationLifecycle.StopForUpdateCore(root,7000,out error,caption),error??"Legacy message-loop close failed");
                gate.ReleaseMutex();
            }
            Require(legacy.WaitForExit(2000),"Legacy fixture did not close.");
            busy=LaunchFixture(root,"ui","busy",caption);
            using(var gate=new Mutex(true,InstallationLifecycle.SetupGateName(root))){
                string error;Require(!InstallationLifecycle.StopForUpdateCore(root,550,out error,caption)&&!busy.HasExited&&!foreign.HasExited,"Busy UI timeout did not preserve processes.");
                gate.ReleaseMutex();
            }
            Console.WriteLine("PASS - real isolated cooperative tray/player close, legacy WM_QUIT, foreign player preserved, busy UI timeout");
        }finally{
            try{using(var ev=EventWaitHandle.OpenExisting(InstallationLifecycle.PlayerStopName(another)))ev.Set();}catch{}
            try{using(var ev=EventWaitHandle.OpenExisting(InstallationLifecycle.PlayerStopName(root)))ev.Set();}catch{}
            try{using(var ev=EventWaitHandle.OpenExisting(ExitEvent(root)))ev.Set();}catch{}
            foreach(var p in new[]{tray,player,foreign,busy,legacy})if(p!=null){try{p.WaitForExit(20000);}catch{}p.Dispose();}
            // Disposable fixture roots are unique test directories only.
            try{if(Directory.Exists(root))Directory.Delete(root,true);}catch{}
            try{if(Directory.Exists(another))Directory.Delete(another,true);}catch{}
        }
    }
    [STAThread] static int Main(string[] args){
        if(args.Length>0)return Fixture(args);
        // No desktop, installed root, or global stop event interaction. These
        // tests use unique fictitious roots and scoped mutex/event fixtures.
        string root=Path.Combine(Path.GetTempPath(),"JoySparkLifecycle-"+Guid.NewGuid().ToString("N"));
        string another=root+"-other";
        try{
            Require(InstallationLifecycle.PlayerStopName(root)==InstallationLifecycle.PlayerStopName(root+"\\"),
                "Trailing separator must not change IPC namespace.");
            Require(InstallationLifecycle.PlayerStopName(root)==InstallationLifecycle.PlayerStopName(root.ToUpperInvariant()),
                "Windows case-insensitive path must share IPC namespace.");
            Require(InstallationLifecycle.PlayerStopName(root)!=InstallationLifecycle.PlayerStopName(another),
                "Different install roots must never share player stop names.");
            Require(InstallationLifecycle.PlayerStopName(root)!=InstallationLifecycle.PlayerMutexName(root)&&
                InstallationLifecycle.PlayerMutexName(root)!=InstallationLifecycle.SetupGateName(root),"IPC role collisions.");
            string tray=Path.Combine(root,"JoyWallpaperTrigger.exe"),ui=Path.Combine(root,"JoyWallpaperUI.exe");
            string player=Path.Combine(root,"Independent","JoyWallpaperPlayer.exe");
            Require(InstallationLifecycle.IsOwnedPath(root,"trigger",tray,1,1),"Exact tray ownership.");
            Require(InstallationLifecycle.IsOwnedPath(root,"ui",ui,1,1),"Exact UI ownership.");
            Require(InstallationLifecycle.IsOwnedPath(root,"player",player,1,1),"Exact player ownership.");
            Require(!InstallationLifecycle.IsOwnedPath(root,"player",player,1,2),"Different session was accepted.");
            Require(!InstallationLifecycle.IsOwnedPath(root,"player",Path.Combine(another,"Independent","JoyWallpaperPlayer.exe"),1,1),"Other root accepted.");
            Require(!InstallationLifecycle.IsOwnedPath(root,"player",Path.Combine(root,"JoyWallpaperPlayer.exe"),1,1),"Wrong executable directory accepted.");
            Require(!InstallationLifecycle.IsOwnedPath(root,"trigger",Path.Combine(root,"sub","JoyWallpaperTrigger.exe"),1,1),"Prefix-only executable accepted.");
            Require(!InstallationLifecycle.SetupInProgress(root),"Unexpected gate exists.");
            using(var gate=new Mutex(true,InstallationLifecycle.SetupGateName(root))) {
                bool observed=false,isolated=false;
                var reader=new Thread(()=>{observed=InstallationLifecycle.SetupInProgress(root);isolated=!InstallationLifecycle.SetupInProgress(another);});
                reader.Start();reader.Join();
                Require(observed&&isolated,"Held gate not recognized or leaked across roots.");
                gate.ReleaseMutex();
                Require(!InstallationLifecycle.SetupInProgress(root),"Released gate remains busy.");
            }
            using(var ev=new EventWaitHandle(false,EventResetMode.ManualReset,InstallationLifecycle.PlayerStopName(root)))
            using(var other=new EventWaitHandle(false,EventResetMode.ManualReset,InstallationLifecycle.PlayerStopName(another))){
                using(var opened=EventWaitHandle.OpenExisting(InstallationLifecycle.PlayerStopName(root)))opened.Set();
                Require(ev.WaitOne(0)&&!other.WaitOne(0),"Scoped player event leaked across roots.");
            }
            Console.WriteLine("PASS - installation ownership, scoped IPC and setup gate");
            RunProcessFixtures(root,another);
            return 0;
        }catch(Exception e){Console.Error.WriteLine(e); return 1;}
    }
}
