using System;using System.Collections.Generic;using System.Collections.Concurrent;using System.Diagnostics;using System.Runtime.InteropServices;using System.Threading;using System.Windows;using System.Windows.Threading;
namespace JoyWallpaper{
sealed class DirectGpuLoop:IDisposable{
 sealed class Frame{public IntPtr Texture,Head;public float Alpha;public long Due,Local,Loop,Duration;}
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr CreateWindowEx(uint ex,string cls,string title,uint style,int x,int y,int w,int h,IntPtr parent,IntPtr menu,IntPtr inst,IntPtr param);
 [DllImport("user32.dll")]static extern bool DestroyWindow(IntPtr hwnd);
 [DllImport("user32.dll")]static extern bool ShowWindow(IntPtr hwnd,int cmd);
 readonly string path;readonly int width,height;readonly long periodInitial,overlap;readonly IntPtr child;readonly Dispatcher dispatcher;readonly Action<int,int> readyCallback;readonly Action<Exception> failure;readonly Action<string> logger;
 readonly DispatcherTimer timer;readonly Stopwatch playback=new Stopwatch();readonly AutoResetEvent frameReturned=new AutoResetEvent(false);
 volatile bool disposed;Thread worker;GpuSurface surface;BlockingCollection<Frame> queue;ConcurrentQueue<IntPtr> free;Frame pending;int prefill;bool ready,failed;long shown,skipped,lastLoop=-1,lastPosition;
 public TimeSpan Position{get{return TimeSpan.FromTicks(Math.Max(0,lastPosition));}}
 public DirectGpuLoop(IntPtr parent,Dispatcher ui,string file,int w,int h,long period,long blend,Action<int,int> opened,Action<Exception> fail,Action<string> log){
  path=file;width=w;height=h;periodInitial=period;overlap=blend;dispatcher=ui;readyCallback=opened;failure=fail;logger=log;
  child=CreateWindowEx(0x08000020,"STATIC",null,0x40000000|0x04000000,0,0,w,h,parent,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
  if(child==IntPtr.Zero)throw new InvalidOperationException("GPU child window unavailable");
  timer=new DispatcherTimer(DispatcherPriority.Render,ui){Interval=TimeSpan.FromMilliseconds(12)};timer.Tick+=(s,e)=>Tick();
 }
 public void Start(){worker=new Thread(Decode);worker.IsBackground=true;worker.SetApartmentState(ApartmentState.MTA);worker.Start();}
 void Log(string s){if(logger!=null)logger(s);}
 void Report(Exception e){try{dispatcher.BeginInvoke(new Action(()=>{if(disposed||failed)return;failed=true;ShowWindow(child,0);timer.Stop();failure(e);}));}catch{}}
 void Decode(){
  var owned=new List<IntPtr>();var heads=new List<IntPtr>();
  try{using(var mf=new MfFrames(path,true,true,width,height)){
   long classifiedPeriod=periodInitial,classifiedBlend=overlap;
   if(classifiedPeriod<=0&&!BufferedLoop.PrepareSmart(path,mf,()=>disposed,Log,out classifiedPeriod,out classifiedBlend))throw new NotSupportedException("Smart Loop probe deferred to compatible player");
   int cap=Math.Max(6,Math.Min(20,96*1024*1024/mf.FrameBytes)),maxHead=Math.Min((int)(classifiedBlend/mf.FrameTicks),Math.Min((int)(classifiedPeriod/mf.FrameTicks/5),96*1024*1024/mf.FrameBytes));prefill=Math.Min(12,cap-1);
   queue=new BlockingCollection<Frame>(cap);free=new ConcurrentQueue<IntPtr>();
   long offset=0,cycle=0,first=0,last=-1,absoluteFirst=-1,period=classifiedPeriod,dur=mf.FrameTicks;int n=0,used=0,skip=0;
   bool eof=false;
   while(!disposed&&!eof){
    bool has=mf.ReadGpu((src,sub,ts,d)=>{
     if(disposed)return;
     if(surface==null){surface=new GpuSurface(child,mf.GpuDevice,mf.GpuContext,src,mf.Width,mf.Height,width,height);for(int j=0;j<cap+2;j++){var t=surface.Allocate();owned.Add(t);free.Enqueue(t);}dispatcher.BeginInvoke(new Action(()=>{if(!disposed)timer.Start();}));Log("Direct GPU ring ready: "+mf.Width+"x"+mf.Height+" to "+width+"x"+height+" @ "+(10000000.0/mf.FrameTicks).ToString("F1")+" FPS, overlap="+maxHead);}
     if(absoluteFirst<0)absoluteFirst=ts;
     if(skip>0){skip--;return;}
     IntPtr dest;while(!free.TryDequeue(out dest)){if(disposed)return;frameReturned.WaitOne(100);}
     if(disposed)return;
     if(n==0)first=ts;long local=ts-first;if(local<=last)local=last+mf.FrameTicks;
     surface.CopyInto(dest,src,sub);
     if(cycle==0&&heads.Count<maxHead){var t=surface.Allocate();owned.Add(t);surface.CopyInto(t,src,sub);heads.Add(t);}
     IntPtr head=IntPtr.Zero;float alpha=0;int count=heads.Count;
     if(count>=2&&count==maxHead&&ts-absoluteFirst+mf.FrameTicks/2>=period-count*mf.FrameTicks&&used<count){
      head=heads[used];double x=(double)(used+1)/count;alpha=(float)(x*x*(3-2*x));used++;
     }
     var f=new Frame{Texture=dest,Head=head,Alpha=alpha,Due=offset+local,Local=local,Loop=cycle,Duration=d};
     while(!disposed&&!queue.TryAdd(f,30)){}last=local;dur=d;n++;
    });
    if(!has){
     if(disposed)break;if(n<2)throw new InvalidOperationException("GPU clip too short");
     if(cycle==0)period=first-absoluteFirst+last+dur;
     offset+=last+dur;cycle++;skip=used;if(used>0)Log("Direct GPU Smart Loop overlap: "+used+" frames");used=0;n=0;last=-1;mf.Rewind();
    }
   }
  }}catch(Exception e){if(!disposed)Report(e);}
  finally{while(!disposed)Thread.Sleep(20);if(surface!=null)surface.Dispose();foreach(var t in owned)Marshal.Release(t);frameReturned.Dispose();}
 }
 void Draw(Frame f){surface.Draw(f.Texture,f.Head,f.Alpha);lastPosition=f.Local;shown++;free.Enqueue(f.Texture);frameReturned.Set();}
 void Tick(){
  if(disposed||failed||surface==null||queue==null)return;
  try{
   if(!ready){if(queue.Count<prefill||!queue.TryTake(out pending))return;Draw(pending);lastLoop=pending.Loop;pending=null;ShowWindow(child,4);playback.Start();ready=true;readyCallback(width,height);return;}
   if(pending==null&&!queue.TryTake(out pending))return;long due=playback.Elapsed.Ticks;Frame current=null;
   while(pending!=null&&pending.Due<=due){if(current!=null){free.Enqueue(current.Texture);frameReturned.Set();skipped++;}current=pending;pending=null;queue.TryTake(out pending);}
   if(current!=null){if(current.Loop!=lastLoop){Log("Direct GPU loop wrap, presented="+shown+" skipped="+skipped);lastLoop=current.Loop;}Draw(current);}
  }catch(Exception e){Report(e);}
 }
 public void Dispose(){if(disposed)return;disposed=true;try{frameReturned.Set();}catch(ObjectDisposedException){}timer.Stop();ShowWindow(child,0);DestroyWindow(child);if(worker==null)frameReturned.Dispose();}
}
}
