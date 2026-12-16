using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Diagnostics;

namespace Ys8Gear {
 public sealed partial class LiveGear {
    long assistedActor;
    int lastEvade=-1,lastGuard=-1;
    long nextEvade,nextGuard;
    float SingleAt(long p){return BitConverter.ToSingle(Read(p,4),0);}
    void Transient(long addr,byte[] data){
        IntPtr n;
        if(!WriteProcessMemory(handle,new IntPtr(addr),data,new IntPtr(data.Length),out n) || n.ToInt64()!=data.Length)
            throw new IOException("动作状态写入失败。");
    }
    internal bool ActionStep(bool dodge,bool block,bool jump){
        if(!(dodge || block || jump) || !Current() || TrialFlag(443)!=0 || TrialFlag(491)!=0 ||
           TrialFlag(493)!=0 || LeaderIndex<0 || LeaderIndex>5 || leader!=ActorAt(LeaderIndex) ||
           !(SingleAt(leader+0x1088)>0))return false;
        if(assistedActor!=leader){lastEvade=lastGuard=-1;assistedActor=leader;nextEvade=nextGuard=0;}
        long now=Stopwatch.GetTimestamp()*1000/Stopwatch.Frequency;
        bool jumped=false;
        if(jump && Read(leader+0x3910,1)[0]==0){
            float speed=SingleAt(leader+0x8d8);
            if(speed>=-1.5f && speed<=.55f && Current()){
                Transient(leader+0x8d8,BitConverter.GetBytes(.59f));jumped=true;
            }
        }
        if(dodge){
            int n=TrialFlag(6978);
            if(lastEvade!=-1 && lastEvade!=n)nextEvade=now+1800;
            lastEvade=n;
            float remain=SingleAt(leader+0x38f8);
            if(now>=nextEvade && remain>=0 && remain<3 && SingleAt(leader+0x3900)<=0){
                var xyz=Read(leader+0x400,12);
                for(int i=0;i<3;i++)if(!(Math.Abs(BitConverter.ToSingle(xyz,4*i))<20000))return jumped;
                if(!Current())return jumped;
                Transient(leader+0x3764,xyz);
                Transient(leader+0x37cc,BitConverter.GetBytes(.50f));
                long top=Pointer(leader+0x280),feet=Pointer(leader+0x790);
                float height=top>65536 && feet>65536?SingleAt(top+0x78)-SingleAt(feet+0x78):1.57f;
                Transient(leader+0x37d0,BitConverter.GetBytes(height>0.5f && height<3f?height:1.57f));
                Transient(leader+0x38f8,BitConverter.GetBytes(4f));
            }
        }else if(block){
            int n=TrialFlag(6977);
            if(lastGuard!=-1 && lastGuard!=n)nextGuard=now+400;
            lastGuard=n;
            float remain=SingleAt(leader+0x38f4);
            if(now>=nextGuard && remain>=0 && remain<3 && SingleAt(leader+0x38fc)<=0 && Current())
                Transient(leader+0x38f4,BitConverter.GetBytes(6f));
        }
        return jumped;
    }
 }
 internal sealed partial class Workshop {
    readonly CheckBox evade=Check("自动完美闪避"),parry=Check("自动格挡"),air=Check("空中再跳");
    readonly TextBlock assistText=T("每按一次追加一跳",12);
    readonly DispatcherTimer assistClock=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(18)};
    bool wasJump,wasEvade,wasBlock;
    void SyncAssist(){
        wasJump=BindingKeys.Held(15);wasEvade=BindingKeys.Held(16);wasBlock=BindingKeys.Held(17);
        if(air.IsChecked==true || evade.IsChecked==true || parry.IsChecked==true || BindingKeys.Code(16)!=0 || BindingKeys.Code(17)!=0)assistClock.Start();
        else assistClock.Stop();
    }
    void InitAssist(){
        evade.Checked+=(s,e)=>{parry.IsChecked=false;SyncAssist();};
        parry.Checked+=(s,e)=>{evade.IsChecked=false;SyncAssist();};
        air.Checked+=(s,e)=>SyncAssist();
        foreach(var c in new[]{air,evade,parry})c.Unchecked+=(s,e)=>SyncAssist();
        Closed+=(s,e)=>assistClock.Stop();
        assistClock.Tick+=(s,e)=>{
            try{
                bool j=BindingKeys.Held(15),a=BindingKeys.Held(16),b=BindingKeys.Held(17);
                bool jump=j && !wasJump,flipA=a && !wasEvade,flipB=b && !wasBlock;
                wasJump=j;wasEvade=a;wasBlock=b;
                if(!Ready || !live.InFront() || Down(18) || Down(91) || Down(92))return;
                if(flipA)evade.IsChecked=evade.IsChecked!=true;
                if(flipB)parry.IsChecked=parry.IsChecked!=true;
                live.ActionStep(evade.IsChecked==true,parry.IsChecked==true,jump && air.IsChecked==true);
            }catch(Exception ex){
                air.IsChecked=evade.IsChecked=parry.IsChecked=false;assistClock.Stop();Say(ex.Message,true);
            }
        };
    }
 }
}
