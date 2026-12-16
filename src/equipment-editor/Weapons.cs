using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Ys8Gear
{
    internal sealed class WeaponSwap
    {
        static readonly string[] types={"EQ_WP_SWORD","EQ_WP_RAPIER","EQ_WP_ANCHOR","EQ_WP_SPEAR","EQ_WP_MACE","EQ_WP_HALBERT"};
        internal static int Owner(Gear g){return g==null || !g.Weapon?-1:Array.IndexOf(types,g.Data[5]);}
        internal Hero Who;
        internal int From,To;
        internal bool WasKnown;
    }
    public sealed partial class LiveGear
    {
        internal bool WeaponChanged(Hero h){
            try{return !Stable(h);}catch(IOException){return true;}
        }
        internal Hero WeaponUser(Gear weapon){
            int index=WeaponSwap.Owner(weapon);
            if(index<0 || !disk.ContainsKey(weapon.Id) || WeaponSwap.Owner(disk[weapon.Id])!=index)
                throw new IOException("无法确认武器类型。");
            if(index==5 && LeaderIndex>=6)throw new IOException("请在普通队伍中为丹娜换装。");
            if(!Party().Contains(index))throw new IOException("对应队友还未入队或不在当前场景。");
            var h=Inspect(index);
            if(WeaponSwap.Owner(disk[h.Weapon])!=index)throw new IOException("该角色当前武器类型不匹配。");
            return h;
        }
        internal WeaponSwap EquipWeapon(Gear weapon,Hero expected,WeaponSwap undo){
            Hero who=WeaponUser(weapon);
            if(!who.Same(expected) || (undo!=null && (!who.Same(undo.Who) || undo.From!=weapon.Id || undo.To!=who.Weapon)))
                throw new IOException("角色或武器已变化，请重新选择。");
            if(weapon.Id==who.Weapon)throw new IOException("已装备这把武器。");
            int id=undo==null?weapon.Id:undo.To;
            long mark=who.Manager+0x22c92+id/4;
            int mask=1<<(2*(id%4));
            byte old=Read(mark,1)[0];
            if(undo!=null && (old&mask)==0)throw new IOException("武器记录已改变，请重新核对。");
            byte next=(byte)(undo!=null && !undo.WasKnown?old&~mask:old|mask);
            var flag=new Change{At=mark,Before=new[]{old},After=new[]{next}};
            var slot=new Change{At=who.Slots+FirstSlot,Before=BitConverter.GetBytes((short)who.Weapon),After=BitConverter.GetBytes((short)weapon.Id)};
            var changed=who.Copy();
            changed.Weapon=weapon.Id;
            bool touchedFlag=false,touchedSlot=false;
            try{
                if(!Stable(who) || Read(mark,1)[0]!=old)throw new IOException("队伍状态已改变。");
                if(next!=old){
                    touchedFlag=true;
                    Write(flag,flag.After);
                }
                if(!Stable(who) || !Read(slot.At,2).SequenceEqual(slot.Before))throw new IOException("换装已中止。");
                touchedSlot=true;
                Write(slot,slot.After);
                if(who.Actor==leader)Worn[0]=weapon.Id;
                if(!Stable(changed) || (Read(mark,1)[0]&mask)!=(next&mask))
                    throw new IOException("游戏刷新了武器，请核对。");
                return new WeaponSwap{Who=changed,From=who.Weapon,To=weapon.Id,WasKnown=(old&mask)!=0};
            }catch(IOException failure){
                try{
                    if(touchedSlot){
                        if(who.Actor==leader)Worn[0]=ReadSlots(who.Slots)[0];
                        if(Stable(changed)){
                            Write(slot,slot.Before);
                            if(who.Actor==leader)Worn[0]=who.Weapon;
                        }
                    }
                    if(!Stable(who))throw new IOException();
                    if(touchedFlag){
                        byte now=Read(mark,1)[0];
                        if(now==next)Write(flag,flag.Before);
                        else if(now!=old)throw new IOException();
                    }
                }catch(IOException){
                    Clear();
                    throw new IOException("场景已切换，无法确认还原，请核对武器。",failure);
                }
                throw;
            }
        }
    }

    public partial class Editor
    {
        readonly Button copyBuild=ActionButton("复制配置",false), pasteBuild=ActionButton("套用配置",false);
        string[] copied;
        void Transfer(bool paste){
            if(selected==null || !selected.Weapon)return;
            try{
                if(!paste){
                    int a,d;
                    if(!int.TryParse(str.Text,out a) || !int.TryParse(def.Text,out d))
                        throw new InvalidDataException("请先填写攻击和防御。");
                    var keys=types.Select(c=>(string)c.SelectedValue).ToArray();
                    var levels=values.Select(c=>(int)c.SelectedValue).ToArray();
                    copied=selected.Edit(a,d,keys,levels);
                    pasteBuild.IsEnabled=true;
                    pasteBuild.ToolTip="来自 "+selected.Label;
                    status.Text="已复制攻防和特殊效果，选择另一把武器后点「套用配置」。";
                    return;
                }
                if(copied==null)return;
                var effects=Enumerable.Range(0,6).Select(i=>copied[16+2*i]).ToArray();
                var power=Enumerable.Range(0,6).Select(i=>int.Parse(copied[17+2*i])).ToArray();
                for(int i=0;i<6;i++){
                    if(effects[i]=="ZOKU_SCRAPENABLE"){effects[i]="0";power[i]=0;}
                    if(power[i]<0 && !Enumerable.Range(0,6).Any(j=>selected.Original[16+j*2]==effects[i] && selected.Original[17+j*2]=="-1"))
                        throw new InvalidDataException("此效果的特殊数值不能复制到目标武器。");
                }
                var fields=selected.Edit(int.Parse(copied[28]),int.Parse(copied[29]),effects,power);
                drafts[selected.Id]=String.Join("\t",fields);
                SelectItem(selected);
                status.Text="已套用至草稿，请核对后点「"+save.Content+"」。";
            }catch(Exception ex){status.Text=ex.Message;}
        }
        readonly Button equip=ActionButton("生成并装备",true),back=ActionButton("撤销换装",false);
        readonly TextBlock ownerLine=Text("",14);
        readonly DockPanel weaponBar=new DockPanel();
        WeaponSwap lastSwap;
        Hero candidate;
        void BuildWeapons(){
            weaponBar.Margin=new Thickness(0,0,0,14);
            DockPanel.SetDock(back,Dock.Right);
            weaponBar.Children.Add(back);
            equip.Margin=new Thickness(0,0,8,0);
            DockPanel.SetDock(equip,Dock.Right);
            weaponBar.Children.Add(equip);
            weaponBar.Children.Add(ownerLine);
            form.Children.Add(weaponBar);
            equip.Click+=(o,e)=>Swap(false);
            back.Click+=(o,e)=>Swap(true);
        }
        void WeaponStatus(){
            candidate=null;
            weaponBar.Visibility=selected!=null && selected.Weapon?Visibility.Visible:Visibility.Collapsed;
            equip.IsEnabled=false;
            back.IsEnabled=connected && lastSwap!=null;
            if(selected==null || !selected.Weapon)return;
            equip.Content="生成并装备";
            ownerLine.Text=Character(selected)+"   ·   读档后可换装";
            if(!connected)return;
            try{
                candidate=live.WeaponUser(selected);
                var current=Items.First(g=>g.Id==candidate.Weapon);
                bool worn=selected.Id==candidate.Weapon;
                ownerLine.Text=Character(selected)+"   ·   "+(worn?"已装备":("当前 "+current.Name+(current.Data[4]=="0"?"":" +"+current.Data[4])));
                equip.IsEnabled=!worn;
                if(worn)equip.Content="已装备";
                if(lastSwap!=null)back.ToolTip="恢复 "+Items.First(g=>g.Id==lastSwap.From).Label;
            }catch(IOException ex){
                ownerLine.Text=Character(selected)+"   ·   "+ex.Message;
            }
        }
        void Swap(bool undo){
            if(!connected || (undo?lastSwap==null:candidate==null))return;
            timer.Stop();
            try{
                var item=undo?Items.First(g=>g.Id==lastSwap.From):selected;
                var actor=undo?lastSwap.Who:candidate;
                if(!undo && drafts.ContainsKey(item.Id)){
                    status.Text="请先点「实时应用」保存这把武器的属性，再换装。";
                    return;
                }
                var old=Items.First(g=>g.Id==actor.Weapon);
                string prompt=Character(item)+"    "+old.Label+"  →  "+item.Label+
                    "\n\n直接替换武器栏，不保留背包副本。建议先手动另存。";
                if(!undo && MessageBox.Show(Window.GetWindow(this),prompt,"生成并装备",MessageBoxButton.OKCancel,MessageBoxImage.Question)!=MessageBoxResult.OK)return;
                var change=live.EquipWeapon(item,actor,undo?lastSwap:null);
                lastSwap=undo?null:change;
                focusedSlot=-1;
                loading=true;
                search.Clear();
                filter.SelectedIndex=0;
                loading=false;
                UpdateLoadout(true,item.Id,null);
                status.Text=Character(item)+" 已装备 "+item.Label+"。重新打开游戏菜单查看。";
            }catch(Exception ex){
                RefreshGame(true);
                status.Text=ex.Message;
            }finally{timer.Start();}
        }
    }
}
