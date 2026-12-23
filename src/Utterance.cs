using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Ting {
 internal sealed class Word {
    public readonly string Surface,Key;
    public readonly double Time;
    public Word(string text,double at){Surface=text;Time=at;Key=text.Trim().ToLowerInvariant();}
 }
 internal sealed class Phrase {
    public readonly string Raw;
    public readonly List<Word> Words=new List<Word>();
    public Phrase(string text){Raw=text;}
 }
 // Same alignment as macos/Sources/Utterance.swift. Repeated words are only
 // candidates for removal when they occupy the same time in overlapping audio.
 internal sealed class Transcript {
    readonly StringBuilder committed=new StringBuilder();
    List<Word> previous=new List<Word>();
    double? center;
    public void Append(Phrase p,double? next){
      int keep=previous.Count,skip=0;
      var incoming=p.Words;
      if(center.HasValue && keep>0 && incoming.Count>0){
        double seam=center.Value,best=double.PositiveInfinity;
        for(int i=0;i<previous.Count;i++){
          var a=previous[i];
          if(Math.Abs(a.Time-seam)>=1.1 || !Array.Exists(a.Key.ToCharArray(),char.IsLetterOrDigit))continue;
          for(int j=0;j<incoming.Count;j++){
            var b=incoming[j];double delta=Math.Abs(a.Time-b.Time);
            if(b.Time>=seam+1.4||delta>.32||a.Key!=b.Key)continue;
            double cost=delta*2+Math.Abs(seam-(a.Time+b.Time)/2);
            for(int d=-1;d<=1;d+=2){
              if(i+d>=0&&j+d>=0&&i+d<previous.Count&&j+d<incoming.Count&&previous[i+d].Key==incoming[j+d].Key)cost-=.16;
            }
            if(cost<best){best=cost;keep=i+1;skip=j+1;}
          }
        }
        if(double.IsInfinity(best)){
          while(keep>0 && previous[keep-1].Time>=seam)keep--;
          while(skip<incoming.Count && incoming[skip].Time<seam)skip++;
        }
      }
      for(int i=0;i<keep;i++)committed.Append(previous[i].Surface);
      if(incoming.Count==0)committed.Append(p.Raw);
      previous=incoming.GetRange(skip,incoming.Count-skip);
      center=next;
    }
    public string Text(){
      var result=new StringBuilder(committed.ToString());
      foreach(var word in previous)result.Append(word.Surface);
      return Model.Clean(result.ToString());
    }
 }

 // WASAPI supplies mono 16 kHz PCM. Keep one bounded window and its overlap.
 internal sealed class Utterance {
    const int Rate=16000,Frame=160,Overlap=38400;
    readonly float[] samples=new float[Rate*10];
    readonly Func<float[],double,Phrase> decode;
    readonly Transcript transcript=new Transcript();
    long start;
    int count,frame,voiceEnd,hot,carried,lastRequest=-Rate;
    float power,peak;
    Phrase preview;
    public bool HadSignal{get;private set;}
    public int Runs{get;private set;}
    public Utterance(Func<float[],double,Phrase> fn){decode=fn;}
    public void Push(float value){
      float x=float.IsInfinity(value)||float.IsNaN(value)?0:Math.Max(-1,Math.Min(1,value));
      samples[count++]=x;power+=x*x;peak=Math.Max(peak,Math.Abs(x));
      // Half of a 150ms pause leaves 75ms of pre-roll, not a multiple
      // of the frame size. Flush the partial frame at the hard window edge.
      if(++frame==Frame || count==samples.Length)ProcessFrame();
    }
    void ProcessFrame(){
      if(Math.Sqrt(power/frame)>Math.Max(.00025,Math.Min(.003,peak*.007))){
        if(++hot>=5)HadSignal=true;
        voiceEnd=count;preview=null;
      }
      frame=0;power=0;
      int silent=count-voiceEnd;
      if(hot<5 && silent>=Rate/2){Advance(Rate/5);return;}
      if(hot>=5 && silent>=2400){
        bool commit=voiceEnd-carried>=4*Rate||silent>=11200;
        if(preview==null&&(commit||count-lastRequest>=Rate)){
          preview=Recognize();lastRequest=count;
        }
        if(commit){
          transcript.Append(preview,null);
          Advance(Math.Min(silent/2,Rate/10));
        }
      }
      if(count==samples.Length){
        if(hot>=5){
          transcript.Append(Recognize(),(start+count-Overlap/2)/(double)Rate);
          Advance(Overlap);carried=Overlap;
        }else Advance(Rate/5);
      }
    }
    void Advance(int keep){
      start+=count-keep;
      Array.Copy(samples,count-keep,samples,0,keep);
      count=keep;voiceEnd=hot=carried=0;peak=0;lastRequest=-Rate;preview=null;
    }
    Phrase Recognize(){
      Runs++;
      int length=Math.Min(count,voiceEnd+Rate/5);
      float[] clip=new float[length];
      float gain=peak>0 && peak<.12f?Math.Min(12,.32f/peak):1;
      for(int i=0;i<length;i++)clip[i]=samples[i]*gain;
      return decode(clip,start/(double)Rate);
    }
    public string Finish(){
      if(frame>0)ProcessFrame();
      if(hot>=5||(carried>0 && hot>0))transcript.Append(preview??Recognize(),null);
      return transcript.Text();
    }
 }

 // Capture never waits for inference. Bound the backlog even under overload.
 internal sealed class AudioFeed {
    readonly System.Collections.Concurrent.BlockingCollection<float[]> queue=
      new System.Collections.Concurrent.BlockingCollection<float[]>(1024);
    readonly CancellationTokenSource cancel=new CancellationTokenSource();
    readonly Utterance u;
    public readonly Task<string> Result;
    public bool HadSignal {get{return u.HadSignal;}}
    public AudioFeed(Task<Model> model){
      u=new Utterance((samples,offset)=>model.GetAwaiter().GetResult().Decode(samples,offset));
      Result=Task.Factory.StartNew<string>(Consume,CancellationToken.None,TaskCreationOptions.LongRunning,TaskScheduler.Default);
    }
    string Consume(){
      foreach(var block in queue.GetConsumingEnumerable(cancel.Token)){
        if(cancel.IsCancellationRequested)return "";
        foreach(float x in block)u.Push(x);
      }
      return cancel.IsCancellationRequested?"":u.Finish();
    }
    public void Send(float[] block){
      if(Result.IsFaulted)throw new InvalidOperationException("转写失败",Result.Exception);
      if(!queue.TryAdd(block))throw new InvalidOperationException("转写积压，请重试");
    }
    public void Close(){queue.CompleteAdding();}
    public void Cancel(){cancel.Cancel();queue.CompleteAdding();}
 }
}
