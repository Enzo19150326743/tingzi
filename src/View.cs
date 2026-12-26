using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Input;
using System.Windows.Automation;

using System.Collections.Generic;
namespace Ting {
public enum Stage { Idle, Starting, Listening, Thinking, Copied, Manual, Silent, Fail, Loading }
public class View {
 public Stage stage;
 public bool pair,two,paused,queued,copyOnly,pauseKey,cancelKey;
 public string pasteHint="";
 public string key="F8",source="电脑声音",text="",hint="",ms="";
 public Action<string> act;
 public double elapsed=0,level=0;
 public bool bound=true,quiet=false,lost=false,testing=false;
 public TextBlock clock;
 public List<Border> bars=new List<Border>();

 public const string dark="#242331",white="#F9F8FF",mint="#AEF2CD",gray="#C5C3D2",ink="#2B203F",green="#53418B",lilac="#CDBBFF",gold="#FFD091";
 public static Brush B(string c){ var b=(SolidColorBrush)new BrushConverter().ConvertFrom(c); b.Freeze();return b; }
 public static TextBlock T(string s,string color=ink,double size=14,bool bold=false) {
  return new TextBlock {Text=s,FontFamily=new FontFamily("Segoe UI, Microsoft YaHei UI"),FontSize=size,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,Foreground=B(color),VerticalAlignment=VerticalAlignment.Center};
 }
 public static TextBlock I(string c,string color=white,int size=15){
  var t=T(c,color,size);t.FontFamily=new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");return t;
 }
 public static StackPanel Row(params UIElement[] items) {
  var sp=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
  foreach(var e in items)if(e!=null)sp.Children.Add(e);return sp;
 }
 public static StackPanel Col(params UIElement[] items) {
  var sp=Row(items);sp.Orientation=Orientation.Vertical;return sp;
 }
 public static Border Box(UIElement v,string fill=null,double radius=0,double x=0,double y=0){
  return new Border{Background=fill==null?Brushes.Transparent:B(fill),CornerRadius=new CornerRadius(radius),Child=v,Padding=new Thickness(x,y,x,y),VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};
 }
 public static Border Gap(double x){return new Border{Width=x};}
 public static Border H(double y){return new Border{Height=y};}
 public static Border Plate(UIElement content,string fill,double rad,double x,double y){
  var b=Box(content,fill,rad,x,y);
  b.Effect=new DropShadowEffect{BlurRadius=16,ShadowDepth=4,Direction=270,Opacity=.21,Color=Color.FromRgb(1,16,25)};
  b.BorderThickness=new Thickness(1);b.BorderBrush=B("#1E7D98AB");return b;
 }
 public Border Hit(UIElement item,string command,string tip,string fill=null,double r=10,double x=7,double y=6){
  var b=Box(item,fill,r,x,y);b.Cursor=Cursors.Hand;b.ToolTip=tip;b.Tag=command;
  AutomationProperties.SetName(b,tip);
  b.MouseEnter+=delegate{b.Opacity=.79;};
  b.MouseLeave+=delegate{b.Opacity=1;};b.LostMouseCapture+=delegate{b.Opacity=1;};
  b.MouseLeftButtonDown+=(o,e)=>{e.Handled=true;b.CaptureMouse();b.Opacity=.53;};
  b.MouseLeftButtonUp+=(o,e)=>{if(!b.IsMouseCaptured)return; b.ReleaseMouseCapture();b.Opacity=1;e.Handled=true;if(b.IsMouseOver)act(command);};
  return b;
 }

 readonly double[] history=new double[56];
 readonly Brush active=B(lilac),rest=B("#615B73");
 public Border Wave(int n,string c,bool live){
   var row=Row();
   for(int i=0;i<n;i++){
     var b=Box(null,c,1.4);b.Width=2.4;b.Height=new[]{5,10,18,10,15,8,4}[i%7];b.Margin=new Thickness(0,0,1.6,0);
     row.Children.Add(b);
   }
   return Box(row);
 }
 public static string Duration(double seconds){
   long n=(long)Math.Max(seconds,0);
   return (n>=3600?(n/3600).ToString()+":":"")+((n/60)%60).ToString("00")+":"+(n%60).ToString("00");
 }
 public void ResetLevels(){Array.Clear(history,0,history.Length);elapsed=level=0;quiet=false;}
 public void Update(double seconds,double volume){
   elapsed=seconds;level=volume;
   Array.Copy(history,1,history,0,history.Length-1);
   history[history.Length-1]=volume;
   if(quiet)Array.Clear(history,0,history.Length);
   Paint();
 }
 void Paint(){
   if(clock!=null)clock.Text=Duration(elapsed);
   for(int i=0;i<bars.Count;i++){
     double v=Math.Min(1,Math.Max(0,history[i]));
     bars[i].Height=3+29*v;
     bars[i].Background=v<.015?rest:active;
     bars[i].Opacity=v<.015?1:.45+i*.01;
   }
 }
 static void Put(Canvas p,FrameworkElement v,double x,double y){
   Canvas.SetLeft(v,x);Canvas.SetTop(v,y);p.Children.Add(v);
 }
 static TextBlock Fitted(string text,double width,string tint){
   var t=T(text,tint,14.5,true);t.Width=width;t.LineHeight=21;t.TextWrapping=TextWrapping.Wrap;
   if(text.Length>256)text=text.Substring(text.Length-256);
   int a=0,b=text.Length;
   while(a<b){
     int n=(a+b+1)/2;
     t.Text=(n<text.Length?"…":"")+text.Substring(text.Length-n);
     t.Measure(new Size(width,Double.PositiveInfinity));
     if(t.DesiredSize.Height<=42.5)a=n;else b=n-1;
   }
   if(a<text.Length && a>0 && char.IsLowSurrogate(text[text.Length-a]))a--;
   t.Text=(a<text.Length?"…":"")+text.Substring(text.Length-a);
   t.MaxHeight=43;
   return t;
 }
 public FrameworkElement Build(){
   bars.Clear();clock=null;
   bool live=stage==Stage.Listening, copied=stage==Stage.Copied, manual=stage==Stage.Manual;
   bool result=copied||manual, disabled=stage==Stage.Loading||stage==Stage.Thinking;
   string title="听字",body=hint,button="开始收听",help="开始",cmd="toggle",tint=lilac;
   switch(stage){
     case Stage.Idle:
       if(two&&body==""){
         string input=Options.Preview(source,9);
         body="回溯 5 秒 · "+input+(pauseKey?"  ·  F8 暂停":"")+"\nCtrl+V 停止并复制，再按一次粘贴。";
       }
       if(pair&&body=="")body="Ctrl+C 开始，Ctrl+V 停止并粘贴。\n普通复制已暂停，点 × 退出听字。";
       if(body=="")body=source=="电脑声音"?"仅收听电脑声音，不使用麦克风。\n再按一次快捷键，停止并复制。":"仅收听 "+source+" 的播放声音。\n再按一次快捷键，停止并复制。";
       break;
     case Stage.Loading:title=two?"准备中":"加载模型";button="请稍候";break;
     case Stage.Starting:title="正在连接";button="取消";cmd="cancel";help="取消";body="正在连接电脑播放声音…";break;
     case Stage.Listening:title=testing?"系统声音自检":quiet?"等待声音":"收听中";button=testing?"结束自检":"停止并复制";help="停止";break;
     case Stage.Thinking:
       title=queued?"等待粘贴":"正在转写";
       button=queued?"改为只复制":"请稍候";
       cmd="copyOnly";
       body=queued?"请保持输入框焦点。\n不想自动粘贴，可改为只复制。":
         copyOnly?"已取消自动粘贴。\n转写完成后可手动粘贴。":
         two&&!testing?"可提前按 Ctrl+V，转写完成后粘贴。\n按 Ctrl+C 可接着录下一题。":"正在处理最后几个字…";
       break;
     case Stage.Copied:title=pasteHint!=""?pasteHint:lost?"已复制 · 音频有中断":"已复制 · Ctrl+V 粘贴";tint=mint;body=text;button="再次复制";help="再录一题";cmd="copy";break;
     case Stage.Manual:title=hint;tint=gold;body=text;button="复制转写";cmd="copy";break;
     case Stage.Silent:title="未识别到语音";button="重试";break;
     case Stage.Fail:title="需要处理";tint=gold;button="重试";cmd="retry";break;
   }
   if(paused){
     title="已暂停";tint=gold;body=hint==""?"普通复制粘贴已恢复，声音回溯已清空。":hint;
     button="恢复听字";cmd="toggle";help="恢复";
   }
   var p=new Canvas{Width=318,Height=130,Background=Brushes.Transparent};
   if(live){
     var dot=Box(null,quiet?gray:mint,6);dot.Width=dot.Height=11;Put(p,dot,15,16);
     if(!testing){
       clock=T(Duration(elapsed),white,18,true);Put(p,clock,121,8);
       for(int i=0;i<56;i++){
         var holder=new Grid{Width=3,Height=34};
         var bar=Box(null,lilac,1.5);bar.Width=2.8;holder.Children.Add(bar);bars.Add(bar);Put(p,holder,15+i*5.16,43);
       }
       Paint();
     }
   }else if(copied)Put(p,Box(I("\uE73E","#154434",14),mint,11,4,4),15,11);
   else Put(p,Wave(7,lilac,false),15,13);
   Put(p,T(title,tint,14,true),live?35:copied?46:52,11);
   if(copied && ms!=""&&pasteHint==""&&!lost)Put(p,T(ms+" ms",gray,11.5),two?180:193,14);
   if(two&&!paused)Put(p,Hit(I("\uE769",gray,12),"pause","暂停听字，恢复普通复制",null,6,6,7),218,6);
   Put(p,Hit(I("\uE712",gray,16),"menu","更多选项",null,6,6,7),247,6);
   Put(p,Hit(I("\uE711",gray,13),"dismiss",live||stage==Stage.Starting||stage==Stage.Thinking?"取消本次，不复制":pair?"退出听字，恢复普通复制":"隐藏小窗",null,6,7,8),288,6);
   if(result){
     var reader=Hit(Fitted(body,267,white),"open","查看完整转写",null,0,0,0);
     reader.Width=284;reader.Height=44;Put(p,reader,15,38);
     Put(p,Hit(I("\uE76C",lilac,13),"open","查看完整转写"),285,39);
   }else if(!live||testing)Put(p,Fitted(body,287,gray),15,38);
   bool withdraw=stage==Stage.Thinking&&queued&&!testing;
   if(withdraw)Put(p,T("×  取消本次转写",gray,12.5),15,94);
   else if(manual)Put(p,T("点正文查看全文",gray,12.5),15,94);
   else if(!disabled){
     if(bound){
       string label=pair&&live&&!testing?"Ctrl+V":key;
       if(pair&&live&&testing){label="自检中";help="";}
       if(pair&&live&&!testing)help=two?"停止并复制":"停止并粘贴";
       if(two&&live&&!testing&&cancelKey)help="停止 · Esc 取消";
       if(paused)label=pauseKey?"F8":"";
       if(two&&copied&&pasteHint==""){label="Ctrl+V";help="粘贴";}
       if(pair&&stage==Stage.Starting){label="Ctrl+V";help="停止";}
       Put(p,T(label,gray,13,true),15,94);Put(p,T(help,gray,12.5,true),pair?77:71,94);
     }
     else Put(p,T("点右侧按钮",gray,12.5),15,94);
   }
   var square=Box(null,ink,2.5);square.Width=square.Height=9;
   bool inactive=disabled&&!withdraw;
   var content=Row(live?square:null,live?Gap(7):null,T(button,inactive?"#D5D1E5":ink,13,true));content.HorizontalAlignment=HorizontalAlignment.Center;
   var btn=inactive?Box(content,"#413D53",10):Hit(content,cmd,button,lilac,10,0,0);
   btn.Width=112;btn.Height=31;Put(p,btn,191,88);
   var panel=Plate(p,dark,18,0,0);panel.BorderBrush=B("#454353");
   AutomationProperties.SetName(panel,title);
   return panel;
 }
}
}
