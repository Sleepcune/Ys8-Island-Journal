using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Ys8Gear {
 public sealed partial class LiveGear {
    // Steam 9885278. The common adventure tool predicate and its eight movement copies.
    internal static readonly int[] ToolRule={0x23fcf0,0x23fd68,0x240914,0x2409a6,0x25b2bd,0x25c000,0x25c078,0x25da03,0x25da78};
    internal static readonly int[] ToolSlot={0x23fd20,0x23fd91,0x240940,0x2409d0,0x25b2f0,0x25c030,0x25c0a1,0x25da30,0x25daa0};
    static readonly byte[] RuleSkip={11,15,11,15,17,11,15,11,15},SlotSkip={28,15,58,15,16,28,15,28,15};
    internal int ToolMode{get;private set;}
    internal bool ToolConflict{get;private set;}
    internal bool ToolsWritable(){return TrialFlag(493)==0;}
    internal bool ToolScene(){
        return Current() && TrialFlag(456)==0 && TrialFlag(492)==0 && TrialFlag(554)==0 && TrialFlag(482)==0 &&
            LeaderIndex>=0 && LeaderIndex<6 && ActorAt(LeaderIndex)==leader;
    }
    internal int[] ToolInfo(){
        long owner=Bag();
        var slots=Read(owner+0x535d8,24);
        var inventory=Read(owner+0x20f34+735*2,22);
        int[] result=new int[12];
        result[0]=TrialFlag(449);
        for(int i=0;i<11;i++){
            int id=i+735;
            bool have=BitConverter.ToInt16(inventory,i*2)>0;
            result[1+i]=!have?0:Enumerable.Range(0,6).Any(j=>BitConverter.ToInt32(slots,j*4)==id)?2:1;
        }
        if(owner!=Bag())throw new IOException("正在切换队伍。");
        return result;
    }
    static byte[] ToolPattern(int k,int mode,bool slot){
        // Owned mode retains the native inventory check. All mode uses 735..745
        // only when the game's tool prohibition flag is clear.
        if(slot)return new byte[]{0x39,0x10,(byte)(mode==1?0xeb:0x74),SlotSkip[k],0x48,0xff,0xc1};
        byte[] test={0x30,0x71,0x2c,0,0,0x74,RuleSkip[k],0x8d,0x82,0x1f,0xfd,0xff,0xff,0x83,0xf8,5};
        if(mode==2){test[0]=0x98;test[5]=0x75;test[9]=0x21;test[15]=10;}
        return test;
    }
    void VerifyTools(int mode){
        for(int i=0;i<9;i++)
            if(!Read(module+ToolRule[i],16).SequenceEqual(ToolPattern(i,mode,false)) ||
               !Read(module+ToolSlot[i],7).SequenceEqual(ToolPattern(i,mode,true)))
                throw new IOException("冒险具规则不匹配。请关闭冲突模组并重启游戏。");
    }
    void ToolChange(Change c,byte[] data){
        Write(c,data);
        if(!FlushInstructionCache(handle,new IntPtr(c.At),new UIntPtr(1)))throw new IOException("冒险具刷新失败。");
    }
    internal void ToggleTools(int mode){
        if(mode<0 || mode>2)throw new IOException("冒险能力设置无效。");
        if(mode==ToolMode)return;
        if(mode!=0 && (!ToolScene() || TrialFlag(493)!=0))throw new IOException("请等待读档与自动保存结束。");
        int before=ToolMode;
        var done=new Stack<Change>();
        try{
            VerifyTools(before);
            foreach(int step in new[]{before,mode}){
                if(step==0)continue;
                bool slot=step==1,reset=step==before;
                int[] order=slot?new[]{2}:reset?new[]{5,15,9,0}:new[]{0,9,15,5};
                for(int i=0;i<9;i++){
                    long start=module+(slot?ToolSlot[i]:ToolRule[i]);
                    var old=ToolPattern(i,reset?step:0,slot);
                    var target=ToolPattern(i,reset?0:step,slot);
                    foreach(int p in order){
                        if(!Read(start,old.Length).SequenceEqual(old))throw new IOException("冒险具状态发生变化。");
                        var c=new Change{At=start+p,Before=new[]{old[p]},After=new[]{target[p]}};
                        done.Push(c);ToolChange(c,c.After);old[p]=target[p];
                    }
                }
            }
            VerifyTools(mode);
            ToolMode=mode;ToolConflict=false;
        }catch{
            while(done.Count!=0){
                var c=done.Pop();
                try{if(Read(c.At,1)[0]==c.After[0])ToolChange(c,c.Before);}catch{}
            }
            try{VerifyTools(before);}catch{ToolConflict=true;throw new IOException("冒险具规则有冲突，已停止自动尝试。请重启游戏。");}
            throw;
        }
    }
 }
}
