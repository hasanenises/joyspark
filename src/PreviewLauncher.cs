using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;
internal static class PreviewLauncher{
 [STAThread] static int Main(){
  string root=AppDomain.CurrentDomain.BaseDirectory;
  foreach(string name in new[]{"JoyWallpaperTrigger","JoyWallpaperPlayer","JoyWallpaperUI"})foreach(Process p in Process.GetProcessesByName(name)){
   using(p){try{if(!p.MainModule.FileName.StartsWith(root,StringComparison.OrdinalIgnoreCase)){MessageBox.Show("Exit the regular JoySpark from its tray icon before opening this separate preview. Your installed version will not be updated.","JoySpark Slideshow Preview",MessageBoxButtons.OK,MessageBoxIcon.Information);return 2;}}catch{MessageBox.Show("Close the running JoySpark before opening this preview.","JoySpark Slideshow Preview");return 2;}}
  }
  try{Process.Start(new ProcessStartInfo(Path.Combine(root,"JoyWallpaperTrigger.exe"),"--open"){UseShellExecute=false,CreateNoWindow=true});return 0;}
  catch(Exception e){MessageBox.Show(e.Message,"JoySpark Slideshow Preview");return 1;}
 }
}