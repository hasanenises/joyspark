using System;using System.Runtime.InteropServices;using System.Diagnostics;using System.Threading;
namespace JoyWallpaper{
sealed class GpuSurface:IDisposable{
 [StructLayout(LayoutKind.Sequential)]struct Mode{public uint W,H,RefreshN,RefreshD,Format,Scan,Scale;}
 [StructLayout(LayoutKind.Sequential)]struct SwapDesc{public Mode Mode;public uint Samples,Quality,Usage,Buffers;public IntPtr Hwnd;public int Windowed;public uint Effect,Flags;}
 [StructLayout(LayoutKind.Sequential)]internal struct TextureDesc{public uint W,H,Mips,Array,Format,Samples,Quality,Usage,Bind,Cpu,Misc;}
 [StructLayout(LayoutKind.Sequential)]struct Box{public uint L,T,F,R,B,Back;}
 [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate int Adapter(IntPtr a,out IntPtr adapter);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate int Parent(IntPtr a,ref Guid iid,out IntPtr parent);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate int CreateSwap(IntPtr a,IntPtr device,ref SwapDesc desc,out IntPtr swap);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate int Buffer(IntPtr a,uint index,ref Guid iid,out IntPtr tex);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate int Present(IntPtr a,uint sync,uint flags);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate void Describe(IntPtr a,out TextureDesc d);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate void CopySub(IntPtr c,IntPtr dest,uint dstSub,uint x,uint y,uint z,IntPtr src,uint srcSub,IntPtr region);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate void CopyResource(IntPtr c,IntPtr dst,IntPtr src);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate int CreateTex(IntPtr dev,ref TextureDesc desc,IntPtr initial,out IntPtr tex);
 [DllImport("d3dcompiler_47.dll",CallingConvention=CallingConvention.StdCall)]
 static extern int D3DCompile(byte[] src,UIntPtr len,IntPtr name,IntPtr defines,IntPtr include,[MarshalAs(UnmanagedType.LPStr)]string entry,[MarshalAs(UnmanagedType.LPStr)]string target,uint flags1,uint flags2,out IntPtr blob,out IntPtr err);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate IntPtr BlobPointer(IntPtr a);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate UIntPtr BlobSize(IntPtr a);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate int CreateShader(IntPtr dev,IntPtr data,UIntPtr len,IntPtr linkage,out IntPtr shader);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate int CreateView(IntPtr dev,IntPtr res,IntPtr desc,out IntPtr view);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate void SetShader(IntPtr ctx,IntPtr shader,IntPtr instances,uint count);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate void SetResources(IntPtr ctx,uint start,uint count,[In]IntPtr[] views);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate void SetTargets(IntPtr ctx,uint count,[In]IntPtr[] views,IntPtr depth);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate void SetTopology(IntPtr ctx,uint topology);
 [StructLayout(LayoutKind.Sequential)]struct Viewport{public float X,Y,W,H,Min,Max;}
 [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate void SetViewport(IntPtr ctx,uint count,ref Viewport vp);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate void DrawCall(IntPtr ctx,uint count,uint start);
 [StructLayout(LayoutKind.Sequential)]struct Mapped{public IntPtr Data;public uint RowPitch,DepthPitch;}
 [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate int MapResource(IntPtr ctx,IntPtr res,uint sub,uint type,uint flags,out Mapped mapped);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate void UnmapResource(IntPtr ctx,IntPtr res,uint sub);
 [StructLayout(LayoutKind.Sequential)]struct SamplerDesc{public uint Filter,U,V,W;public float LodBias;public uint Anisotropy,Comparison;public float R,G,B,A,MinLod,MaxLod;}
 [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate int CreateSampler(IntPtr dev,ref SamplerDesc d,out IntPtr sampler);
 IntPtr vs,ps,plainPs,rt,cb,sampler; readonly System.Collections.Generic.Dictionary<IntPtr,IntPtr> views=new System.Collections.Generic.Dictionary<IntPtr,IntPtr>();
 [StructLayout(LayoutKind.Sequential)]struct BufferDesc{public uint Bytes,Usage,Bind,Cpu,Misc,Stride;}
 [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate int CreateBuffer(IntPtr dev,ref BufferDesc desc,IntPtr initial,out IntPtr ptr);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate void UpdateResource(IntPtr ctx,IntPtr dst,uint sub,IntPtr box,IntPtr src,uint rowPitch,uint depthPitch);
 // Cache interop delegates and parameter arrays once; preserve the complete
 // per-frame pipeline rebind because Media Foundation shares this context.
 CopySub copySub;Present presentFrame;SetViewport setViewport;SetTargets setTargets;SetShader setVS,setPS;
 SetTopology setTopology;UpdateResource updateResource;SetResources setCB,setSampler,setViews;DrawCall drawCall;
 readonly IntPtr[] renderTargetArg=new IntPtr[1],constantArg=new IntPtr[1],samplerArg=new IntPtr[1],sourceArg=new IntPtr[2],clearArg=new IntPtr[2];
 float lastAlpha=float.NaN;
 void CacheInterop(){
  copySub=Fn<CopySub>(context,46);presentFrame=Fn<Present>(swap,8);setViewport=Fn<SetViewport>(context,44);setTargets=Fn<SetTargets>(context,33);
  setVS=Fn<SetShader>(context,11);setPS=Fn<SetShader>(context,9);setTopology=Fn<SetTopology>(context,24);
  updateResource=Fn<UpdateResource>(context,48);setCB=Fn<SetResources>(context,16);setSampler=Fn<SetResources>(context,10);setViews=Fn<SetResources>(context,8);drawCall=Fn<DrawCall>(context,13);
  renderTargetArg[0]=rt;constantArg[0]=cb;samplerArg[0]=sampler;
 }
 IntPtr ViewFor(IntPtr src){
  IntPtr v;if(!views.TryGetValue(src,out v)){Check(Fn<CreateView>(dev,7)(dev,src,IntPtr.Zero,out v));views.Add(src,v);}return v;
 }
 IntPtr CompileShader(string code,string entry,string target,int slot){
  var bytes=System.Text.Encoding.ASCII.GetBytes(code);IntPtr blob=IntPtr.Zero,err=IntPtr.Zero;
  try{int hr=D3DCompile(bytes,(UIntPtr)bytes.Length,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,entry,target,1<<15,0,out blob,out err);
   if(hr<0&&err!=IntPtr.Zero)throw new Exception(Marshal.PtrToStringAnsi(Fn<BlobPointer>(err,3)(err)));
   Check(hr);IntPtr shader;Check(Fn<CreateShader>(dev,slot)(dev,Fn<BlobPointer>(blob,3)(blob),Fn<BlobSize>(blob,4)(blob),IntPtr.Zero,out shader));return shader;
  }finally{Release(ref blob);Release(ref err);}
 }
 void InitShaders(){
  const string code="struct V {float4 pos:SV_Position;}; V vs(uint id:SV_VertexID){V o;float2 uv=float2((id<<1)&2,id&2);o.pos=float4(uv*float2(2,-2)+float2(-1,1),0,1);return o;} Texture2D tex:register(t0);Texture2D tex2:register(t1);SamplerState linearClamp:register(s0);cbuffer Params:register(b0){float alpha;float exactPixels;float2 uvScale;float2 uvOffset;float2 padding;} float4 ps(V i):SV_Target {int3 p=int3(int2(i.pos.xy),0);float2 uv=i.pos.xy*uvScale+uvOffset;float3 a=exactPixels>0?tex.Load(p).rgb:tex.SampleLevel(linearClamp,uv,0).rgb;if(alpha<=0)return float4(a,1);float3 b=exactPixels>0?tex2.Load(p).rgb:tex2.SampleLevel(linearClamp,uv,0).rgb;return float4(lerp(a,b,alpha),1);}";
  vs=CompileShader(code,"vs","vs_4_0",12);ps=CompileShader(code,"ps","ps_4_0",15);
  string plain="struct V {float4 pos:SV_Position;};Texture2D tex:register(t0);SamplerState linearClamp:register(s0);cbuffer Params:register(b0){float alpha;float exactPixels;float2 uvScale;float2 uvOffset;float2 padding;} float4 plain(V i):SV_Target {float3 a="+(exact?"tex.Load(int3(int2(i.pos.xy),0)).rgb":"tex.SampleLevel(linearClamp,i.pos.xy*uvScale+uvOffset,0).rgb")+";return float4(a,1);}";plainPs=CompileShader(plain,"plain","ps_4_0",15);Check(Fn<CreateView>(dev,9)(dev,back,IntPtr.Zero,out rt));var b=new BufferDesc{Bytes=32,Bind=4};Check(Fn<CreateBuffer>(dev,3)(dev,ref b,IntPtr.Zero,out cb));
  var sd=new SamplerDesc{Filter=0x15,U=3,V=3,W=3,Anisotropy=1,Comparison=1,MinLod=0,MaxLod=0};Check(Fn<CreateSampler>(dev,23)(dev,ref sd,out sampler));
 }
 public byte[] Capture(){
  var d=DescribeTexture(back);d.Usage=3;d.Cpu=0x20000;d.Bind=0;d.Misc=0;IntPtr staging=IntPtr.Zero;
  try{Check(Fn<CreateTex>(dev,5)(dev,ref d,IntPtr.Zero,out staging));Fn<CopyResource>(context,47)(context,staging,back);
   Mapped m;Check(Fn<MapResource>(context,14)(context,staging,0,1,0,out m));
   try{byte[] data=new byte[d.W*d.H*4];for(int y=0;y<d.H;y++)Marshal.Copy(IntPtr.Add(m.Data,checked(y*(int)m.RowPitch)),data,checked(y*(int)d.W*4),checked((int)d.W*4));return data;}
   finally{Fn<UnmapResource>(context,15)(context,staging,0);}
  }finally{Release(ref staging);}
 }
 static T Fn<T>(IntPtr obj,int slot) where T:class{return (T)(object)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(Marshal.ReadIntPtr(obj),slot*IntPtr.Size),typeof(T));}
 static void Check(int hr,[System.Runtime.CompilerServices.CallerLineNumber]int line=0){if(hr<0)throw new Exception("GPU HRESULT 0x"+hr.ToString("X8")+" line="+line,Marshal.GetExceptionForHR(hr));}
 static void Release(ref IntPtr p){if(p!=IntPtr.Zero){Marshal.Release(p);p=IntPtr.Zero;}}
 internal static TextureDesc DescribeTexture(IntPtr t){TextureDesc d;Fn<Describe>(t,10)(t,out d);return d;}
 readonly IntPtr dev,context;IntPtr swap,back;TextureDesc shape;bool retained;readonly int outputW,outputH,sourceW,sourceH;readonly float scaleX,scaleY,offsetX,offsetY;readonly bool exact;
 internal static double[] Cover(int sw,int sh,int dw,int dh){double scale=Math.Max((double)dw/sw,(double)dh/sh);return new[]{1/scale,(sw-dw/scale)/2,(sh-dh/scale)/2};}
 public GpuSurface(IntPtr hwnd,IntPtr device,IntPtr ctx,IntPtr initial,int sw,int sh,int dw,int dh){
  dev=device;context=ctx;shape=DescribeTexture(initial);sourceW=sw;sourceH=sh;outputW=dw;outputH=dh;
  if(sw<1||sh<1||dw<1||dh<1||shape.W<sw||shape.H<sh||shape.W-sw>16||shape.H-sh>16)throw new NotSupportedException("Unexpected GPU texture size");
  var cover=Cover(sw,sh,dw,dh);scaleX=(float)(cover[0]/shape.W);scaleY=(float)(cover[0]/shape.H);offsetX=(float)(cover[1]/shape.W);offsetY=(float)(cover[2]/shape.H);exact=sw==dw&&sh==dh;
  if(shape.Format!=88&&shape.Format!=87)throw new NotSupportedException("GPU texture format "+shape.Format);Marshal.AddRef(dev);Marshal.AddRef(context);retained=true;
  IntPtr dx=IntPtr.Zero,adapter=IntPtr.Zero,factory=IntPtr.Zero;
  try{
   var iid=new Guid("54ec77fa-1377-44e6-8c32-88fd5f44c84c");Check(Marshal.QueryInterface(dev,ref iid,out dx));
   Check(Fn<Adapter>(dx,7)(dx,out adapter));iid=new Guid("7b7166ec-21c7-44ae-b21a-c9ae321ae369");Check(Fn<Parent>(adapter,6)(adapter,ref iid,out factory));
   var d=new SwapDesc{Mode=new Mode{W=(uint)outputW,H=(uint)outputH,RefreshD=1,Format=87},Samples=1,Usage=0x20,Buffers=2,Hwnd=hwnd,Windowed=1,Effect=0};
   Check(Fn<CreateSwap>(factory,10)(factory,dev,ref d,out swap));
   iid=new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c");Check(Fn<Buffer>(swap,9)(swap,0,ref iid,out back));InitShaders();CacheInterop();
  }catch{Dispose();throw;}finally{Release(ref factory);Release(ref adapter);Release(ref dx);}
 }
 public IntPtr Allocate(){
  var d=shape;d.Array=1;d.Mips=1;d.Bind=8;d.Cpu=0;d.Misc=0;d.Usage=0;IntPtr t;Check(Fn<CreateTex>(dev,5)(dev,ref d,IntPtr.Zero,out t));return t;
 }
 public void CopyInto(IntPtr dst,IntPtr src,uint sub){copySub(context,dst,0,0,0,0,src,sub,IntPtr.Zero);}
 public unsafe void Draw(IntPtr src,IntPtr head,float alpha,bool present=true){
  // Same pixels, same center-cover interpolator and frame timestamp. The ordinary
  // non-overlap frame needs one texture, not the blend shader/two texture bindings.
  bool blending=head!=IntPtr.Zero&&alpha>0;float amount=blending?alpha:0;
  var v=new Viewport{W=outputW,H=outputH,Min=0,Max=1};
  setViewport(context,1,ref v);setTargets(context,1,renderTargetArg,IntPtr.Zero);
  setVS(context,vs,IntPtr.Zero,0);setPS(context,blending?ps:plainPs,IntPtr.Zero,0);setTopology(context,4);
  // Plain exact-size frames require neither a sampler nor a parameter buffer.
  // Scaled plain frames need only unchanged cover geometry: they never read
  // alpha. Blend frames update alpha only when it actually changes.
  bool needsConstants=blending||!exact;
  if(needsConstants&&(float.IsNaN(lastAlpha)||(blending&&lastAlpha!=amount))){
   float* a=stackalloc float[8];a[0]=amount;a[1]=exact?1:0;a[2]=scaleX;a[3]=scaleY;a[4]=offsetX;a[5]=offsetY;a[6]=a[7]=0;
   updateResource(context,cb,0,IntPtr.Zero,(IntPtr)a,0,0);lastAlpha=amount;
  }
  if(!exact||blending)setSampler(context,0,1,samplerArg);
  if(needsConstants)setCB(context,0,1,constantArg);
  sourceArg[0]=ViewFor(src);sourceArg[1]=blending?ViewFor(head):IntPtr.Zero;
  uint views=blending?2u:1u;setViews(context,0,views,sourceArg);drawCall(context,3,0);setViews(context,0,views,clearArg);
  if(present)Check(presentFrame(swap,0,0));
 }

 public void Dispose(){foreach(var v in views.Values)Marshal.Release(v);views.Clear();Release(ref sampler);Release(ref cb);Release(ref rt);Release(ref plainPs);Release(ref ps);Release(ref vs);Release(ref back);Release(ref swap);if(retained){Marshal.Release(context);Marshal.Release(dev);retained=false;}}
}
}

