
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Ting;
static class CopyKeysChecks {
  static void Check(bool result,string title){
    if(!result)throw new Exception(title);
    Console.WriteLine("PASS "+title);
  }
  internal static void Test(){
    var held=new Dictionary<int,uint>();
    var keys=new CopyKeys((id,key)=>{if(held.ContainsKey(id))return false;held.Add(id,key);return true;},id=>held.Remove(id));
    Check(!keys.Listen()&&held.Count==0,"unarmed mode leaves copy and paste untouched");
    Check(keys.Arm()&&keys.Arm()&&held.Count==1&&held[CopyKeys.CopyId]==67,"Ctrl+C only while armed");
    Check(keys.Listen()&&keys.Listen()&&held.Count==2&&held[CopyKeys.PasteId]==86,"Ctrl+V during capture");
    keys.Finish();keys.Finish();
    Check(keys.Armed&&!keys.Waiting&&held.Count==1,"paste restored after cancel or completion");
    keys.Listen();keys.Dispose();Check(held.Count==0,"exit releases both bindings");
    Check(keys.Arm()&&keys.BindPause()&&keys.Listen(),"dual V binds C, V and F8");
    keys.BindCancel();Check(held.Count==4&&held[44]==27&&held[43]==119,"Esc only while capturing");
    keys.UnbindCancel();Check(held.Count==3&&!keys.CanCancel&&keys.Waiting,"Esc released at first V");
    keys.Pause();Check(held.Count==1&&keys.CanPause&&!keys.Armed&&!keys.Waiting,"pause releases C and V");
    Check(keys.Arm()&&keys.Listen(),"resume can bind again");
    keys.Dispose();Check(held.Count==0,"exit releases F8 too");
    var replay=new Replay();
    long now=System.Diagnostics.Stopwatch.Frequency*10;
    for(int n=0;n<625;n++){
      var packet=new float[160];packet[0]=n;
      replay.Add(packet,now-(624-n)*System.Diagnostics.Stopwatch.Frequency/100);
    }
    var slice=replay.Take(now);
    Check(slice.Length==80000&&slice[0]==125&&slice[79840]==624,"exact five-second rolling window");
    Check(replay.Take(now).Length==0,"no replay across questions");
    replay.Add(new float[160],now);
    Check(replay.Take(now+6*System.Diagnostics.Stopwatch.Frequency).Length==0,"expire even without incoming packets");
    replay.Add(new float[160],now);replay.Clear();
    Check(replay.Take(now).Length==0,"pause clears pre-roll");
    var conflict=new CopyKeys((id,key)=>key!=86,id=>{});
    Check(conflict.Arm()&&!conflict.Listen()&&!conflict.Waiting,"busy paste key fails safely");
    conflict.Dispose();
    var first=new PasteTarget{Window=(IntPtr)1,Focus=(IntPtr)2,ThreadId=3};
    var other=first;other.Focus=(IntPtr)5;
    Check(Paste.CanSend(first,first,77,77,false),"same target and same clipboard");
    Check(!Paste.CanSend(first,other,77,77,false),"different input");
    other=first;other.Window=(IntPtr)6;
    Check(!Paste.CanSend(first,other,77,77,false),"different window");
    Check(!Paste.CanSend(first,first,77,78,false)&&!Paste.CanSend(first,first,0,0,false),"changed or unavailable clipboard");
    Check(!Paste.CanSend(first,first,77,77,true),"other modifiers");
    var pair=Paste.Chord(true);
    Check(pair.Length==2&&pair[0].key==86&&pair[0].flags==0&&pair[1].flags==2,"Ctrl held, one V and no Ctrl release");
    var chord=Paste.Chord(false);
    Check(chord.Length==4&&chord[0].key==17&&chord[1].key==86&&chord[2].key==86&&chord[3].key==17&&chord[3].flags==2,"Ctrl released, one paste chord");
    Check(Marshal.SizeOf(typeof(Paste.Input))==40,"Windows x64 INPUT size");
  }
}
