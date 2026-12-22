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
      Decode(new float[16000],0);
    }
    public static string Clean(string s){
      s=Regex.Replace(s.Trim(),@"(?<=[\u3000-\u9fff，。！？；：、])\s+(?=[\u3000-\u9fff，。！？；：、])","");
      s=Regex.Replace(s,@"(?<![a-zA-Z])([A-Z])\s+(?=[A-Z](?![a-zA-Z]))","$1");
      s=Regex.Replace(s,@"\s+([，。！？：；、,.!?:;])","$1");
      return Regex.IsMatch(s,@"[\p{L}\p{N}]")?s:"";
    }
    // Prefix of SherpaOnnxOfflineRecognizerResult from the 2.0.4 header.
    [StructLayout(LayoutKind.Sequential)]
    struct Output {public IntPtr text,times; public int count; public IntPtr tokens,tokenArray;}
    static string ReadUtf8(IntPtr text){
      if(text==IntPtr.Zero)return "";
      int n=0;while(n<65536 && Marshal.ReadByte(text,n)!=0)n++;
      byte[] bytes=new byte[n]; Marshal.Copy(text,bytes,0,n);
      return Encoding.UTF8.GetString(bytes);
    }
    public Phrase Decode(float[] data,double offset){
      if(data.Length==0||data.Length>160000)throw new ArgumentOutOfRangeException("data");
      if(data.Length<4000)Array.Resize(ref data,4000);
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
          Output o=(Output)Marshal.PtrToStructure(result,typeof(Output));
          var phrase=new Phrase(ReadUtf8(o.text));
          if(o.times!=IntPtr.Zero && o.tokenArray!=IntPtr.Zero && o.count>0 && o.count<=65536){
            var times=new float[o.count];Marshal.Copy(o.times,times,0,o.count);
            for(int i=0;i<times.Length;i++){
              string t=ReadUtf8(Marshal.ReadIntPtr(o.tokenArray,i*IntPtr.Size));
              if(t.Length>0)phrase.Words.Add(new Word(t,offset+times[i]));
            }
          }
          return phrase;
        }finally{
          if(result!=IntPtr.Zero)SherpaOnnxDestroyOfflineRecognizerResult(result);
          SherpaOnnxDestroyOfflineStream(stream);
        }
      }
    }
    public void Dispose(){lock(this){if(engine!=IntPtr.Zero){SherpaOnnxDestroyOfflineRecognizer(engine);engine=IntPtr.Zero;}}}
 }

}
