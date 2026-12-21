using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using Ting;
class Checks {
 [DllImport("kernel32.dll", CharSet=CharSet.Unicode)]static extern bool SetDllDirectory(string path);
 static void Require(bool ok,string label){if(!ok)throw new Exception(label);Console.WriteLine("PASS "+label);}
 static void Test(string root,Model model,string file,string expected){
   var data=File.ReadAllBytes(Path.Combine(root,"tests","samples",file+".wav"));
   int start=System.Text.Encoding.ASCII.GetString(data,0,128).IndexOf("data")+8;
   var u=new Utterance(model.Decode,30);
   for(int i=start;i<data.Length-1;i+=2){
     u.Push(BitConverter.ToInt16(data,i)/32768f);
     if((i-start)%320==318){u.Poll(0);u.WaitTest();}
   }
   string got=u.Finish().Result;
   Require(System.Text.RegularExpressions.Regex.Replace(got,@"[\s\p{P}]","")==expected,file+" speech");
 }
 static int Main(string[] a){
   try{
     var u=new Utterance(s=>"wrong",30);
     for(int i=0;i<5000;i++)u.Push(0);
     Require(u.Finish().Result=="","silence");
     var v=new Utterance(s=>s.Length.ToString(),30);
     for(int i=0;i<16000;i++)v.Push(.25f);
     for(int i=0;i<4000;i++)v.Push(0);
     v.Poll(0);v.WaitTest();
     for(int i=0;i<8000;i++)v.Push(.3f);
     Require(v.Finish().Result=="28000"&&v.Runs==2,"resume invalidates tentative result");
     Require(Model.Clean("中文， 继续。")=="中文，继续。","punctuation");
     Require(SetDllDirectory(Path.Combine(a[0],"app")),"runtime");
     using(var model=new Model(Path.Combine(a[0],"app"),2)){
       Test(a[0],model,"q0","请你做一个简单的自我介绍");
       Test(a[0],model,"q2","假如你在项目上线以后发现用户反馈页面加载速度特别慢你会怎么定位这个问题如果最后发现是数据库查询导致的你会采取哪些措施来优化你又怎么验证优化的效果");
     }
     return 0;
   }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
 }
}
