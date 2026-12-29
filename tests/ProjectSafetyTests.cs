using System;using System.IO;using System.IO.Compression;using System.Reflection;
class ProjectSafetyTests {
 static void Need(bool b,string label){if(!b)throw new Exception(label);}
 static void Add(ZipArchive z,string n,string data){using(var w=new StreamWriter(z.CreateEntry(n).Open()))w.Write(data);}
 static void Write(string p,int type,string name,string body,bool duplicate=false,string folder=""){
  using(var z=ZipFile.Open(p,ZipArchiveMode.Create)){Add(z,folder+"LivelyInfo.json","{\"Title\":\"Fixture\",\"Type\":"+type+",\"FileName\":\"index.html\"}");Add(z,folder+name,body);if(duplicate)Add(z,folder+name,body);}
 }
 [STAThread]static int Main(){try{
  string here=AppDomain.CurrentDomain.BaseDirectory,work=Path.Combine(Path.GetTempPath(),"JoyWallpaperTest-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(work);
  var a=Assembly.LoadFrom(Path.Combine(here,"JoyWallpaperUI.exe"));var m=a.GetType("JoyWallpaper.LivelyProjects",true).GetMethod("ImportZip",BindingFlags.Public|BindingFlags.Static);
  string zip=Path.Combine(work,"good.zip");Write(zip,1,"index.html","<html><body>Original test</body></html>");Need(m.Invoke(null,new object[]{zip,work})!=null,"valid local package");
  string wrap=Path.Combine(work,"wrapped.zip");Write(wrap,1,"index.html","<html>Wrapped test</html>",false,"project/");Need(m.Invoke(null,new object[]{wrap,work})!=null,"single folder package");
  int count=0;string[] names={"../outside.html","C:/escape.html","danger.exe","index.html","index.html","not-main.html"};
  int[] types={1,1,1,0,1,1};
  for(int i=0;i<names.Length;i++){string bad=Path.Combine(work,"bad-"+i+".zip");Write(bad,types[i],names[i],"test",i==4);try{m.Invoke(null,new object[]{bad,work});}catch(TargetInvocationException){count++;}}
  Need(count==6,"reject unsafe packages");Console.WriteLine("PASS: 2 safe project fixtures, 6 invalid archives rejected. No wallpaper executed.");return 0;
 }catch(Exception e){Console.WriteLine(e);return 1;}}
}
