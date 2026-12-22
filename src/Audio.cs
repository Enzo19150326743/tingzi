using System;
using System.Diagnostics;
using System.Threading;
using System.Runtime.InteropServices;

namespace Ting {
 // Windows 11 process loopback. Whole-computer mode excludes this program's own process tree.
 [ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface IAudioClient {
   void Initialize(int share, uint flags, long duration,long period,ref Pcm format,IntPtr session);
   void GetBufferSize(out uint n); void GetStreamLatency(out long h);
   void GetCurrentPadding(out uint n); void IsFormatSupported(); void GetMixFormat(); void GetDevicePeriod();
   void Start(); void Stop(); void Reset(); void SetEventHandle(IntPtr e);
   void GetService(ref Guid id,[MarshalAs(UnmanagedType.IUnknown)]out object service);
 }
 [ComImport,Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface IAudioCaptureClient {
   void GetBuffer(out IntPtr data,out int frames,out uint flags,out ulong device,out ulong clock);
   void ReleaseBuffer(int frames);
   void GetNextPacketSize(out int n);
 }
 [StructLayout(LayoutKind.Sequential,Pack=2)]
 struct Pcm {public ushort format,channels; public int rate,bytesPerSec; public ushort align,bits,extra;}
 [ComImport,Guid("72A22D78-CDE4-431D-B8CC-843A71199B6D"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 public interface IOperation { void GetActivateResult(out int code,[MarshalAs(UnmanagedType.IUnknown)]out object audio); }
 [ComVisible(true),Guid("41D949AB-9862-444A-80F6-C261334DA5EB"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 public interface IComplete { [PreserveSig] int ActivateCompleted(IOperation operation); }
 [ComVisible(true),Guid("94EA2B94-E9CC-49E0-C0FF-EE64CA8F5B90"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 public interface IAgile {}
 [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
 public sealed class Activation:IComplete, IAgile {
   internal readonly ManualResetEventSlim complete=new ManualResetEventSlim();
   internal object audio;
   internal Exception error;
   public int ActivateCompleted(IOperation operation) {
     try{int code;operation.GetActivateResult(out code,out audio);Marshal.ThrowExceptionForHR(code);}
     catch(Exception e){error=e;}finally{complete.Set();}
     return 0;
   }
 }
 internal sealed class Audio: IDisposable {
   [StructLayout(LayoutKind.Explicit,Size=24)]
   struct Variant { [FieldOffset(0)]public ushort vt;[FieldOffset(8)]public int length;[FieldOffset(16)]public IntPtr data;}
   [DllImport("Mmdevapi.dll",ExactSpelling=true,CharSet=CharSet.Unicode)]
   static extern int ActivateAudioInterfaceAsync(string name,ref Guid iid,ref Variant args,IComplete callback,out IOperation operation);
   IAudioClient device;
   IAudioCaptureClient reader;
   bool active;
   public int Discontinuities{get;private set;}
   bool started;
   public Audio(int process){
     int id=process==0?Process.GetCurrentProcess().Id:process;
     Variant v=new Variant{vt=65,length=12,data=Marshal.AllocHGlobal(12)};
     Activation a=new Activation();
     IOperation op=null;
     try{
       Marshal.Copy(new int[]{1,id,process==0?1:0},0,v.data,3);
       var guid=typeof(IAudioClient).GUID;
       int hr=ActivateAudioInterfaceAsync(@"VAD\Process_Loopback",ref guid,ref v,a,out op);
       Marshal.ThrowExceptionForHR(hr);
       if(!a.complete.Wait(4000))throw new TimeoutException("等待播放设备超时");
       if(a.error!=null)throw a.error;
       device=(IAudioClient)a.audio;
       var pcm=new Pcm{format=1,channels=1,rate=16000,bytesPerSec=32000,align=2,bits=16};
       device.Initialize(0,0x80020000,2000000,0,ref pcm,IntPtr.Zero);
       Guid service=typeof(IAudioCaptureClient).GUID;
       object obj;device.GetService(ref service,out obj);reader=(IAudioCaptureClient)obj;
     }catch{Dispose();throw;}
     finally{Marshal.FreeHGlobal(v.data);if(op!=null)Marshal.ReleaseComObject(op);}
   }
   public void Start(){started=false;Discontinuities=0;device.Start();active=true;}
   public void Stop(){if(active){active=false;device.Stop();device.Reset();}}
   public float Peak{get;private set;}
   public unsafe int Drain(AudioFeed session) {
      Peak=0;int total=0,n;
      for(int j=0;j<40;j++){
        reader.GetNextPacketSize(out n);if(n==0)break;
        IntPtr mem;uint flags;ulong pos,ts;
        reader.GetBuffer(out mem,out n,out flags,out pos,out ts);
        if(n==0)break;
        try {
          if((flags&1)!=0&&started)Discontinuities++;
          bool silent=(flags&2)!=0||mem==IntPtr.Zero;
          short* samples=(short*)mem.ToPointer();
          var block=new float[n];
          if(!silent)for(int i=0;i<n;i++){
             block[i]=samples[i]/32768f;Peak=Math.Max(Peak,Math.Abs(block[i]));
          }
          session.Send(block);
          total+=n;started=true;
        } finally{reader.ReleaseBuffer(n);}
      }
      return total;
   }
   public void Dispose(){
      try{Stop();}catch(COMException){}
      if(reader!=null){Marshal.ReleaseComObject(reader);reader=null;}
      if(device!=null){Marshal.ReleaseComObject(device);device=null;}
   }
 }
}
