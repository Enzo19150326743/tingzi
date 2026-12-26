using System;
using System.IO;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Media;
using System.Runtime.InteropServices;

using System.Threading;
using System.Text;
using Ting;
// Separate noninteractive window station. Exercise actual WASAPI, ASR,
// clipboard and EDIT control. Never send global keystrokes to the user.
class Isolated {
 [DllImport("user32.dll")]static extern IntPtr CreateWindowStationW(IntPtr name,int flags,int access,IntPtr sec);
 [DllImport("user32.dll")]static extern IntPtr GetProcessWindowStation();
 [DllImport("user32.dll")]static extern bool SetProcessWindowStation(IntPtr h);
 [DllImport("user32.dll")]static extern int CountClipboardFormats();
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr CreateDesktopW(string s,IntPtr d,IntPtr mode,int flags,int access,IntPtr sec);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern bool GetUserObjectInformationW(IntPtr h,int i,StringBuilder buf,int len,out int n);
 [DllImport("user32.dll")]static extern bool OpenClipboard(IntPtr owner);
 [DllImport("user32.dll")]static extern bool CloseClipboard();
 [DllImport("user32.dll")]static extern bool EmptyClipboard();
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr CreateWindowExW(int e,string cls,string title,int style,int x,int y,int w,int h,IntPtr parent,IntPtr menu,IntPtr instance,IntPtr data);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]internal static extern IntPtr SendMessageW(IntPtr hwnd,int m,IntPtr w,IntPtr l);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]internal static extern int GetWindowTextW(IntPtr h,StringBuilder s,int size);
 static string Name(IntPtr h){int n;var b=new StringBuilder(200);Check(GetUserObjectInformationW(h,2,b,400,out n),"Station");return b.ToString();}
 static void Check(bool b,string m){if(!b)throw new Exception(m);Console.WriteLine("OK "+m);}
 public static void Main(){
  try{
   var old=GetProcessWindowStation();var ws=CreateWindowStationW(IntPtr.Zero,0,0xf037f,IntPtr.Zero);
   Check(ws!=IntPtr.Zero&&Name(ws)!=Name(old)&&Name(ws)!="WinSta0"&&SetProcessWindowStation(ws),"isolated");
   var dd=CreateDesktopW("Default",IntPtr.Zero,IntPtr.Zero,0,0xf01ff,IntPtr.Zero);
   Check(dd!=IntPtr.Zero,"desktop");
   var t=new Thread(()=>{try{
     IntPtr z=IntPtr.Zero;
     Check(Name(GetProcessWindowStation())==Name(ws)&&Name(ws)!="WinSta0","isolated station");
     Check(CountClipboardFormats()==0||System.Windows.Clipboard.GetText()=="请你做一个简单的自我介绍。","blank or previous test sample required");
     var h=CreateWindowExW(0,"EDIT","",0x80,0,0,320,80,z,z,z,z);
     Check(h!=z,"private text field");

     Field=h;
     try{Bar.Suite();}finally{if(OpenClipboard(h)){EmptyClipboard();CloseClipboard();}}
   }catch(Exception e){Console.WriteLine(e);Environment.ExitCode=1;}});
   t.SetApartmentState(ApartmentState.STA);t.Start();t.Join();
  }catch(Exception e){Console.WriteLine(e);Environment.ExitCode=1;}
 }
 internal static IntPtr Field;
 internal static bool Switched;
 internal static PasteTarget Target(){return Switched?new PasteTarget():new PasteTarget{Focus=Field,Window=Field,ThreadId=10};}
 internal static bool PasteNow(Paste.Input[] chord){SendMessageW(Field,0x302,IntPtr.Zero,IntPtr.Zero);return true;}
 internal static string Text(){
   var text=new StringBuilder(4096);GetWindowTextW(Field,text,4096);return text.ToString();
 }
}
namespace Ting {
 partial class Bar {
  static void Assert(bool x,string s){if(!x)throw new Exception(s);Console.WriteLine("PASS "+s);}
  async Task WaitFor(Func<bool> f,string label,int timeout=15000){
   var sw=Stopwatch.StartNew();while(!f()&&sw.ElapsedMilliseconds<timeout)await Task.Delay(40);Assert(f(),label);
  }

  void Key(int k){bool did=false;Message(handle,0x312,new IntPtr(k),IntPtr.Zero,ref did);if(!did)throw new Exception("ignored "+k);}
  void C(){Key(CopyKeys.CopyId);}
  void V(){Key(CopyKeys.PasteId);}
  async Task Sample(string name="q0"){
    var data=File.ReadAllBytes(Path.Combine("tests","samples",name+".wav"));
    int first=System.Text.Encoding.ASCII.GetString(data,0,128).IndexOf("data")+8;
    for(int i=first;i<data.Length-1;i+=2){short n=(short)(BitConverter.ToInt16(data,i)/85);data[i]=(byte)n;data[i+1]=(byte)(n>>8);}
    using(var player=new SoundPlayer(new MemoryStream(data))){player.Load();await Task.Run(()=>player.PlaySync());}
  }
  public async void RunSuite(){
   try{
    await WaitFor(()=>available||ui.stage==Stage.Fail,"initialization");
    Assert(available&&TwoStep&&UsingCopyKeys&&copyKeys.CanPause,"two-step armed "+ui.hint);
    var proc=Process.GetCurrentProcess();
    Connect(new Target{Id=proc.Id,Birth=proc.StartTime.Ticks,Label="Test"});
    await WaitFor(()=>available,"targeted audio");
    await Desktop.Copy(handle,"OLD",0,false,()=>true);
    uint seq=Desktop.GetClipboardSequenceNumber();
    C();C();await WaitFor(()=>ui.stage==Stage.Listening,"C starts, repeated C ignored");
    Key(44);Assert(!Busy&&!copyKeys.Waiting&&!copyKeys.CanCancel&&seq==Desktop.GetClipboardSequenceNumber(),"Esc restores V and leaves clipboard");
    await Task.Delay(220);
    await Sample();
    C();V();
    await WaitFor(()=>!Busy,"stop immediately after C, whole sample from pre-roll");
    Console.WriteLine(ui.stage+" "+ui.text+" "+ui.ms+" ms");
    Assert(ui.stage==Stage.Copied&&ui.text.Contains("自我介绍")&&Isolated.Text()==""&&!copyKeys.Waiting,"first V copies only");
    string expected=ui.text;
    Isolated.PasteNow(null);
    Assert(Isolated.Text()==expected,"late V native paste once");
    seq=Desktop.GetClipboardSequenceNumber();
    C();await Task.Delay(200);V();V();
    await WaitFor(()=>!Busy,"empty following question");
    Assert(ui.stage==Stage.Silent&&seq==Desktop.GetClipboardSequenceNumber()&&Isolated.Text()==expected,"no repeated audio or stale paste");
    V();Assert(Isolated.Text()==expected,"late extra V blocked on silence");
    for(int i=0;i<3;i++){
      C();await WaitFor(()=>ui.stage==Stage.Listening,"next starts");
      await Sample();
      V();V();V();
      Assert(ui.queued&&!copyKeys.CanCancel,"early second V queued; third ignored");
      if(i!=1){
        C();await WaitFor(()=>ui.stage==Stage.Listening,"C while finishing");
        await WaitFor(()=>pending.Count==0,"previous delivered while next active");
        Assert(copyKeys.Waiting&&copyKeys.CanCancel,"V and Esc still bound for next");
        Key(44);
      }else await WaitFor(()=>!Busy,"early paste");
      Assert(!copyKeys.CanCancel&&!copyKeys.Waiting&&ui.text.Contains("自我介绍"),"fixture complete");
      expected+=ui.text;
      if(Isolated.Text()!=expected)Console.WriteLine("Mismatch stage={0} status={1} hint={2} expected={3} actual={4} history={5}",ui.stage,ui.pasteHint,ui.hint,expected.Length,Isolated.Text().Length,recent.Count);
      Assert(Isolated.Text()==expected,"one new paste per question "+i);
    }
    Assert(recent.Count==3,"only three records");
    C();await Task.Delay(200);await Sample();V();V();Key(43);
    await Task.Delay(750);
    Assert(paused&&!copyKeys.Waiting&&!copyKeys.Armed&&Isolated.Text()==expected,"F8 aborts outstanding paste");
    Key(43);await WaitFor(()=>available,"F8 resumes");
    C();await Task.Delay(180);V();V();
    await WaitFor(()=>!Busy,"resumed empty question");
    Assert(ui.stage==Stage.Silent&&Isolated.Text()==expected,"pause clears audio");
    C();await Task.Delay(180);await Sample();V();C();
    await WaitFor(()=>ui.stage==Stage.Listening,"rapid real follow-up");
    await Sample("q7");V();V();
    await WaitFor(()=>!Busy,"second question ready");
    Console.WriteLine(ui.text+" "+ui.ms+" ms");
    Assert(!ui.text.Contains("自我介绍")&&ui.text.Length>5&&Isolated.Text()==expected+ui.text,"second question pasted without prior tail");
    expected=Isolated.Text();
    C();await Task.Delay(120);await Sample();V();V();Isolated.Switched=true;
    await WaitFor(()=>!Busy,"focus changed during delayed paste");
    Isolated.Switched=false;
    Assert(ui.pasteHint.Contains("手动")&&Isolated.Text()==expected,"changed focus: copy only");
    Isolated.PasteNow(null);expected+=ui.text;
    Assert(Isolated.Text()==expected,"manual recovery pastes the correct text");
    C();await Task.Delay(120);await Sample();V();V();C();V();V();
    await WaitFor(()=>!Busy&&pending.Count==0,"overlapping finishes");
    Assert(ui.stage==Stage.Silent&&Isolated.Text()==expected,"superseded job cannot paste into empty new question");
    C();await Task.Delay(120);await Sample();V();V();Action("copyOnly");V();
    Assert(!ui.queued&&ui.copyOnly,"withdrawal ignores an extra V");
    await WaitFor(()=>!Busy,"copy without paste");
    Assert(ui.stage==Stage.Copied&&Isolated.Text()==expected&&!copyKeys.Waiting,"withdrawal still copies");
    seq=Desktop.GetClipboardSequenceNumber();
    C();await Task.Delay(120);await Sample();V();V();C();Key(44);
    await WaitFor(()=>pending.Count==0,"late result after cancelling follow-up");
    Assert(Desktop.GetClipboardSequenceNumber()==seq&&Isolated.Text()==expected,"late result cannot write or paste after cancellation");
    for(int i=0;i<25;i++){C();V();V();}
    await WaitFor(()=>pending.Count==0&&!Busy,"25 immediate C/V/V cycles");
    Assert(Isolated.Text()==expected&&ui.stage==Stage.Silent,"rapid silence never pasted stale data");
    Forget(); Assert(recent.Count==0&&ui.text=="","clear all");
    // Use a different value each time so a duplicate or previous result
    // cannot accidentally pass when the recorded fixture repeats.
    for(int j=0;j<200;j++){
      if(!copyKeys.Listen())throw new Exception("V registration");
      string phrase="第"+j+"题。";
      uint sequence=0;
      var copied=await Desktop.Copy(handle,phrase,0,false,()=>true,n=>sequence=n);
      if(copied!=Commit.Copied||sequence==0)throw new Exception("clipboard write "+j+" "+copied);
      if(!await Paste.Once(copyKeys,Isolated.Target(),sequence,()=>true))
        throw new Exception("paste blocked "+j+" sequence="+sequence+" current="+Desktop.GetClipboardSequenceNumber());
      expected+=phrase;
      if(Isolated.Text()!=expected)throw new Exception("paste mismatch "+j+" expected="+expected.Length+" actual="+Isolated.Text().Length);
    }
    Assert(!copyKeys.Waiting,"200 distinct native clipboard pastes in order");
    Console.WriteLine("COMPLETE");
   }catch(Exception ex){Console.WriteLine("ERROR "+ex);Environment.ExitCode=1;}
   finally{Close();}
  }
  public static void Suite(){
   var app=new Application{ShutdownMode=ShutdownMode.OnMainWindowClose};
   var bar=new Bar();bar.pref.Key=Options.TwoStep;bar.pref.Protect=false;
   bar.copyKeys=new CopyKeys((i,k)=>true,i=>{},Isolated.Target,Isolated.PasteNow);
   bar.Loaded+=delegate{bar.BeginAnimation(OpacityProperty,null);bar.Opacity=0;bar.IsHitTestVisible=false;bar.RunSuite();};
   app.Run(bar);
  }
 }
}
