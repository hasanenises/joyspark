using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Windows.Forms;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

[assembly: AssemblyProduct("JoySpark")]
[assembly: AssemblyTitle("JoySpark Setup")]
[assembly: AssemblyVersion(JoySparkSetup.CurrentVersion + ".0")]
[assembly: AssemblyFileVersion(JoySparkSetup.CurrentVersion + ".0")]

internal static class JoySparkSetup {
    // Bump this version to match the approved vMAJOR.MINOR.PATCH release tag.
    internal const string CurrentVersion="0.2.2";
    const string Payload = "JoySpark.Payload";
    static readonly string[] Required = { "JoyWallpaperTrigger.exe", "JoyWallpaperUI.exe", @"Independent\JoyWallpaperPlayer.exe", @"Independent\Microsoft.Web.WebView2.Core.dll", @"Independent\Microsoft.Web.WebView2.Wpf.dll", @"Independent\WebView2Loader.dll" };
    static readonly string[] Samples = {"Static","Motion","Thumbs"};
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
    }
    static bool AppRunning(string dest) {
        foreach(string name in new[]{"JoyWallpaperTrigger","JoyWallpaperUI","JoyWallpaperPlayer"}) {
            foreach(Process p in Process.GetProcessesByName(name)) using(p) {
                try { if(p.MainModule.FileName.StartsWith(dest.TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase)) return true; }
                catch { return true; }
            }
        }
        return false;
    }
    static void Install(string stage, string dest) {
        RejectReparse(stage); RejectReparse(dest);
        foreach(string relative in Required) {
            RejectReparse(Path.Combine(stage,relative));
            RejectReparse(Path.Combine(dest,relative));
        }
        if (!Directory.Exists(dest)) { Directory.Move(stage,dest); return; }
        if ((File.GetAttributes(dest)&FileAttributes.ReparsePoint)!=0 || !File.Exists(Path.Combine(dest,Required[0]))) throw new IOException("Existing folder is not a recognized JoySpark installation.");
        if (AppRunning(dest)) throw new IOException("Exit JoySpark from its tray icon, then try again.");
        string backup=Path.Combine(Path.GetDirectoryName(stage), "rollback-"+Guid.NewGuid().ToString("N"));
        RejectReparse(backup);
        Directory.CreateDirectory(backup);
        var changed=new System.Collections.Generic.List<string>();
        var added=new System.Collections.Generic.List<string>();
        bool recovered = false;
        try {
            foreach(string relative in Required) {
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
                throw new IOException("Update rollback failed. Recovery files preserved at: " + backup, rollbackError);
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
    // Fresh installs start with Windows; an upgrade preserves the user's existing choice.
    internal static bool StartWithWindowsByDefault(bool upgrade, bool startupShortcutExists) {
        return !upgrade || startupShortcutExists;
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
            string marker=Path.Combine(dest,"user-settings.txt"); File.WriteAllText(marker,"preserve"); File.WriteAllText(Path.Combine(dest,"slideshow.txt"),"selected\n15"); File.WriteAllText(Path.Combine(dest,"slideshow-selection.txt"),"personal-wallpaper");
            Extract(stage); Install(stage,dest);
            if(File.ReadAllText(marker)!="preserve" || File.ReadAllText(Path.Combine(dest,"slideshow.txt"))!="selected\n15" || File.ReadAllText(Path.Combine(dest,"slideshow-selection.txt"))!="personal-wallpaper") return 3;
            string shortcut=Path.Combine(root,"JoySpark.lnk"); Shortcut(shortcut,Path.Combine(dest,Required[0]),"--open");
            if(!File.Exists(shortcut)) return 4;
            return 0;
        } catch { return 1; } finally { try{Directory.Delete(root,true);}catch{} }
    }
    [STAThread] static int Main(string[] args) {
        if(Array.IndexOf(args,"--self-test")>=0) return SelfTest();
        Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
        string dest=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"JoyWallpaperSelector");
        // When the user opens a verified update, let the old tray app and player close gracefully.
        if(Array.IndexOf(args,"--wait-for-exit")>=0) {
            var wait=Stopwatch.StartNew();
            while(AppRunning(dest)&&wait.ElapsedMilliseconds<20000) System.Threading.Thread.Sleep(250);
            if(AppRunning(dest)) {
                MessageBox.Show("JoySpark is still running. Exit it from the tray, then reopen this installer.","JoySpark Setup",MessageBoxButtons.OK,MessageBoxIcon.Information);
                return 1;
            }
        }
        using(Form form=new Form()) {
            form.Text="JoySpark "+CurrentVersion+" Setup"; form.ClientSize=new Size(420,250); form.FormBorderStyle=FormBorderStyle.FixedDialog;
            form.MaximizeBox=false;form.MinimizeBox=false;form.StartPosition=FormStartPosition.CenterScreen;
            form.Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            bool upgrade=Directory.Exists(dest);
            var title=new Label{Text="JoySpark "+CurrentVersion,Font=new Font("Segoe UI",25,FontStyle.Bold),AutoSize=true,Location=new Point(25,20)};
            var sub=new Label{Text=upgrade?"Update your existing JoySpark without changing your wallpaper library or settings.":"Live Wallpaper Manager — your desktop, one shortcut away.",AutoSize=false,Size=new Size(365,42),Location=new Point(27,69),Font=new Font("Segoe UI",10)};
            var start=new CheckBox{Text="Start JoySpark when I sign in",AutoSize=true,Location=new Point(28,125)};
            string startup=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup),"JoySpark.lnk");
            start.Checked=StartWithWindowsByDefault(upgrade,File.Exists(startup));
            var desktop=new CheckBox{Text="Create desktop shortcut",AutoSize=true,Location=new Point(28,151),Checked=true};
            var install=new Button{Text=upgrade?"Update":"Install",Location=new Point(205,195),Size=new Size(90,32)};
            var cancel=new Button{Text="Cancel",Location=new Point(305,195),Size=new Size(90,32),DialogResult=DialogResult.Cancel};
            form.Controls.AddRange(new Control[]{title,sub,start,desktop,install,cancel});form.AcceptButton=install;form.CancelButton=cancel;
            install.Click+=(sender,e)=>{
                string stage=Path.Combine(Path.GetDirectoryName(dest),".JoySparkSetup-"+Guid.NewGuid().ToString("N"));
                install.Enabled=false;form.UseWaitCursor=true;
                try {
                    Extract(stage);Install(stage,dest);
                    File.WriteAllText(Path.Combine(dest,"version.txt"),CurrentVersion);
                    string target=Path.Combine(dest,Required[0]);
                    Shortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs),"JoySpark.lnk"),target,"--open");
                    if(desktop.Checked) Shortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),"JoySpark.lnk"),target,"--open");
                    if(start.Checked) Shortcut(startup,target,"");
                    else if(File.Exists(startup)) File.Delete(startup);
                    Process.Start(new ProcessStartInfo(target,"--open"){UseShellExecute=false,CreateNoWindow=true});
                    form.DialogResult=DialogResult.OK;form.Close();
                } catch(Exception ex) { MessageBox.Show(form,ex.Message,"JoySpark Setup",MessageBoxButtons.OK,MessageBoxIcon.Error); }
                finally {try{if(Directory.Exists(stage))Directory.Delete(stage,true);}catch{} install.Enabled=true;form.UseWaitCursor=false;}
            };
            return form.ShowDialog()==DialogResult.OK?0:1;
        }
    }
}