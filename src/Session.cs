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
   readonly Stopwatch listening=new Stopwatch(),lastPacket=new Stopwatch();
   Model model;
   Audio audio;
   Utterance current;
   Target target=new Target();
   int seconds,ticket;
   volatile bool quitting;
   public volatile float Level;
   public Action<int,string,string> Notify;
   public Action<int,Task<string>,long,bool> Final;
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
        current=null;CloseAudio();
        if(model==null)model=new Model(AppDomain.CurrentDomain.BaseDirectory,2);
        Prepare();Notify(ticket,"ready","");
      });
   }
   public void Begin(int sequence,int limit){
      Post(delegate{
        ticket=sequence;seconds=limit;Level=0;
        Prepare();
        current=new Utterance(model.Decode,limit);
        audio.Start();listening.Restart();lastPacket.Restart();
      });
   }
   public void End(int sequence,long t){
      Post(delegate{if(current!=null && ticket==sequence)Complete(t);});
   }
   void Complete(long t){
      audio.Drain(current);
      var finished=current;current=null;
      bool gap=audio.Discontinuities>0;
      var task=finished.Finish();
      Final(ticket,task,t,gap);
      CloseAudio();
   }
   public void Cancel(int sequence){
      Post(delegate{
        if(ticket!=sequence)return;
        current=null;Level=0;CloseAudio();
      });
   }
   void Work(){
     while(!quitting){
       try{
         Action cmd;while(!quitting&&actions.TryDequeue(out cmd))cmd();
         if(quitting)break;
         if(current!=null){
           int n=audio.Drain(current);
           if(n!=0)lastPacket.Restart();
           Level=lastPacket.ElapsedMilliseconds>100?0:current.Meter;
           if(listening.ElapsedMilliseconds>=seconds*1000||current.Count>=seconds*16000){Complete(Now);continue;}
           current.Poll((int)lastPacket.ElapsedMilliseconds);
         }
         trigger.WaitOne(current==null?Timeout.Infinite:6);
       }catch(Exception ex){
         current=null;CloseAudio();Level=0;
         string msg=model==null?"模型加载失败":!target.Valid()?"目标应用已关闭":"播放设备连接失败";
         Notify(ticket,"error",msg+"（"+ex.HResult.ToString("X8")+"）");
       }
     }
     current=null;CloseAudio();
     if(model!=null)model.Dispose();
   }
   public void Dispose(){quitting=true;trigger.Set();if(thread.Join(1200))trigger.Dispose();}
 }
}
