using System;
using System.IO;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Ting.Native;

namespace Ting {
 internal sealed class Model : IDisposable {
    const string Lib="sherpa-onnx-c-api.dll";
    [DllImport(Lib)] static extern IntPtr SherpaOnnxGetVersionStr();
    [DllImport(Lib)] static extern IntPtr SherpaOnnxCreateOfflineRecognizer(ref OfflineRecognizerConfig config);
    [DllImport(Lib)] static extern IntPtr SherpaOnnxCreateOfflineStream(IntPtr engine);
    [DllImport(Lib)] static extern void SherpaOnnxAcceptWaveformOffline(IntPtr stream,int rate,float[] audio,int count);
    [DllImport(Lib)] static extern void SherpaOnnxDecodeOfflineStream(IntPtr engine,IntPtr stream);
    [DllImport(Lib)] static extern IntPtr SherpaOnnxGetOfflineStreamResult(IntPtr stream);
    [DllImport(Lib)] static extern void SherpaOnnxDestroyOfflineRecognizerResult(IntPtr result);
    [DllImport(Lib)] static extern void SherpaOnnxDestroyOfflineStream(IntPtr stream);
    [DllImport(Lib)] static extern void SherpaOnnxDestroyOfflineRecognizer(IntPtr engine);
    IntPtr engine;
    public Model(string root,int threads) {
      if(IntPtr.Size!=8 || !Marshal.PtrToStringAnsi(SherpaOnnxGetVersionStr()).Contains("2.0.4"))throw new InvalidOperationException("推理库版本不符");
      List<IntPtr> strings=new List<IntPtr>();
      Func<string,IntPtr> utf8=s=>{
        byte[] bytes=Encoding.UTF8.GetBytes(s+"\0");
        IntPtr p=Marshal.AllocHGlobal(bytes.Length);strings.Add(p);Marshal.Copy(bytes,0,p,bytes.Length);return p;};
      Func<string,IntPtr> file=s=>{
        string path=Path.Combine(root,"model",s);
        if(!File.Exists(path))throw new FileNotFoundException("模型文件缺失",s);
        return utf8(path);
      };
      try{
        OfflineRecognizerConfig c=new OfflineRecognizerConfig();
        c.feat_config.sample_rate=16000;c.feat_config.feature_dim=80;
        c.model_config.transducer.encoder=file("encoder-epoch-99-avg-1.int8.onnx");
        c.model_config.transducer.decoder=file("decoder-epoch-99-avg-1.onnx");
        c.model_config.transducer.joiner=file("joiner-epoch-99-avg-1.int8.onnx");
        c.model_config.tokens=file("tokens.txt");
        c.model_config.provider=utf8("cpu");c.model_config.num_threads=threads;
        c.model_config.model_type=utf8("transducer");c.decoding_method=utf8("greedy_search");
        c.max_active_paths=4;
        engine=SherpaOnnxCreateOfflineRecognizer(ref c);
        if(engine==IntPtr.Zero)throw new InvalidDataException("模型初始化失败");
      }finally{foreach(var p in strings)Marshal.FreeHGlobal(p);}
      Decode(new float[16000]);
    }
    public static string Clean(string s){
      s=Regex.Replace(s.Trim(),@"(?<=[\u3000-\u9fff，。！？；：、])\s+(?=[\u3000-\u9fff，。！？；：、])","");
      return Regex.IsMatch(s,@"[\p{L}\p{N}]")?s:"";
    }
    public string Decode(float[] data){
      lock(this){
        if(engine==IntPtr.Zero)throw new ObjectDisposedException("model");
        IntPtr stream=SherpaOnnxCreateOfflineStream(engine);
        if(stream==IntPtr.Zero)throw new InvalidOperationException();
        IntPtr result=IntPtr.Zero;
        try{
          SherpaOnnxAcceptWaveformOffline(stream,16000,data,data.Length);
          SherpaOnnxDecodeOfflineStream(engine,stream);
          result=SherpaOnnxGetOfflineStreamResult(stream);
          if(result==IntPtr.Zero)throw new InvalidDataException();
          IntPtr text=Marshal.ReadIntPtr(result);
          if(text==IntPtr.Zero)return "";
          int n=0;while(n<65536&&Marshal.ReadByte(text,n)!=0)++n;
          byte[] bytes=new byte[n];Marshal.Copy(text,bytes,0,n);
          return Clean(Encoding.UTF8.GetString(bytes));
        }finally{
          if(result!=IntPtr.Zero)SherpaOnnxDestroyOfflineRecognizerResult(result);
          SherpaOnnxDestroyOfflineStream(stream);
        }
      }
    }
    public void Dispose(){lock(this){if(engine!=IntPtr.Zero){SherpaOnnxDestroyOfflineRecognizer(engine);engine=IntPtr.Zero;}}}
 }

 // Only the capture thread mutates the buffer. The decoder sees immutable snapshots.
 internal sealed class Utterance {
    readonly float[] samples;
    readonly Func<float[],string> decode;
    int pos,lastVoice,hotFrames,planned=-1,nextAttempt,frame;
    float framePeak;
    Task<string> job;
    int committed, splitAt, splitVoice;
    string prefix="";
#if TEST
    public void WaitTest(){if(job!=null)job.Wait();}
#endif
    public int Count{get{return pos;}}
    public int Runs{get;private set;}
    public float Meter{get;private set;}
    public bool HasSignal{get{return hotFrames>=6;}}
    public Utterance(Func<float[],string> fn,int seconds){samples=new float[16000*seconds];decode=fn;}
    public void Push(float x){
      if(pos==samples.Length)return;
      if(float.IsNaN(x)||float.IsInfinity(x))x=0;
      samples[pos++]=x;framePeak=Math.Max(framePeak,Math.Abs(x));
      if(++frame==160){
        Meter=Math.Max(Meter*.84f,(float)Math.Min(1,Math.Sqrt(framePeak)*1.9));
        if(framePeak>.0006f){lastVoice=pos;hotFrames++;}
        framePeak=0;frame=0;
      }
    }
    public void Poll(int quietMs){
      if(!HasSignal||planned==lastVoice||pos<nextAttempt||Math.Max((pos-lastVoice)/16,quietMs)<180)return;
      if(job!=null&&!job.IsCompleted)return;
      StartJob(true); nextAttempt=pos+16000;
    }
    void StartJob(bool pause){
      // Reuse a completed phrase only across a genuine pause, with enough new speech
      // for an independent decode. A short correction instead re-opens the phrase.
      if(splitAt>committed && lastVoice-splitAt>=24000 && hotFrames-splitVoice>=70
         && job!=null && job.Status==TaskStatus.RanToCompletion && job.Result.Length>prefix.Length){
        prefix=job.Result;
        // A pause inside a dependent clause can look like a sentence end to an
        // isolated decoder. Only normalise punctuation at this exact join.
        prefix=Regex.Replace(prefix,@"(如果[^。？！，]{1,35}|假如[^。？！，]{1,35}|过程中|之前|之后|的时候|的话|按照[^。？！，]{1,18})。$", "$1，");
        committed=splitAt;
      }
      splitAt=0;
      planned=lastVoice;Runs++;
      int n=Math.Min(pos,lastVoice+3200);
      float[] snap=new float[Math.Max(4000,n-committed)];
      float max=0;
      for(int i=committed;i<n;i++)max=Math.Max(max,Math.Abs(samples[i]));
      float gain=max<.18f?Math.Min(12,.38f/Math.Max(max,.0001f)):1;
      for(int i=committed;i<n;i++)snap[i-committed]=samples[i]*gain;
      if(pause && lastVoice-committed>=96000 && pos-lastVoice>=2880){
        splitAt=lastVoice+1440;splitVoice=hotFrames;
      }
      string head=prefix;
      job=Task.Run(()=>head+decode(snap));
    }
    public Task<string> Finish(){
      if(framePeak>.0006f)lastVoice=pos;
      if(!HasSignal)return Task.FromResult("");
      if(planned!=lastVoice||job==null||job.IsFaulted)StartJob(false);
      return job;
    }
 }
}
