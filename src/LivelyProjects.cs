using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
namespace JoyWallpaper {
 static class LivelyProjects {
  const long MaxZip=100L*1024*1024, MaxExpanded=300L*1024*1024, MaxFile=150L*1024*1024;
  const int MaxEntries=2000, MaxMeta=128*1024;
  static readonly HashSet<string> Denied=new HashSet<string>(StringComparer.OrdinalIgnoreCase){".exe",".dll",".com",".scr",".bat",".cmd",".msi",".msp",".ps1",".psm1",".vbs",".vbe",".jse",".wsf",".wsh",".lnk",".url",".hta",".cpl",".sys",".reg",".pif",".jar",".chm"};
  static readonly HashSet<string> Reserved=new HashSet<string>(StringComparer.OrdinalIgnoreCase){"CON","PRN","AUX","NUL","COM1","COM2","COM3","COM4","COM5","COM6","COM7","COM8","COM9","LPT1","LPT2","LPT3","LPT4","LPT5","LPT6","LPT7","LPT8","LPT9"};
  public static bool MotionExtension(string ext){return new[]{".mp4",".wmv",".m4v",".webm",".gif",".mov",".mkv",".avi",".mpeg",".mpg",".m2ts",".ogv",".ts"}.Contains(ext,StringComparer.OrdinalIgnoreCase);}
  static string Normalize(string raw){
   if(String.IsNullOrWhiteSpace(raw)||raw.Length>200||raw.IndexOf(':')>=0)throw new InvalidDataException("Invalid project path.");
   string s=raw.Replace('\\','/');
   if(s.StartsWith("/")||s.EndsWith("/")||s.Split('/').Any(x=>String.IsNullOrWhiteSpace(x)||x=="."||x==".."||x.EndsWith(".")||x.EndsWith(" ")||x.IndexOfAny(Path.GetInvalidFileNameChars())>=0||Reserved.Contains(x.Split('.')[0])))throw new InvalidDataException("Unsafe project path.");
   return s;
  }
  static string Under(string root,string relative){
   string prefix=Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;
   string path=Path.GetFullPath(Path.Combine(root,Normalize(relative).Replace('/',Path.DirectorySeparatorChar)));
   if(!path.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Path leaves project.");
   return path;
  }
  static Dictionary<string,object> Parse(string json){
   if(json.Length>MaxMeta)throw new InvalidDataException("Metadata too large.");
   return new JavaScriptSerializer{MaxJsonLength=MaxMeta,RecursionLimit=20}.Deserialize<Dictionary<string,object>>(json);
  }
  static string Text(Dictionary<string,object> obj,string key){object v;return obj.TryGetValue(key,out v)?v as string??"":"";}
  static bool Absolute(Dictionary<string,object> obj){object v;return obj.TryGetValue("IsAbsolutePath",out v)&&v is bool&&(bool)v;}
  static int TypeCode(Dictionary<string,object> obj){object v;return obj.TryGetValue("Type",out v)&&v is int?(int)v:-1;}
  static string ValidateMain(Dictionary<string,object> info){
   if(Absolute(info))throw new InvalidDataException("Only self-contained local packages are accepted.");
   string main=Normalize(Text(info,"FileName")),ext=Path.GetExtension(main);int type=TypeCode(info);
   bool isWeb=(type==1||type==2)&&(ext.Equals(".html",StringComparison.OrdinalIgnoreCase)||ext.Equals(".htm",StringComparison.OrdinalIgnoreCase));
   bool isMotion=(type==7&&MotionExtension(ext)&&!ext.Equals(".gif",StringComparison.OrdinalIgnoreCase))||(type==8&&ext.Equals(".gif",StringComparison.OrdinalIgnoreCase));
   if(!isWeb&&!isMotion)throw new InvalidDataException("ZIP must contain a local HTML, video or GIF wallpaper; program, URL, and game packages are not supported.");
   return main;
  }
  static string ReadBounded(ZipArchiveEntry e){if(e.Length>MaxMeta)throw new InvalidDataException("Metadata too large.");using(var s=e.Open())using(var r=new StreamReader(s,Encoding.UTF8,true)){char[] b=new char[MaxMeta+1];int n=r.ReadBlock(b,0,b.Length);if(n>MaxMeta)throw new InvalidDataException("Metadata too large.");return new string(b,0,n);}}
  public static Entry ReadProject(string dir){
   string meta=Under(dir,"LivelyInfo.json");if(!File.Exists(meta)||new FileInfo(meta).Length>MaxMeta)throw new InvalidDataException("LivelyInfo.json missing or too large.");
   var info=Parse(File.ReadAllText(meta));string main=Under(dir,ValidateMain(info));if(!File.Exists(main))throw new InvalidDataException("Main wallpaper file missing.");
   string thumb="",t=Text(info,"Thumbnail");
   if(!String.IsNullOrEmpty(t)){try{string p=Under(dir,t);if(File.Exists(p)&&new[]{".jpg",".jpeg",".png",".bmp",".gif",".webp"}.Contains(Path.GetExtension(p),StringComparer.OrdinalIgnoreCase))thumb=p;}catch{}}
   string name=Text(info,"Title");if(String.IsNullOrWhiteSpace(name))name=Path.GetFileName(dir);
   return new Entry{Path=dir,Name=String.Concat(name.Where(c=>!Char.IsControl(c)).Take(100)),Motion=true,Project=true,Thumb=thumb,PreviewPath=MotionExtension(Path.GetExtension(main))?main:""};
  }
  public static Entry ImportZip(string file,string root){
   var fi=new FileInfo(file);if(fi.Length<=0||fi.Length>MaxZip)throw new InvalidDataException("ZIP must be between 1 byte and 100 MB.");
   string projectRoot=Path.Combine(root,"Projects"),stagingRoot=Path.Combine(root,"ImportStaging");
   using(var z=ZipFile.OpenRead(file)){
    if(z.Entries.Count==0||z.Entries.Count>MaxEntries)throw new InvalidDataException("Too many archive entries.");
    var entries=new Dictionary<string,ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);long total=0;
    foreach(var e in z.Entries){
     string raw=e.FullName.Replace('\\','/');if(raw.EndsWith("/")){Normalize(raw.TrimEnd('/'));continue;}
     string name=Normalize(raw);if(Denied.Contains(Path.GetExtension(name)))throw new InvalidDataException("Executable or script launcher in archive.");
     if(entries.ContainsKey(name))throw new InvalidDataException("Duplicate archive entry.");
     if(e.Length<0||e.Length>MaxFile||total>MaxExpanded-e.Length)throw new InvalidDataException("Archive expansion limit exceeded.");
     total+=e.Length;entries.Add(name,e);
    }
    var metas=entries.Keys.Where(n=>String.Equals(Path.GetFileName(n),"LivelyInfo.json",StringComparison.OrdinalIgnoreCase)).ToList();
    if(metas.Count!=1)throw new InvalidDataException("Expected exactly one LivelyInfo.json.");
    string prefix=metas[0].Substring(0,metas[0].Length-"LivelyInfo.json".Length);
    if(prefix.Length>0&&entries.Keys.Any(x=>!x.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)))throw new InvalidDataException("Archive must contain one self-contained project.");
    var info=Parse(ReadBounded(entries[metas[0]]));string main=ValidateMain(info);
    if(!entries.ContainsKey(prefix+main))throw new InvalidDataException("Main wallpaper file is missing from ZIP.");
    // Validate all paths and conflicts before creating files. Never use general-purpose extract APIs.
    var relative=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    foreach(string path in entries.Keys)relative.Add(Normalize(path.Substring(prefix.Length)));
    foreach(string path in relative){string parent=path;while(parent.IndexOf('/')>=0){parent=parent.Substring(0,parent.LastIndexOf('/'));if(relative.Contains(parent))throw new InvalidDataException("File/directory conflict.");}}
    Directory.CreateDirectory(projectRoot);Directory.CreateDirectory(stagingRoot);
    string id="Lively-"+Guid.NewGuid().ToString("N"),stage=Under(stagingRoot,id),final=Under(projectRoot,id);
    Directory.CreateDirectory(stage);byte[] buffer=new byte[65536];long actualTotal=0;
    foreach(var pair in entries){
     string output=Under(stage,pair.Key.Substring(prefix.Length));Directory.CreateDirectory(Path.GetDirectoryName(output));
     using(var input=pair.Value.Open())using(var dest=new FileStream(output,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
      long bytes=0;int n;while((n=input.Read(buffer,0,buffer.Length))>0){bytes+=n;actualTotal+=n;if(bytes>pair.Value.Length||actualTotal>MaxExpanded)throw new InvalidDataException("Archive actual size exceeded declared limit.");dest.Write(buffer,0,n);}
      if(bytes!=pair.Value.Length)throw new InvalidDataException("Truncated archive entry.");
     }
    }
    ReadProject(stage);Directory.Move(stage,final);return ReadProject(final);
   }
  }
 }
}
