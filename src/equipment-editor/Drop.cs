using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Ys8Gear
{
    public sealed partial class LiveGear
    {
        // Build 9885278. The two item counters already implement x3 for Infinity.
        // Override only their arithmetic and local branch distances. Never set SF_INFINITY.
        static readonly byte[] LootCount={0x83,0xb8,0xd0,0x71,0x2c,0,0,0x74,4,0x47,0x8d,0x24,0x64};
        static readonly byte[] GatherCount={0x44,0x39,0xb0,0xd0,0x71,0x2c,0,0x0f,0xb6,0xc1,0x74,10,2,0xc9,2,0xc1,0x88,0x87,1,0xf,0,0};
        const int LootSite=0x3d95af,GatherSite=0x3f4d93;
        [DllImport("kernel32.dll")]static extern bool FlushInstructionCache(SafeProcessHandle h,IntPtr address,UIntPtr size);
        int factor=1,plusOne,rareRate;
        sealed class Bonus{
            internal long Slot;
            internal byte Before,After;
        }
        readonly Dictionary<long,Bonus> activeBonus=new Dictionary<long,Bonus>();
        internal bool DropOn{get{return factor!=1 || plusOne!=0 || rareRate!=0 || activeBonus.Count!=0;}}
        static byte[] Counter(bool gather,int value){
            var b=(byte[])(gather?GatherCount:LootCount).Clone();
            if(value>1)b[gather?11:8]=0;
            if(value==2)b[12]=(byte)(gather?0x8a:0x24);
            return b;
        }
        void SetFactor(int value){
            if(value<1 || value>3)throw new IOException("倍率越界。");
            if(factor==value)return;
            var writes=new List<Change>();
            foreach(bool gather in new[]{false,true}){
                long address=module+(gather?GatherSite:LootSite);
                var before=Counter(gather,factor);
                var after=Counter(gather,value);
                if(!before.SequenceEqual(Read(address,before.Length)))throw new IOException("掉落计算与预期不同，已停止切换。");
                foreach(int j in value==1?new[]{gather?11:8,12}:new[]{12,gather?11:8}){
                    if(before[j]!=after[j])writes.Add(new Change{At=address+j,Before=new[]{before[j]},After=new[]{after[j]}});
                }
            }
            var touched=new Stack<Change>();
            try{
                foreach(var w in writes){
                    if(!Read(w.At,1).SequenceEqual(w.Before))throw new IOException("掉落状态变化。");
                    touched.Push(w);Write(w,w.After);
                    if(!FlushInstructionCache(handle,new IntPtr(w.At),new UIntPtr(1)))throw new IOException("掉落倍率未刷新。");
                }
                factor=value;
            }catch(IOException){
                foreach(var w in touched){
                    try{
                        if(Read(w.At,1).SequenceEqual(w.After)){
                            Write(w,w.Before);
                            FlushInstructionCache(handle,new IntPtr(w.At),new UIntPtr(1));
                        }
                    }catch(IOException){}
                }
                throw new IOException("掉落切换失败，请重启游戏还原。");
            }
        }
        void BonusWrite(long at,byte old,byte value){
            if(Read(at,1)[0]!=old)throw new IOException("队伍加成已刷新，请稍后再试。");
            Write(new Change{At=at},new[]{value});
        }
        // Game's derived party cache is rebuilt when gear changes. Do not write the worn items.
        internal void RefreshDrops(){
            if((plusOne==0 && rareRate==0) || !Active)return;
            long m=Bag();
            var wanted=new Dictionary<long,int>();
            foreach(int i in Party()){
                long slots=m+0x1e6e4+0x1dc*i;
                if(Pointer(ActorAt(i)+Equipment)!=slots)continue;
                if(plusOne!=0)wanted[slots+0x147]=plusOne;
                if(rareRate!=0)wanted[slots+0x143]=rareRate;
            }
            foreach(var p in wanted){
                byte seen=Read(p.Key,1)[0];
                Bonus last;
                if(activeBonus.TryGetValue(p.Key,out last) && last.After==seen)continue;
                if(seen>127)throw new IOException("检测到旧版越界加成，请先在装备页改回 100 以内。");
                byte next=(byte)Math.Max((int)seen,p.Value);
                if(next==seen){activeBonus.Remove(p.Key);continue;}
                if(Bag()!=m)throw new IOException("场景已改变。");
                activeBonus[p.Key]=new Bonus{Slot=p.Key,Before=seen,After=next};
                BonusWrite(p.Key,seen,next);
            }
        }
        internal void SetDrops(int multiple,int one,int rare){
            if(multiple<1 || multiple>3 || one<0 || one>100 || rare<0 || rare>100)
                throw new IOException("请核对倍率和概率。");
            IslandRoot();
            StopDrops();
            try{
                SetFactor(multiple);plusOne=one;rareRate=rare;
                RefreshDrops();
            }catch{StopDrops();throw;}
        }
        internal void StopDrops(){
            if(!Alive)return;
            SetFactor(1);plusOne=rareRate=0;
            long m=Pointer(module+0x4f90d0);
            foreach(var b in activeBonus.Values.ToArray()){
                if(m!=0 && Enumerable.Range(0,10).Any(i=>b.Slot==m+0x1e6e4+0x1dc*i+0x147 || b.Slot==m+0x1e6e4+0x1dc*i+0x143)
                    && Read(b.Slot,1)[0]==b.After)BonusWrite(b.Slot,b.After,b.Before);
                activeBonus.Remove(b.Slot);
            }
        }
    }
}
