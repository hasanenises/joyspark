using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
internal static class SlideshowTests {
 static void Check(bool ok,string msg){if(!ok)throw new Exception(msg);}
 static int Main(){
  string root=Path.Combine(Path.GetTempPath(),"JoySpark-Slideshow-"+Guid.NewGuid().ToString("N"));
  try{
   Directory.CreateDirectory(root);var d=SlideshowSettings.Load(root);Check(d.Mode=="off"&&d.Minutes==5,"default off");
   Check(SlideshowSettings.Parse("invalid\n999").Mode=="off"&&SlideshowSettings.Parse("invalid\n999").Minutes==5,"invalid settings");
   d.Mode="selected";d.Minutes=15;d.Save(root);var reread=SlideshowSettings.Load(root);Check(reread.Mode=="selected"&&reread.Minutes==15,"settings persisted");
   d.Mode="live";d.Save(root);Check(SlideshowSettings.Load(root).Mode=="live","replace existing settings");
   string one=Path.Combine(root,"One.jpg"),two=Path.Combine(root,"Two.mp4");
   SlideshowSettings.SaveSelection(root,new[]{one,two,one});var picked=SlideshowSettings.ReadSelection(root);Check(picked.Count==2&&picked.Contains(one)&&picked.Contains(two.ToUpperInvariant()),"selection persisted/deduplicated");
   Check(!SlideshowSettings.Includes("off",false,false,true),"off excludes");
   Check(SlideshowSettings.Includes("static",false,false,false)&&!SlideshowSettings.Includes("static",true,false,true),"static mode");
   Check(SlideshowSettings.Includes("live",true,false,false)&&!SlideshowSettings.Includes("live",false,false,true),"live mode");
   Check(SlideshowSettings.Includes("mixed",true,false,false)&&SlideshowSettings.Includes("mixed",false,false,false),"mixed mode");
   Check(SlideshowSettings.Includes("selected",true,false,true)&&SlideshowSettings.Includes("selected",false,false,true)&&!SlideshowSettings.Includes("selected",false,false,false),"selected mode");
   Check(!SlideshowSettings.Includes("mixed",true,true,true)&&!SlideshowSettings.Includes("selected",true,true,true),"web project never cycles");
   var paths=new[]{one,two};var rng=new Random(42);for(int n=0;n<1000;n++)Check(SlideshowSettings.Pick(paths,p=>p,one,rng)==two,"never immediately repeat");
   Check(SlideshowSettings.Pick(new[]{one},p=>p,one,rng)==null,"single current item is idle");
   Check(SlideshowSettings.Pick(new string[0],p=>p,one,rng)==null,"empty list idle");
   DateTime now=DateTime.UtcNow;Check(!SlideshowSettings.IsDue("off",now,now,false),"off timer");
   Check(!SlideshowSettings.IsDue("live",now,now,true),"busy pause");
   Check(!SlideshowSettings.IsDue("static",now,now.AddMinutes(1),false)&&SlideshowSettings.IsDue("mixed",now,now,false),"interval gate");
   Console.WriteLine("Slideshow settings, selection and timer rules passed.");return 0;
  }catch(Exception e){Console.Error.WriteLine(e);return 1;}finally{try{Directory.Delete(root,true);}catch{}}
 }
}