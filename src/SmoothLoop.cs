using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
namespace JoyWallpaper {
 // Reuse the two native decks. Switch while the old deck still presents a frame.
 // Only the active deck and a short pre-roll of the next deck consume playback time.
 sealed class SmoothLoop:IDisposable {
  sealed class Deck { public MediaElement Media;public bool Open; }
  readonly Grid host;readonly string path;readonly Action<int,int> opened;readonly Action<Exception> failed;readonly Action<string> log;
  readonly DispatcherTimer timer;readonly Stopwatch clock=Stopwatch.StartNew();
  Deck active,next;bool primed,attempted,paused,disposed,announced,transition,waitingFrame;
  double resumePos;long transitionTime,fadeTime=-1;
  public TimeSpan Position{get{return active==null?TimeSpan.Zero:active.Media.Position;}}
  public SmoothLoop(Grid grid,string source,Action<int,int> onOpen,Action<Exception> onFail,Action<string> onLog){
   host=grid;path=source;opened=onOpen;failed=onFail;log=onLog;
   timer=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(45)};
   timer.Tick+=(s,e)=>Tick();
  }
  Deck Make(bool standby){
   var d=new Deck{Media=new MediaElement{LoadedBehavior=MediaState.Manual,UnloadedBehavior=MediaState.Manual,Stretch=Stretch.UniformToFill,Volume=0,IsMuted=true,IsHitTestVisible=false,Opacity=standby?.001:0,Source=new Uri(path)}};
   var m=d.Media;Panel.SetZIndex(m,standby?-1:2);
   m.MediaOpened+=(s,e)=>{d.Open=true;};
   m.MediaEnded+=(s,e)=>{if(d==active)End();};
   m.MediaFailed+=(s,e)=>{
    if(disposed)return;
    if(d==next){CloseDeck(next);next=null;primed=false;transition=false;fadeTime=-1;Log("Loop prewarm unavailable; single decoder fallback");}
    else if(d==active){var x=e.ErrorException;Dispose();if(failed!=null)failed(x);}
   };
   host.Children.Add(m);return d;
  }
  public void Start(){if(disposed||active!=null)return;active=Make(false);active.Media.Play();timer.Start();}
  void Log(string s){if(log!=null)log(s);}
  void BeginPrewarm(){
   attempted=true;
   try{
    if(next==null)next=Make(true);
    Panel.SetZIndex(next.Media,-1);next.Media.Opacity=.001;
    if(next.Open)next.Media.Position=TimeSpan.Zero;next.Media.Play();
   }catch(Exception ex){CloseDeck(next);next=null;Log("Prewarm failed "+ex.Message);}
  }
  void BeginTransition(){
   if(next==null||!primed||transition)return;
   transition=true;resumePos=next.Media.Position.TotalMilliseconds;transitionTime=clock.ElapsedMilliseconds;fadeTime=-1;
   Panel.SetZIndex(next.Media,3);next.Media.Opacity=.001;next.Media.Play();
  }
  void Swap(){
   if(next==null)return;
   var old=active;active=next;next=old;primed=false;attempted=false;transition=false;fadeTime=-1;waitingFrame=false;
   Panel.SetZIndex(active.Media,2);active.Media.Opacity=1;active.Media.Play();
   // The old deck is covered before rewinding; reuse rather than reopening every loop.
   Panel.SetZIndex(next.Media,-1);next.Media.Opacity=.001;next.Media.Pause();next.Media.Position=TimeSpan.Zero;
   Log("Loop early composite swap");
  }
  void Tick(){
   if(disposed||paused||active==null||!active.Open)return;
   var pos=active.Media.Position.TotalMilliseconds;
   if((!announced||waitingFrame)&&pos>=35&&(!waitingFrame||pos<1000)){
    active.Media.Opacity=1;waitingFrame=false;if(!announced){announced=true;if(opened!=null)opened(active.Media.NaturalVideoWidth,active.Media.NaturalVideoHeight);}
   }
   if(attempted&&next!=null&&next.Open&&!primed&&next.Media.Position.TotalMilliseconds>=35&&next.Media.Position.TotalMilliseconds<1100){
    next.Media.Pause();primed=true;Log("Loop prewarmed at "+next.Media.Position.TotalMilliseconds.ToString("0")+" ms");
   }
   if(!active.Media.NaturalDuration.HasTimeSpan)return;
   double duration=active.Media.NaturalDuration.TimeSpan.TotalMilliseconds,remain=duration-pos;
   if(!attempted&&duration>=2400&&remain>0&&remain<=1200)BeginPrewarm();
   if(primed&&!transition&&remain>0&&remain<=430)BeginTransition();
   if(transition&&next!=null){
    long now=clock.ElapsedMilliseconds;
    // Wait for the new decoder to advance again before fading, and leave the old layer under it.
    if(fadeTime<0&&(next.Media.Position.TotalMilliseconds>=resumePos+65||now-transitionTime>=180))fadeTime=now;
    if(fadeTime>=0){
     double amount=Math.Min(1.0,(now-fadeTime)/120.0);
     next.Media.Opacity=Math.Max(.001,amount);
     if(amount>=1||remain<90)Swap();
    }else if(remain<90)Swap();
   }
  }
  void End(){
   if(disposed||active==null)return;
   if(next!=null&&primed&&!paused){Swap();return;}
   CloseDeck(next);next=null;primed=false;attempted=false;transition=false;fadeTime=-1;
   // Reveal a cached poster instead of a black native surface during a fallback seek.
   waitingFrame=true;active.Media.Opacity=0;active.Media.Position=TimeSpan.Zero;if(!paused)active.Media.Play();
   Log("Loop single-decoder fallback");
  }
  public void Pause(){if(disposed||paused)return;paused=true;timer.Stop();if(active!=null)active.Media.Pause();CloseDeck(next);next=null;primed=false;attempted=false;transition=false;fadeTime=-1;}
  public void Resume(){if(disposed||!paused)return;paused=false;if(active!=null)active.Media.Play();timer.Start();}
  void CloseDeck(Deck d){if(d==null)return;try{d.Media.Stop();d.Media.Close();host.Children.Remove(d.Media);}catch{}}
  public void Dispose(){if(disposed)return;disposed=true;timer.Stop();var a=active;var n=next;active=null;next=null;CloseDeck(n);CloseDeck(a);}
 }
}
