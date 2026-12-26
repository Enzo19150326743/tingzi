using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Ting;
class Checks {
 [DllImport("kernel32.dll", CharSet=CharSet.Unicode)] static extern bool SetDllDirectory(string path);
 static void Require(bool ok,string label){if(!ok)throw new Exception(label);Console.WriteLine("PASS "+label);}
 static float[] Load(string root,string file){
   var data=File.ReadAllBytes(Path.Combine(root,"tests","samples",file+".wav"));
   int start=Encoding.ASCII.GetString(data,0,128).IndexOf("data")+8;
   var result=new float[BitConverter.ToInt32(data,start-4)/2];
   for(int j=0;j<result.Length;j++)result[j]=BitConverter.ToInt16(data,start+j*2)/32768f;
   return result;
 }
 static string Text(Utterance u){return Regex.Replace(u.Finish(),@"[\s\p{P}]","");}
 static void Test(string root,Model model,string file,string expected){
   var u=new Utterance(model.Decode);
   foreach(float x in Load(root,file))u.Push(x);
   Require(Text(u)==expected,file+" speech");
 }
 static void Feed(Utterance u,int n,float x){for(int i=0;i<n;i++)u.Push(x);}
 static int Main(string[] a){
   try{
     CopyKeysChecks.Test();
     var u=new Utterance((s,t)=>new Phrase("unexpected"));
     Feed(u,90*16000,0);
     Require(u.Finish()==""&&u.Runs==0,"90s silence");
     var v=new Utterance((s,t)=>new Phrase(s.Length.ToString()));
     Feed(v,16000,.25f);Feed(v,4000,0);
     Require(v.Runs==1,"pause preview");
     Feed(v,8000,.3f);Require(v.Finish()=="28000"&&v.Runs==2,"resume invalidates tentative result");
     Require(Model.Clean("中文， 继续。 A B C !")=="中文，继续。 ABC!","punctuation and acronyms");
     var boundary=new Utterance((samples,t)=>{
       if(samples.Length>160000)throw new Exception("window too long");
       return new Phrase("字");
     });
     Feed(boundary,64000,.2f);Feed(boundary,2400,0);Feed(boundary,180000,.1f);
     Require(boundary.Finish()=="字字字","75ms carry then uninterrupted speech");
     var tr=new Transcript();
     var p=new Phrase("");p.Words.Add(new Word("再",8.5));p.Words.Add(new Word("再",8.9));p.Words.Add(new Word("看",9.2));
     var q=new Phrase("");q.Words.Add(new Word("再",8.92));q.Words.Add(new Word("看",9.22));q.Words.Add(new Word("看",10.1));
     tr.Append(p,8.8);tr.Append(q,null);Require(tr.Text()=="再再看看","time-aligned seam");
     var noMatch=new Transcript();
     var r=new Phrase("");r.Words.Add(new Word("错",8.2));r.Words.Add(new Word("字",9.5));
     noMatch.Append(p,8.8);noMatch.Append(r,null);Require(noMatch.Text()=="再字","midpoint seam");
#if PORTABLE
     Console.WriteLine("Portable checks complete. Native Windows runtime and ASR tests skipped.");
#else
     Require(SetDllDirectory(Path.Combine(a[0],"app")),"runtime");
     using(var model=new Model(Path.Combine(a[0],"app"),2)){
       Test(a[0],model,"q0","请你做一个简单的自我介绍");
       Test(a[0],model,"q2","假如你在项目上线以后发现用户反馈页面加载速度特别慢你会怎么定位这个问题如果最后发现是数据库查询导致的你会采取哪些措施来优化你又怎么验证优化的效果");
       var sample=Load(a[0],"q0");
       var repeated=new Utterance(model.Decode);
       for(int j=0;j<2;j++){foreach(float x in sample)repeated.Push(x);Feed(repeated,16000,0);}
       Require(Regex.Matches(Text(repeated),"自我介绍").Count==2,"intentional repeats");
       var rapid=new Utterance(model.Decode);
       foreach(var name in new[]{"q2","q6","q8"}){
         var samples=Load(a[0],name);
         int quiet=0;
         for(int j=0;j<samples.Length;j+=160){
           int k=Math.Min(j+160,samples.Length);float max=0;
           for(int i=j;i<k;i++)max=Math.Max(max,Math.Abs(samples[i]));
           quiet=max<22/32768f?quiet+1:0;
           if(quiet<=4)for(int i=j;i<k;i++)rapid.Push(samples[i]);
         }
       }
       string all=Text(rapid);Console.WriteLine(all);
       Require(rapid.Runs>=5&&Regex.Matches(all,"数据库").Count==1&&all.Contains("推迟发布")&&all.EndsWith("自己的判断"),"continuous speech >30s");
     }
#endif
     return 0;
   }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
 }
}
