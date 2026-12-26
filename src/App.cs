using System;
using System.Threading;
using System.IO;
using System.Collections.Generic;
using System.Media;
using Microsoft.Win32;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Forms=System.Windows.Forms;
using Drawing=System.Drawing;

namespace Ting {
 public sealed class Program {
   [STAThread] public static void Main(string[] args){
     bool first;
     using(var guard=new Mutex(true,@"Local\TingZi_74F3_1",out first)){
       if(!first){Desktop.PostMessage(new IntPtr(65535),Bar.Wake,IntPtr.Zero,IntPtr.Zero);return;}
       var app=new Application{ShutdownMode=ShutdownMode.OnMainWindowClose};
       app.Run(new Bar(Array.IndexOf(args,"--audio-check")>=0));
     }
   }
 }

 internal sealed partial class Bar:Window {
   internal static readonly uint Wake=Desktop.RegisterWindowMessage("TingZi_74F3_Show");
   readonly Options pref=Options.Load();
   readonly View ui=new View();
   readonly Session engine=new Session();
   readonly DispatcherTimer tick=new DispatcherTimer(),fold=new DispatcherTimer();
   Forms.NotifyIcon tray;
   Settings settings;
   Drawing.Icon icon;
   IntPtr handle;
   int hotId,ticket;
   CopyKeys copyKeys;
   bool paused;
   bool TwoStep {get{return pref.Key==Options.TwoStep;}}
   readonly Dictionary<int,Delivery> pending=new Dictionary<int,Delivery>();
   readonly SortedList<int,string> recent=new SortedList<int,string>();
   int lastStop;
   long protectUntil;
   bool ResumeGuard {get{return protectUntil>Session.Now;}}
   void Remember(int id,string text){
     recent[id]=text;
     if(recent.Count>3)recent.RemoveAt(0);
     ui.text=recent.Values[recent.Count-1];
   }
   bool UsingCopyKeys {get{return copyKeys!=null&&copyKeys.Armed;}}
   string Shortcut {get{return UsingCopyKeys?(Busy?"Ctrl+V":"Ctrl+C"):ui.key;}}
   void ReleasePaste(){
     copyKeys.Finish();
     copyKeys.UnbindCancel();
     protectUntil=0;
   }
   bool closing,available,dragged,showOnce;
   long started;
   uint clipboard;
   Target target=new Target();
   double anchorX,anchorY;
   Point? origin;
   Point anchor;
   Reader reader;
   SoundPlayer sample;
   bool launchCheck;
   public Bar(bool check=false){
     launchCheck=check;
     Title="听字";WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;
     AllowsTransparency=true;Background=Brushes.Transparent;Topmost=true;ShowInTaskbar=false;
     Focusable=false;ShowActivated=false;SizeToContent=SizeToContent.Manual;
     WindowStartupLocation=WindowStartupLocation.Manual;
     UseLayoutRounding=true;SnapsToDevicePixels=true;Width=1;Height=1;Opacity=0;
     TextOptions.SetTextFormattingMode(this,TextFormattingMode.Display);
     ui.act=Action;ui.stage=Stage.Loading;ui.hint=TwoStep?"正在连接电脑声音，可按 Ctrl+C 开始。":"正在加载中文模型";
     engine.Notify=(id,op,msg)=>OnUi(()=>Status(id,op,msg));
     engine.Final=(id,task,stop,gap)=>OnUi(()=>Output(id,task,stop,gap));
     Loaded+=LoadBar;Closed+=Shutdown;
     PreviewMouseLeftButtonDown+=DragStart;PreviewMouseMove+=DragMoveBar;PreviewMouseLeftButtonUp+=DragEnd;
     MouseRightButtonUp+=delegate{Menu();};
     tick.Interval=TimeSpan.FromMilliseconds(50);tick.Tick+=RefreshLive;
     fold.Tick+=delegate{fold.Stop();if(!Busy){Idle();if(!UsingCopyKeys&&!TwoStep)Hide();}};
   }
   void OnUi(Action action){if(!Dispatcher.HasShutdownStarted)Dispatcher.BeginInvoke(DispatcherPriority.Normal,new Action(()=>{if(!closing)action();}));}
   bool Busy {get{return ui.stage==Stage.Starting||ui.stage==Stage.Listening||ui.stage==Stage.Thinking;}}
   void LoadBar(object sender,RoutedEventArgs e){
     Loaded-=LoadBar;
     handle=new WindowInteropHelper(this).Handle;
     Desktop.SetWindowLong(handle,-20,Desktop.GetWindowLong(handle,-20)|0x08000080);
     HwndSource.FromHwnd(handle).AddHook(Message);
     SystemEvents.PowerModeChanged+=PowerChanged;
     var a=SystemParameters.WorkArea;
     anchorX=pref.X<0?a.Right-188:pref.X;anchorY=pref.Y<0?a.Bottom-40:pref.Y;
     if(copyKeys==null)copyKeys=new CopyKeys(handle);
     SetupTray();
     string reason;
     if(!SetKey(pref.Key,out reason)){
       foreach(int key in new[]{119,120,118})if(SetKey(key,out reason)){
          bindingWarning="原快捷键已被占用，本次使用 "+ui.key+"。可在设置中更改。";break;
       }
     }
     Draw();BeginAnimation(OpacityProperty,new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(150)));
     engine.Boot(TwoStep);
   }
   void SetupTray(){
     icon=Drawing.Icon.ExtractAssociatedIcon(Process.GetCurrentProcess().MainModule.FileName);
     tray=new Forms.NotifyIcon{Icon=icon,Text="听字 · 正在准备"};
     var cm=new Forms.ContextMenuStrip{ShowImageMargin=false};
     cm.Items.Add("显示小窗",null,delegate{OnUi(Reveal);});
     var start=cm.Items.Add("开始收听",null,delegate{OnUi(Toggle);});
     var cancel=cm.Items.Add("取消本次，不复制",null,delegate{OnUi(Cancel);});
     cm.Items.Add(new Forms.ToolStripSeparator());
     var read=cm.Items.Add("查看完整转写",null,delegate{OnUi(ReadLast);});
     var copy=cm.Items.Add("复制上一条",null,delegate{OnUi(CopyAgain);});
     var history=new Forms.ToolStripMenuItem("最近三条");
     cm.Items.Add(history);
     var forget=cm.Items.Add("清除转写记录",null,delegate{OnUi(Forget);});
     cm.Items.Add(new Forms.ToolStripSeparator());
     var check=cm.Items.Add("自检 · 播放并识别示例题",null,delegate{OnUi(()=>Begin(true));});
     cm.Items.Add("设置 · 播放来源和快捷键",null,delegate{OnUi(OpenSettings);});
     cm.Items.Add(new Forms.ToolStripSeparator());
     cm.Items.Add("退出听字",null,delegate{OnUi(Close);});
     cm.Opening+=delegate{
       history.DropDownItems.Clear();
       history.Enabled=!Busy&&recent.Count>0;
       for(int i=recent.Count-1;i>=0;i--){
         string line=recent.Values[i];
         string preview=Options.Preview(line,26);
         history.DropDownItems.Add(preview.Replace("&","&&"),null,delegate{OnUi(()=>ReadText(line));});
       }
       start.Text=paused?"恢复听字    F8":(Busy?(ui.testing?"结束自检":"停止并复制"):"开始收听")+(ui.bound?"    "+Shortcut:"");
       start.Enabled=paused||available&&ui.stage!=Stage.Thinking&&ui.stage!=Stage.Starting;
       cancel.Visible=Busy;check.Enabled=available&&!Busy;
       read.Enabled=copy.Enabled=forget.Enabled=!Busy&&ui.text.Length>0;
     };
     cm.Closed+=delegate{OnUi(()=>history.DropDownItems.Clear());if(ui.stage==Stage.Copied||ui.stage==Stage.Silent)Later(4000);};
     tray.ContextMenuStrip=cm;tray.MouseClick+=(s,e)=>{if(e.Button==Forms.MouseButtons.Left)OnUi(Reveal);};
     tray.Visible=true;
   }
   string bindingWarning="";
   void PowerChanged(object sender,PowerModeChangedEventArgs e){
     if(e.Mode==PowerModes.Suspend)OnUi(()=>{if(TwoStep&&!paused)PauseMode();else Cancel();});
   }
   void Menu(){fold.Stop();tray.ContextMenuStrip.Show(Forms.Cursor.Position);}
   void Reveal(){showOnce=true;Draw();}
   void ReadLast(){
     ReadText(ui.text);
   }
   void ReadText(string line){
     if(Busy||line.Length==0)return;
     fold.Stop();if(!UsingCopyKeys&&!paused)Hide();
     if(reader!=null)reader.Close();
     reader=new Reader(line,()=>CopyText(line));reader.Closed+=delegate{reader=null;};reader.Show();
   }
   void Forget(){
     if(Busy)return;
     if(reader!=null)reader.Close();
     recent.Clear();pending.Clear();ui.text="";ui.ms="";ui.lost=false;
     if(available)Info("已清除应用内记录，剪贴板未改动。");
     else Draw();
   }
   IntPtr Message(IntPtr h,int msg,IntPtr w,IntPtr l,ref bool handled){
     if(msg==0x0312){
       int code=w.ToInt32();
       if(code==CopyKeys.PauseId&&TwoStep&&copyKeys.CanPause){
         handled=true;PauseMode();
       }else if(code==CopyKeys.CancelId&&copyKeys.CanCancel){
         handled=true;Cancel();
       }else if(code==CopyKeys.CopyId&&UsingCopyKeys){
         handled=true;
         // Connect and Begin run in order on the capture thread. Queue a
         // start even during cold start or immediately after F8 resume.
         if(TwoStep&&ui.stage==Stage.Loading&&!paused)available=true;
         if(available&&!closing)Begin(false);
       }else if(code==CopyKeys.PasteId&&copyKeys.Waiting){
         handled=true;
         if(ui.stage==Stage.Listening||ui.stage==Stage.Starting)Stop(!TwoStep);
         else if(TwoStep&&ui.stage==Stage.Thinking){
           Delivery job;
           if(pending.TryGetValue(ticket,out job)&&job.Request(copyKeys)){
             ui.queued=true;Draw();
           }
         }else if(!ResumeGuard)ReleasePaste();
       }else if(code==hotId&&hotId!=0){handled=true;Toggle();}
     }
     if(msg==0x0021){handled=true;return new IntPtr(3);}
     if(msg==Wake){handled=true;OnUi(Reveal);}
     if(msg==0x007E||msg==0x02E0)OnUi(Draw);
     return IntPtr.Zero;
   }
   void PauseMode(){
     if(paused){
       if(!copyKeys.Arm()){Info("Ctrl+C 已被占用，暂时无法恢复。");return;}
       paused=false;Connect(target);return;
     }
     paused=true;available=false;tick.Stop();fold.Stop();StopSound();ui.testing=false;
     pending.Clear();copyKeys.Pause();protectUntil=0;
     engine.Pause(++ticket);Idle();
   }
   bool SetKey(int vk,out string error){
     error="";
     if(!Options.Allowed(vk))return false;
     if(hotId!=0&&vk==pref.Key)return true;
     if(Options.Pair(vk)){
       if(!copyKeys.Arm()){error="Ctrl+C 已被占用，请换一个启停键。";return false;}
       if(hotId!=0)Desktop.UnregisterHotKey(handle,hotId);
       hotId=0;
       if(vk==Options.TwoStep){
         if(!copyKeys.BindPause())bindingWarning="F8 已被占用，可点小窗暂停。";
       }else copyKeys.UnbindPause();
       paused=false;pref.Key=vk;ui.key=Options.Name(vk);ui.bound=true;return true;
     }
     int next=hotId==1?2:1;
     bool restore=vk==119&&copyKeys.CanPause;
     if(restore)copyKeys.UnbindPause();
     if(!Desktop.RegisterHotKey(handle,next,0x4000,(uint)vk)){
       if(restore)copyKeys.BindPause();
       error=Options.Name(vk)+" 已被占用，请换一个键。";
       ui.bound=hotId!=0||UsingCopyKeys;return false;
     }
     if(hotId!=0)Desktop.UnregisterHotKey(handle,hotId);
     copyKeys.Dispose();
     paused=false;hotId=next;pref.Key=vk;ui.key=Options.Name(vk);ui.bound=true;
     return true;
   }
   void Idle(){
     ui.stage=Stage.Idle;ui.lost=false;showOnce=false;ui.hint="";
     Draw();
   }
   void Info(string message){
     fold.Stop();showOnce=true;ui.stage=Stage.Idle;ui.hint=message;Draw();
   }
   void Status(int id,string op,string message){
     if(ticket!=id)return;
     tick.Stop();fold.Stop();
     if(op=="started"){
       if(ui.stage!=Stage.Starting)return;
       ui.stage=Stage.Listening;started=Session.Now;ui.hint=ui.testing?"正在播放示例题并核对识别结果…":"";
       Draw();tick.Start();if(ui.testing)PlayCheck(id);return;
     }
     available=op=="ready";
     if(available){
       if(launchCheck){launchCheck=false;Begin(true);}
       else if(hotId==0&&!UsingCopyKeys)Info(Options.Name(pref.Key)+" 已被占用。可用按钮收听，或点「…」改键。");
       else if(bindingWarning!=""){Info(bindingWarning);bindingWarning="";}
       else Idle();
     }else{
       pending.Clear();ReleasePaste();StopSound();ui.testing=false;
       if(TwoStep)copyKeys.Pause();
       ui.stage=Stage.Fail;ui.hint=message.Split('（')[0]+"，请检查播放来源后重试。";Draw();
       if(settings!=null)settings.Warn(message);
     }
   }
   void Later(int ms){fold.Stop();fold.Interval=TimeSpan.FromMilliseconds(ms);fold.Start();}
   void Action(string cmd){
     if(cmd=="pause"){if(TwoStep)PauseMode();return;}
     if(cmd=="menu"){Menu();return;}
     if(cmd=="cancel"||cmd=="dismiss"){
       if(Busy)Cancel();else if(UsingCopyKeys||TwoStep)Close();else {fold.Stop();Hide();if(available){ui.stage=Stage.Idle;ui.hint="";}}
       return;
     }
     if(cmd=="copyOnly"){
       Delivery job;
       if(ui.stage==Stage.Thinking&&pending.TryGetValue(ticket,out job)&&job.Withdraw()){
         ui.queued=false;ui.copyOnly=true;Draw();
       }
       return;
     }
     if(cmd=="toggle"){Toggle();return;}
     if(cmd=="retry"&&!Busy){Retry();return;}
     if(Busy)return;
     if(cmd=="copy")CopyAgain();
     if(cmd=="open")ReadLast();
   }
   void Cancel(){
     if(!Busy)return;
     // Late results are still available in history, but must not write or
     // attempt a paste once a follow-up has been cancelled.
     lastStop=0;
     int id=ticket++;pending.Remove(id);engine.Cancel(id);tick.Stop();StopSound();ui.testing=false;
     ReleasePaste();Idle();if(!UsingCopyKeys&&!TwoStep)Hide();
   }
   void Stop(bool paste){
     long t=Session.Now;
     copyKeys.UnbindCancel();
     var job=new Delivery{Clipboard=clipboard};
     if(paste)job.Request(copyKeys);
     lastStop=ticket;pending[ticket]=job;ui.queued=paste;ui.copyOnly=false;
     engine.End(ticket,t);tick.Stop();StopSound();ui.stage=Stage.Thinking;Draw();
   }
   void Toggle(){
     if(paused){PauseMode();return;}
     if(closing||ui.stage==Stage.Thinking)return;
     if(ui.stage==Stage.Starting){Cancel();return;}
     if(ui.stage==Stage.Listening){
        Stop(false);return;
     }
     if(!available){if(ui.stage==Stage.Fail||ui.stage==Stage.Idle)Retry();else Reveal();return;}
     Begin(false);
   }
   void Begin(bool test){
     bool follow=TwoStep&&!test&&!ui.testing&&ui.stage==Stage.Thinking;
     if((Busy&&!follow)||!available||closing||paused)return;
     if(reader!=null)reader.Close();
     if(!follow)ReleasePaste();
     if(UsingCopyKeys&&!test&&!copyKeys.Listen()){
       Info("Ctrl+V 已被其他程序占用，未开始收听。\n请在设置中切回 F8。");return;
     }
     if(TwoStep&&!test)copyKeys.BindCancel();
     fold.Stop();ui.ResetLevels();ui.lost=false;ui.testing=test;
     lastLoud=0;clipboard=Desktop.GetClipboardSequenceNumber();
     ui.stage=Stage.Starting;ui.hint="";engine.Begin(++ticket,test);Draw();
   }
   void StopSound(){
     if(sample!=null){sample.Stop();sample.Dispose();sample=null;}
   }
   async void PlayCheck(int id){
     try{
       await Task.Delay(350);
       if(id!=ticket || ui.stage!=Stage.Listening || !ui.testing)return;
       using(var stream=typeof(Bar).Assembly.GetManifestResourceStream("Ting.sample.wav")){
         if(stream==null)throw new FileNotFoundException();
         using(var buffer=new MemoryStream()){
           stream.CopyTo(buffer);
           byte[] wav=buffer.ToArray();
           int first=System.Text.Encoding.ASCII.GetString(wav,0,128).IndexOf("data")+8;
           for(int i=first;i<wav.Length-1;i+=2){
             short n=(short)(BitConverter.ToInt16(wav,i)/16);
             wav[i]=(byte)n;wav[i+1]=(byte)(n>>8);
           }
           sample=new SoundPlayer(new MemoryStream(wav));sample.Load();sample.Play();
         }
       }
       await Task.Delay(4100);
       if(id==ticket && ui.stage==Stage.Listening && ui.testing)Toggle();
     }catch{if(ticket==id){Cancel();Info("无法播放自检样本，请检查播放设备。");}}
   }
   double lastLoud;
   void RefreshLive(object o,EventArgs e){
     if(ui.stage!=Stage.Listening){tick.Stop();return;}
     if(ui.testing)return;
     double seconds=Session.Since(started)*.001;
     // Match the Mac peak gate (0.0006 PCM) after sqrt(peak) * 2.
     if(engine.Level>.049)lastLoud=seconds;
     bool quiet=seconds-lastLoud>1.5;
     if(quiet!=ui.quiet){ui.quiet=quiet;Draw();}
     ui.Update(seconds,engine.Level);
   }
   async void GuardFailure(int id){
     // Allow a user's immediate second V to arrive without pasting stale text.
     if(!TwoStep||!copyKeys.Waiting){ReleasePaste();return;}
     protectUntil=Session.Now+2*Stopwatch.Frequency;
     await Task.Delay(2000);
     if(id==ticket&&!closing)ReleasePaste();
   }
   async void Output(int id,AudioFeed feed,long stop,bool gap){
     Delivery job;
     if(closing||!pending.TryGetValue(id,out job))return;
     try{
       await Deliver(id,job,feed,stop,gap);
     }finally{pending.Remove(id);}
   }
   async Task Deliver(int id,Delivery job,AudioFeed feed,long stop,bool gap){
     string result;
     try{result=await feed.Result;}catch{
       if(ticket==id&&!closing){GuardFailure(id);ui.testing=false;ui.stage=Stage.Fail;ui.hint="转写失败，请重试。";Draw();}
       return;
     }
     if(!pending.ContainsKey(id)||closing)return;
     if(ticket==id&&ui.testing){
       ui.testing=false;
       int matches=0;foreach(var word in new[]{"简单","自我","介绍"})if(result.Contains(word))matches++;
       Info(matches>=2?"自检通过，系统声音转写正常。\n剪贴板未改动。":"未确认示例题。请检查播放设备和音量后重新自检。");
       return;
     }
     if(result.Length==0){
       if(ticket!=id)return;
       GuardFailure(id);
       ui.stage=Stage.Silent;
       ui.hint=!target.Valid()?"目标应用已关闭，剪贴板未改动。":feed.HadSignal?"有声音，但没听清人声。剪贴板未改动。":"剪贴板未改动。请确认有声音播放，\n或点「…」运行自检。";
       Draw();Later(6000);return;
     }
     Remember(id,result);
     // A new C can already be capturing, but a newer STOP supersedes this
     // delivery. Old text remains in the history, ordered by question.
     Func<bool> valid=()=>!closing&&pending.ContainsKey(id)&&id==lastStop;
     if(!valid())return;
     uint written=0;
     var state=await Desktop.Copy(handle,result,job.Clipboard,pref.Protect,valid,seq=>written=seq);
     if(!valid())return;
     if(state==Commit.Copied&&written!=0&&ticket!=id&&clipboard==job.Clipboard)clipboard=written;
     string elapsed=Math.Max(1,Math.Round(Session.Since(stop))).ToString("0");
     if(TwoStep&&state==Commit.Copied&&!job.Requested&&id==ticket){
       // Keep the first V reserved through key-up so holding it cannot
       // turn a fast recognition into an ordinary paste via auto-repeat.
       while(Paste.VDown()&&!job.Requested&&id==ticket&&valid())await Task.Delay(10);
       // Drain a second WM_HOTKEY which arrived during the clipboard write.
       await Dispatcher.Yield(DispatcherPriority.Background);
       if(!valid())return;
     }
     bool requested=job.Requested&&state==Commit.Copied;
     bool sent=false;
     if(requested){
       sent=await Paste.Once(copyKeys,job.Target,written,()=>valid()&&job.Requested);
       requested=job.Requested;
       if(!valid())return;
       if(id!=ticket&&Busy&&!copyKeys.Listen()){
         Cancel();Info("Ctrl+V 已被占用，已停止本题。");return;
       }
     }
     if(id!=ticket)return;
     ui.ms=elapsed;ui.lost=gap;
     if(state==Commit.Copied)ReleasePaste();else GuardFailure(id);
     Copied(state,requested,sent);
   }
   void Copied(Commit state,bool requested=false,bool sent=false){
     ui.pasteHint=requested?(sent?"已复制 · 已发出粘贴":"已复制 · 请手动粘贴"):"";
     if(state==Commit.Copied){ui.stage=Stage.Copied;Draw();Later(4000);}
     else {ui.stage=Stage.Manual;ui.hint=state==Commit.Changed?"未覆盖剪贴板":"剪贴板忙";Draw();}
   }
   void CopyAgain(){CopyText(ui.text);}
   async void CopyText(string line){
     if(line.Length==0||Busy)return;
     if(reader!=null)reader.Close();
     fold.Stop();int id=ticket;
     var state=await Desktop.Copy(handle,line,0,false,()=>ticket==id&&!closing&&ui.text.Length>0);
     if(id==ticket&&!closing&&ui.text.Length>0){
       ReleasePaste();
       if(line!=ui.text||paused)Info(state==Commit.Copied?"已复制所选记录。":"剪贴板忙，请重试。");
       else{ui.ms="";Copied(state);}
     }
   }
   void Retry(){
     if(!target.Valid()){OpenSettings();return;}
     if(TwoStep&&!copyKeys.Arm()){Info("Ctrl+C 已被占用，请更改快捷键。");return;}
     Connect(target);
   }
   void Connect(Target app){
     pending.Clear();ReleasePaste();target=app;available=false;ui.source=target.Label;ui.stage=Stage.Loading;
     ui.hint="正在准备音频";fold.Stop();Draw();
     engine.Connect(app,++ticket,TwoStep);
   }
   void OpenSettings(){
     if(settings!=null){settings.Activate();return;}
     settings=new Settings(pref,target,hotId!=0||UsingCopyKeys,Apply,Close);
     settings.Closed+=delegate{settings=null;};settings.Show();
   }
   string Apply(int vk,bool protect,bool hide,Target app){
     if(Busy)return "请先结束或取消本次转写。";
     if(!app.Valid())return "选中的应用已关闭，请重新选择。";
     string msg;
     bool changed=vk!=pref.Key;
     if(!SetKey(vk,out msg))return msg;
     pref.Protect=protect;pref.HideIdle=hide;
     if(changed||app.Id!=target.Id||app.Birth!=target.Birth||!available)Connect(app);
     else if(ui.stage==Stage.Manual)Draw();else Idle();
     return pref.Save()?"":"已应用，当前目录不能保存设置。";
   }
   void Draw(){
     if(closing)return;
     ui.pair=UsingCopyKeys||TwoStep;ui.two=TwoStep;ui.paused=paused;
     ui.cancelKey=copyKeys.CanCancel;ui.pauseKey=copyKeys.CanPause;
     if(!ui.pair&&pref.HideIdle&&!showOnce&&ui.stage==Stage.Idle&&ui.bound){Hide();return;}
     var content=ui.Build();
     content.Measure(new Size(850,640));Size size=content.DesiredSize;
     Width=Math.Ceiling(size.Width)+32;Height=Math.Ceiling(size.Height)+32;
     Content=new Border{Padding=new Thickness(16),Child=content};
     Place();if(!IsVisible)Show();
     if(tray!=null)tray.Text="听字 · "+(ui.stage==Stage.Listening?"正在收听 · ":ui.stage==Stage.Thinking?"转写中 · ":"")+(paused?"已暂停":TwoStep?"Ctrl+C 开始，Ctrl+V 复制，再按粘贴":UsingCopyKeys?"Ctrl+C 开始，Ctrl+V 停止并粘贴":ui.bound?ui.key+" 启停":"快捷键未绑定");
   }
   void Place(){
     var a=SystemParameters.WorkArea;
     Left=Math.Round(Math.Max(a.Left-6,Math.Min(a.Right-Width+6,anchorX-Width/2)));
     Top=Math.Round(Math.Max(a.Top-6,Math.Min(a.Bottom-Height+6,anchorY-Height+16)));
   }
   void DragStart(object sender,MouseButtonEventArgs e){
     origin=PointToScreen(e.GetPosition(this));anchor=new Point(anchorX,anchorY);dragged=false;
   }
   void DragMoveBar(object sender,MouseEventArgs e){
     if(origin==null||e.LeftButton!=MouseButtonState.Pressed)return;
     var delta=PointToScreen(e.GetPosition(this))-origin.Value;
     if(!dragged&&delta.Length<7)return;
     if(!dragged){Mouse.Capture(this);dragged=true;}
     delta=PresentationSource.FromVisual(this).CompositionTarget.TransformFromDevice.Transform(delta);
     anchorX=anchor.X+delta.X;anchorY=anchor.Y+delta.Y;Place();
   }
   void DragEnd(object sender,MouseButtonEventArgs e){
     origin=null;if(!dragged)return;
     dragged=false;ReleaseMouseCapture();e.Handled=true;
     anchorX=pref.X=Left+Width/2;anchorY=pref.Y=Top+Height-16;pref.Save();Draw();
   }
   void Shutdown(object sender,EventArgs e){
     SystemEvents.PowerModeChanged-=PowerChanged;
     closing=true;ticket++;if(copyKeys!=null)copyKeys.Dispose();StopSound();tick.Stop();fold.Stop();
     if(hotId!=0)Desktop.UnregisterHotKey(handle,hotId);
     if(tray!=null){tray.Visible=false;tray.ContextMenuStrip.Dispose();tray.Dispose();icon.Dispose();}
     engine.Dispose();
   }
 }
}
