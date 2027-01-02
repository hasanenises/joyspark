using System;using System.Collections.Concurrent;using System.Diagnostics;using System.IO;using System.Threading;using System.Windows;using System.Windows.Controls;using System.Windows.Media;using System.Windows.Media.Imaging;using System.Windows.Threading;
namespace JoyWallpaper{
 // Selector-only preview: one small ring, one decoder. The poster is never hidden
 // until a decoded, non-black image is already written to the WPF surface.
 sealed class CardPreview:IDisposable{
  sealed class Frame{public byte[] Bytes;public long Due,Local,Duration;}
  readonly Grid host;readonly string path;readonly int targetW,targetH;readonly Action<int,int> opened;readonly Action<Exception> failed;
  readonly DispatcherTimer timer;readonly Stopwatch clock=new Stopwatch();readonly SemaphoreSlim frameReturned=new SemaphoreSlim(0,1);
  BlockingCollection<Frame> queue;ConcurrentQueue<byte[]> free;Thread worker;volatile bool disposed;bool ready,reported,held;Frame pending;
  int width,height,stride;Image surface;WriteableBitmap bitmap;long position,shown;
  public TimeSpan Position{get{return TimeSpan.FromTicks(Math.Max(0,position));}}
  public bool HasFrame{get{return ready;}}
  public int Width{get{return width;}}public int Height{get{return height;}}
  public CardPreview(Grid g,string file,int w,int h,Action<int,int> onOpen,Action<Exception> onFail){
   host=g;path=file;targetW=w;targetH=h;opened=onOpen;failed=onFail;
   timer=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(15)};timer.Tick+=(s,e)=>Tick();
  }
  public void Start(){if(disposed||worker!=null)return;worker=new Thread(Decode);worker.IsBackground=true;worker.SetApartmentState(ApartmentState.MTA);worker.Start();}
  MfFrames Decoder(){try{return new MfFrames(path,true,true,targetW,targetH);}catch{try{return new MfFrames(path,true,false,targetW,targetH);}catch{return new MfFrames(path,false,false);}}}
  internal static bool NearBlack(byte[] raw,int w,int h){
   int n=0,bright=0;long sum=0;
   for(int y=0;y<16;y++)for(int x=0;x<24;x++){int i=((y*h/16)*w+x*w/24)*4;int b=raw[i],g=raw[i+1],r=raw[i+2];sum+=r+g+b;n++;if(Math.Max(r,Math.Max(g,b))>18)bright++;}
   return bright<=n/100&&sum<=n*3*8;
  }
  void Decode(){
   try{using(var mf=Decoder()){
    width=mf.Width;height=mf.Height;stride=mf.RowBytes;
    int count=Math.Max(3,Math.Min(7,(32*1024*1024)/mf.FrameBytes));queue=new BlockingCollection<Frame>(count);free=new ConcurrentQueue<byte[]>();
    for(int i=0;i<count+2;i++)free.Enqueue(new byte[mf.FrameBytes]);
    host.Dispatcher.BeginInvoke(new Action(()=>{if(!disposed)timer.Start();}),DispatcherPriority.Background);
    long offset=0,first=0,last=-1,dur=mf.FrameTicks;int n=0,rawFrames=0;bool keepPoster=true;
    while(!disposed){
     byte[] bytes;if(!free.TryDequeue(out bytes)){frameReturned.Wait(100);continue;}
     long ts,d;if(!mf.Read(bytes,out ts,out d)){
      free.Enqueue(bytes);if(n<2)throw new IOException("No visible preview frame.");
      offset+=last+dur;mf.Rewind();n=0;last=-1;rawFrames=0;keepPoster=true;continue;
     }
     rawFrames++;
     // Suppress only near-pure-black lead-in; genuine dark scenes remain intact.
     if(keepPoster&&NearBlack(bytes,width,height)){free.Enqueue(bytes);if(rawFrames>Math.Max(120,2*10000000/mf.FrameTicks))throw new IOException("No visible preview frame yet.");continue;}
     keepPoster=false;
     if(n==0)first=ts;long local=ts-first;if(local<=last)local=last+mf.FrameTicks;
     var f=new Frame{Bytes=bytes,Due=offset+local,Local=local,Duration=d};
     while(!disposed&&!queue.TryAdd(f,60)){}last=local;dur=d;n++;
    }
   }}catch(Exception e){Report(e);}
  }
  void Report(Exception e){try{host.Dispatcher.BeginInvoke(new Action(()=>{if(disposed||reported)return;reported=true;timer.Stop();if(surface!=null)host.Children.Remove(surface);surface=null;bitmap=null;if(failed!=null)failed(e);}),DispatcherPriority.Background);}catch{}}
  void WakeDecoder(){if(frameReturned.CurrentCount==0)try{frameReturned.Release();}catch(SemaphoreFullException){}}
  void Draw(Frame f){
   if(bitmap==null){
    bitmap=new WriteableBitmap(width,height,96,96,PixelFormats.Bgr32,null);
    // Populate before attaching it. A newly allocated black bitmap is never visible.
    bitmap.WritePixels(new Int32Rect(0,0,width,height),f.Bytes,stride,0);
    surface=new Image{Source=bitmap,Stretch=Stretch.UniformToFill,IsHitTestVisible=false};
    RenderOptions.SetBitmapScalingMode(surface,BitmapScalingMode.HighQuality);Panel.SetZIndex(surface,3);host.Children.Add(surface);
   }else bitmap.WritePixels(new Int32Rect(0,0,width,height),f.Bytes,stride,0);
   position=f.Local;shown++;free.Enqueue(f.Bytes);WakeDecoder();
  }
  void Tick(){
   if(disposed||reported||queue==null)return;
   try{
    if(!ready){if(queue.Count<2||!queue.TryTake(out pending))return;Draw(pending);pending=null;clock.Start();ready=true;if(opened!=null)opened(width,height);return;}
    if(pending==null&&!queue.TryTake(out pending))return;long due=clock.Elapsed.Ticks;Frame newest=null;
    while(pending!=null&&pending.Due<=due){if(newest!=null){free.Enqueue(newest.Bytes);WakeDecoder();}newest=pending;pending=null;queue.TryTake(out pending);}
    if(newest!=null)Draw(newest);
   }catch(Exception e){Report(e);}
  }
  // Freeze the latest actual frame for the fullscreen apply transition without a second ongoing decoder.
  public void HoldFrame(){if(disposed)return;held=true;disposed=true;WakeDecoder();timer.Stop();clock.Stop();pending=null;}
  public void Dispose(){if(disposed&&!held)return;disposed=true;held=false;WakeDecoder();timer.Stop();clock.Stop();if(surface!=null)host.Children.Remove(surface);surface=null;bitmap=null;pending=null;}
 }
}
