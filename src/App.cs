using System;
using System.Threading;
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
   [STAThread] public static void Main(){
     bool first;
     using(var guard=new Mutex(true,@"Local\TingZi_74F3_1",out first)){
       if(!first){Desktop.PostMessage(new IntPtr(65535),Bar.Wake,IntPtr.Zero,IntPtr.Zero);return;}
       var app=new Application{ShutdownMode=ShutdownMode.OnMainWindowClose};
       app.Run(new Bar());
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
   bool closing,available,dragged,showOnce;
   long started;
   uint clipboard;
   Target target=new Target();
   double anchorX,anchorY;
   Point? origin;
   Point anchor;
   public Bar(){
     Title="听字";WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;
     AllowsTransparency=true;Background=Brushes.Transparent;Topmost=true;ShowInTaskbar=false;
     Focusable=false;ShowActivated=false;SizeToContent=SizeToContent.Manual;
     WindowStartupLocation=WindowStartupLocation.Manual;
     UseLayoutRounding=true;SnapsToDevicePixels=true;Width=1;Height=1;Opacity=0;
     TextOptions.SetTextFormattingMode(this,TextFormattingMode.Display);
     ui.act=Action;ui.stage=Stage.Loading;ui.hint="正在加载中文模型";
     engine.Notify=(id,op,msg)=>OnUi(()=>Status(id,op,msg));
     engine.Final=(id,task,stop,gap)=>OnUi(()=>Output(id,task,stop,gap));
     Loaded+=LoadBar;Closed+=Shutdown;
     PreviewMouseLeftButtonDown+=DragStart;PreviewMouseMove+=DragMoveBar;PreviewMouseLeftButtonUp+=DragEnd;
     MouseRightButtonUp+=delegate{OpenSettings();};
     tick.Interval=TimeSpan.FromMilliseconds(40);tick.Tick+=RefreshLive;
     fold.Tick+=delegate{fold.Stop();if(!Busy&&!ui.expanded)Idle();};
   }
   void OnUi(Action action){if(!Dispatcher.HasShutdownStarted)Dispatcher.BeginInvoke(DispatcherPriority.Normal,new Action(()=>{if(!closing)action();}));}
   bool Busy {get{return ui.stage==Stage.Listening||ui.stage==Stage.Thinking;}}
   void LoadBar(object sender,RoutedEventArgs e){
     Loaded-=LoadBar;
     handle=new WindowInteropHelper(this).Handle;
     Desktop.SetWindowLong(handle,-20,Desktop.GetWindowLong(handle,-20)|0x08000080);
     HwndSource.FromHwnd(handle).AddHook(Message);
     var a=SystemParameters.WorkArea;
     anchorX=pref.X<0?a.Left+a.Width/2:pref.X;anchorY=pref.Y<0?a.Bottom-24:pref.Y;
     SetupTray();
     string reason;SetKey(pref.Key,out reason);
     Draw();BeginAnimation(OpacityProperty,new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(150)));
     engine.Boot();
   }
   void SetupTray(){
     icon=Drawing.Icon.ExtractAssociatedIcon(Process.GetCurrentProcess().MainModule.FileName);
     tray=new Forms.NotifyIcon{Icon=icon,Text="听字 · 正在准备"};
     var cm=new Forms.ContextMenuStrip{ShowImageMargin=false};
     cm.Items.Add("显示悬浮条",null,delegate{OnUi(Reveal);});
     cm.Items.Add("开始 / 结束转写",null,delegate{OnUi(Toggle);});
     cm.Items.Add("查看上次结果",null,delegate{OnUi(()=>{if(!Busy&&ui.text.Length>0){ui.expanded=true;Draw();}else Reveal();});});
     cm.Items.Add("设置",null,delegate{OnUi(OpenSettings);});
     cm.Items.Add(new Forms.ToolStripSeparator());
     cm.Items.Add("退出听字",null,delegate{OnUi(Close);});
     tray.ContextMenuStrip=cm;tray.MouseClick+=(s,e)=>{if(e.Button==Forms.MouseButtons.Left)OnUi(Reveal);};
     tray.Visible=true;
   }
   void Reveal(){showOnce=true;Draw();if(ui.stage==Stage.Idle&&!ui.expanded)Later(4000);}
   IntPtr Message(IntPtr h,int msg,IntPtr w,IntPtr l,ref bool handled){
     if(msg==0x0312&&w.ToInt32()==hotId&&hotId!=0){handled=true;Toggle();}
     if(msg==0x0021){handled=true;return new IntPtr(3);}
     if(msg==Wake){handled=true;OnUi(Reveal);}
     if(msg==0x007E||msg==0x02E0)OnUi(Draw);
     return IntPtr.Zero;
   }
   bool SetKey(int vk,out string error){
     error="";
     if(!Options.Allowed(vk))return false;
     if(hotId!=0&&vk==pref.Key)return true;
     int next=hotId==1?2:1;
     if(!Desktop.RegisterHotKey(handle,next,0x4000,(uint)vk)){
       error=Options.Name(vk)+" 已被占用，请换一个键。";
       ui.bound=hotId!=0;return false;
     }
     if(hotId!=0)Desktop.UnregisterHotKey(handle,hotId);
     hotId=next;pref.Key=vk;ui.key=Options.Name(vk);ui.bound=true;
     return true;
   }
   void Idle(){
     ui.stage=Stage.Idle;ui.expanded=false;ui.lost=false;showOnce=false;ui.hint="";
     Draw();
   }
   void Status(int id,string op,string message){
     if(ticket!=id)return;
     tick.Stop();fold.Stop();available=op=="ready";
     if(available){
       if(hotId==0)Notice(Options.Name(pref.Key)+" 被占用，请改键",5500);
       else Idle();
     }else{
       ui.expanded=false;ui.stage=Stage.Fail;ui.hint=message.Split('（')[0];Draw();
       if(settings!=null)settings.Warn(message);
     }
   }
   void Notice(string label,int wait=2600){
      ui.stage=Stage.Silent;ui.hint=label;ui.expanded=false;Draw();Later(wait);
   }
   void Later(int ms){fold.Stop();fold.Interval=TimeSpan.FromMilliseconds(ms);fold.Start();}
   void Action(string cmd){
     if(cmd=="menu"){OpenSettings();return;}
     if(cmd=="cancel"&&Busy){
       int id=ticket++;engine.Cancel(id);tick.Stop();Notice("已取消，剪贴板未变",1300);return;
     }
     if(cmd=="toggle"){Toggle();return;}
     if(cmd=="retry"&&!Busy){Connect(target);return;}
     if(Busy)return;
     if(cmd=="copy"&&available){CopyAgain();return;}
     if(cmd=="open"){fold.Stop();ui.expanded=!ui.expanded;Draw();if(!ui.expanded&&ui.stage==Stage.Copied)Later(2000);}
     if(cmd=="fold"){if(ui.expanded){ui.expanded=false;Draw();if(ui.stage==Stage.Copied)Later(1500);}else Idle();}
   }
   void Toggle(){
     if(closing||ui.stage==Stage.Thinking)return;
     if(ui.stage==Stage.Listening){
        var t=Session.Now;engine.End(ticket,t);tick.Stop();ui.stage=Stage.Thinking;Draw();return;
     }
     if(!available){if(ui.stage==Stage.Fail)Connect(target);return;}
     fold.Stop();ui.expanded=false;ui.quiet=false;ui.lost=false;
     lastLoud=0;started=Session.Now;clipboard=Desktop.GetClipboardSequenceNumber();
     ui.stage=Stage.Listening;ui.elapsed=ui.level=0;ui.limit=pref.Seconds;
     engine.Begin(++ticket,pref.Seconds);
     Draw();tick.Start();
   }
   void RefreshLive(object o,EventArgs e){
     if(ui.stage!=Stage.Listening){tick.Stop();return;}
     double seconds=Session.Since(started)*.001;
     bool quiet;
     if(engine.Level>.01)lastLoud=seconds;

     quiet=seconds-lastLoud>2.5;
     if(quiet!=ui.quiet){ui.quiet=quiet;Draw();}
     ui.Update(seconds,engine.Level);
   }
   double lastLoud;
   async void Output(int id,Task<string> job,long stop,bool gap){
     if(ticket!=id||closing)return;
     tick.Stop();
     if(!job.IsCompleted&&ui.stage!=Stage.Thinking){ui.stage=Stage.Thinking;Draw();}
     string result;
     try{result=await job;}catch{if(ticket==id&&!closing)Notice("转写失败，请重试");return;}
     if(ticket!=id||closing)return;
     if(result.Length==0){Notice(target.Valid()?"没有听到人声，未复制":"目标应用已关闭，未复制");return;}
     ui.stage=Stage.Thinking;
     var state=await Desktop.Copy(handle,result,clipboard,pref.Protect,()=>id==ticket&&!closing);
     if(ticket!=id||closing)return;
     ui.text=result;ui.ms=Math.Max(1,Math.Round(Session.Since(stop))).ToString("0");ui.lost=gap;
     Copied(state);
   }
   void Copied(Commit state){
     ui.expanded=false;
     if(state==Commit.Copied){ui.stage=Stage.Copied;Draw();Later(2500);}
     else {ui.stage=Stage.Manual;ui.hint=state==Commit.Changed?"剪贴板已更新":"剪贴板忙";Draw();}
   }
   async void CopyAgain(){
     if(ui.text.Length==0)return;
     fold.Stop();int id=ticket;
     var state=await Desktop.Copy(handle,ui.text,0,false,()=>ticket==id&&!closing);
     if(id==ticket&&!closing)Copied(state);
   }
   void Connect(Target app){
     target=app;available=false;ui.source=target.Label;ui.stage=Stage.Loading;
     ui.hint="正在准备音频";ui.expanded=false;fold.Stop();Draw();
     engine.Connect(app,++ticket);
   }
   void OpenSettings(){
     if(settings!=null){settings.Activate();return;}
     settings=new Settings(pref,target,hotId!=0,Apply,Close);
     settings.Closed+=delegate{settings=null;};settings.Show();
   }
   string Apply(int vk,bool protect,bool hide,int seconds,Target app){
     if(Busy)return "请先结束或取消本次转写。";
     if(!app.Valid())return "选中的应用已关闭，请重新选择。";
     string msg;
     if(!SetKey(vk,out msg))return msg;
     pref.Seconds=seconds;pref.Protect=protect;pref.HideIdle=hide;
     if(app.Id!=target.Id||app.Birth!=target.Birth||!available)Connect(app);
     else if(ui.stage==Stage.Manual)Draw();else Idle();
     return pref.Save()?"":"已应用，当前目录不能保存设置。";
   }
   void Draw(){
     if(closing)return;
     if(pref.HideIdle&&!showOnce&&!ui.expanded&&ui.stage==Stage.Idle&&ui.bound){Hide();return;}
     var content=ui.Build();
     content.Measure(new Size(850,640));Size size=content.DesiredSize;
     Width=Math.Ceiling(size.Width)+32;Height=Math.Ceiling(size.Height)+32;
     Content=new Border{Padding=new Thickness(16),Child=content};
     Place();if(!IsVisible)Show();
     if(tray!=null)tray.Text="听字 · "+(ui.stage==Stage.Listening?"正在听 · ":ui.stage==Stage.Thinking?"转写中 · ":"")+(ui.bound?ui.key+" 启停":"快捷键未绑定");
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
     closing=true;ticket++;tick.Stop();fold.Stop();
     if(hotId!=0)Desktop.UnregisterHotKey(handle,hotId);
     if(tray!=null){tray.Visible=false;tray.ContextMenuStrip.Dispose();tray.Dispose();icon.Dispose();}
     engine.Dispose();
   }
 }
}
