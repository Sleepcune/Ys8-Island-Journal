using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;

namespace Ys8Gear {
    // A short-lived request tied to one gameplay session, map menu and village shortcut.
    // This doesn't create a checkpoint or enable travel. The normal map script makes
    // the decision and we require its own localized travel prompt before continuing.
    internal sealed class VillageRoute {
        internal long Owner,Dialog;
        internal readonly Aim Via=new Aim();
        internal string Question,Yes,No;
        internal bool Requested;
        internal IntPtr Window;
        internal DateTime After;
        internal enum Phase { Focus,Map,Prompt,Submitted }
        internal Phase Step;
    }

    public sealed partial class LiveGear {
        const int OpenMapRequest=0x181610,GameDialog=0x1dd58,TravelInfo=0x19a410;
        const int MapMode=0x1e08,MapWindow=0x1e10;
        const int TravelInput=0x4f9c7c,DialogInput=0x4f9c70;
        [DllImport("user32.dll")]static extern bool IsIconic(IntPtr window);
        [DllImport("user32.dll")]static extern bool ShowWindowAsync(IntPtr window,int command);
        internal IntPtr FocusAdventure(){
            IntPtr window;
            using(var game=Process.GetProcessById(GetProcessId(handle)))window=game.MainWindowHandle;
            int id;
            GetWindowThreadProcessId(window,out id);
            if(window==IntPtr.Zero || !Alive || id!=GetProcessId(handle))throw new IOException("游戏窗口不可用。");
            if(IsIconic(window))ShowWindowAsync(window,9);
            if(FrontClient()!=window)ReturnFocus(window);
            return window;
        }
        internal static int VillageMarker(byte[] markers){
            for(int n=0;n+36<=markers.Length;n+=36){
                if(BitConverter.ToUInt16(markers,n)!=13)continue;
                int id=BitConverter.ToInt32(markers,n+32);
                if(id==0 || id==1)return n;
            }
            return -1;
        }
        internal static bool Disabled(byte[] disabled,int id){
            foreach(byte n in disabled){
                if(n==255)return false;
                if(n==id)return true;
            }
            return false;
        }
        void RequireAdventure(long m){
            if(m!=TravelRoot() || Num(engine+0x251bf0)!=32 || Pointer(m+TravelInfo)!=0 ||
               Num(engine+0x2c7068)!=0 || Read(m+0x19a979,1)[0]!=0)
                throw new IOException("请回到可以自由行动的场景。");
            // SF_CANTSAVE and SF_WARP_DISABLED are also checked by the game's shortcut.
            if(Num(engine+0x2c7080)!=0 || Num(engine+0x2c7274)!=0 || Num(engine+0x2c726c)<0)
                throw new IOException("当前剧情或区域禁止快速移动。");
            if(Num(engine+0x2c71cc)!=0)
                throw new IOException("自动跨图仅适用于现代的普通探索地图。");
            if(Pointer(m+MapWindow)!=0 && Num(m+MapMode)!=1)
                throw new IOException("请先退出其他菜单。");
        }
        internal VillageRoute NewVillageRoute(){
            long m=TravelRoot();
            RequireAdventure(m);
            if(Pointer(m+GameDialog)!=0)throw new IOException("请先关闭游戏确认框。");
            int mission;
            var markers=TravelMarkers(out mission);
            int n=VillageMarker(markers);
            if(n<0)throw new IOException("存档尚未开放返回据点。可关闭「自动跨图」再试手动方式。");
            var trip=new VillageRoute{Owner=m};
            trip.Via.Crystal=BitConverter.ToInt32(markers,n+32);
            trip.Via.Page=BitConverter.ToInt32(markers,n+12);
            trip.Via.Scene=BitConverter.ToInt32(markers,n+28);
            if(trip.Via.Page!=243 || trip.Via.Scene!=12)throw new IOException("无法核对漂流村的据点。");
            return trip;
        }

        // Request the normal map menu through the game's own one-shot command.
        // Do not send M, since it is rebindable and might toggle an already-open map.
        internal void RequestGameMap(VillageRoute trip){
            RequireWrite();
            long m=trip.Owner;
            RequireAdventure(m);
            if(Pointer(m+GameDialog)!=0)throw new IOException("游戏正在等待其他确认。");
            if(Pointer(m+MapWindow)!=0)return;
            if(Read(m+0x1815fc,28).Any(v=>v!=0))throw new IOException("游戏正在处理其他菜单操作。");
            IntPtr written;
            trip.Requested=true;
            if(!StoreMemory(new IntPtr(m+OpenMapRequest),BitConverter.GetBytes(1),new IntPtr(4),out written) || written.ToInt64()!=4)
                throw new IOException("无法打开游戏地图。");
        }
        internal void CancelGameMap(VillageRoute trip){
            if(!trip.Requested || !Alive)return;
            if(Pointer(module+0x4f90d0)==trip.Owner && Num(trip.Owner+OpenMapRequest)==1){
                var change=Part(trip.Owner+OpenMapRequest,BitConverter.GetBytes(0));
                if(BitConverter.ToInt32(change.Before,0)==1)Write(change,change.After);
            }
            trip.Requested=false;
        }
        string PromptLabel(long at,int bytes){
            var raw=Read(at,bytes);
            int end=Array.IndexOf(raw,(byte)0);
            if(end<=0)throw new IOException("无法核对游戏内传送提示。");
            return new UTF8Encoding(false,true).GetString(raw,0,end);
        }
        internal bool ReadyForVillage(VillageRoute trip){
            long m=trip.Owner;
            RequireAdventure(m);
            if(Pointer(m+GameDialog)!=0)throw new IOException("已打开其他确认框。");
            long menu=Pointer(m+MapWindow);
            if(menu==0)return false;
            // The game allocates its window before finishing the map fade-in.
            if(Num(m+MapMode)!=1)throw new IOException("请先退出其他菜单。");
            if(Num(menu+0x14)!=0 || (uint)Num(menu+0x10)>1)return false;
            if(Num(m+OpenMapRequest)!=0 || Num(module+TravelInput)!=0)return false;
            trip.Requested=false;
            int cp=trip.Via.Crystal;
            if(Disabled(Read(m+0x19afa8,128),cp))throw new IOException("游戏暂时禁止返回据点，已停止跨图。");
            long table,strings;
            byte[] data;
            int row=WarpRow(trip.Via,out table,out strings,out data);
            if(Num(module+WarpData-8)!=90 || Pointer(module+WarpData)!=table)
                throw new IOException("无法核对游戏水晶数据。");
            int name=BitConverter.ToInt32(data,row+40);
            if(name<0 || name>0x1450)throw new IOException("据点名无效。");
            string format=PromptLabel(Pointer(module+(Num(engine+0x2c726c)==0?0x4efed0:0x4f09d0)),128);
            if(!format.Contains("%s"))throw new IOException("当前语言无法识别传送提示。");
            trip.Question=format.Replace("%s",PromptLabel(strings+name,96));
            trip.Yes=PromptLabel(Pointer(module+0x4efeb8),64);
            trip.No=PromptLabel(Pointer(module+0x4efec0),64);
            if(Pointer(m+MapWindow)!=menu || Pointer(m+GameDialog)!=0)return false;
            trip.Via.Menu=menu;
            return true;
        }
        internal bool Confirmable(VillageRoute trip){
            long m=trip.Owner;
            RequireAdventure(m);
            if(Pointer(m+MapWindow)!=trip.Via.Menu || trip.Via.Menu==0 || Num(m+MapMode)!=1)
                throw new IOException("地图已经关闭，已停止跨图。");
            long box=Pointer(m+GameDialog);
            if(box==0 && trip.Dialog==0)return false;
            if(trip.Dialog!=0 && box!=trip.Dialog)throw new IOException("游戏确认框已关闭或切换。");
            trip.Dialog=box;
            var v=Read(box+0x180,40);
            Func<int,int> at=i=>BitConverter.ToInt32(v,i*4);
            if(at(5)==0)return false; // Opening animation.
            if(at(5)!=1 || at(0)!=-1 || at(1)!=-1 || at(2)!=1 || at(3)!=0 || at(8)!=0)
                throw new IOException("确认选项已改变，已停止跨图。");
            if(at(9)!=1 || Num(module+DialogInput)!=0)return false;
            if(Num(module+TravelInput)!=1 || Disabled(Read(m+0x19afa8,128),trip.Via.Crystal) ||
               PromptLabel(box,256)!=trip.Question || PromptLabel(box+256,64)!=trip.Yes || PromptLabel(box+320,64)!=trip.No ||
               Pointer(m+GameDialog)!=box)
                throw new IOException("这不是本次的据点传送提示，未执行确认。");
            return true;
        }
        internal bool PromptDismissed(VillageRoute trip){
            return MenuOpen && Pointer(trip.Owner+GameDialog)!=trip.Dialog &&
                   Pointer(trip.Owner+TravelInfo)==0 && Num(engine+0x2c7068)==0;
        }
        internal void ArmVillage(Spot target,VillageRoute trip){
            PrepareTravel(target,trip.Via,()=>Confirmable(trip));
        }
    }

    internal sealed partial class Workshop {
        readonly CheckBox autoTravel=Check("自动跨图");
        internal bool DirectMode { get{return autoTravel.IsChecked==true;} }
        VillageRoute automatic;
        bool Confirming {get{return automatic!=null && automatic.Step==VillageRoute.Phase.Submitted && !landCheck;}}
        string CrossTip {get{return DirectMode?"自动回到游戏并前往落点，无需手动选择水晶。":"对准可移动的蓝色水晶，按 "+BindingKeys.Name(14)+" 后确认。";}}
        string TravelModeFile {get{return Path.Combine(Preferences,"map-travel.txt");}}
        void SetupDirect(){
            autoTravel.FontSize=13;
            autoTravel.ToolTip="自动打开游戏地图、返回据点并确认到达所选位置。关闭后使用手动水晶。";
            string file=TravelModeFile;
            autoTravel.IsChecked=true;
            try{if(File.Exists(file) && File.ReadAllText(file).Trim()=="manual")autoTravel.IsChecked=false;}
            catch(IOException){}catch(UnauthorizedAccessException){}
            RoutedEventHandler refresh=(s,e)=>{
                if(IsLoaded){TripActions();if(desk!=null)desk.RefreshTrip();}
            };
            autoTravel.Checked+=refresh;autoTravel.Unchecked+=refresh;
        }
        CheckBox TravelSwitch(){
            var c=Check("自动跨图");c.FontSize=13;c.ToolTip=autoTravel.ToolTip;
            c.SetBinding(CheckBox.IsCheckedProperty,new System.Windows.Data.Binding("IsChecked"){
                Source=autoTravel,Mode=System.Windows.Data.BindingMode.TwoWay});
            c.SetBinding(IsEnabledProperty,new System.Windows.Data.Binding("IsEnabled"){Source=autoTravel});
            c.Click+=(s,e)=>{
                try{
                    Directory.CreateDirectory(Preferences);
                    File.WriteAllText(TravelModeFile,DirectMode?"auto":"manual");
                    Say(DirectMode?"自动跨图已开启。":"已切换为手动水晶确认。");
                }catch(IOException){Say("本次已切换，未能保存偏好。",true);}
                catch(UnauthorizedAccessException){Say("本次已切换，无法写入偏好目录。",true);}
            };
            return c;
        }
        static bool DirectConflict(){
            return BindingKeys.Assigned(0x46);
        }
        // Never type into a different program. Release even if the user switches away
        // between key-down and key-up, or the window closes during a transition.
        sealed class MenuTap {
            int key;
            internal void Press(int code){
                if(code!=0x46 && code!=0x0d)throw new InvalidOperationException();
                if(System.Threading.Interlocked.CompareExchange(ref key,code,0)!=0)
                    throw new IOException("请等上一步操作结束。");
                Emit(code,true);
                try{System.Threading.Tasks.Task.Delay(78).ContinueWith(t=>Release());}
                catch{Release();throw;}
            }
            internal void Release(){
                int code=System.Threading.Interlocked.Exchange(ref key,0);
                if(code!=0)Emit(code,false);
            }
        }
        MenuTap tap;
        void ReleaseTap(){
            if(tap!=null){tap.Release();tap=null;}
        }
        void CheckedTap(VillageRoute trip,int code){
            if(Down(0x1b) || Down(0x20) || Down(13) || Down(0x46) || Down(1) || Down(2) ||
               Down(16) || Down(17) || Down(18) || Down(91) || Down(92))
                throw new IOException("检测到其他操作，已停止自动跨图。");
            if(client.FrontClient()!=trip.Window || trip.Window==IntPtr.Zero)
                throw new IOException("游戏不在前台，已停止自动跨图。");
            tap=new MenuTap();
            tap.Press(code);
        }
        VillageRoute StartDirect(){
            if(DirectConflict())throw new IOException("F 已绑定修改器快捷键。请改键或关闭「自动跨图」。");
            var trip=live.NewVillageRoute();
            trip.Window=live.FocusAdventure();
            return trip;
        }
        void DirectStep(VillageRoute trip,VillageRoute.Phase phase,DateTime now,int delay){
            trip.Step=phase;
            trip.After=now.AddMilliseconds(delay);
            expires=now.AddSeconds(phase==VillageRoute.Phase.Submitted?8:4);
            lastCountdown=-1;
            ShowRoute(now);
        }
        void DirectStatus(VillageRoute trip){
            string step=landCheck?"正在定位角色":trip.Step==VillageRoute.Phase.Focus?"正在切回游戏":
                trip.Step==VillageRoute.Phase.Map?"正在打开游戏地图":
                trip.Step==VillageRoute.Phase.Prompt?"正在核对据点":"正在切换场景";
            RouteStatus(Destination(pending)+"   ·   "+step+"\n自动跨图期间请勿操作游戏。");
        }
        void EndDirect(){
            var trip=automatic;
            if(trip==null)return;
            ReleaseTap();
            if(client!=null)client.CancelGameMap(trip);
            automatic=null;
        }
        void AdvanceDirect(DateTime now){
            var trip=automatic;
            if(trip.Step!=VillageRoute.Phase.Submitted && trip.Step!=VillageRoute.Phase.Focus && client.FrontClient()!=trip.Window)
                throw new IOException("焦点已经离开游戏，自动跨图已停止。");
            if(now<trip.After)return;
            if(trip.Step==VillageRoute.Phase.Submitted){
                if(!client.MenuOpen){
                    if(settle==DateTime.MinValue)settle=now.AddMilliseconds(350);
                    if(now<settle)return;
                    BeginLanding(now);
                    return;
                }
                if(now>trip.After.AddMilliseconds(200) && client.PromptDismissed(trip))
                    throw new IOException("游戏已关闭确认框，自动跨图已取消。");
                if(now>=expires)throw new IOException("未检测到切图。若游戏仍在询问，请取消移动。");
                return;
            }
            if(now>=expires)throw new IOException(trip.Step==VillageRoute.Phase.Focus?
                "游戏未切到前台。请切回游戏后重试。":"游戏未就绪。请先取消弹窗，或关闭「自动跨图」改用水晶。");
            if(trip.Step==VillageRoute.Phase.Focus && client.FrontClient()!=trip.Window)return;
            if(Down(27))throw new IOException("已取消自动跨图。");
            if(!Ready || Here().Map!=departure.Map)throw new IOException("当前场景已变化，请重新选点。");
            switch(trip.Step){
                case VillageRoute.Phase.Focus:
                    client.RequestGameMap(trip);
                    DirectStep(trip,VillageRoute.Phase.Map,now,230);
                    Notice("前往"+Destination(pending)+"  ·  自动跨图中，无需手动确认。");
                    break;
                case VillageRoute.Phase.Map:
                    if(!client.ReadyForVillage(trip))return;
                    if(DirectConflict())throw new IOException("请取消 F 快捷键绑定或改用手动跨图。");
                    CheckedTap(trip,0x46);
                    DirectStep(trip,VillageRoute.Phase.Prompt,now,160);
                    break;
                case VillageRoute.Phase.Prompt:
                    if(!client.Confirmable(trip))return;
                    if(pending.Id>0 && client.ChestOpened(pending))throw new IOException("宝箱已打开。");
                    client.ArmVillage(pending,trip);
                    if(!client.Confirmable(trip))throw new IOException("确认框状态已改变，请取消移动。");
                    CheckedTap(trip,0x0d);
                    DirectStep(trip,VillageRoute.Phase.Submitted,now,90);
                    break;
            }
        }
    }
}
