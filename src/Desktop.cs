using System;
using System.IO;
using System.Text;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Threading.Tasks;
namespace Ting {
 [DataContract] internal sealed class Options {
   public const int CopyPaste=0x10043,TwoStep=0x20043;
   public static bool Pair(int n){return n==TwoStep||n==CopyPaste;}
   [DataMember]public int Key=119;
   [DataMember]public bool Protect=true;
   [DataMember]public bool HideIdle=false;
   [DataMember]public double X=-1;
   [DataMember]public double Y=-1;
   static string file{get{return Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"preferences.json");}}
   public static Options Load(){
     try{using(var input=File.OpenRead(file)){
        var v=(Options)new DataContractJsonSerializer(typeof(Options)).ReadObject(input);
        if(v==null||!Allowed(v.Key))return new Options();
        return v;
     }}catch{return new Options();}
   }
   // Limit the visible prefix without splitting surrogate pairs or combining marks.
   internal static string Preview(string text,int limit){
     if(text.Length<=limit)return text;
     var parts=System.Globalization.StringInfo.GetTextElementEnumerator(text);
     while(parts.MoveNext())if(limit--==0)return text.Substring(0,parts.ElementIndex)+"…";
     return text;
   }
   public static bool Allowed(int n){return Pair(n)||n>=112&&n<=122||n==19||n==145;}
   public static string Name(int n){return Pair(n)?"Ctrl+C":n==19?"Pause":n==145?"ScrLk":"F"+(n-111);}
   public bool Save(){
     try{
        using(var output=File.Create(file+".tmp"))new DataContractJsonSerializer(typeof(Options)).WriteObject(output,this);
        if(File.Exists(file))File.Replace(file+".tmp",file,null);else File.Move(file+".tmp",file);
        return true;
     }catch{return false;}
   }
 }
 internal enum Commit { Copied, Changed, Busy, Aborted }
 internal static class Desktop {
   [DllImport("user32.dll", SetLastError=true)]internal static extern bool RegisterHotKey(IntPtr h,int id,uint modifiers,uint key);
   [DllImport("user32.dll")]internal static extern bool UnregisterHotKey(IntPtr h,int id);
   [DllImport("user32.dll",CharSet=CharSet.Unicode)]internal static extern uint RegisterWindowMessage(string name);
   [DllImport("user32.dll")]internal static extern bool PostMessage(IntPtr h,uint msg,IntPtr w,IntPtr l);
   [DllImport("user32.dll")]internal static extern int GetWindowLong(IntPtr h,int index);
   [DllImport("user32.dll")]internal static extern int SetWindowLong(IntPtr h,int index,int val);
   [DllImport("user32.dll")]internal static extern uint GetClipboardSequenceNumber();
   [DllImport("user32.dll")]static extern IntPtr GetClipboardOwner();
   [DllImport("user32.dll")]static extern bool OpenClipboard(IntPtr h);
   [DllImport("user32.dll")]static extern bool EmptyClipboard();
   [DllImport("user32.dll")]static extern bool CloseClipboard();
   [DllImport("user32.dll")]static extern IntPtr SetClipboardData(uint format,IntPtr handle);
   [DllImport("kernel32.dll")]static extern IntPtr GlobalAlloc(uint flags,UIntPtr bytes);
   [DllImport("kernel32.dll")]static extern IntPtr GlobalLock(IntPtr h);
   [DllImport("kernel32.dll")]static extern bool GlobalUnlock(IntPtr h);
   [DllImport("kernel32.dll")]static extern IntPtr GlobalFree(IntPtr h);
   public static async Task<Commit> Copy(IntPtr owner,string text,uint initial,bool protect,Func<bool> valid,Action<uint> written=null){
     if(String.IsNullOrWhiteSpace(text))return Commit.Aborted;
     byte[] bytes=Encoding.Unicode.GetBytes(text+"\0");
     IntPtr h=GlobalAlloc(2,(UIntPtr)bytes.Length);
     if(h==IntPtr.Zero)return Commit.Busy;
     try {
       IntPtr p=GlobalLock(h);if(p==IntPtr.Zero)return Commit.Busy;
       Marshal.Copy(bytes,0,p,bytes.Length);GlobalUnlock(h);
       foreach(int ms in new int[]{0,5,10,20,40,80}){
         if(ms>0)await Task.Delay(ms);
         if(!valid())return Commit.Aborted;
         if(!OpenClipboard(owner))continue;
         try {
           if(protect&&(initial==0||GetClipboardSequenceNumber()!=initial))return Commit.Changed;
           if(!EmptyClipboard()||SetClipboardData(13,h)==IntPtr.Zero)return Commit.Busy;
           h=IntPtr.Zero;
         }finally{CloseClipboard();}
         // Windows can synthesize extra text formats on CloseClipboard.
         // Snapshot the final sequence only if we still own the data.
         if(written!=null){
           uint seq=GetClipboardSequenceNumber();
           written(GetClipboardOwner()==owner?seq:0);
         }
         return Commit.Copied;
       }
       return Commit.Busy;
     }finally{if(h!=IntPtr.Zero)GlobalFree(h);}
   }
 }
}
