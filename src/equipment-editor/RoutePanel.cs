using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Ys8Gear {
    internal sealed partial class Workshop {
        readonly CheckBox nativeKey=Check("F11  游戏地图选点 / 跨图");
        readonly TextBlock routeText=T("",14);
        readonly DispatcherTimer routeClock=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(55)};
        Spot pending,departure;
        LiveGear client;
        DateTime expires,settle;
        bool keyHeld;
        Window toast;
        readonly DispatcherTimer hideToast=new DispatcherTimer{Interval=TimeSpan.FromSeconds(4)};
        void Notice(string text,bool error=false){
            Say(text,error);
            if(live==null || !live.InFront())return;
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
            hideToast.Tick+=(s,e)=>{hideToast.Stop();if(toast!=null)toast.Hide();};
            routeClock.Tick+=(s,e)=>RouteTick();
            nativeKey.Checked+=(s,e)=>routeClock.Start();
            nativeKey.Unchecked+=(s,e)=>{try{CancelRoute();}catch(Exception ex){Say(ex.Message,true);}};
            Closing+=(s,e)=>{try{CancelRoute();}catch(Exception ex){Say(ex.Message,true);e.Cancel=true;}};
            Closed+=(s,e)=>{routeClock.Stop();hideToast.Stop();if(toast!=null)toast.Close();};
        }
        void CancelRoute(){
            if(client!=null && client.Armed && client.Alive)client.ResetRoute();
            pending=null;client=null;departure=null;routeText.Text="";
            if(nativeKey.IsChecked!=true)routeClock.Stop();
        }
        void QueueRoute(Spot p){
            if(pending!=null)throw new IOException("请先取消上一趟跨图。");
            live.ValidateRoute(p);
            departure=Here();pending=p;client=live;settle=DateTime.MinValue;
            expires=DateTime.UtcNow.AddMinutes(2);routeClock.Start();
            routeText.Text="跨图  ·  "+p.Title+"   "+p.Map;
            Notice("已选 "+p.Title+"  "+p.Map+"。在区域地图对准可移动的蓝色水晶，按 "+BindingKeys.Name(14)+"。");
        }
        void RouteTick(){
            bool key=BindingKeys.Held(14);
            bool hit=key && !keyHeld;
            keyHeld=key;
            try{
                bool front=Ready && live.InFront();
                if(pending!=null){
                    if(client!=live || !client.Alive){CancelRoute();return;}
                    if(client.Armed && !client.MenuOpen){
                        if(settle==DateTime.MinValue)settle=DateTime.UtcNow.AddMilliseconds(1200);
                        if(DateTime.UtcNow<settle)return;
                        client.ResetRoute();
                        if(Ready){
                            var here=live.PlayerSpot();
                            if(here!=null && here.Map==pending.Map){
                                var prev=departure;CancelRoute();
                                if(tabIndex==5)RefreshTravel();
                                origin=prev;Notice("已到达 "+here.Map+"，水晶已还原。");return;
                            }
                        }
                        CancelRoute();Notice("水晶已还原，请核对当前位置。");return;
                    }
                    if(DateTime.UtcNow>expires){CancelRoute();Notice("跨图已超时，已取消。");return;}
                }
                if(!hit || !front || (pending==null && nativeKey.IsChecked!=true) || Down(17) || Down(18) || Down(91) || Down(92))return;
                if(client!=null && client.Armed){CancelRoute();Notice("已取消跨图，水晶已还原。");return;}
                var aim=live.Crosshair();
                if(pending!=null){
                    if(Here().Map!=departure.Map){CancelRoute();throw new IOException("场景已变化，已取消跨图。");}
                    live.ArmRoute(pending,aim);
                    expires=DateTime.UtcNow.AddSeconds(20);
                    routeText.Text="已准备  ·  "+pending.Map;
                    Notice("20 秒内确认移动到 "+pending.Map+"。游戏仍显示原水晶名，再按 "+BindingKeys.Name(14)+" 取消。");return;
                }
                if(aim.Box!=null){GoSpot(aim.Box);return;}
                if(aim.Crystal>=0 && !live.LocalAim(aim))throw new IOException("跨图请先选宝箱或在地点速传选择目标。");
                if(!live.LocalAim(aim))throw new IOException("请选当前场景地面，跨图请对准宝箱或从工坊选择。");
                var at=Here();
                var mesh=at.Map==region && terrain.Faces.Count>0?terrain.Faces:Terrain.Load(catalog.Root,at.Map);
                var zs=Terrain.Levels(mesh,aim.X,aim.Y);
                if(zs.Count==0)throw new IOException("准星下没有地面，请移向平台内部。");
                if(zs.Count>1 && zs.Any(z=>Math.Abs(z-at.Z)>1.8)){
                    SelectPage(5);ChooseGround(aim.X,aim.Y);
                    Notice("这里有多层地面。请在工坊选择落点高度，再点传送。");return;
                }
                if(live.Crosshair().Menu!=aim.Menu)throw new IOException("地图已关闭。");
                TravelTo(new Spot(0,"准星",at.Map,"",aim.X,aim.Y,zs.OrderBy(z=>Math.Abs(z-at.Z)).First()));
                Notice("已传送，关闭地图查看。");
            }catch(Exception ex){Notice(ex.Message,true);}
        }
        void GoSpot(Spot t){
            if(t==null)throw new IOException("请先选择目的地。");
            var at=Here();
            if(pending!=null)throw new IOException("请先取消已有跨图目标。");
            if(t.Id!=0 && live.ChestOpened(t))throw new IOException("这个宝箱已经打开。");
            var faces=region==t.Map && terrain.Faces.Count>0?terrain.Faces:Terrain.Load(catalog.Root,t.Map);
            Spot to=t;
            if(t.Id!=0)to=Landing.Near(t,faces);
            else{
                var levels=Terrain.Levels(faces,t.X,t.Y).Where(z=>Math.Abs(z-t.Z)<2).OrderBy(z=>Math.Abs(z-t.Z)).ToArray();
                if(levels.Length==0)throw new IOException("目的地附近没有可用地面。");
                to=new Spot(0,t.Title,t.Map,t.Page,t.X,t.Y,levels[0]);
            }
            if(Here().Map!=at.Map)throw new IOException("地图已切换。");
            if(t.Map!=at.Map){QueueRoute(to);return;}
            if(TravelTo(to))
            Notice(t.Id>0?"已传送到宝箱附近，请自行开箱。":"已传送到 "+t.Title);
        }
        void UpdateBoxes(){
            if(!Ready || region==""){terrain.Boxes=new Spot[0];return;}
            var list=Spot.Boxes.Where(b=>b.Map==region && !live.ChestOpened(b)).ToArray();
            if(terrain.Boxes.SequenceEqual(list))return;
            terrain.Boxes=list;DisplayRadar();
            terrain.InvalidateVisual();
        }
        void ChooseBox(Spot t){
            try{
                if(live.ChestOpened(t)){UpdateBoxes();throw new IOException("这个宝箱已开。");}
                var p=Landing.Near(t,terrain.Faces);SelectTravel(p);
                Say(t.Name+"   ·   已选箱旁地面，点「传送到此」。");
            }catch(Exception e){terrain.Goal=null;layers.ItemsSource=null;TargetText();terrain.InvalidateVisual();Say(e.Message,true);}
        }
        void NearestBox(){
            RefreshTravel();UpdateBoxes();
            var at=Here();
            var box=terrain.Boxes.OrderBy(p=>Math.Pow(p.Distance(at),2)+Math.Pow(p.Z-at.Z,2)).FirstOrDefault();
            if(box==null)throw new IOException("当前场景没有已收录的未开宝箱。");
            ChooseBox(box);terrain.FocusPlace(box);DisplayRadar();
        }
    }
}
