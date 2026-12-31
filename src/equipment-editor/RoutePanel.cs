using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Ys8Gear {
    internal sealed partial class Workshop {
        readonly CheckBox nativeKey=Check("F11  游戏地图选点");
        readonly TextBlock routeText=T("",13),guideRoute=T("",14);
        readonly DispatcherTimer routeClock=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(55)};
        Spot pending,departure;
        LiveGear client;
        DateTime expires,settle,checkAt;
        bool keyHeld,landCheck,pressed9,pressed10,isReturn;
        int lastCountdown=-1;
        Window toast;
        readonly DispatcherTimer hideToast=new DispatcherTimer{Interval=TimeSpan.FromSeconds(4)};
        void Notice(string text,bool error=false){
            Say(text,error);
            if(live==null || !live.Alive || !live.InFront())return;
            if(toast==null){
                toast=new Window{WindowStyle=WindowStyle.None,ShowActivated=false,ShowInTaskbar=false,Topmost=true,
                    ResizeMode=ResizeMode.NoResize,SizeToContent=SizeToContent.WidthAndHeight,Focusable=false,IsHitTestVisible=false,
                    FontFamily=FontFamily,Background=Editor.ColorOf("#123B56")};
            }
            toast.Content=new TextBlock{Text=text,Foreground=error?Brushes.MistyRose:Brushes.White,FontSize=17,
                Padding=new Thickness(20,12,20,12),MaxWidth=760,TextWrapping=TextWrapping.Wrap};
            var bounds=SystemParameters.WorkArea;
            toast.Top=bounds.Top+55;toast.Left=bounds.Left+bounds.Width/2-210;
            toast.Show();toast.UpdateLayout();toast.Left=bounds.Left+(bounds.Width-toast.ActualWidth)/2;
            hideToast.Stop();hideToast.Start();
        }
        void SetupRoute(){
            SetupDirect();
            // F2 and the destination list work even before the map page is constructed.
            hideToast.Tick+=(s,e)=>{hideToast.Stop();if(toast!=null)toast.Hide();};
            routeClock.Tick+=(s,e)=>RouteTick();
            nativeKey.Checked+=(s,e)=>SetRouteClock();
            nativeKey.Unchecked+=(s,e)=>{try{if(automatic==null)CancelRoute();else SetRouteClock();}catch(Exception ex){Say(ex.Message,true);}};
            travelKeys.Checked+=(s,e)=>SetRouteClock();
            travelKeys.Unchecked+=(s,e)=>SetRouteClock();
            Closed+=(s,e)=>{routeClock.Stop();hideToast.Stop();if(toast!=null)toast.Close();};
            RouteStatus("");
        }
        void SetRouteClock(){
            bool on=pending!=null || nativeKey.IsChecked==true || travelKeys.IsChecked==true;
            if(!on){routeClock.Stop();return;}
            if(!routeClock.IsEnabled){
                pressed9=BindingKeys.Held(12);pressed10=BindingKeys.Held(13);keyHeld=BindingKeys.Held(14);
                routeClock.Start();
            }
        }
        void TripActions(){
            if(storyGo==null)return;
            BookmarkActions();StoryButtons();ShowHistory();TargetText();DisplayRadar();
        }
        void RouteStatus(string text){
            routeText.Text=guideRoute.Text=text;
            routeText.Visibility=guideRoute.Visibility=text.Length==0?Visibility.Collapsed:Visibility.Visible;
            if(routeBanner!=null)routeBanner.Visibility=routeText.Visibility;
            if(guideCancel!=null)guideCancel.IsEnabled=pending!=null && !Confirming;
            autoTravel.IsEnabled=pending==null;
            nativeKey.Content=BindingKeys.Name(14)+"  游戏地图选点";
            if(desk!=null)desk.RefreshTrip();
        }
        void CancelRoute(){
            EndDirect();
            if(client!=null && client.Armed && client.Alive)client.ResetRoute();
            routedChest=null;pending=null;client=null;departure=null;landCheck=false;isReturn=false;
            lastCountdown=-1;RouteStatus("");SetRouteClock();TripActions();
        }
        void StopRoute(){
            if(pending==null)return;
            if(Confirming){Say("游戏正在切图，请稍候。");return;}
            bool armed=client!=null && client.Armed;
            bool question=automatic!=null && automatic.Step==VillageRoute.Phase.Prompt;
            CancelRoute();
            Notice(question?"已停止自动跨图。若仍显示据点提示，请按 Esc 取消。":armed?"已取消，水晶已还原。":"已取消跨图。");
        }
        string Destination(Spot p){
            var area=catalog.Maps.Get(p.Map).Title;
            return p.Story!=null?p.Title:p.Id>0?area+" · "+p.Name:area;
        }
        void QueueRoute(Spot p,bool back){
            if(pending!=null)throw new IOException("请先取消上一趟跨图。");
            if(!DirectMode && BindingKeys.Code(14)==0)throw new IOException("请先在「快捷键」绑定游戏地图选点键。");
            live.ValidateRoute(p);
            var from=Here();
            automatic=DirectMode?StartDirect():null;
            departure=from;pending=p;client=live;settle=DateTime.MinValue;
            landCheck=false;isReturn=back;lastCountdown=-1;
            expires=DateTime.UtcNow.AddSeconds(automatic==null?120:4);
            SetRouteClock();ShowRoute(DateTime.UtcNow);TripActions();
            if(automatic!=null)Say("自动跨图 · "+Destination(p));
            else if(pending!=null)Notice("前往"+Destination(p)+"。打开地图，对准「移动」可用的蓝色水晶，按 "+BindingKeys.Name(14)+" 后确认移动。");
        }
        void ShowRoute(DateTime now){
            int seconds=(int)Math.Max(0,Math.Ceiling((expires-now).TotalSeconds));
            if(lastCountdown==seconds)return;
            if(automatic!=null){lastCountdown=seconds;DirectStatus(automatic);return;}
            if(!landCheck && !client.Armed && Ready && !client.TravelerAlive()){
                CancelRoute();Notice("角色已倒下，跨图已取消。标记仍然保留。",true);return;
            }
            lastCountdown=seconds;
            string hint=landCheck?"水晶已还原，等待角色落地":client.Armed?"确认移动，游戏仍显示原水晶名":"对准可移动的蓝色水晶，按 "+BindingKeys.Name(14)+(nativeKey.IsChecked==true?"":"（临时生效）");
            string step=landCheck?"3/3":client.Armed?"2/3":"1/3";
            RouteStatus(step+"   "+Destination(pending)+"   ·   "+seconds+" 秒\n"+hint);
        }
        // Revert the temporary crystal as soon as the game has copied it. Loading
        // a map can take far longer. Wait separately and never write a second jump.
        void BeginLanding(DateTime now){
            client.ResetRoute();landCheck=true;lastCountdown=-1;
            expires=now.AddSeconds(35);checkAt=now;ShowRoute(now);
        }
        void CheckRoute(DateTime now){
            if(client!=live || !client.Alive){CancelRoute();return;}
            if(automatic!=null && !landCheck){
                try{AdvanceDirect(now);}
                catch(Exception ex){
                    var message=ex.Message;
                    if(automatic!=null && automatic.Step==VillageRoute.Phase.Prompt)
                        message+=" 若仍显示据点确认框，请按 Esc 取消。";
                    CancelRoute();Notice(message,true);
                }
                return;
            }
            if(client.Armed && !client.MenuOpen){
                if(settle==DateTime.MinValue)settle=now.AddMilliseconds(1200);
                if(now<settle)return;
                BeginLanding(now);
            }
            if(now>=expires){
                bool waiting=landCheck,armed=client.Armed;
                CancelRoute();Notice(waiting?"水晶已还原。未确认到达，请查看游戏位置。":armed?
                    "跨图已超时，水晶已还原。此时确认会去原水晶，请先取消游戏里的移动。":"跨图等待超时，目标已取消。",true);return;
            }
            ShowRoute(now);
            if(!landCheck || now<checkAt || !Ready)return;
            checkAt=now.AddMilliseconds(200);
            Spot here;
            try{here=live.PlayerSpot();}catch(IOException){return;}
            if(here==null || here.Map!=pending.Map)return;
            if(here.Distance(pending)>4 || Math.Abs(here.Z-pending.Z)>3)return;
            var prev=departure;var target=pending;bool back=isReturn,direct=automatic!=null;
            bool hunting=routedChest==target && chainMode.IsChecked==true;
            CancelRoute();RememberTrip(prev,back);
            if(hunting){waitingBox=target.Id;jumpAgain=DateTime.UtcNow.AddMilliseconds(1200);RefreshSkip();}
            if(tabIndex==5){
                if(desk!=null && desk.Visibility==Visibility.Visible)desk.Observe(true);
                else RefreshTravel();
            }
            Notice(hunting?"已到箱旁，请手动开箱或在地图页跳过。":"已到达"+Destination(target)+(direct?"。":"，水晶已还原。"));
        }
        void RouteTick(){
            bool a=BindingKeys.Held(12),b=BindingKeys.Held(13),key=BindingKeys.Held(14);
            bool save=a&&!pressed9,go=b&&!pressed10,hit=key&&!keyHeld;
            pressed9=a;pressed10=b;keyHeld=key;
            try{
                if(pending!=null){
                    bool direct=automatic!=null;
                    CheckRoute(DateTime.UtcNow);
                    if(direct)return;
                }
                if(!(save || go || hit) || !Ready || !live.InFront() || Down(17) || Down(18) || Down(91) || Down(92))return;
                if(travelKeys.IsChecked==true){
                    if(save){CapturePlace();return;}
                    if(go){ReturnMark();return;}
                }
                if(!hit || (pending==null && nativeKey.IsChecked!=true))return;
                if(landCheck)return;
                if(client!=null && client.Armed){StopRoute();return;}
                var aim=live.Crosshair();
                if(pending!=null){
                    if(Here().Map!=departure.Map){CancelRoute();throw new IOException("场景已变化，已取消跨图。");}
                    if(pending.Id!=0 && live.ChestOpened(pending)){CancelRoute();throw new IOException("宝箱已打开，已取消跨图。");}
                    live.ArmRoute(pending,aim);
                    expires=DateTime.UtcNow.AddSeconds(20);lastCountdown=-1;ShowRoute(DateTime.UtcNow);
                    Notice("20 秒内确认移动到"+Destination(pending)+"。游戏仍显示原水晶名，再按 "+BindingKeys.Name(14)+" 取消。");return;
                }
                if(aim.Overview)throw new IOException("世界地图仅支持跨图确认，请先选择标记或地点。");
                if(aim.Box!=null){GoSpot(aim.Box);return;}
                if(!live.LocalAim(aim))throw new IOException("跨图请先选标记、宝箱或地点。");
                var at=Here();
                var mesh=ChartFor(at.Map);
                var zs=Terrain.Levels(mesh,aim.X,aim.Y);
                if(zs.Count==0)throw new IOException("准星下没有地面，请移向平台内部。");
                if(zs.Count>1){
                    SelectPage(5);ChooseGround(aim.X,aim.Y);
                    Notice("有多层地面。请在修改器地图页选择高度，再点传送。");return;
                }
                var to=new Spot(0,"准星",at.Map,"",aim.X,aim.Y,zs[0]);
                Landing.CheckGround(mesh,to);
                var again=live.Crosshair();
                if(again.Menu!=aim.Menu || again.Page!=aim.Page || !live.LocalAim(again) ||
                    Math.Abs(again.X-aim.X)>.1 || Math.Abs(again.Y-aim.Y)>.1)throw new IOException("准星已移动，请重新选点。");
                TravelChecked(to,true);
            }catch(Exception ex){Notice(ex.Message,true);}
        }
        List<FloorFace> ChartFor(string code){
            return region==code && terrain.Faces.Count>0?terrain.Faces:surfaces.Get(code);
        }
        void GoSpot(Spot t){
            if(t==null)throw new IOException("请先选择目的地。");
            var at=Here();
            if(pending!=null)throw new IOException("请先取消已有跨图目标。");
            if(t.Type=="标记"){TravelTo(t);return;}
            var mesh=ChartFor(t.Map);
            var to=Landing.ForPlace(t,mesh);
            if(Here().Map!=at.Map)throw new IOException("地图已切换。");
            TravelTo(to);
        }
        void UpdateBoxes(){
            if(!Ready || region==""){terrain.Boxes=new Spot[0];return;}
            var status=live.OpenChests();
            var list=Spot.Boxes.Where(b=>b.Map==region && !status.Contains(b.Id) && live.BoxVisible(b)).ToArray();
            if(terrain.Goal!=null && terrain.Goal.Id>0 && status.Contains(terrain.Goal.Id))ClearGoal();
            if(terrain.Boxes.SequenceEqual(list))return;
            terrain.Boxes=list;DisplayRadar();
            terrain.InvalidateVisual();
        }
        void ChooseBox(Spot t){
            try{
                if(t.Map!=Here().Map)throw new IOException("场景已切换，请重新选择。");
                if(live.ChestOpened(t)){UpdateBoxes();throw new IOException("这个宝箱已开。");}
                var p=Landing.Near(t,terrain.Faces);SelectTravel(p);
                Say(t.Name+"   ·   已选箱旁地面，点「传送到此」。");
            }catch(Exception e){ClearGoal();Say(e.Message,true);}
        }
    }
}
