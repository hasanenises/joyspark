using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Windows.Forms;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

[assembly: AssemblyProduct("JoySpark")]
[assembly: AssemblyTitle("JoySpark Setup")]
[assembly: AssemblyVersion(JoySparkSetup.CurrentVersion + ".0")]
[assembly: AssemblyFileVersion(JoySparkSetup.CurrentVersion + ".0")]

internal static class JoySparkSetup {
    // Bump this version to match the approved vMAJOR.MINOR.PATCH release tag.
    internal const string CurrentVersion="0.2.7";
    const string Payload = "JoySpark.Payload";
    static readonly string[] Required = { "JoyWallpaperTrigger.exe", "JoyWallpaperUI.exe", @"Independent\JoyWallpaperPlayer.exe", @"Independent\Microsoft.Web.WebView2.Core.dll", @"Independent\Microsoft.Web.WebView2.Wpf.dll", @"Independent\WebView2Loader.dll" };
    static readonly string[] Samples = {"Static","Motion","Thumbs"};
    static readonly string[] TransactionFiles = Required.Concat(new[]{"version.txt"}).ToArray();
    sealed class RollbackFailedException:IOException {public RollbackFailedException(string message,Exception inner):base(message,inner){}}
    // Do not follow directory junctions or symbolic links when updating user data.
    internal static void RejectReparse(string path) {
        string current = Path.GetFullPath(path);
        while (!String.IsNullOrEmpty(current)) {
            try {
                if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Unsafe linked installation path: " + current);
            } catch (FileNotFoundException) {} catch (DirectoryNotFoundException) {}
            string parent = Path.GetDirectoryName(current);
            if (String.IsNullOrEmpty(parent) || String.Equals(parent,current,StringComparison.OrdinalIgnoreCase)) break;
            current = parent;
        }
    }
    internal static string HashFile(string path) {
        using (var sha = SHA256.Create())
        using (var input = File.OpenRead(path))
            return Convert.ToBase64String(sha.ComputeHash(input));
    }
    internal static void VerifiedCopy(string source, string target, bool overwrite) {
        RejectReparse(source); RejectReparse(target);
        string expected = HashFile(source);
        File.Copy(source, target, overwrite);
        if (!String.Equals(expected, HashFile(target), StringComparison.Ordinal))
            throw new IOException("Installation file integrity check failed.");
    }
    static void Extract(string dir) {
        RejectReparse(dir);
        Directory.CreateDirectory(dir);
        using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(Payload))
        using (ZipArchive zip = new ZipArchive(stream, ZipArchiveMode.Read)) {
            string root = Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            foreach (ZipArchiveEntry entry in zip.Entries) {
                string path = Path.GetFullPath(Path.Combine(root, entry.FullName));
                if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new IOException("Invalid installer entry.");
                RejectReparse(path);
                if (String.IsNullOrEmpty(entry.Name)) { Directory.CreateDirectory(path); continue; }
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                entry.ExtractToFile(path, false);
            }
        }
        foreach (string p in Required) if (!File.Exists(Path.Combine(dir,p))) throw new IOException("Missing installation file: " + p);
        foreach (string p in Samples) if (!Directory.Exists(Path.Combine(dir,p)) || Directory.GetFiles(Path.Combine(dir,p),"*",SearchOption.AllDirectories).Length==0) throw new IOException("Missing wallpaper samples.");
        string marker=Path.Combine(dir,"version.txt");RejectReparse(marker);File.WriteAllText(marker,CurrentVersion);
    }
    static bool AppRunning(string dest) { return InstallationLifecycle.AnyOwned(dest); }
    static void Install(string stage, string dest) {
        RejectReparse(stage); RejectReparse(dest);
        foreach(string relative in TransactionFiles) {
            RejectReparse(Path.Combine(stage,relative));
            RejectReparse(Path.Combine(dest,relative));
        }
        if (!Directory.Exists(dest)) { Directory.Move(stage,dest); return; }
        if ((File.GetAttributes(dest)&FileAttributes.ReparsePoint)!=0 || !File.Exists(Path.Combine(dest,Required[0]))) throw new IOException("Existing folder is not a recognized JoySpark installation.");
        if (AppRunning(dest)) throw new IOException("JoySpark restarted during update. No running files will be replaced.");
        string backup=Path.Combine(Path.GetDirectoryName(stage), "rollback-"+Guid.NewGuid().ToString("N"));
        RejectReparse(backup);
        Directory.CreateDirectory(backup);
        var changed=new System.Collections.Generic.List<string>();
        var added=new System.Collections.Generic.List<string>();
        bool recovered = false;
        try {
            foreach(string relative in TransactionFiles) {
                string target=Path.Combine(dest,relative), source=Path.Combine(stage,relative), saved=Path.Combine(backup,relative);
                RejectReparse(target);
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                if(File.Exists(target)) {
                    Directory.CreateDirectory(Path.GetDirectoryName(saved));
                    VerifiedCopy(target,saved,false);
                    changed.Add(relative);
                } else added.Add(relative);
                VerifiedCopy(source,target,true);
            }
            // Preserve existing personal library, wallpapers and settings.
            recovered = true;
        } catch {
            try {
                foreach(string relative in changed) VerifiedCopy(Path.Combine(backup,relative),Path.Combine(dest,relative),true);
                foreach(string relative in added) {
                    string path = Path.Combine(dest,relative);
                    RejectReparse(path); File.Delete(path);
                }
                recovered = true;
            } catch (Exception rollbackError) {
                throw new RollbackFailedException("Update rollback failed. Recovery files preserved at: " + backup, rollbackError);
            }
            throw;
        } finally { if(recovered) { try { Directory.Delete(backup,true); } catch {} } }
    }
    static void Shortcut(string path,string target,string args) {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        Type type=Type.GetTypeFromProgID("WScript.Shell");
        object shell=Activator.CreateInstance(type);
        object link=null;
        try {
            link=type.InvokeMember("CreateShortcut",BindingFlags.InvokeMethod,null,shell,new object[]{path});
            Type lt=link.GetType();
            lt.InvokeMember("TargetPath",BindingFlags.SetProperty,null,link,new object[]{target});
            lt.InvokeMember("Arguments",BindingFlags.SetProperty,null,link,new object[]{args});
            lt.InvokeMember("WorkingDirectory",BindingFlags.SetProperty,null,link,new object[]{Path.GetDirectoryName(target)});
            lt.InvokeMember("IconLocation",BindingFlags.SetProperty,null,link,new object[]{target+",0"});
            lt.InvokeMember("Save",BindingFlags.InvokeMethod,null,link,null);
        } finally { if(link!=null) Marshal.FinalReleaseComObject(link); Marshal.FinalReleaseComObject(shell); }
    }
    // Remember an explicit setup choice; a missing old shortcut alone is not an opt-out.
    internal static bool StartWithWindowsByDefault(bool? savedChoice, bool windowsDisabled) {
        return !windowsDisabled && (!savedChoice.HasValue || savedChoice.Value);
    }
    const string RunKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
    const string Approved=@"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";
    const string StartupChoice="startup-choice.txt";
    internal static bool WindowsDisabled(byte[] state) {
        return state!=null && state.Length>0 && (state[0]==3 || state[0]==7);
    }
    static bool Disabled(string source,string name) {
        try { using(var key=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(Approved+source)) {
            return key!=null && WindowsDisabled(key.GetValue(name) as byte[]);
        }} catch { return false; }
    }
    static bool? ReadStartupChoice(string dest) {
        try {
            string p=Path.Combine(dest,StartupChoice);RejectReparse(p);
            var v=File.ReadAllText(p).Trim();
            if(v=="on")return true;if(v=="off")return false;
        } catch {}
        return null;
    }
    internal static string StartupCommand(string target) {
        return "\""+Path.GetFullPath(target)+"\"";
    }
    static bool StartupRegistered(string legacy,string target) {
        try{using(var key=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey)){if(key!=null&&String.Equals(key.GetValue("JoySpark") as string,StartupCommand(target),StringComparison.OrdinalIgnoreCase))return true;}}catch{}
        return File.Exists(legacy);
    }
    static void ConfigureStartup(string dest,string target,string legacy,bool enabled) {
        string choice=Path.Combine(dest,StartupChoice);
        RejectReparse(legacy);RejectReparse(choice);
        // Use one named per-user Run entry (both Win10 and Win11 expose that in Startup Apps).
        // Leave StartupApproved alone: the Windows user can enable/disable the item independently.
        using(var key=Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunKey)) {
            if(key==null)throw new IOException("Could not configure startup.");
            if(enabled) {
                var command=StartupCommand(target);
                key.SetValue("JoySpark",command,Microsoft.Win32.RegistryValueKind.String);
                if(!String.Equals(key.GetValue("JoySpark") as string,command,StringComparison.Ordinal))
                    throw new IOException("JoySpark startup entry could not be verified.");
            } else key.DeleteValue("JoySpark",false);
        }
        // Retire the old shortcut so that both startup mechanisms never launch the app.
        if(File.Exists(legacy))File.Delete(legacy);
        File.WriteAllText(choice,enabled?"on":"off");
        if(enabled&&Disabled("Run","JoySpark"))
            MessageBox.Show("JoySpark is registered for startup, but Windows has disabled it. Enable JoySpark in Task Manager > Startup apps.","JoySpark Setup",MessageBoxButtons.OK,MessageBoxIcon.Information);
    }
    static int SelfTest() {
        string root=Path.Combine(Path.GetTempPath(),"JoySparkSetupTest-"+Guid.NewGuid().ToString("N"));
        try {
            string stage=Path.Combine(root,"stage"), dest=Path.Combine(root,"target");
            Extract(stage); Install(stage,dest);
            foreach(string p in Required) if(!File.Exists(Path.Combine(dest,p))) return 2;
            string check=Path.Combine(root,"integrity-test.txt");
            File.WriteAllText(check,"integrity fixture");
            VerifiedCopy(check,check+".copy",false);
            if(HashFile(check)!=HashFile(check+".copy")) return 5;
            string marker=Path.Combine(dest,"user-settings.txt"); File.WriteAllText(marker,"preserve");File.WriteAllText(Path.Combine(dest,"startup-choice.txt"),"off");File.WriteAllText(Path.Combine(dest,"version.txt"),"0.0.1"); File.WriteAllText(Path.Combine(dest,"slideshow.txt"),"selected\n15"); File.WriteAllText(Path.Combine(dest,"slideshow-selection.txt"),"personal-wallpaper");
            Extract(stage); Install(stage,dest);
            if(File.ReadAllText(marker)!="preserve" || File.ReadAllText(Path.Combine(dest,"slideshow.txt"))!="selected\n15" || File.ReadAllText(Path.Combine(dest,"slideshow-selection.txt"))!="personal-wallpaper"||File.ReadAllText(Path.Combine(dest,"startup-choice.txt"))!="off"||File.ReadAllText(Path.Combine(dest,"version.txt"))!=CurrentVersion) return 3;
            // Simulate a late locked-file failure after the first binary changed.
            // The verified old file and version must both survive rollback.
            string failStage=Path.Combine(root,"stage-fail");Extract(failStage);
            string prior=Path.Combine(dest,Required[0]),locked=Path.Combine(dest,Required[1]);File.WriteAllText(prior,"old binary fixture");File.WriteAllText(Path.Combine(dest,"version.txt"),"0.0.2");
            using(var blocker=new FileStream(locked,FileMode.Open,FileAccess.Read,FileShare.None)){
                try{Install(failStage,dest);return 6;}catch(RollbackFailedException){return 7;}catch(IOException){}
            }
            if(File.ReadAllText(prior)!="old binary fixture"||File.ReadAllText(Path.Combine(dest,"version.txt"))!="0.0.2")return 8;
            string shortcut=Path.Combine(root,"JoySpark.lnk"); Shortcut(shortcut,Path.Combine(dest,Required[0]),"--open");
            if(!File.Exists(shortcut)) return 4;
            return 0;
        } catch { return 1; } finally { try{Directory.Delete(root,true);}catch{} }
    }
    static bool RestartTray(string dest,bool open) {
        try {
            string target=Path.Combine(dest,Required[0]);RejectReparse(target);if(!File.Exists(target))return false;
            // Existing tray's singleton prevents duplicates. Do not relaunch into
            // an update gate or an unresolved UI action.
            if(InstallationLifecycle.SetupInProgress(dest))return false;
            var ui=InstallationLifecycle.Owned(dest,"ui");try{if(ui.Length>0)return false;}finally{foreach(var process in ui)process.Dispose();}
            Process.Start(new ProcessStartInfo(target,open?"--open":"--resume-now"){UseShellExecute=false,CreateNoWindow=true});return true;
        }catch{return false;}
    }
    [STAThread] static int Main(string[] args) {
        if(Array.IndexOf(args,"--self-test")>=0) return SelfTest();
        Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
        string dest=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"JoyWallpaperSelector");
        // Versions before 0.2.7 closed themselves before opening the verified
        // installer. New versions keep playing until the actual Update click.
        bool legacyHandoff=Array.IndexOf(args,"--wait-for-exit")>=0,completed=false,busy=false,legacyRestored=false,allowLegacyRecovery=true;

        using(Form form=new Form()) {
            form.Text="JoySpark "+CurrentVersion+" Setup"; form.ClientSize=new Size(420,250); form.FormBorderStyle=FormBorderStyle.FixedDialog;
            form.MaximizeBox=false;form.MinimizeBox=false;form.StartPosition=FormStartPosition.CenterScreen;
            form.Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            bool upgrade=Directory.Exists(dest);
            var title=new Label{Text="JoySpark "+CurrentVersion,Font=new Font("Segoe UI",25,FontStyle.Bold),AutoSize=true,Location=new Point(25,20)};
            var sub=new Label{Text=upgrade?"Update your existing JoySpark without changing your wallpaper library or settings.":"Live Wallpaper Manager — your desktop, one shortcut away.",AutoSize=false,Size=new Size(365,42),Location=new Point(27,69),Font=new Font("Segoe UI",10)};
            var start=new CheckBox{Text="Start JoySpark when I sign in",AutoSize=true,Location=new Point(28,125)};
            string startup=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup),"JoySpark.lnk");
            var savedChoice=ReadStartupChoice(dest);string targetPath=Path.Combine(dest,Required[0]);
            bool disabled=Disabled("Run","JoySpark")||(!savedChoice.HasValue&&Disabled("StartupFolder","JoySpark.lnk"));
            start.Checked=upgrade?(!disabled&&(savedChoice.HasValue?savedChoice.Value:StartupRegistered(startup,targetPath))):StartWithWindowsByDefault(null,false);
            bool startupChanged=false;start.CheckedChanged+=(sender,e)=>startupChanged=true;
            string desktopPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),"JoySpark.lnk");
            var desktop=new CheckBox{Text="Create desktop shortcut",AutoSize=true,Location=new Point(28,151),Checked=!upgrade||File.Exists(desktopPath)};
            var install=new Button{Text=upgrade?"Update":"Install",Location=new Point(205,195),Size=new Size(90,32)};
            var cancel=new Button{Text="Cancel",Location=new Point(305,195),Size=new Size(90,32),DialogResult=DialogResult.Cancel};
            form.Controls.AddRange(new Control[]{title,sub,start,desktop,install,cancel});form.AcceptButton=install;form.CancelButton=cancel;
            form.FormClosing+=(sender,e)=>{if(busy)e.Cancel=true;};
            form.FormClosed+=(sender,e)=>{if(legacyHandoff&&!completed&&!legacyRestored&&allowLegacyRecovery&&upgrade)RestartTray(dest,false);};
            install.Click+=async (sender,e)=>{
                if(busy)return;
                string stage=Path.Combine(Path.GetDirectoryName(dest),".JoySparkSetup-"+Guid.NewGuid().ToString("N"));
                bool shutdownAttempted=false,wasActive=legacyHandoff,rollbackSafe=true,binariesInstalled=false;
                bool wantStartup=start.Checked,writeStartup=!upgrade||startupChanged,wantDesktop=desktop.Checked;
                busy=true;install.Enabled=cancel.Enabled=start.Enabled=desktop.Enabled=false;form.UseWaitCursor=true;
                string statusBefore=sub.Text;sub.Text="Preparing update and safely closing JoySpark…";
                try {
                    // Stage and verify all payloads before requesting shutdown.
                    await Task.Run(()=>{
                        Extract(stage);
                        bool created;using(var gate=new Mutex(false,InstallationLifecycle.SetupGateName(dest),out created)){
                            bool held=false;try{
                                try{held=gate.WaitOne(0);}catch(AbandonedMutexException){held=true;}
                                if(!held)throw new IOException("Another JoySpark update is already running.");
                                if(upgrade){
                                    RejectReparse(dest);if(!File.Exists(Path.Combine(dest,Required[0])))throw new IOException("Existing folder is not a recognized JoySpark installation.");
                                    wasActive=wasActive||AppRunning(dest);shutdownAttempted=wasActive;
                                    string error;if(!InstallationLifecycle.StopForUpdate(dest,60000,out error))throw new IOException(error);
                                }
                                try{Install(stage,dest);binariesInstalled=true;}catch(RollbackFailedException){rollbackSafe=false;throw;}
                            }finally{if(held)gate.ReleaseMutex();}
                        }
                    });
                    // Files and version marker are committed together. Post-copy
                    // shortcut issues must not be confused with a binary rollback.
                    string warning=null;string target=Path.Combine(dest,Required[0]);
                    try{
                        Shortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs),"JoySpark.lnk"),target,"--open");
                        if(wantDesktop) Shortcut(desktopPath,target,"--open");
                        if(writeStartup)ConfigureStartup(dest,target,startup,wantStartup);
                    }catch(Exception ex){warning="JoySpark was updated, but some shortcuts/startup settings could not be changed: "+ex.Message;}
                    bool restarted=RestartTray(dest,!upgrade);
                    completed=true;busy=false;
                    if(!restarted)warning=(warning==null?"":warning+"\n")+"JoySpark is installed. Open it from the Start menu to resume the selected wallpaper.";
                    if(warning!=null)MessageBox.Show(form,warning,"JoySpark Setup",MessageBoxButtons.OK,MessageBoxIcon.Information);
                    form.DialogResult=DialogResult.OK;form.Close();
                }catch(Exception ex){
                    if(!rollbackSafe)allowLegacyRecovery=false;
                    if(!binariesInstalled&&rollbackSafe&&shutdownAttempted&&wasActive){legacyRestored=RestartTray(dest,false);}
                    MessageBox.Show(form,ex.Message+(rollbackSafe?"":"\nThe old installation could not be fully restored; do not run mixed binaries."),"JoySpark Setup",MessageBoxButtons.OK,MessageBoxIcon.Error);
                }
                finally {
                    try{if(Directory.Exists(stage))Directory.Delete(stage,true);}catch{}
                    busy=false;install.Enabled=cancel.Enabled=start.Enabled=desktop.Enabled=true;form.UseWaitCursor=false;if(!completed)sub.Text=statusBefore;
                }
            };
            return form.ShowDialog()==DialogResult.OK?0:1;
        }
    }
}