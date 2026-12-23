using System;
using System.Diagnostics;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;

namespace Ting {
 internal sealed class Target {
   public int Id;
   public long Birth;
   public string Label="电脑声音";
   public string Display="所有电脑声音";
   public bool Valid() {
     if(Id==0)return true;
     try{using(var p=Process.GetProcessById(Id)){return !p.HasExited && p.StartTime.Ticks==Birth;}}
     catch{return false;}
   }
   public override string ToString(){return Display;}
 }
 internal sealed class Session:IDisposable {
   readonly ConcurrentQueue<Action> actions=new ConcurrentQueue<Action>();
   readonly AutoResetEvent trigger=new AutoResetEvent(false);
   readonly Thread thread;
   readonly Stopwatch lastPacket=new Stopwatch();
   Task<Model> warmup;
   // The loopback and keyboard must be ready before inference finishes
   // warming up. Only the worker decoding its first phrase may have to wait.
   void PrepareModel(){
     if(warmup==null||warmup.IsFaulted)
       warmup=Task.Run(()=>new Model(AppDomain.CurrentDomain.BaseDirectory,2));
   }
   Audio audio;
   AudioFeed current;
   readonly Replay replay=new Replay();
   bool rewind,streaming,testing;
   int gapStart;
   void StartStream(){
     if(!streaming){audio.Start();streaming=true;}
     gapStart=audio.Discontinuities;
   }
   void Cache(float[] block){replay.Add(block,Now);}
   void Standby(){
     if(testing){CloseAudio();testing=false;}
     if(rewind){Prepare();StartStream();}
     else CloseAudio();
   }
   Target target=new Target();
   int ticket;
   volatile bool quitting;
   public volatile float Level;
   public Action<int,string,string> Notify;
   public Action<int,AudioFeed,long,bool> Final;
   public static long Now{get{return Stopwatch.GetTimestamp();}}
   public static double Since(long t){return (Now-t)*1000.0/Stopwatch.Frequency;}
   public Session(){
      thread=new Thread(Work){IsBackground=true,Name="Ting.Capture"};
      thread.SetApartmentState(ApartmentState.MTA);
   }
   public void Boot(bool buffer){thread.Start();Connect(new Target(),0,buffer);}
   void Post(Action a){actions.Enqueue(a);trigger.Set();}
   void CloseAudio(){replay.Clear();streaming=false;if(audio!=null){audio.Dispose();audio=null;}}
   void Prepare(){
      if(!target.Valid())throw new ArgumentException("目标应用已关闭");
      if(audio==null)audio=new Audio(target.Id);
   }
   public void Connect(Target app,int sequence,bool buffer){
      Post(delegate{
        ticket=sequence;target=app;rewind=buffer;testing=false;
        if(current!=null)current.Cancel();current=null;CloseAudio();
        PrepareModel();
        Prepare();
        if(rewind)StartStream();else warmup.GetAwaiter().GetResult();
        Notify(ticket,"ready","");
      });
   }
   public void Begin(int sequence,bool check){
      Post(delegate{
        ticket=sequence;Level=0;testing=check;
        if(check){
          CloseAudio();
          using(var proc=Process.GetCurrentProcess())audio=new Audio(proc.Id);
        }else Prepare();
        current=new AudioFeed(warmup);
        if(streaming){
          audio.Drain(Cache);
          float[] prefix=replay.Take(Now);
          if(prefix.Length>0)current.Send(prefix);
        }else StartStream();
        lastPacket.Restart();
        Notify(ticket,"started","");
      });
   }
   public void End(int sequence,long t){
      Post(delegate{if(current!=null && ticket==sequence)Complete(t);});
   }
   void Complete(long t){
      audio.Drain(current.Send);
      var finished=current;current=null;
      bool gap=audio.Discontinuities>gapStart;
      finished.Close();
      Final(ticket,finished,t,gap);
      Standby();
   }
   public void Cancel(int sequence){
      Post(delegate{
        if(ticket!=sequence)return;
        if(current!=null)current.Cancel();current=null;Level=0;CloseAudio();Standby();
      });
   }
   public void Pause(int sequence){
     Post(delegate{
        ticket=sequence;rewind=testing=false;Level=0;
        if(current!=null)current.Cancel();
        current=null;CloseAudio();
     });
   }
   void Work(){
     while(!quitting){
       try{
         Action cmd;while(!quitting&&actions.TryDequeue(out cmd))cmd();
         if(quitting)break;
         if(streaming&&warmup!=null&&warmup.IsFaulted)
           throw new InvalidOperationException("模型加载失败",warmup.Exception);
         if(current!=null){
           int n=audio.Drain(current.Send);
           if(n>0){
             lastPacket.Restart();
             Level=Math.Max(Level*.80f,(float)Math.Min(1,Math.Sqrt(audio.Peak)*2));
           }else if(lastPacket.ElapsedMilliseconds>80)Level=0;
           if(current.Result.IsFaulted)throw new InvalidOperationException("转写失败",current.Result.Exception);
         }
         if(current==null&&streaming){
           audio.Drain(Cache);replay.Trim(Now);
         }
         trigger.WaitOne(current!=null?6:streaming?20:Timeout.Infinite);
       }catch(Exception ex){
         if(current!=null)current.Cancel();current=null;CloseAudio();Level=0;
         string msg=ex is InvalidOperationException?ex.Message:warmup==null||warmup.IsFaulted?"模型加载失败":!target.Valid()?"目标应用已关闭":"播放设备连接失败";
         Notify(ticket,"error",msg+"（"+ex.HResult.ToString("X8")+"）");
       }
     }
     if(current!=null)current.Cancel();current=null;CloseAudio();
     if(warmup!=null)warmup.ContinueWith(t=>{
       if(t.Status==TaskStatus.RanToCompletion)t.Result.Dispose();
     },TaskContinuationOptions.ExecuteSynchronously);
   }
   public void Dispose(){quitting=true;trigger.Set();if(thread.Join(1200))trigger.Dispose();}
 }
}
