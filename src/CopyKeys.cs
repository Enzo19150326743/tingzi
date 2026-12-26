
using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
namespace Ting {
 // Only reserve V during a capture, including while the final text is being
 // prepared. An idle paste must always go to the foreground application.
 internal sealed class CopyKeys : IDisposable {
   internal const int CopyId=41, PasteId=42, PauseId=43, CancelId=44;
   readonly Func<int,uint,bool> register;
   readonly Action<int> release;
   internal readonly Func<PasteTarget> Focus;
   internal readonly Func<Paste.Input[],bool> Send;
   internal bool Armed{get;private set;}
   internal bool Waiting{get;private set;}
   internal bool CanPause{get;private set;}
   internal bool CanCancel{get;private set;}
   internal CopyKeys(IntPtr window):this(
     (id,key)=>Desktop.RegisterHotKey(window,id,id==PauseId||id==CancelId?0x4000u:0x4002u,key),
     id=>Desktop.UnregisterHotKey(window,id)){}
   internal CopyKeys(Func<int,uint,bool> add,Action<int> remove,Func<PasteTarget> focus=null,Func<Paste.Input[],bool> send=null){
     register=add;release=remove;Focus=focus??PasteTarget.Current;Send=send??Paste.SendChord;
   }
   internal bool Arm(){
     if(!Armed)Armed=register(CopyId,0x43);
     return Armed;
   }
   internal bool BindPause(){
     return CanPause||(CanPause=register(PauseId,0x77));
   }
   internal void BindCancel(){
     if(Armed&&!CanCancel)CanCancel=register(CancelId,0x1B);
   }
   internal void UnbindCancel(){
     if(CanCancel){release(CancelId);CanCancel=false;}
   }
   internal bool Listen(){
     if(!Armed)return false;
     if(!Waiting)Waiting=register(PasteId,0x56);
     return Waiting;
   }
   internal void Finish(){
     if(Waiting){release(PasteId);Waiting=false;}
   }
   internal void Pause(){
     UnbindCancel();Finish();
     if(Armed){release(CopyId);Armed=false;}
   }
   internal void UnbindPause(){
     if(CanPause){release(PauseId);CanPause=false;}
   }
   public void Dispose(){
     Pause();UnbindPause();
   }
 }

 // Withdrawing an early paste must not cancel recognition. A further V
 // during the same delivery is swallowed instead of re-arming the request.
 internal sealed class Delivery {
   internal uint Clipboard;
   internal bool Requested {get;private set;}
   internal PasteTarget Target {get;private set;}
   bool copyOnly;
   internal bool Request(CopyKeys keys){
     if(Requested||copyOnly)return false;
     Target=keys.Focus();Requested=true;return true;
   }
   internal bool Withdraw(){
     if(!Requested)return false;
     Target=new PasteTarget();Requested=false;copyOnly=true;return true;
   }
 }

 // Record window identifiers only. Do not inspect the user's text.
 internal struct PasteTarget {
   internal IntPtr Window,Focus;
   internal uint ThreadId;
   [StructLayout(LayoutKind.Sequential)]
   struct GuiInfo {
     public int size,flags;
     public IntPtr active,focus,capture,menuOwner,moveSize,caret;
     public int left,top,right,bottom;
   }
   [DllImport("user32.dll")]static extern bool GetGUIThreadInfo(uint thread,ref GuiInfo info);
   [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr window,out uint process);
   [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
   [DllImport("kernel32.dll")]static extern uint GetCurrentProcessId();
   internal static PasteTarget Current(){
     GuiInfo info=new GuiInfo{size=Marshal.SizeOf(typeof(GuiInfo))};
     uint pid;
     if(!GetGUIThreadInfo(0,ref info)||info.active==IntPtr.Zero||info.focus==IntPtr.Zero||
        info.active!=GetForegroundWindow()||info.menuOwner!=IntPtr.Zero)return new PasteTarget();
     uint thread=GetWindowThreadProcessId(info.focus,out pid);
     if(thread==0 || pid==GetCurrentProcessId())return new PasteTarget();
     return new PasteTarget{Window=info.active,Focus=info.focus,ThreadId=thread};
   }
   internal bool Same(PasteTarget other){
     return Focus!=IntPtr.Zero&&Window!=IntPtr.Zero&&ThreadId!=0&&Window==other.Window&&Focus==other.Focus&&ThreadId==other.ThreadId;
   }
 }

 internal static class Paste {
   // INPUT on Windows x64 is a DWORD and an aligned 32-byte union.
   [StructLayout(LayoutKind.Explicit,Size=40)]
   internal struct Input {
     [FieldOffset(0)] public uint kind;
     [FieldOffset(8)] public ushort key;
     [FieldOffset(12)] public uint flags;
     public Input(ushort vk,bool up):this(){kind=1;key=vk;flags=up?2u:0;}
   }
   [DllImport("user32.dll",SetLastError=true)]static extern uint SendInput(uint n,Input[] input,int size);
   [DllImport("user32.dll")]static extern short GetAsyncKeyState(int key);
   static bool Down(int key){return (GetAsyncKeyState(key)&0x8000)!=0;}
   internal static bool VDown(){return Down(0x56);}
   internal static bool SendChord(Input[] input){
     return SendInput((uint)input.Length,input,Marshal.SizeOf(typeof(Input)))==input.Length;
   }
   internal static Input[] Chord(bool ctrl){
     var v=new Input(0x56,false);var up=new Input(0x56,true);
     return ctrl?new Input[]{v,up}:new Input[]{new Input(0x11,false),v,up,new Input(0x11,true)};
   }
   internal static bool CanSend(PasteTarget initial,PasteTarget current,uint expected,uint sequence,bool modified){
     return !modified && expected!=0 && expected==sequence && initial.Same(current);
   }
   internal static async Task<bool> Once(CopyKeys keys,PasteTarget target,uint sequence,Func<bool> valid){
     // Holding V must not let auto-repeat through. Keep the registration until
     // key-up, then release it before our single synthetic paste.
     for(int i=0;i<100&&Down(0x56)&&valid();i++)await Task.Delay(10);
     if(!valid()||!keys.Waiting)return false;
     keys.Finish();
     bool other=Down(0x56)||Down(0x10)||Down(0x12)||Down(0x5B)||Down(0x5C)||Down(1)||Down(2);
     var input=Chord(Down(0x11));
     if(!CanSend(target,keys.Focus(),sequence,Desktop.GetClipboardSequenceNumber(),other))return false;
     return keys.Send(input);
   }
 }
}
