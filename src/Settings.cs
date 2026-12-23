using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Controls;
using System.Collections.Generic;
using System.Linq;

namespace Ting {
 internal sealed class Settings:Window {
   readonly ComboBox keys=new ComboBox(),targets=new ComboBox();
   readonly CheckBox protect=new CheckBox(),hide=new CheckBox();
   readonly TextBlock status=View.T("仅在本机识别，不保存录音。","#48636B",12);
   readonly StackPanel form=new StackPanel();
   readonly List<int> numbers=new List<int>();
   public void Warn(string s){status.Text=s;status.Foreground=View.B("#A33B18");}
   void Field(string title,ComboBox control){
      Grid row=new Grid{Margin=new Thickness(0,0,0,14)};
      row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(103)});
      row.ColumnDefinitions.Add(new ColumnDefinition());
      row.Children.Add(View.T(title,View.ink,14,true));
      control.Padding=new Thickness(11,7,8,7);control.FontSize=13;control.Height=36;
      control.VerticalContentAlignment=VerticalAlignment.Center;
      control.Background=View.B("#FFFFFF");control.BorderBrush=View.B("#C7D5D7");
      Grid.SetColumn(control,1);row.Children.Add(control);
      form.Children.Add(row);
   }
   void Check(string s,CheckBox b,bool initial){
      b.Content=s;b.VerticalContentAlignment=VerticalAlignment.Center;b.IsChecked=initial;
      b.Margin=new Thickness(0,4,0,8);b.FontSize=13;b.Foreground=View.B(View.ink);
      form.Children.Add(b);
   }
   void Enumerate(Target current){
     targets.Items.Clear();targets.Items.Add(new Target());targets.SelectedIndex=0;
     var apps=new List<Target>();
     int self=Process.GetCurrentProcess().Id;
     foreach(var p in Process.GetProcesses()){
       using(p)try{
         if(p.Id==self||p.MainWindowHandle==IntPtr.Zero)continue;
         string label=p.ProcessName;
         apps.Add(new Target{Id=p.Id,Birth=p.StartTime.Ticks,Label=label,Display=label+"   ·   "+p.Id});
       }catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
     }
     foreach(var p in apps.OrderBy(t=>t.Label)){
       targets.Items.Add(p);if(p.Id==current.Id&&p.Birth==current.Birth)targets.SelectedItem=p;
     }
     if(current.Id!=0&&targets.SelectedIndex==0){targets.Items.Add(current);targets.SelectedItem=current;}
   }
   static Button Btn(string label,bool solid){
      var b=new Button{Content=label,FontSize=13,Cursor=Cursors.Hand,Padding=new Thickness(17,9,17,9),BorderThickness=new Thickness(0),
        Background=solid?View.B("#53418B"):Brushes.Transparent,Foreground=solid?Brushes.White:View.B("#395259")};
      var root=new FrameworkElementFactory(typeof(Border));
      root.SetValue(Border.CornerRadiusProperty,new CornerRadius(8));
      root.SetValue(Border.BackgroundProperty,new TemplateBindingExtension(Control.BackgroundProperty));
      root.SetValue(Border.PaddingProperty,new TemplateBindingExtension(Control.PaddingProperty));
      root.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
      b.Template=new ControlTemplate(typeof(Button)){VisualTree=root};
      b.MouseEnter+=delegate{b.Opacity=.78;};b.MouseLeave+=delegate{b.Opacity=1;};
      return b;
   }
   public Settings(Options opt,Target current,bool bound,Func<int,bool,bool,Target,string> apply,Action exit){
     Title="听字 · 设置";ResizeMode=ResizeMode.NoResize;Width=418;SizeToContent=SizeToContent.Height;
     Background=View.B("#F7FAF9");WindowStartupLocation=WindowStartupLocation.CenterScreen;
     FontFamily=new FontFamily("Microsoft YaHei UI");UseLayoutRounding=true;
     form.Margin=new Thickness(25,21,25,20);Content=form;
     form.Children.Add(View.Row(new View().Wave(5,View.green,false),View.Gap(10),View.T("听字",View.ink,21,true)));
     form.Children.Add(View.H(4));form.Children.Add(View.T("手动启停，不限时长。停止后自动复制。","#526771",13));
     form.Children.Add(View.H(22));
     Enumerate(current);Field("播放来源",targets);
     targets.ToolTip="只列出有窗口的应用。指定应用的选择仅在本次运行有效。";
     var note=View.T("指定应用仅本次生效，重启后恢复所有电脑声音。","#526771",12);
     note.Margin=new Thickness(0,-6,0,15);form.Children.Add(note);
     numbers.Add(Options.TwoStep);numbers.Add(Options.CopyPaste);
     for(int i=112;i<=122;i++)numbers.Add(i);
     numbers.Add(19);numbers.Add(145);foreach(int key in numbers)keys.Items.Add(key==Options.TwoStep?"Ctrl+C 开始，两次 Ctrl+V":key==Options.CopyPaste?"Ctrl+C 开始，Ctrl+V 停止并粘贴":Options.Name(key));
     keys.SelectedIndex=numbers.IndexOf(opt.Key);Field("启停键",keys);
     var warning=View.T("听字运行时接管 Ctrl+C，待机点 × 退出。\nCtrl+V 只在收听时接管，按下后粘贴到当前光标。","#76420D",12);
     warning.Margin=new Thickness(0,-4,0,12);
     form.Children.Add(warning);
     Check("转写期间复制过其他内容时，保留剪贴板",protect,opt.Protect);
     Check("待机时隐藏小窗，仅保留托盘图标",hide,opt.HideIdle);
     Action refresh=delegate{
       bool pair=keys.SelectedIndex==0||keys.SelectedIndex==1;
       warning.Text=keys.SelectedIndex==0?"Ctrl+V 停止并复制，再按一次粘贴，可提前按。\n待机回溯 5 秒电脑声音。F8 暂停，Esc 取消本题。":"听字运行时接管 Ctrl+C，待机点 × 退出。\nCtrl+V 只在收听时接管，按下后粘贴到当前光标。";
       warning.Visibility=pair?Visibility.Visible:Visibility.Collapsed;
       hide.IsEnabled=!pair;
     };
     keys.SelectionChanged+=delegate{refresh();};refresh();
     form.Children.Add(View.H(11));status.TextWrapping=TextWrapping.Wrap;form.Children.Add(status);
     if(!bound)Warn("快捷键被占用，请选择其他按键。");
     form.Children.Add(View.H(16));
     var save=Btn("保存设置",true);save.IsDefault=true;
     save.Click+=delegate{
       if(keys.SelectedIndex<0||targets.SelectedItem==null)return;
       string msg=apply(numbers[keys.SelectedIndex],protect.IsChecked==true,hide.IsChecked==true,(Target)targets.SelectedItem);
       if(String.IsNullOrEmpty(msg))Close();else Warn(msg);
     };
     var quit=Btn("退出听字",false);quit.Click+=delegate{Close();exit();};
     var cancel=Btn("取消",false);cancel.IsCancel=true;cancel.Click+=delegate{Close();};
     var buttons=View.Row(quit,View.Gap(88),cancel,View.Gap(6),save);
     form.Children.Add(buttons);
   }
 }
}
