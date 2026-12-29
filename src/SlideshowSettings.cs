using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

internal sealed class SlideshowSettings {
 public string Mode="off";
 public int Minutes=5;
 public static readonly string[] Modes={"off","static","live","mixed","selected"};
 public static readonly int[] Intervals={1,5,10,15,30,60};
 public static SlideshowSettings Parse(string text) {
  var result=new SlideshowSettings();var lines=(text??"").Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries);
  if(lines.Length>=1&&Modes.Contains(lines[0],StringComparer.OrdinalIgnoreCase))result.Mode=lines[0].ToLowerInvariant();
  int n;if(lines.Length>=2&&Int32.TryParse(lines[1],out n)&&Intervals.Contains(n))result.Minutes=n;
  return result;
 }
 public static SlideshowSettings Load(string root){try{return Parse(File.ReadAllText(Path.Combine(root,"slideshow.txt")));}catch{return new SlideshowSettings();}}
 public void Save(string root){WriteAtomic(Path.Combine(root,"slideshow.txt"),Mode+"\n"+Minutes+"\n");}
 public static HashSet<string> ReadSelection(string root){try{return new HashSet<string>(File.ReadLines(Path.Combine(root,"slideshow-selection.txt")).Where(p=>!String.IsNullOrWhiteSpace(p)).Select(p=>p.Trim()),StringComparer.OrdinalIgnoreCase);}catch{return new HashSet<string>(StringComparer.OrdinalIgnoreCase);}}
 public static void SaveSelection(string root,IEnumerable<string> files){WriteAtomic(Path.Combine(root,"slideshow-selection.txt"),String.Join("\n",files.Distinct(StringComparer.OrdinalIgnoreCase))+"\n");}
 static void WriteAtomic(string path,string content){string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";try{File.WriteAllText(temp,content);if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);}finally{if(File.Exists(temp))File.Delete(temp);}}
 public static bool Includes(string mode,bool motion,bool project,bool selected){if(project)return false;switch(mode){case "static":return !motion;case "live":return motion;case "mixed":return true;case "selected":return selected;default:return false;}}
 public static bool SameFile(string a,string b){try{return String.Equals(Path.GetFullPath(a),Path.GetFullPath(b),StringComparison.OrdinalIgnoreCase);}catch{return false;}}
 public static T Pick<T>(IEnumerable<T> entries,Func<T,string> path,string current,Random random) where T:class {
  var choices=entries.Where(x=>!SameFile(path(x),current)).ToList();return choices.Count==0?null:choices[random.Next(choices.Count)];
 }
 public static bool IsDue(string mode,DateTime now,DateTime due,bool busy){return mode!="off"&&!busy&&now>=due;}
}
