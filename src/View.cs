using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Input;
using System.Windows.Automation;

using System.Collections.Generic;
namespace Ting {
public enum Stage { Idle, Listening, Thinking, Copied, Manual, Silent, Fail, Loading }
public class View {
 public Stage stage;
 public string key="F8",source="电脑声音",text="",hint="",ms="186",partial="";
 public Action<string> act;
 public double elapsed=0,level=0;
 public int limit=30; public bool bound=true,expanded=false,quiet=false,lost=false;
 public TextBlock clock;
 public List<Border> bars=new List<Border>();

 public const string dark="#182127",white="#F7FAFC",mint="#73F1C5",gray="#B7C3CA",ink="#122932",green="#006C5D";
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
 public Border Wave(int n,string c,bool live){
  StackPanel p=Row();p.Height=24;
  for(int i=0;i<n;i++){
   double h=live?3: new double[]{6,14,21,10,16,6}[i%6];
   Border b=Box(null,c,1.6);b.Width=3;b.Height=h;b.Margin=new Thickness(1,0,1,0);p.Children.Add(b);if(live)bars.Add(b);
  }
  return Box(p);
 }
 public void Update(double seconds,double volume){
  elapsed=seconds;level=volume;
  if(clock!=null){clock.Text=seconds>=limit-5?"剩 "+Math.Ceiling(Math.Max(0,limit-seconds))+" 秒":TimeSpan.FromSeconds(seconds).ToString(@"mm\:ss");}
  for(int i=0;i<bars.Count;i++)bars[i].Height=3+Math.Min(1,volume)*20*(.2+.8*Math.Abs(Math.Sin(i*.7+seconds*5)*Math.Sin(i*.47-seconds*7)));

 }
 public FrameworkElement Build(){
  bars.Clear();clock=null;

var bar=Strip();Update(elapsed,level);
  if(!expanded||text.Length==0)return bar;
  var label=T("上次转写",gray,12,true);
  var head=Row(label,Gap(12),T(text.Length+" 字",gray,12),Gap(88),
       Hit(Row(I("\uE8C8",mint,14),Gap(6),T("复制全文",mint,13,true)),"copy","复制全文","#2A4542",8,10,6),Gap(5),Hit(I("\uE711",gray,12),"fold","收起"));
  var paragraph=T(text,white,15);paragraph.TextWrapping=TextWrapping.Wrap;paragraph.LineHeight=25;paragraph.Width=302;
  var scroll=new ScrollViewer{Content=paragraph,MaxHeight=162,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Focusable=false};
  var panel=Plate(Col(head,H(10),scroll),dark,16,17,15);
  return Col(panel,H(8),bar);
 }
 Border Key(){return Box(T(key,mint,12,true),"#2A4542",5,6,2);}
 Border Cancel(){return Hit(I("\uE711",gray,14),"cancel","取消本次，不复制",null,12,9,9);}
 Border Menu(){return Hit(I("\uE712",gray,17),"menu","设置、上次结果及退出",null,9,8,8);}
 public Border Strip(){
  StackPanel main;
  if(stage==Stage.Idle){
   var title=T(source,white,13,true);title.MaxWidth=122;title.TextTrimming=TextTrimming.CharacterEllipsis;
   main=Row(Hit(Row(Wave(5,mint,false),Gap(9),title,Gap(14),bound?Key():null,Gap(bound?6:0),T(bound?"开始":"点击开始",white,13)),"toggle","开始转写 · "+source,null,14,7,4),
      text.Length>0?Hit(I(expanded?"\uE70D":"\uE70E",gray,12),"open","上次转写"):null,Menu());
  }else if(stage==Stage.Listening){
    clock=T("00:00",white,15,true);clock.MinWidth=44;
    var time=Row(Gap(7),clock,Gap(8),quiet?(UIElement)T("等待声音","#FFD399",13):Wave(14,mint,true),Gap(13));
    main=Row(time,Hit(Row(I("\uE71A",ink,13),Gap(6),T(bound?key+"  结束":"结束",ink,13,true)),"toggle","结束并复制",mint,17,12,7),Gap(3),Cancel());
  }else if(stage==Stage.Copied){
    main=Row(Hit(Row(I("\uE73E",mint,16),Gap(8),T(lost?"已复制 · 音频有中断":"已复制",white,14,true),Gap(11),T(text.Length+" 字  ·  "+ms+" ms",gray,12),Gap(10),I(expanded?"\uE70D":"\uE70E",white,11)),"open","查看转写结果"),Menu());
  }else if(stage==Stage.Manual){
    main=Row(Hit(Row(I("\uE8C8","#FFD99B",14),Gap(8),T(hint,white,13,true),Gap(7),I("\uE70E",white,11)),"open","查看文字"),Gap(3),
        Hit(T("复制转写",ink,13,true),"copy","覆盖当前剪贴板",mint,16,12,7),Gap(2),Hit(I("\uE711",gray,12),"fold","保留当前剪贴板"));
  }else if(stage==Stage.Thinking){
    main=Row(Gap(9),Wave(5,mint,false),Gap(10),T("正在转写",white,13,true),Gap(12),Cancel());
  }else if(stage==Stage.Fail){
    main=Row(Gap(7),I("\uE7BA","#FFCE8C",16),Gap(8),T(hint,white,13,true),Gap(9),Hit(T("重试",ink,13,true),"retry","重新连接",mint,14,10,5),Menu());
  }else {
    main=Row(Gap(6),Wave(4,stage==Stage.Silent?"#FFCE8C":mint,false),Gap(9),T(hint,white,13),Gap(4),Menu());
  }
  var b=Plate(main,dark,26,9,6);b.MinHeight=48;return b;
 }
}
}
