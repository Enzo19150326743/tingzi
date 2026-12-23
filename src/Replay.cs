using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace Ting {
 // Used only on the audio thread. Expire by time too, since a silent endpoint
 // may stop producing packets entirely. Consume once, never across a stop.
 internal sealed class Replay {
   const int Limit=16000*5;
   struct Packet {public float[] Data;public long End;}
   readonly Queue<Packet> packets=new Queue<Packet>();
   int count;
   public void Trim(long now){
     while(packets.Count>0 && now-packets.Peek().End>=5*Stopwatch.Frequency)
       count-=packets.Dequeue().Data.Length;
   }
   public void Add(float[] data,long now){
     Trim(now);
     packets.Enqueue(new Packet{Data=data,End=now});count+=data.Length;
     while(count-packets.Peek().Data.Length>=Limit)count-=packets.Dequeue().Data.Length;
   }
   public float[] Take(long now){
     Trim(now);
     var buffer=new float[Math.Min(count,Limit)];
     int dest=0;
     while(packets.Count>0){
       Packet packet=packets.Dequeue();
       int use=Math.Min(packet.Data.Length,Math.Max(0,Limit-(int)((now-packet.End)*16000/Stopwatch.Frequency)));
       use=Math.Min(use,buffer.Length-dest);
       int skip=Math.Max(0,count-Limit);
       use=Math.Min(use,packet.Data.Length-skip);
       Array.Copy(packet.Data,packet.Data.Length-use,buffer,dest,use);
       dest+=use;count-=packet.Data.Length;
     }
     if(dest!=buffer.Length)Array.Resize(ref buffer,dest);
     return buffer;
   }
   public void Clear(){packets.Clear();count=0;}
 }
}
