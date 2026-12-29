using System;using System.Collections.Generic;using System.Diagnostics;using System.IO;using System.Runtime.InteropServices;using System.Threading;
namespace JoyWallpaper {
 // Native Windows Media Foundation decoder, local-file only. No external runtime.
 sealed class MfFrames:IDisposable{
  const uint Video=0xfffffffc,All=0xfffffffe,EOS=2;
  static Guid Major=new Guid("48eba18e-f8c9-4687-bf11-0a74c9f96a8f"),Subtype=new Guid("f7e34c9a-42e8-4714-b74b-cb29d72c35e5"),VideoType=new Guid("73646976-0000-0010-8000-00aa00389b71"),Rgb32=new Guid("00000016-0000-0010-8000-00aa00389b71"),Size=new Guid("1652c33d-d6b2-4012-b834-72030849a37d"),Rate=new Guid("c459a2e8-3d2c-4e44-b132-fee5156c7bb0"),Stride=new Guid("644b4e48-1e02-4516-b0eb-c01ca9d49ac6"),VideoProcessing=new Guid("fb394f3d-ccf1-42ee-bbb3-f9b845d5681d"),Buffer2D=new Guid("7dc9d5f9-9ed9-44ec-9bbf-0600bb589fbb");
  [DllImport("mfplat.dll")]static extern int MFStartup(int version,int flags);
  [DllImport("mfplat.dll")]static extern int MFShutdown();
  [DllImport("mfplat.dll")]static extern int MFCreateAttributes(out IntPtr a,uint cap);
  [DllImport("mfplat.dll")]static extern int MFCreateMediaType(out IntPtr type);
  [DllImport("mfreadwrite.dll",CharSet=CharSet.Unicode)]static extern int MFCreateSourceReaderFromURL(string path,IntPtr attrs,out IntPtr reader);
  [DllImport("mfplat.dll")]static extern int MFGetStrideForBitmapInfoHeader(uint format,uint width,out int stride);
  [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate int GetGuid(IntPtr o,ref Guid key,out Guid val);
  [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate int GetU32(IntPtr o,ref Guid key,out uint value);
  [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate int GetU64(IntPtr o,ref Guid key,out ulong value);
  [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate int SetU32(IntPtr o,ref Guid key,uint value);
  [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate int SetU64(IntPtr o,ref Guid key,ulong value);
  [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate int SetGuid(IntPtr o,ref Guid key,ref Guid value);
  [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate int SetStream(IntPtr o,uint index,[MarshalAs(UnmanagedType.Bool)]bool yes);
  [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate int ReadMediaType(IntPtr o,uint index,out IntPtr type);
  [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate int ReadNativeType(IntPtr o,uint index,uint mediaIndex,out IntPtr type);
  [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate int SetType(IntPtr o,uint index,IntPtr reserved,IntPtr type);
  [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate int ReadSample(IntPtr o,uint index,uint flags,out uint actual,out uint streamFlags,out long timestamp,out IntPtr sample);
  [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate int GetDuration(IntPtr o,out long duration);
  [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate int ToBuffer(IntPtr o,out IntPtr buffer);
  [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate int Lock2D(IntPtr o,out IntPtr row,out int stride);
  [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate int LockBuf(IntPtr o,out IntPtr data,out uint max,out uint length);
  [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate int NoArgs(IntPtr o);
  [StructLayout(LayoutKind.Explicit,Size=24)]struct PropVariant{[FieldOffset(0)]public ushort vt;[FieldOffset(8)]public long ticks;}
  [DllImport("ole32.dll")]static extern int PropVariantClear(ref PropVariant p);
  [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate int ReadAttribute(IntPtr o,uint index,ref Guid key,out PropVariant val);
  [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate int Seek(IntPtr o,ref Guid time,ref PropVariant pos);
  static T Fn<T>(IntPtr obj,int slot) where T:class{var ptr=Marshal.ReadIntPtr(Marshal.ReadIntPtr(obj),slot*IntPtr.Size);return (T)(object)Marshal.GetDelegateForFunctionPointer(ptr,typeof(T));}
  static void Check(int hr,[System.Runtime.CompilerServices.CallerLineNumber]int line=0){if(hr<0)throw new Exception("Native HRESULT 0x"+hr.ToString("X8")+" at line "+line,Marshal.GetExceptionForHR(hr));}
  static void Release(ref IntPtr p){if(p!=IntPtr.Zero){Marshal.Release(p);p=IntPtr.Zero;}}
  [DllImport("d3d11.dll")]static extern int D3D11CreateDevice(IntPtr adapter,int driver,IntPtr software,uint flags,IntPtr levels,uint levelCount,uint sdk,out IntPtr device,out uint feature,out IntPtr context);
  [DllImport("mfplat.dll")]static extern int MFCreateDXGIDeviceManager(out uint token,out IntPtr manager);
  [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate int SetUnknown(IntPtr o,ref Guid key,IntPtr value);
  [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate int ResetDevice(IntPtr manager,IntPtr device,uint token);
  [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate int Protect(IntPtr mt,int enabled);
  IntPtr reader,device,context,manager;
  void AttachGpu(IntPtr attrs){
   uint feature,token;IntPtr mt=IntPtr.Zero;
   try{
    Check(D3D11CreateDevice(IntPtr.Zero,1,IntPtr.Zero,0x820,IntPtr.Zero,0,7,out device,out feature,out context));
    var g=new Guid("9b7e4e00-342c-4106-a19f-4f2704f689f0");
    if(Marshal.QueryInterface(context,ref g,out mt)<0)Check(Marshal.QueryInterface(device,ref g,out mt));
    Fn<Protect>(mt,5)(mt,1);
    Check(MFCreateDXGIDeviceManager(out token,out manager));Check(Fn<ResetDevice>(manager,7)(manager,device,token));
    var key=new Guid("ec822da2-e1e9-4b29-a0d8-563c719f5269");Check(Fn<SetUnknown>(attrs,27)(attrs,ref key,manager));
   }finally{Release(ref mt);}
  }

  bool started;
  int stride,storageHeight;
  public int Width{get;private set;} public int Height{get;private set;}
  public long FrameTicks{get;private set;} public long DurationTicks{get;private set;}
  public int RowBytes{get{return Width*4;}}
  public int FrameBytes{get{return checked(RowBytes*Height);}}
  public MfFrames(string path,bool advanced=true,bool gpu=true,int screenW=0,int screenH=0,int capFps=0){
   if(!File.Exists(path)||!Path.IsPathRooted(path))throw new IOException("Local video required.");
   IntPtr attrs=IntPtr.Zero,type=IntPtr.Zero,current=IntPtr.Zero,native=IntPtr.Zero;
   try{
    Check(MFStartup(0x00020070,0));started=true;
    Check(MFCreateAttributes(out attrs,3));
    if(advanced){var adv=new Guid("0f81da2c-b537-4672-a8b2-a681b17307a3");var hardware=new Guid("a634a91c-822b-41b9-a494-4de4643612b0");Check(Fn<SetU32>(attrs,21)(attrs,ref adv,1));Check(Fn<SetU32>(attrs,21)(attrs,ref hardware,1));}else Check(Fn<SetU32>(attrs,21)(attrs,ref VideoProcessing,1));
    if(gpu)AttachGpu(attrs);
    Check(MFCreateSourceReaderFromURL(path,attrs,out reader));
    Check(Fn<SetStream>(reader,4)(reader,All,false));
    Check(Fn<SetStream>(reader,4)(reader,Video,true));
    Check(MFCreateMediaType(out type));
    Check(Fn<SetGuid>(type,24)(type,ref Major,ref VideoType));
    Check(Fn<SetGuid>(type,24)(type,ref Subtype,ref Rgb32));
    if(advanced&&(screenW>0||capFps>0)){
     Check(Fn<ReadNativeType>(reader,5)(reader,Video,0,out native));
     ulong nativeSize;if(Fn<GetU64>(native,8)(native,ref Size,out nativeSize)>=0){
      int nw=(int)(nativeSize>>32),nh=(int)(nativeSize&0xffffffff);
      if(screenW>0&&screenH>0&&nw>0&&nh>0){
       double f=Math.Min(1,Math.Max((double)screenW/nw,(double)screenH/nh));
       int w=Math.Max(16,(int)Math.Round(nw*f/2)*2),h=Math.Max(16,(int)Math.Round(nh*f/2)*2);
       if(f<.99)Check(Fn<SetU64>(type,22)(type,ref Size,((ulong)(uint)w<<32)|(uint)h));
      }
     }
     ulong nativeRate;
     if(capFps>0&&Fn<GetU64>(native,8)(native,ref Rate,out nativeRate)>=0&&(nativeRate&0xffffffff)>0&&(double)(nativeRate>>32)/(nativeRate&0xffffffff)>capFps+.1){
      Check(Fn<SetU64>(type,22)(type,ref Rate,((ulong)(uint)capFps<<32)|1));
     }
    }
    Check(Fn<SetType>(reader,7)(reader,Video,IntPtr.Zero,type));
    Check(Fn<ReadMediaType>(reader,6)(reader,Video,out current));
    ulong size;
    Check(Fn<GetU64>(current,8)(current,ref Size,out size));Width=checked((int)(size>>32));Height=checked((int)(size&0xffffffff));storageHeight=Height;
    if(Width<16||Height<16||Width>1920||Height>1080)throw new NotSupportedException("Frame-buffer resolution limit.");
    var rotate=new Guid("c380465d-2271-428c-9b83-ecea3b4a85c1");uint angle;if(Fn<GetU32>(current,7)(current,ref rotate,out angle)>=0&&angle!=0)throw new NotSupportedException("Rotated video uses native fallback.");var aspect=new Guid("c6376a1e-8d0a-4027-be45-6d9a0ad39bb6");ulong ar;if(Fn<GetU64>(current,8)(current,ref aspect,out ar)>=0&&(ar>>32)!=(ar&0xffffffff))throw new NotSupportedException("Non-square pixels use native fallback.");
    ulong rate;int hr=Fn<GetU64>(current,8)(current,ref Rate,out rate);FrameTicks=(hr>=0&&(rate>>32)>0&&(rate&0xffffffff)>0)?(long)(10000000.0*(rate&0xffffffff)/(rate>>32)):416667;
    if(FrameTicks<166666||FrameTicks>1000000)throw new NotSupportedException("Frame-buffer frame rate limit.");
    uint u;if(Fn<GetU32>(current,7)(current,ref Stride,out u)>=0)stride=unchecked((int)u);else Check(MFGetStrideForBitmapInfoHeader(22,(uint)Width,out stride));
    if(Math.Abs((long)stride)<RowBytes)throw new IOException("Invalid stride");
    var durationKey=new Guid("6c990d33-bb8e-477a-8598-0d5d96fcd88a");PropVariant pv;int dh=Fn<ReadAttribute>(reader,12)(reader,0xffffffff,ref durationKey,out pv);try{if(dh>=0&&(pv.vt==21||pv.vt==20)&&pv.ticks>0)DurationTicks=pv.ticks;}finally{PropVariantClear(ref pv);}
   }catch{Dispose();throw;}finally{Release(ref native);Release(ref current);Release(ref type);Release(ref attrs);}
  }
  public IntPtr GpuDevice{get{return device;}}
  public IntPtr GpuContext{get{return context;}}
  [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate int GetResource(IntPtr a,ref Guid g,out IntPtr resource);
  [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate int GetSubresource(IntPtr a,out uint sub);
  public bool ReadGpu(Action<IntPtr,uint,long,long> consume){
   for(int attempt=0;attempt<128;attempt++){
    uint actual,flags;long ts;IntPtr sample=IntPtr.Zero,buf=IntPtr.Zero,dx=IntPtr.Zero,tex=IntPtr.Zero;
    try{
     Check(Fn<ReadSample>(reader,9)(reader,Video,0,out actual,out flags,out ts,out sample));
     if((flags&1)!=0)throw new IOException("GPU reader error");
     if(sample==IntPtr.Zero){if((flags&EOS)!=0)return false;continue;}
     long d;if(Fn<GetDuration>(sample,37)(sample,out d)<0||d<=0||d>1000000)d=FrameTicks;
     Check(Fn<ToBuffer>(sample,41)(sample,out buf));var g=new Guid("e7174cfa-1c9e-48b1-8866-626226bfc258");
     Check(Marshal.QueryInterface(buf,ref g,out dx));var iid=new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c");
     Check(Fn<GetResource>(dx,3)(dx,ref iid,out tex));uint sub;Check(Fn<GetSubresource>(dx,4)(dx,out sub));
     consume(tex,sub,ts,d);return true;
    }finally{Release(ref tex);Release(ref dx);Release(ref buf);Release(ref sample);}
   }throw new IOException("GPU reader returned no frame");
  }
  public bool Read(byte[] dest,out long timestamp,out long duration){
   if(dest.Length!=FrameBytes)throw new ArgumentException("Frame buffer length");
   timestamp=0;duration=FrameTicks;
   for(int attempt=0;attempt<128;attempt++){
    uint actual,flags;IntPtr sample=IntPtr.Zero,buf=IntPtr.Zero,two=IntPtr.Zero;bool locked=false,locked2=false;
    try{
     Check(Fn<ReadSample>(reader,9)(reader,Video,0,out actual,out flags,out timestamp,out sample));
     if((flags&1)!=0)throw new IOException("Reader error flag");
     if((flags&0x30)!=0){IntPtr changed=IntPtr.Zero;try{Check(Fn<ReadMediaType>(reader,6)(reader,Video,out changed));ulong dims;Check(Fn<GetU64>(changed,8)(changed,ref Size,out dims));Guid format;Check(Fn<GetGuid>(changed,10)(changed,ref Subtype,out format));int dw=(int)(dims>>32),dh=(int)(dims&0xffffffff);if(dw<Width||dw-Width>16||dh<Height||dh-Height>16||format!=Rgb32)throw new IOException("Video format changed: "+(dims>>32)+"x"+(dims&0xffffffff)+" "+format+" flags="+flags);storageHeight=dh;uint newPitch;if(Fn<GetU32>(changed,7)(changed,ref Stride,out newPitch)>=0)stride=unchecked((int)newPitch);}finally{Release(ref changed);}}
     if(sample==IntPtr.Zero){if((flags&EOS)!=0)return false;continue;}
     long d;if(Fn<GetDuration>(sample,37)(sample,out d)>=0&&d>0&&d<=1000000)duration=d;
     Check(Fn<ToBuffer>(sample,41)(sample,out buf));
     IntPtr row;int pitch;
     if(Marshal.QueryInterface(buf,ref Buffer2D,out two)>=0&&two!=IntPtr.Zero){
      Check(Fn<Lock2D>(two,3)(two,out row,out pitch));locked2=true;
     }else{
      uint max,len;
    Check(Fn<LockBuf>(buf,3)(buf,out row,out max,out len));locked=true;pitch=stride;
      long need=(long)Math.Abs(pitch)*(storageHeight-1)+RowBytes;if(need>len)throw new IOException("Truncated video frame");
      if(pitch<0)row=IntPtr.Add(row,checked((storageHeight-1)*-pitch));
     }
     if(Math.Abs((long)pitch)<RowBytes)throw new IOException("Invalid video pitch");
     if(pitch==RowBytes){Marshal.Copy(row,dest,0,FrameBytes);}
     else for(int y=0;y<Height;y++)Marshal.Copy(IntPtr.Add(row,checked(y*pitch)),dest,y*RowBytes,RowBytes);
     return true;
    }finally{if(locked2)Fn<NoArgs>(two,4)(two);if(locked)Fn<NoArgs>(buf,4)(buf);Release(ref two);Release(ref buf);Release(ref sample);}
   }
   throw new IOException("Decoder returned too many empty samples.");
  }
  public void Rewind(){SeekTo(0);} public void SeekTo(long ticks){var g=Guid.Empty;var p=new PropVariant{vt=20,ticks=Math.Max(0,ticks)};
    Check(Fn<Seek>(reader,8)(reader,ref g,ref p));}
  public void Dispose(){Release(ref reader);Release(ref manager);Release(ref context);Release(ref device);if(started){MFShutdown();started=false;}}
 }
}



