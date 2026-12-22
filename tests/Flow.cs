using System;
using System.IO;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Media;
using System.Runtime.InteropServices;
namespace Ting {
 partial class Bar {
  [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
  static void Assert(bool x,string s){if(!x)throw new Exception(s);Console.WriteLine("PASS "+s);}
  async Task WaitFor(Func<bool> f,string label,int timeout=15000){
   var sw=Stopwatch.StartNew();while(!f()&&sw.ElapsedMilliseconds<timeout)await Task.Delay(40);Assert(f(),label);
  }
  void FireKey(){Desktop.PostMessage(handle,0x0312,new IntPtr(hotId),IntPtr.Zero);}
  public async void RunSuite(IntPtr old){
   try{
    await WaitFor(()=>available||ui.stage==Stage.Fail,"initialization");
    Assert(available,ui.hint+" loaded");
    Assert(!IsActive&&(Desktop.GetWindowLong(handle,-20)&0x08000000)!=0,"WS_EX_NOACTIVATE");
    Assert(hotId!=0 && !Desktop.RegisterHotKey(handle,31,0x4000,(uint)pref.Key),"hotkey binding "+ui.key);
    Console.WriteLine("focus same "+(old==GetForegroundWindow()));
    var proc=Process.GetCurrentProcess();
    Connect(new Target{Id=proc.Id,Birth=proc.StartTime.Ticks,Label="Test"});
    await WaitFor(()=>available,"targeted audio");
    FireKey();await WaitFor(()=>ui.stage==Stage.Listening,"first key starts");
    Action("cancel");await Task.Delay(120);
    Assert(ui.stage==Stage.Idle&&!Busy,"cancel");
    pref.Protect=true;
    FireKey();await WaitFor(()=>ui.stage==Stage.Listening,"second recording after cancel");
    var data=File.ReadAllBytes(Path.Combine("tests","samples","q0.wav"));int first=System.Text.Encoding.ASCII.GetString(data,0,128).IndexOf("data")+8;
    for(int i=first;i<data.Length-1;i+=2){short n=(short)(BitConverter.ToInt16(data,i)/95);data[i]=(byte)n;data[i+1]=(byte)(n>>8);}
    using(var player=new SoundPlayer(new MemoryStream(data))){
       player.Load();await Task.Delay(120);await Task.Run(()=>player.PlaySync());
       clipboard=0;pref.Protect=true; // force clipboard protection. Never change the desktop clipboard.
       FireKey();await WaitFor(()=>!Busy,"second key stops");
       Console.WriteLine(ui.stage+" "+ui.hint+" "+ui.text+" "+ui.ms);
       Assert(ui.stage==Stage.Manual&&ui.text.Contains("自我介绍"),"transcript held and focus safe");
    }
    var saved=ui.text;
    Begin(true);await WaitFor(()=>ui.stage==Stage.Listening,"self-check start");
    await WaitFor(()=>!Busy,"self-check end");
    Assert(ui.hint.Contains("自检通过")&&ui.text==saved,"sample recognized without replacing last");
    Assert(View.Duration(67)=="01:07"&&View.Duration(3600)=="1:00:00","timer format");
    FireKey();await WaitFor(()=>ui.stage==Stage.Listening,"restart");
    clipboard=0;
    await Task.Delay(31300);
    Console.WriteLine("elapsed="+ui.elapsed.ToString("0.0")+"s quiet="+ui.quiet);
    Assert(ui.stage==Stage.Listening&&ui.quiet&&ui.elapsed>30,"still listening after 30 seconds of silence");
    FireKey();await WaitFor(()=>!Busy,"manual stop");
    Assert(ui.stage==Stage.Silent && ui.text.Contains("自我介绍"),"silence does not replace previous result");
    Forget();Assert(ui.text==""&&ui.stage==Stage.Idle,"forget");
    Console.WriteLine("COMPLETE");
   }catch(Exception ex){Console.WriteLine("ERROR "+ex);Environment.ExitCode=1;}
   finally{Close();}
  }
  [STAThread] public static void Main(){
   var old=GetForegroundWindow();
   var app=new Application{ShutdownMode=ShutdownMode.OnMainWindowClose};
   var bar=new Bar();
   bar.Loaded+=delegate{bar.BeginAnimation(OpacityProperty,null);bar.Opacity=0;bar.IsHitTestVisible=false;bar.RunSuite(old);};
   app.Run(bar);
  }
 }
}
