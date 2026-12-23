using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls.Primitives;
using Ting;
class Art{
 static byte[] Png(Visual v,int w,int h,double scale){
  var bmp=new RenderTargetBitmap((int)(w*scale),(int)(h*scale),96*scale,96*scale,PixelFormats.Pbgra32);
  bmp.Render(v);var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));
  using(var ms=new MemoryStream()){enc.Save(ms);return ms.ToArray();}
 }
 static void DrawIcon(){
  var dv=new DrawingVisual();
  using(var c=dv.RenderOpen()){
    var back=new LinearGradientBrush(Color.FromRgb(77,69,107),Color.FromRgb(26,23,41),65);
    var front=new LinearGradientBrush(Color.FromRgb(235,224,255),Color.FromRgb(166,133,240),90);
    c.DrawRoundedRectangle(back,null,new Rect(2,2,60,60),14,14);
    for(int i=0;i<7;i++){
      double h=new double[]{8,17,30,15,25,12,7}[i];
      c.DrawRoundedRectangle(front,null,new Rect(11+i*6.2,31-h/2,4.4,h),2.2,2.2);
    }
    c.DrawEllipse(View.B("#ABF7CF"),null,new Point(50,45),3,3);
  }
  int[] sizes={16,20,24,32,40,48,64,128,256};
  using(var w=new BinaryWriter(File.Create("Ting.ico"))){
    w.Write((short)0);w.Write((short)1);w.Write((short)sizes.Length);int pos=6+16*sizes.Length;
    var blobs=new System.Collections.Generic.List<byte[]>();
    foreach(int s in sizes){
      var data=Png(dv,64,64,s/64.0);blobs.Add(data);
      w.Write((byte)s);w.Write((byte)s);w.Write((short)0);w.Write((short)1);w.Write((short)32);
      w.Write(data.Length);w.Write(pos);pos+=data.Length;
    }
    foreach(var b in blobs)w.Write(b);
  }
 }
 static void Panel(FrameworkElement v,string name,int width,int height,double scale){
  var root=new Border{Background=View.B("#EFF3F5"),Width=width,Height=height,Child=v};
  root.Measure(new Size(width,height));root.Arrange(new Rect(0,0,width,height));root.UpdateLayout();
  File.WriteAllBytes(name,Png(root,width,height,scale));
 }
 [STAThread] public static void Main(){
  Application a=new Application();DrawIcon();
  var col=new StackPanel();var all=new StackPanel();
  foreach(Stage s in new Stage[]{Stage.Idle,Stage.Listening,Stage.Copied,Stage.Manual,Stage.Silent,Stage.Loading,Stage.Starting,Stage.Fail,Stage.Thinking}){
   var u=new View{pair=true,two=true,cancelKey=true,pauseKey=true,key="Ctrl+C",stage=s,ms="152",text="你刚才提到这个方案能节省时间，具体节省了多少？你们是怎么统计出来的？",
     hint=s==Stage.Manual?"未覆盖剪贴板":s==Stage.Fail?"播放设备连接失败，请检查播放来源后重试。":s==Stage.Silent?"剪贴板未改动。请确认有声音播放，\n或点「…」运行自检。":s==Stage.Loading?"正在准备本地语音模型…":""};
   for(int i=0;i<56;i++)u.Update(67,.12+.75*Math.Abs(Math.Sin(i*.9)*Math.Cos(i*.17)));
   all.Children.Add(new Border{Height=158,Child=u.Build()});
   if(s==Stage.Idle||s==Stage.Listening||s==Stage.Copied)col.Children.Add(new Border{Height=158,Child=u.Build()});
  }
  Panel(all,"states.png",370,1422,1.25);
  Panel(col,"finalstates.png",370,474,1.5);
  var cfg=new Settings(new Options{Key=Options.TwoStep,Protect=false},new Target(),true,(k,x,y,t)=>"",()=>{});
  var v=(FrameworkElement)cfg.Content;cfg.Content=null;Panel(v,"settings.png",408,500,1.25);
 }
}
