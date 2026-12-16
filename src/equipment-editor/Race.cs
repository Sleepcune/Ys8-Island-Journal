using System;
using System.IO;
using System.Text;
using System.Diagnostics;
using System.Runtime.InteropServices;
namespace Ys8Gear {
    internal sealed class RaceMenu {
        internal long World,Menu,Rows,Panel,Rule;internal int Code;
        internal int Mode,Rank,Dialog,Index,IndexId,Available,Count;
    }
    public sealed partial class LiveGear {
        internal bool FocusRace(){
            if(InFront())return true;
            using(var p=Process.GetProcessById(GetProcessId(handle))){
                if(!Alive || p.MainWindowHandle==IntPtr.Zero)return false;
                ReturnFocus(p.MainWindowHandle);return InFront();
            }
        }
        void RaceWrite(long address,int before,int value){
            if(!InFront() || Num(address)!=before)throw new IOException("游戏已切换，请重试。");
            if(value!=before)Write(new Change{At=address},BitConverter.GetBytes(value));
        }
        internal bool LaunchRace(){
            long app=Pointer(module+0x4f8e70),w=Pointer(app+0x172178),m=Pointer(module+0x4f90d0);
            if(w==0 || Num(w+0x251bf0)!=7 || (m!=0 && Pointer(m+0x1e00)!=0))return false;
            long t=Pointer(w+0x2f2050);
            if(t==0 || Pointer(t)!=w || Num(t+0x4f8)!=0 || Num(t+0x508)!=0 || Num(w+0x2c705c)!=0 ||
               Num(t+8)<0 || Num(t+8)>6 || Num(t+0x510)!=0)return false;
            if(!FocusRace())throw new IOException("请切回游戏标题菜单。");
            if(Num(w+0x251bf0)!=7 || Pointer(w+0x2f2050)!=t || Pointer(t)!=w)return false;
            int old=Num(t+8);
            try{
                RaceWrite(t+8,old,5);RaceWrite(t+0x510,0,5);
                if(Pointer(t)!=w || Num(t+0x508)!=0)throw new IOException("标题菜单正在变化。");
                RaceWrite(w+0x251bf0,7,8);
            }catch(IOException){
                if(Num(w+0x251bf0)==7 && Pointer(t)==w && InFront()){
                    if(Num(t+0x510)==5)RaceWrite(t+0x510,5,0);
                    if(Num(t+8)==5)RaceWrite(t+8,5,old);
                }
                throw;
            }
            return true;
        }
        internal RaceMenu MenuFor(int id){
            if(id<2 || id>42 || id==35)return null;
            long w=Pointer(module+EngineRva),m=Pointer(module+0x4f90d0);
            if(w==0 || m==0 || Pointer(m+0x1e00)!=w || Num(w+0x251bf0)!=32 || Num(m+0x1e08)!=12 ||
                Num(w+0x2c6a10+492*4)!=1 || Num(w+0x2c6a10+456*4)!=0 || Num(w+0x2c6a10+493*4)!=0)return null;
            long p=Pointer(m+0x1e10);
            if(p==0 || Pointer(p)!=w || Pointer(p+8)!=w+0x2f0878 || Num(p+0x14)!=6971 || Num(p+0x18)!=6974 ||
                Num(p+0x1c)!=6972 || Num(p+0x20)!=6969)return null;
            int mode=Num(p+0x28),rank=Num(p+0x24),tab=mode==3?1:0;
            if(mode<0 || mode>3 || rank<0 || rank>4 || Num(p+0xb8)!=tab)return null;
            var r=new RaceMenu{World=w,Menu=p,Mode=mode,Rank=rank,Dialog=Num(p+0xbc),Available=-1};
            if((id>=36)!=(mode==3))return r;
            long panel=Pointer(w+0x20)+0x1239f8+tab*0xf8;
            int count=Num(panel+0x28);
            if(Num(panel)!=tab || count!=(tab==0?34:8) || Num(panel+0x2c)!=count || Pointer(panel+0x20)!=0)return null;
            r.Panel=panel;r.Count=count;r.Rows=Pointer(panel+0x18);r.Index=Num(panel+0xb0);
            if(r.Index<0 || r.Index>=count || r.Rows==0)return null;
            r.IndexId=Num(r.Rows+r.Index*16);
            long table=w+0x2f0878;
            int k=Num(Pointer(table+0x38)+id*4);
            if(k<0 || k>=41)return null;
            int code=Num(Pointer(table+0x10)+128*k+16);
            if(code<0x100001 || code>0x1000fd)return null;
            r.Rule=Pointer(table+0x10)+128*k+16;r.Code=code;
            r.Available=Read(m+code-0xdd46e,1)[0]>0?1:0;
            if(Pointer(m+0x1e10)!=p || Pointer(p)!=w)return null;
            return r;
        }
        long ruleWorld,ruleAt,ruleBase;
        int originalRule,borrowedRule;
        internal bool Previewing{get{return ruleAt!=0;}}
        internal void RestoreRule(){
            if(ruleAt==0)return;
            if(Alive && Pointer(module+EngineRva)==ruleWorld && Pointer(ruleWorld+0x2f0888)==ruleBase && Num(ruleAt)==borrowedRule)
                Write(new Change{At=ruleAt},BitConverter.GetBytes(originalRule));
            ruleAt=0;
        }
        void Preview(RaceMenu r,int id){
            long data=Pointer(r.World+0x2f0888);
            if(r.Rule<data+16 || r.Rule>=data+128*41 || (r.Rule-data-16)%128!=0 || r.Available!=0 || r.Dialog!=0)
                throw new IOException("竞速数据变化，已取消。");
            long manager=Pointer(module+0x4f90d0);
            if(manager==0 || Pointer(manager+0x1e00)!=r.World)throw new IOException("请等待列表稳定。");
            int borrowed=0;
            for(int i=2;i<=42;i++){
                if(i==35 || i==id)continue;
                int k=Num(Pointer(r.World+0x2f08b0)+i*4);
                if(k<0 || k>=41)continue;
                int code=Num(data+128*k+16);
                if(code>=0x100001 && code<=0x1000fd && Read(manager+code-0xdd46e,1)[0]>0){borrowed=code;break;}
            }
            if(borrowed==0 || Pointer(manager+0x1e10)!=r.Menu || Num(r.Menu+0xbc)!=0)
                throw new IOException("需先在游戏中开放至少一场计时战。");
            ruleWorld=r.World;ruleBase=data;ruleAt=r.Rule;originalRule=r.Code;borrowedRule=borrowed;
            try{RaceWrite(ruleAt,originalRule,borrowedRule);}
            catch{RestoreRule();throw;}
        }
        internal long SelectRace(int id,bool solo,bool preview=false){
            RestoreRule();
            var r=MenuFor(id);
            if(r==null || r.Dialog!=0)throw new IOException("请先停在时间竞速的首领列表。");
            if(r.Available<0)throw new IOException(id>=36?"请在游戏中用 Tab 切换到丹娜模式。":"请用 Tab 切回现代队伍。");
            if(solo && r.Mode!=2 && r.Mode!=3)throw new IOException("请先用 Tab 切换到单人模式。");
            if(r.Available==0 && !preview)throw new IOException("首领未开放，可勾选「临时练习未开放首领」。");
            int index=id-(r.Mode==3?36:2);
            if(index<0 || index>=r.Count || Num(r.Rows+16*index)!=id || Pointer(r.Rows+16*index+8)!=r.Menu ||
                Pointer(r.Panel+0x18)!=r.Rows || Num(r.Menu+0xbc)!=0)throw new IOException("列表顺序已变化，已取消。");
            if(r.Available==0)Preview(r,id);
            try{RaceWrite(r.Panel+0xb0,r.Index,index);}
            catch{RestoreRule();throw;}
            return r.Menu;
        }
        internal string LatestRaceEvent(){
            long w=Pointer(module+EngineRva);
            if(w==0 || Num(w+0x2c6a10+492*4)!=1)return "";
            int head=Num(w+0x2ebba8);
            if(head<0 || head>80)return "";
            var bytes=Read(w+0x2eb1a8+((head+79)%80)*32,32);
            return Encoding.ASCII.GetString(bytes).TrimEnd('\0').ToLowerInvariant();
        }
        internal bool AtRace(){long w=Pointer(module+EngineRva);return w!=0 && Num(w+0x2c6a10+492*4)==1 && Num(w+0x2c6a10+456*4)==1;}
        internal static bool VictoryEvent(string tag){
            int p=tag.IndexOf(':');
            if(p<3 || !tag.StartsWith("mp",StringComparison.OrdinalIgnoreCase))return false;
            switch(tag.Substring(p+1).ToLowerInvariant()){
                case "battleend_check":case "ev_bossdead":case "ev_boss_dead":case "ev_boss_dead2":
                case "ev_boss_dead_1":case "ev_boss_dead_2":case "ev_m06s241":case "ev_m06s244_ed":
                case "ev_boss_b009dead":case "ev_boss_b010dead":case "qs_611_complete":return true;
                default:return false;
            }
        }
    }
    internal sealed partial class TrialWindow {
        readonly System.Windows.Controls.Button launch=Editor.ActionButton("进入游戏挑战",true);
        int step,armedId;
        long menu;
        DateTime deadline,ready;
        bool heldKey,linked,inBattle,endEvent;
        LiveGear driver;
        void StopDrive(){
            if(heldKey)Workshop.Emit(13,false);
            heldKey=false;step=0;
            if(driver!=null && driver.Previewing)try{driver.RestoreRule();}
            catch(Exception){notice="临时设置未能确认恢复，请重启游戏。";}
        }
        void QueueRace(){
            StopDrive();inBattle=endEvent=false;step=1;menu=0;
            armedId=Run.Ids[Run.Index];deadline=DateTime.UtcNow.AddSeconds(75);ready=DateTime.UtcNow.AddMilliseconds(450);
        }
        void Launch(){
            try{
                var target=game();
                if(target==null || !target.Alive)throw new IOException("请先打开游戏并停在标题菜单。");
                if(Run.Active && (!linked || inBattle))return;
                int id=Run.Ids[Run.Active?Run.Index:0];
                var selected=target.MenuFor(id);
                if(selected!=null && selected.Dialog!=0)throw new IOException("请先关闭游戏确认框。");
                if(selected!=null && selected.Available==0 && preview.IsChecked!=true)throw new IOException("请勾选「临时练习未开放首领」。");
                if(selected!=null && selected.Available<0)throw new IOException("请在游戏里用 Tab 切换现代或丹娜队伍。");
                if(selected!=null && solo.IsChecked==true && selected.Mode!=2 && selected.Mode!=3)throw new IOException("请先切换单人模式。");
                if(selected==null && !target.LaunchRace())throw new IOException("请先返回标题主菜单或时间竞速列表。");
                if(!target.FocusRace())throw new IOException("请切回游戏重试。");
                if(!Run.Active){auto.IsChecked=true;Begin();}
                linked=true;connection=driver=target;QueueRace();notice="等待时间竞速列表，首次请自行看完说明。";Refresh();
            }catch(Exception ex){hint.Text=ex.Message;}
        }
        void Drive(LiveGear live){
            if(heldKey){Workshop.Emit(13,false);heldKey=false;return;}
            if(step==0 || DateTime.UtcNow<ready)return;
            if(live!=driver || live==null || !live.Alive || DateTime.UtcNow>deadline ||
               !Run.Active || Run.Ids[Run.Index]!=armedId)throw new IOException("已暂停选关，请重新点进入。");
            if(!live.InFront()){
                if(step>=2)throw new IOException("游戏失去焦点，已暂停选关。");
                return;
            }
            if(step==4){
                if(live.AtRace()){step=0;notice="";Refresh();return;}
                if(DateTime.UtcNow>ready.AddSeconds(6))throw new IOException("请在游戏核对确认框。");
                return;
            }
            var r=live.MenuFor(armedId);
            if(step==1){
                if(r==null)return;
                menu=live.SelectRace(armedId,solo.IsChecked==true,preview.IsChecked==true);step=2;ready=DateTime.UtcNow.AddMilliseconds(250);return;
            }
            if(r==null || r.Menu!=menu || r.IndexId!=armedId || r.Available!=1 || r.Dialog!=step-2 ||
               (solo.IsChecked==true && r.Mode!=2 && r.Mode!=3) || !live.InFront() || Workshop.Down(13) || Workshop.Down(17) || Workshop.Down(18) || Workshop.Down(16) || Workshop.Down(91) || Workshop.Down(92))
                throw new IOException("选项有变化，请在游戏中确认。");
            if(step==3 && live.Previewing){
                live.RestoreRule();
                var restored=live.MenuFor(armedId);
                if(restored==null || restored.Dialog!=1 || restored.Available!=0 || restored.Menu!=menu ||
                   restored.IndexId!=armedId || !live.InFront())throw new IOException("已暂停练习，请检查确认框。");
            }
            Workshop.Emit(13,true);heldKey=true;step++;ready=DateTime.UtcNow.AddMilliseconds(490);
        }
        void FollowResult(LiveGear live){
            if(!Run.Active)return;
            if(!linked && last!=null && last.TitleMode && live.LatestRaceEvent()=="system:gameover"){Lose("队伍战败");return;}
            if(!linked || !inBattle || live!=driver)return;
            string tag=live.LatestRaceEvent();
            if(tag=="system:gameover"){Lose("队伍战败");return;}
            if(LiveGear.VictoryEvent(tag))endEvent=true;
            if(tag!="system:timeatkmenu" || live.MenuFor(Run.Ids[Run.Index])==null)return;
            inBattle=false;
            if(!endEvent){
                StopDrive();notice="未确认击破，请按 "+BindingKeys.Name(10)+" 记胜或手动记败。";Refresh();return;
            }
            carry=last;last=null;automatic++;Run.Pass();next=DateTime.UtcNow.AddSeconds(1);
            if(Run.Active){
                if(Run.Index%5==0 && pauseFive.IsChecked==true){notice="已到休息点，点击继续进入下一场。";StopDrive();}
                else {QueueRace();notice="已击破，准备进入下一场。";}
            }
            Changed();
        }
    }
}
