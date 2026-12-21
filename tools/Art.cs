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
    c.DrawRoundedRectangle(View.B("#15252B"),null,new Rect(0,0,64,64),16,16);
    for(int i=0;i<5;i++){
      int h=new[]{14,30,44,22,32}[i];c.DrawRoundedRectangle(View.B("#73F1C5"),null,new Rect(9+i*10,32-h/2,6,h),3,3);
    }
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
  foreach(Stage s in new Stage[]{Stage.Idle,Stage.Listening,Stage.Copied,Stage.Manual,Stage.Silent,Stage.Loading,Stage.Fail,Stage.Thinking}){
   var u=new View{stage=s,elapsed=12.6,level=.95,ms="216",text=s==Stage.Idle?"":"如果上线后发现页面加载变慢，你会怎么定位问题？又会用什么方法验证优化效果？",hint=s==Stage.Manual?"剪贴板已更新":s==Stage.Fail?"播放设备连接失败":s==Stage.Silent?"没有听到人声，未复制":"正在加载中文模型"};
   all.Children.Add(new Border{Height=74,Child=u.Build()});
   if(s==Stage.Idle||s==Stage.Listening||s==Stage.Copied)col.Children.Add(new Border{Height=76,Child=u.Build()});
   if(s==Stage.Copied){u.expanded=true;Panel(u.Build(),"open.png",435,264,1.5);}
  }
  Panel(all,"states.png",430,592,1.5);
  Panel(col,"finalstates.png",390,228,1.75);
  var cfg=new Settings(new Options(),new Target(),true,(k,x,y,l,t)=>"",()=>{});
  var v=(FrameworkElement)cfg.Content;cfg.Content=null;Panel(v,"settings.png",408,460,1.5);
 }
}
