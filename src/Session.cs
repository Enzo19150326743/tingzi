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
   Model model;
   Audio audio;
   AudioFeed current;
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
   public void Boot(){thread.Start();Connect(new Target(),0);}
   void Post(Action a){actions.Enqueue(a);trigger.Set();}
   void CloseAudio(){if(audio!=null){audio.Dispose();audio=null;}}
   void Prepare(){
      if(!target.Valid())throw new ArgumentException("目标应用已关闭");
      if(audio==null)audio=new Audio(target.Id);
   }
   public void Connect(Target app,int sequence){
      Post(delegate{
        ticket=sequence;target=app;
        if(current!=null)current.Cancel();current=null;CloseAudio();
        if(model==null)model=new Model(AppDomain.CurrentDomain.BaseDirectory,2);
        Prepare();Notify(ticket,"ready","");
      });
   }
   public void Begin(int sequence,bool check){
      Post(delegate{
        ticket=sequence;Level=0;
        if(check){
          CloseAudio();
          using(var proc=Process.GetCurrentProcess())audio=new Audio(proc.Id);
        }else Prepare();
        current=new AudioFeed(model);
        audio.Start();lastPacket.Restart();
        Notify(ticket,"started","");
      });
   }
   public void End(int sequence,long t){
      Post(delegate{if(current!=null && ticket==sequence)Complete(t);});
   }
   void Complete(long t){
      audio.Drain(current);
      var finished=current;current=null;
      bool gap=audio.Discontinuities>0;
      finished.Close();
      Final(ticket,finished,t,gap);
      CloseAudio();
   }
   public void Cancel(int sequence){
      Post(delegate{
        if(ticket!=sequence)return;
        if(current!=null)current.Cancel();current=null;Level=0;CloseAudio();
      });
   }
   void Work(){
     while(!quitting){
       try{
         Action cmd;while(!quitting&&actions.TryDequeue(out cmd))cmd();
         if(quitting)break;
         if(current!=null){
           int n=audio.Drain(current);
           if(n>0){
             lastPacket.Restart();
             Level=Math.Max(Level*.80f,(float)Math.Min(1,Math.Sqrt(audio.Peak)*2));
           }else if(lastPacket.ElapsedMilliseconds>80)Level=0;
           if(current.Result.IsFaulted)throw new InvalidOperationException("转写失败",current.Result.Exception);
         }
         trigger.WaitOne(current==null?Timeout.Infinite:6);
       }catch(Exception ex){
         if(current!=null)current.Cancel();current=null;CloseAudio();Level=0;
         string msg=ex is InvalidOperationException?ex.Message:model==null?"模型加载失败":!target.Valid()?"目标应用已关闭":"播放设备连接失败";
         Notify(ticket,"error",msg+"（"+ex.HResult.ToString("X8")+"）");
       }
     }
     if(current!=null)current.Cancel();current=null;CloseAudio();
     if(model!=null)model.Dispose();
   }
   public void Dispose(){quitting=true;trigger.Set();if(thread.Join(1200))trigger.Dispose();}
 }
}
