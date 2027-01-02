using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

// Installation-scoped process coordination. Never kill a process or signal an
// unverified process belonging to another installation/session.
internal static class InstallationLifecycle {
    internal const uint UpdateShutdownMessage=0x8002;
    const uint WM_CLOSE=0x0010, WM_QUIT=0x0012;
    const string LegacyStop="Local\\JoyIndependentWallpaperStopV1";
    static readonly string[] Roles={"trigger","ui","player"};

    static string Root(string root) {
        if(String.IsNullOrWhiteSpace(root)||!Path.IsPathRooted(root))throw new ArgumentException("Absolute installation directory required.");
        return Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar);
    }
    static string Suffix(string root) {
        using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(Root(root).ToUpperInvariant()))).Replace("-","");
    }
    internal static string PlayerStopName(string root){return "Local\\JoySparkPlayerStop-"+Suffix(root);}
    internal static string PlayerMutexName(string root){return "Local\\JoySparkPlayer-"+Suffix(root);}
    internal static string SetupGateName(string root){return "Local\\JoySparkSetup-"+Suffix(root);}
    internal static bool SetupInProgress(string root) {
        try {
            using(var gate=Mutex.OpenExisting(SetupGateName(root))) {
                bool held=false;
                try { held=gate.WaitOne(0); return !held; }
                catch(AbandonedMutexException){held=true;return false;}
                finally{if(held)gate.ReleaseMutex();}
            }
        }catch(WaitHandleCannotBeOpenedException){return false;}catch(UnauthorizedAccessException){return true;}
    }
    static string Executable(string role) {
        switch((role??"").ToLowerInvariant()) {
            case "trigger":case "joywallpapertrigger":case "joywallpapertrigger.exe":return "JoyWallpaperTrigger.exe";
            case "ui":case "joywallpaperui":case "joywallpaperui.exe":return "JoyWallpaperUI.exe";
            case "player":case "joywallpaperplayer":case "joywallpaperplayer.exe":return @"Independent\JoyWallpaperPlayer.exe";
            default:throw new ArgumentException("Unknown JoySpark process role.");
        }
    }
    internal static string ExpectedPath(string root,string role){return Path.GetFullPath(Path.Combine(Root(root),Executable(role)));}
    internal static bool IsOwnedPath(string root,string role,string imagePath,int expectedSession,int actualSession){
        if(expectedSession!=actualSession||String.IsNullOrWhiteSpace(imagePath)||!Path.IsPathRooted(imagePath))return false;
        return String.Equals(ExpectedPath(root,role),Path.GetFullPath(imagePath),StringComparison.OrdinalIgnoreCase);
    }
    static int CurrentSession(){using(var p=Process.GetCurrentProcess())return p.SessionId;}
    static bool Gone(Process p){try{return p.HasExited;}catch{return false;}}
    static string Image(Process p) { return p.MainModule.FileName; }
    static void Release(IEnumerable<Process> items){foreach(var p in items)p.Dispose();}
    internal static Process[] Owned(string root,string role) {
        string expected=ExpectedPath(root,role);
        string name=Path.GetFileNameWithoutExtension(expected);
        int session=CurrentSession();
        var matches=new List<Process>();
        var candidates=Process.GetProcessesByName(name);
        try {
            foreach(var p in candidates){
                try {
                    if(Gone(p)||p.SessionId!=session)continue;
                    // Keep a process handle alive while we retain the PID and inspect the image.
                    var handle=p.Handle;
                    if(IsOwnedPath(root,role,Image(p),session,session))matches.Add(p);
                }catch(Exception e){if(!Gone(p))throw new IOException("Could not verify the identity of a "+name+" process. No unverified process was closed.",e);}
            }
            foreach(var p in candidates)if(!matches.Contains(p))p.Dispose();
            return matches.ToArray();
        }catch{Release(candidates);throw;}
    }
    internal static bool AnyOwned(string root) {
        foreach(string role in Roles){var processes=Owned(root,role);try{if(processes.Length!=0)return true;}finally{Release(processes);}}
        return false;
    }
    static bool NoForeignPlayer(string root) {
        int session=CurrentSession();
        var candidates=Process.GetProcessesByName("JoyWallpaperPlayer");
        try{
            foreach(var p in candidates)try{
                if(Gone(p)||p.SessionId!=session)continue;
                var handle=p.Handle;
                if(!IsOwnedPath(root,"player",Image(p),session,session))return false;
            }catch{if(!Gone(p))return false;}
            return true;
        }finally{Release(candidates);}
    }

    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string cls,string title);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetWindowText(IntPtr h,StringBuilder b,int n);
    [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);
    [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll",SetLastError=true)]static extern bool PostMessage(IntPtr h,uint msg,IntPtr w,IntPtr l);
    [DllImport("user32.dll",SetLastError=true)]static extern bool PostThreadMessage(uint thread,uint msg,IntPtr w,IntPtr l);
    delegate bool EnumProc(IntPtr h,IntPtr l);
    [DllImport("user32.dll")]static extern bool EnumWindows(EnumProc e,IntPtr l);

    static bool StillOwned(string root,string role,Process p){
        if(Gone(p))return false;
        try{return IsOwnedPath(root,role,Image(p),CurrentSession(),p.SessionId);}catch{if(Gone(p))return false;throw;}
    }
    static IntPtr TrayHost(Process p,out uint thread,string caption){
        thread=0;IntPtr h=IntPtr.Zero;
        for(int i=0;i<1024;i++){
            h=FindWindowEx(new IntPtr(-3),h,null,caption);if(h==IntPtr.Zero)break;
            uint pid;uint t=GetWindowThreadProcessId(h,out pid);
            if(t!=0&&pid==(uint)p.Id){thread=t;return h;}
        }
        return IntPtr.Zero;
    }
    static bool RequestTrayShutdown(string root,Process p,bool allowLegacyQuit,string caption){
        if(!StillOwned(root,"trigger",p))return false;
        uint thread;IntPtr host=TrayHost(p,out thread,caption);
        if(host==IntPtr.Zero)return false;
        // New tray handles this message by cancelling timers and waiting for
        // its own in-flight work. Older trays safely ignore the unknown message.
        uint pid;uint currentThread=GetWindowThreadProcessId(host,out pid);
        if(pid!=(uint)p.Id||currentThread!=thread||!StillOwned(root,"trigger",p))return false;
        PostMessage(host,UpdateShutdownMessage,IntPtr.Zero,IntPtr.Zero);
        if(!allowLegacyQuit)return false;
        // Legacy-only fallback: tray is a message-loop process without a
        // visible main window. Once every selector/background UI has finished,
        // post WM_QUIT to the exact verified host's message thread, never Kill.
        var vi=FileVersionInfo.GetVersionInfo(ExpectedPath(root,"trigger"));
        var version=new Version(Math.Max(0,vi.FileMajorPart),Math.Max(0,vi.FileMinorPart),Math.Max(0,vi.FileBuildPart));
        if(version>=new Version(0,2,5))return false;
        if(AnyRole(root,"ui"))return false;
        currentThread=GetWindowThreadProcessId(host,out pid);
        return pid==(uint)p.Id&&currentThread==thread&&StillOwned(root,"trigger",p)&&PostThreadMessage(thread,WM_QUIT,IntPtr.Zero,IntPtr.Zero);
    }
    static void RequestUiClose(string root,Process p,string caption){
        if(!StillOwned(root,"ui",p))return;
        uint expected=(uint)p.Id;
        // Cooperative standalone tray host, if present; never treat an unidentified background UI as a tray.
        uint thread;IntPtr host=TrayHost(p,out thread,caption);if(host!=IntPtr.Zero){uint pid;GetWindowThreadProcessId(host,out pid);if(pid==expected&&StillOwned(root,"ui",p))PostMessage(host,UpdateShutdownMessage,IntPtr.Zero,IntPtr.Zero);}
        EnumWindows(delegate(IntPtr h,IntPtr unused){
            uint pid;GetWindowThreadProcessId(h,out pid);
            if(pid!=expected||!IsWindowVisible(h))return true;
            var b=new StringBuilder(256);GetWindowText(h,b,b.Capacity);
            string title=b.ToString();
            if(!(title.StartsWith("JoySpark",StringComparison.Ordinal)||title.StartsWith("Joy Duvar",StringComparison.Ordinal))||(!StillOwned(root,"ui",p)))return true;
            GetWindowThreadProcessId(h,out pid);
            if(pid==expected)PostMessage(h,WM_CLOSE,IntPtr.Zero,IntPtr.Zero);
            return true;
        },IntPtr.Zero);
    }
    static bool AnyRole(string root,string role){
        var list=Owned(root,role);try{return list.Length>0;}finally{Release(list);}
    }
    static bool SetStopEvent(string name){
        try{using(var ev=EventWaitHandle.OpenExisting(name)){ev.Set();return true;}}
        catch(WaitHandleCannotBeOpenedException){return false;}
    }
    static int Remaining(Stopwatch watch,int timeoutMs){return Math.Max(0,timeoutMs-(int)Math.Min(int.MaxValue,watch.ElapsedMilliseconds));}
    internal static bool StopPlayer(string root,int timeoutMs,out string error){
        error=null;var watch=Stopwatch.StartNew();
        try {
            do{
                var players=Owned(root,"player");
                try{
                    if(players.Length==0)return true;
                    bool scoped=SetStopEvent(PlayerStopName(root));
                    // The old event is session-wide. Only signal it if all
                    // same-session candidate players are verifiably this exact installation.
                    if(!scoped&&NoForeignPlayer(root))SetStopEvent(LegacyStop);
                    int left=Remaining(watch,timeoutMs);
                    if(left<=0)break;
                    foreach(var p in players){
                        if(!Gone(p))p.WaitForExit(Math.Min(100,Remaining(watch,timeoutMs)));
                        if(Remaining(watch,timeoutMs)<=0)break;
                    }
                }finally{Release(players);}
            }while(Remaining(watch,timeoutMs)>0);
            if(!AnyRole(root,"player"))return true;
            error="The installed live wallpaper player did not close safely. No files were changed.";
            return false;
        }catch(Exception e){error="Could not stop the installed live wallpaper safely: "+e.Message;return false;}
    }
    internal static bool StopForUpdate(string root,int timeoutMs,out string error){return StopForUpdateCore(root,timeoutMs,out error,"JoyWallpaperHotkey");}
    // Off-screen test fixtures use an unrelated unique host caption so they
    // cannot intercept anyone's real JoySpark tray/hotkey message.
    internal static bool StopForUpdateCore(string root,int timeoutMs,out string error,string caption){
        error=null;var watch=Stopwatch.StartNew();
        try{
            // Send new tray's cooperative stop promptly. Close selectors with
            // WM_CLOSE repeatedly; applying/importing windows reject closure until
            // their operations finish. Allow old tray's message-loop exit only
            // after all UI processes have finished. Never force a busy UI closed.
            do{
                var trays=Owned(root,"trigger");
                try{foreach(var p in trays)RequestTrayShutdown(root,p,false,caption);}finally{Release(trays);}
                var uis=Owned(root,"ui");
                try{foreach(var p in uis)RequestUiClose(root,p,caption);}finally{Release(uis);}
                if(!AnyRole(root,"ui")){
                    trays=Owned(root,"trigger");
                    try{foreach(var p in trays)RequestTrayShutdown(root,p,watch.ElapsedMilliseconds>=1500,caption);}finally{Release(trays);}
                    if(!AnyRole(root,"trigger")&&!AnyRole(root,"ui")){
                        if(!StopPlayer(root,Remaining(watch,timeoutMs),out error))return false;
                        if(!AnyOwned(root))return true;
                    }
                }
                int remaining=Remaining(watch,timeoutMs);
                if(remaining>0)Thread.Sleep(Math.Min(150,remaining));
            }while(Remaining(watch,timeoutMs)>0);
            error="JoySpark is finishing an action or did not close safely. No files were changed. Try Update again when the current action finishes.";
            return false;
        }catch(Exception e){error="Could not safely prepare JoySpark for update: "+e.Message;return false;}
    }
}
