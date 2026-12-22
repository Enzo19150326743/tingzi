using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Ting {
 internal sealed class Reader:Window {
   public Reader(string text,Action copy){
     Title="听字 · 最近一次转写";Width=480;Height=330;MinWidth=320;MinHeight=200;
     WindowStartupLocation=WindowStartupLocation.CenterScreen;Topmost=true;
     Background=View.B("#FAF9FF");FontFamily=new FontFamily("Microsoft YaHei UI");
     var layout=new DockPanel{Margin=new Thickness(18)};
     var row=View.Row(View.T(text.Length+" 字","#615B73",13),View.Gap(16));
     var btn=new Button{Content="复制全文",Padding=new Thickness(14,7,14,7),Background=View.B(View.lilac),
       Foreground=View.B(View.ink),BorderThickness=new Thickness(0),Cursor=System.Windows.Input.Cursors.Hand};
     btn.Click+=delegate{Close();copy();};row.Children.Add(btn);
     row.HorizontalAlignment=HorizontalAlignment.Right;row.Margin=new Thickness(0,12,0,0);
     DockPanel.SetDock(row,Dock.Bottom);layout.Children.Add(row);
     var box=new TextBox{Text=text,IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
       FontSize=16,Background=Brushes.Transparent,BorderThickness=new Thickness(0),Foreground=View.B(View.ink)};
     TextBlock.SetLineHeight(box,26);layout.Children.Add(box);Content=layout;
     Closed+=delegate{box.Clear();};
   }
 }
}
