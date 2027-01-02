using System;
using System.IO;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
namespace JoyWallpaper {
 // One continuously displayed bitmap. Short clips are decoded once, not seeked or
 // re-opened at loop boundaries. Longer clips use a fixed prefetch ring.
 sealed class BufferedLoop:IDisposable{
  sealed class Frame{public byte[] Data;public long Due,Local,Duration,Loop;}
  [StructLayout(LayoutKind.Sequential)]struct MemStatus{public uint Size,Load;public ulong TotalPhys,AvailPhys,TotalPage,AvailPage,TotalVirtual,AvailVirtual,AvailExtendedVirtual;}
  [DllImport("kernel32.dll")]static extern bool GlobalMemoryStatusEx(ref MemStatus s);
  readonly Grid host;readonly int renderW,renderH,capFps;readonly string path;readonly Action<int,int> opened;readonly Action<Exception> failed;readonly Action<string> log;
  readonly Stopwatch clock=new Stopwatch();readonly DispatcherTimer timer;
  volatile bool disposed,cancelDecode;bool started;Thread worker;SmoothLoop fallback;WriteableBitmap bitmap;Image surface;
  List<Frame> cache;BlockingCollection<Frame> queue;ConcurrentQueue<byte[]> free;Frame pending;
  long period,lastLoop=-1,lastShown,shown,dropped;int width,height,stride,startupCount,lastIndex=-1;
  bool ready,ringStarved;long lastStarveLog=-20000000;
  public TimeSpan Position{get{return fallback!=null?fallback.Position:TimeSpan.FromTicks(Math.Max(0,lastShown));}}
  public BufferedLoop(Grid grid,string file,Action<int,int> onOpen,Action<Exception> onFail,Action<string> onLog,int targetWidth=0,int targetHeight=0,int targetFps=0){
   host=grid;path=file;opened=onOpen;failed=onFail;log=onLog;renderW=targetWidth;renderH=targetHeight;capFps=targetFps;
   timer=new DispatcherTimer(DispatcherPriority.Render){Interval=TimeSpan.FromMilliseconds(12)};timer.Tick+=(s,e)=>Tick();
  }
  void Log(string s){if(log!=null)log(s);}
  public void Start(){if(started||disposed)return;started=true;worker=new Thread(Decode);worker.IsBackground=true;worker.SetApartmentState(ApartmentState.MTA);worker.Start();}
  void Post(Action a){try{host.Dispatcher.BeginInvoke(a,DispatcherPriority.Normal);}catch{}}
  static long Budget(){var m=new MemStatus{Size=(uint)Marshal.SizeOf(typeof(MemStatus))};if(!GlobalMemoryStatusEx(ref m))return 0;return (long)Math.Min(256UL*1024*1024,m.AvailPhys/8);}
  MfFrames OpenDecoder(){
   MfFrames probe=null;
   try{probe=new MfFrames(path,true,true,renderW,renderH,capFps);byte[] first=new byte[probe.FrameBytes];long ts,d;
    if(!probe.Read(first,out ts,out d))throw new IOException("GPU reader returned no frame.");
    probe.Rewind();Log("D3D11 video device enabled; output "+probe.Width+"x"+probe.Height+" @ "+(10000000.0/probe.FrameTicks).ToString("F1")+" FPS");return probe;
   }catch(Exception ex){if(probe!=null)probe.Dispose();Log("D3D11 decoder unavailable: "+ex.Message);}
   try{return new MfFrames(path,true,true);}catch(Exception ex){Log("Native-size GPU fallback unavailable: "+ex.Message);}try{return new MfFrames(path,true,false,renderW,renderH,capFps);}catch(Exception ex){Log("Advanced decoder unavailable: "+ex.Message);return new MfFrames(path,false,false);}
  }
  void Decode(){
   try{using(var mf=OpenDecoder()){
    width=mf.Width;height=mf.Height;
    long budget=Budget(),estimate=mf.DurationTicks>0?(mf.DurationTicks/mf.FrameTicks+3)*(long)width*height*3:long.MaxValue;
    if(estimate<=budget&&mf.DurationTicks<=200000000&&budget>0){
     var list=DecodeCache(mf,budget);if(disposed)return; if(list!=null)SmoothCache(list,mf.FrameTicks);
     if(list!=null){long total=list[list.Count-1].Due+list[list.Count-1].Duration;Post(()=>{if(disposed)return;cache=list;period=total;stride=width*3;CreateSurface(PixelFormats.Bgr24);DrawCache(0);clock.Start();timer.Start();Log("Frame cache ready "+list.Count+" frames, "+(list.Count*(long)stride*height/1048576)+" MiB");SignalReady();});return;}
     mf.Rewind();
    }
    Stream(mf);
   }}catch(Exception ex){if(!disposed)Post(()=>UseFallback(ex));}
  }
  List<Frame> DecodeCache(MfFrames mf,long budget){
   var list=new List<Frame>();var raw=new byte[mf.FrameBytes];long first=0,last=-1;int size=checked(width*height*3);long ts,d;
   var cacheWarmup=Stopwatch.StartNew();
   while(!disposed&&!cancelDecode&&mf.Read(raw,out ts,out d)){
    // Avoid decoding an entire video before showing it on slow systems. The ordinary
    // frame ring uses the same decoder, dimensions, and frame timestamps.
    if(cacheWarmup.ElapsedMilliseconds>=750||(list.Count+1L)*size>budget||list.Count>=1200){list.Clear();return null;}
    if(list.Count==0)first=ts;long local=ts-first;if(local<=last)local=last+mf.FrameTicks;
    var b=new byte[size];for(int i=0,j=0;i<raw.Length;i+=4,j+=3){b[j]=raw[i];b[j+1]=raw[i+1];b[j+2]=raw[i+2];}
    list.Add(new Frame{Data=b,Due=local,Local=local,Duration=d});last=local;
   }
   return list.Count>1?list:null;
  }
  // Overlap the end and beginning, preserving one continuous picture.
  static long Overlap(long duration,long frame){return duration>=frame*8?Math.Min(6500000L,duration/5):0;}
  static int Ease(double value){value=Math.Max(0,Math.Min(1,value));return (int)Math.Round(256*value*value*(3-2*value));}
  internal static unsafe void Mix32(byte[] tail,byte[] head,int alpha){
   if(alpha<=0)return;if(alpha>=256){Buffer.BlockCopy(head,0,tail,0,tail.Length);return;}
   uint beta=(uint)(256-alpha);
   fixed(byte* t=tail,h=head){
    uint* a=(uint*)t;uint* b=(uint*)h;
    for(int i=0;i<tail.Length/4;i++){
     uint x=a[i],y=b[i];
     uint rb=(((x&0x00ff00ffu)*beta+(y&0x00ff00ffu)*(uint)alpha)>>8)&0x00ff00ffu;
     uint g=(((x&0x0000ff00u)*beta+(y&0x0000ff00u)*(uint)alpha)>>8)&0x0000ff00u;
     a[i]=rb|g|0xff000000u;
    }
   }
  }
  static byte[] Small(byte[] src,int w,int h,int bpp){
   byte[] dst=new byte[40*24*3];int k=0;
   for(int y=0;y<24;y++)for(int x=0;x<40;x++){
    int i=((y*h/24)*w+x*w/40)*bpp;dst[k++]=src[i];dst[k++]=src[i+1];dst[k++]=src[i+2];
   }return dst;
  }
  static double Difference(byte[] x,byte[] y){long s=0;for(int i=0;i<x.Length;i++)s+=Math.Abs(x[i]-y[i]);return (double)s/x.Length;}
  sealed class LoopDecision{
   public double Jump,Typical;public long Period;
   public bool Natural{get{return Jump<=Math.Max(.6,Typical*1.25);}}
   // A clean seam is identity. Otherwise the overlap grows with the relative discontinuity.
   public long BlendTicks{get{if(Natural)return 0;double ratio=Jump/Math.Max(.6,Typical*1.25);return (long)(2500000+4000000*Math.Min(1,Math.Max(0,(ratio-1)/2)));}}
  }
  static string DecisionPathFor(string path){
   var f=new FileInfo(path);string key=f.FullName.ToUpperInvariant()+"|"+f.Length+"|"+f.LastWriteTimeUtc.Ticks;
   using(var sha=System.Security.Cryptography.SHA256.Create()){
    string id=BitConverter.ToString(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(key))).Replace("-","");
    return Path.Combine(Path.GetDirectoryName(AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar)), "SmartLoopCache",id+".txt");
   }
  }
  string DecisionPath(){return DecisionPathFor(path);}
  static LoopDecision ReadDecisionFor(string path){
   try{var v=File.ReadAllText(DecisionPathFor(path)).Split('|');if(v.Length!=4||v[0]!="2")return null;
    var c=System.Globalization.CultureInfo.InvariantCulture;
    var a=new LoopDecision{Jump=double.Parse(v[1],c),Typical=double.Parse(v[2],c),Period=long.Parse(v[3],c)};
    return a.Jump>=0&&a.Jump<=255&&a.Typical>=0&&a.Typical<=255&&a.Period>0?a:null;
   }catch{return null;}
  }
  LoopDecision ReadDecision(){return ReadDecisionFor(path);}
  internal static bool KnownSmart(string file,out long period,out long overlap){var d=ReadDecisionFor(file);period=d==null?0:d.Period;overlap=d==null?0:d.BlendTicks;return d!=null;}
  void SaveDecision(LoopDecision a){SaveDecisionFor(path,a);}
  static void SaveDecisionFor(string path,LoopDecision a){
   try{var f=DecisionPathFor(path);Directory.CreateDirectory(Path.GetDirectoryName(f));var c=System.Globalization.CultureInfo.InvariantCulture;
    File.WriteAllText(f,"2|"+a.Jump.ToString("R",c)+"|"+a.Typical.ToString("R",c)+"|"+a.Period.ToString(c));}catch{}
  }
  static LoopDecision Decide(byte[] first,byte[] last,List<double> changes,long period){
   if(first==null||last==null||changes.Count<3||period<=0)return null;
   changes.Sort();return new LoopDecision{Jump=Difference(first,last),Typical=changes[(int)((changes.Count-1)*.95)],Period=period};
  }
  void Describe(LoopDecision d,string source){
   if(d==null){Log("Smart Loop: analyzing first cycle without alteration");return;}
   Log("Smart Loop "+source+": seam="+d.Jump.ToString("F2")+" normal="+d.Typical.ToString("F2")+" natural="+d.Natural+" overlap="+(d.BlendTicks/10000)+"ms");
  }
  // Bounded same-decoder probe. If seeking is slow or unavailable, analyze the first
  // ordinary pass; never guess a blend for an unclassified natural source.
  LoopDecision ProbeSeam(MfFrames mf){return ProbeSeam(mf,()=>disposed,Log);}
  static LoopDecision ProbeSeam(MfFrames mf,Func<bool> canceled,Action<string> logger){
   if(mf.DurationTicks<=0)return null;
   var timer=Stopwatch.StartNew();byte[] raw=new byte[mf.FrameBytes];long ts,d,firstTs=0,lastTs=0,lastD=0;
   try{
    if(!mf.Read(raw,out ts,out d))return null;firstTs=ts;
    byte[] first=Small(raw,mf.Width,mf.Height,4),last=first;var changes=new List<double>();
    for(int i=0;i<12&&!canceled()&&timer.ElapsedMilliseconds<3000;i++){if(!mf.Read(raw,out ts,out d))break;var v=Small(raw,mf.Width,mf.Height,4);changes.Add(Difference(last,v));last=v;}
    mf.SeekTo(Math.Max(0,mf.DurationTicks-12000000));last=null;
    bool eof=false;for(int i=0;i<300&&!canceled()&&timer.ElapsedMilliseconds<3000;i++){
     if(!mf.Read(raw,out ts,out d)){eof=true;break;}
     var v=Small(raw,mf.Width,mf.Height,4);if(last!=null)changes.Add(Difference(last,v));last=v;lastTs=ts;lastD=d;
    }
    if(!eof)return null;
    return Decide(first,last,changes,lastTs-firstTs+lastD);
   }catch(Exception e){if(logger!=null)logger("Smart Loop probe deferred: "+e.Message);return null;}
   finally{mf.Rewind();}
  }
  internal static bool PrepareSmart(string file,MfFrames mf,Func<bool> canceled,Action<string> logger,out long period,out long overlap){
   var d=ReadDecisionFor(file);if(d==null){d=ProbeSeam(mf,canceled,logger);if(d!=null&&!canceled())SaveDecisionFor(file,d);}
   period=d==null?0:d.Period;overlap=d==null?0:d.BlendTicks;return d!=null&&!canceled();
  }
  void SmoothCache(List<Frame> list,long frameTicks){
   var jumps=new List<double>();byte[] first=Small(list[0].Data,width,height,3),previous=first;
   for(int i=1;i<list.Count;i++){var current=Small(list[i].Data,width,height,3);jumps.Add(Difference(previous,current));previous=current;}
   var result=Decide(first,previous,jumps,list[list.Count-1].Due+list[list.Count-1].Duration);
   Describe(result,"cache");if(result==null)return;SaveDecision(result);if(result.Natural)return;
   int n=Math.Min(list.Count/5,(int)(result.BlendTicks/frameTicks));if(n<2)return;
   int start=list.Count-n;
   for(int i=0;i<n;i++){
    int alpha=Ease((double)(i+1)/n),beta=256-alpha;byte[] tail=list[start+i].Data,head=list[i].Data;
    for(int j=0;j<tail.Length;j++)tail[j]=(byte)((tail[j]*beta+head[j]*alpha+128)>>8);
   }
   list.RemoveRange(0,n);long startTime=list[0].Due;
   foreach(var f in list){f.Due-=startTime;f.Local-=startTime;}
   Log("Cached Smart Loop overlap: "+n+" frames");
  }
  void Stream(MfFrames mf){
   const int maxBytes=96*1024*1024;
   var decision=ReadDecision();if(decision==null){decision=ProbeSeam(mf);if(decision!=null)SaveDecision(decision);}
   Describe(decision,"initial");
   int cap=Math.Max(4,Math.Min(30,maxBytes/mf.FrameBytes));startupCount=Math.Max(3,Math.Min(cap-1,16));stride=mf.RowBytes;
   queue=new BlockingCollection<Frame>(cap);free=new ConcurrentQueue<byte[]>();for(int i=0;i<cap+2;i++)free.Enqueue(new byte[mf.FrameBytes]);
   Post(()=>{if(disposed)return;CreateSurface(PixelFormats.Bgr32);timer.Start();Log("Frame ring ready, capacity "+cap);});
   int headLimit=Math.Min((int)(6500000L/mf.FrameTicks),(int)(Math.Min(96L*1024*1024,Math.Max(0,Budget()/2))/mf.FrameBytes));
   if(mf.DurationTicks>0)headLimit=Math.Min(headLimit,(int)(mf.DurationTicks/mf.FrameTicks/5));
   if(decision!=null)headLimit=Math.Min(headLimit,(int)(decision.BlendTicks/mf.FrameTicks));
   var head=new List<byte[]>();var changes=new List<double>();byte[] firstSmall=null,prevSmall=null;
   long offset=0,cycle=0,first=0,last=-1,dur=mf.FrameTicks,absoluteFirst=-1,periodGuess=decision==null?mf.DurationTicks:decision.Period;
   int n=0,mixed=0,skip=0;
   while(!disposed&&!cancelDecode){
    byte[] bytes;
    if(!free.TryDequeue(out bytes)){Thread.Sleep(6);continue;}
    long ts,d;if(!mf.Read(bytes,out ts,out d)){
     free.Enqueue(bytes);if(n<2)throw new IOException("Video loop too short.");
     if(cycle==0){
      periodGuess=first-absoluteFirst+last+dur;
      if(decision==null){
       decision=Decide(firstSmall,prevSmall,changes,periodGuess);Describe(decision,"measured");
       if(decision!=null){SaveDecision(decision);headLimit=Math.Min(headLimit,(int)(decision.BlendTicks/mf.FrameTicks));if(head.Count>headLimit)head.RemoveRange(headLimit,head.Count-headLimit);}
      }
     }
     offset=checked(offset+last+dur);cycle++;skip=mixed;
     if(mixed>0)Log("Smart Loop overlap wrap: "+mixed+" frames; one decoder");
     if(decision!=null&&decision.Natural)head.Clear();
     mf.Rewind();n=0;last=-1;mixed=0;continue;
    }
    if(absoluteFirst<0)absoluteFirst=ts;
    if(skip>0){skip--;free.Enqueue(bytes);continue;}
    if(n==0)first=ts;
    long local=ts-first;if(local<=last)local=last+mf.FrameTicks;
    if(cycle==0){
     if(head.Count<headLimit){var copy=new byte[bytes.Length];Buffer.BlockCopy(bytes,0,copy,0,bytes.Length);head.Add(copy);}
     if(decision==null){byte[] tiny=Small(bytes,width,height,4);if(firstSmall==null)firstSmall=tiny;
      if(prevSmall!=null&&changes.Count<2400)changes.Add(Difference(prevSmall,tiny));prevSmall=tiny;}
    }
    int count=head.Count;
    long fadeStart=periodGuess-count*mf.FrameTicks;
    if(decision!=null&&!decision.Natural&&count>=2&&head.Count==headLimit&&periodGuess>0&&ts-absoluteFirst+mf.FrameTicks/2>=fadeStart&&mixed<count){
     int alpha=Ease((double)(mixed+1)/count);Mix32(bytes,head[mixed],alpha);mixed++;
    }
    var f=new Frame{Data=bytes,Due=checked(offset+local),Local=local,Duration=d,Loop=cycle};
    while(!disposed&&!cancelDecode&&!queue.TryAdd(f,80)){}
    if(disposed||cancelDecode)return;last=local;dur=d;n++;
   }
  }
  void CreateSurface(PixelFormat format){bitmap=new WriteableBitmap(width,height,96,96,format,null);surface=new Image{Source=bitmap,Stretch=Stretch.UniformToFill,IsHitTestVisible=false};Panel.SetZIndex(surface,3);host.Children.Add(surface);}
  void Draw(Frame f){bitmap.WritePixels(new Int32Rect(0,0,width,height),f.Data,stride,0);lastShown=f.Local;shown++;}
  void SignalReady(){if(ready)return;ready=true;if(opened!=null)opened(width,height);}
  void DrawCache(int index){if(lastIndex==index)return;Draw(cache[index]);lastIndex=index;}
  void Tick(){
   if(disposed||fallback!=null||bitmap==null)return;
   try{
    if(cache!=null){
     long now=clock.Elapsed.Ticks,loop=now/period,local=now%period;int lo=0,hi=cache.Count-1;
     while(lo<hi){int mid=(lo+hi+1)/2;if(cache[mid].Due<=local)lo=mid;else hi=mid-1;}
     if(lastLoop<0)lastLoop=loop;
     else if(loop!=lastLoop){Log("Cached loop wrap, presented="+shown+" skipped="+dropped);lastLoop=loop;lo=0;}
     if(lastIndex>=0&&lo!=lastIndex){int step=(lo-lastIndex+cache.Count)%cache.Count;if(step>1)dropped+=step-1;}
     DrawCache(lo);return;
    }
    if(queue==null)return;
    if(!ready){
     if(queue.Count<startupCount)return;
     if(!queue.TryTake(out pending))return;
     Draw(pending);free.Enqueue(pending.Data);lastLoop=pending.Loop;pending=null;clock.Start();SignalReady();return;
    }
    if(pending==null&&!queue.TryTake(out pending)){
     if(!ringStarved){ringStarved=true;if(clock.Elapsed.Ticks-lastStarveLog>=20000000){lastStarveLog=clock.Elapsed.Ticks;Log("Frame ring temporarily empty; retaining previous frame");}}return;
    }
    ringStarved=false;long due=clock.Elapsed.Ticks;Frame chosen=null;
    while(pending!=null&&pending.Due<=due){
     if(chosen!=null){free.Enqueue(chosen.Data);dropped++;}
     chosen=pending;pending=null;queue.TryTake(out pending);
    }
    if(chosen!=null){if(chosen.Loop!=lastLoop){Log("Ring loop wrap, presented="+shown+" skipped="+dropped);lastLoop=chosen.Loop;}Draw(chosen);free.Enqueue(chosen.Data);}
   }catch(Exception ex){UseFallback(ex);}
  }
  void UseFallback(Exception e){
   if(disposed||fallback!=null)return;cancelDecode=true;Log("Buffered playback fallback: "+e.Message);
   timer.Stop();clock.Stop();if(surface!=null)host.Children.Remove(surface);surface=null;bitmap=null;cache=null;pending=null;
   fallback=new SmoothLoop(host,path,(w,h)=>{if(!ready){ready=true;if(opened!=null)opened(w,h);}},failed,log);fallback.Start();
  }
  public void Dispose(){if(disposed)return;disposed=true;timer.Stop();clock.Stop();if(surface!=null)host.Children.Remove(surface);surface=null;bitmap=null;cache=null;pending=null;if(fallback!=null)fallback.Dispose();fallback=null;}
 }
}






