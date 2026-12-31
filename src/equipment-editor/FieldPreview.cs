using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
namespace Ys8Gear {
    internal sealed partial class Workshop {
        internal sealed partial class FieldDesk {
            bool working;
            string lastMap="";
            string unavailable="";
            void PlaceActor(){
                sketch.Player=actor!=null && selected!=null && selected.Pin!=null && actor.Map==selected.Pin.Map?actor:null;
                sketch.InvalidateVisual();
            }
            static string What(Entry item){
                if(item==null || item.Pin==null)return "";
                return item.Water!=null?"传到岸边":item.Pin.Type=="标记"?"返回标记":item.Pin.Id>0?"传到箱旁":"传到附近";
            }
            internal async void Select(Entry item){
                if(System.Threading.SynchronizationContext.Current==null && Dispatcher.CheckAccess()){
                    await Dispatcher.InvokeAsync(()=>{if(active && places.SelectedItem==item)Select(item);});return;
                }
                int ticket=++no;working=false;selected=item;target=null;unavailable="";
                go.IsEnabled=false;sketch.Feature=null;sketch.Pool=null;sketch.Goal=null;sketch.Player=null;
                large.IsEnabled=false;
                var p=item==null?null:item.Pin;
                rightHead.Text=item==null?"没有匹配结果":p==null?item.Title:p.Title;
                rightHead.ToolTip=rightHead.Text;
                desc.Text=item==null?"":item.Details;
                desc.ToolTip=desc.Text;
                location.Text=p==null?"":AreaName(p.Map)+"   ·   "+p.Map;
                if(p!=null && mode==3)location.Text+="   ·   "+p.X.ToString("0.0")+",  "+p.Y.ToString("0.0")+"    高度 "+p.Z.ToString("0.0");
                location.ToolTip=location.Text;
                if(mode==3){
                    group.Text=p==null?"":p.Group;memo.Text=p==null?"":p.Memo;
                    tint.SelectedIndex=p==null?0:p.Tint;star.IsChecked=p!=null && p.Star;
                    markEditor.IsEnabled=p!=null;
                }
                if(p==null){lastMap="";sketch.UnloadGround();sketch.InvalidateVisual();Buttons();return;}
                if(p.Map!=lastMap){sketch.UnloadGround();lastMap="";}
                PlaceActor();
                working=true;Buttons();
                var cache=host.surfaces;
                try{
                    // Arrow keys and a rapid search should only schedule work for the last row.
                    await Task.Delay(85);
                    if(!active || ticket!=no)return;
                    var mesh=await Task.Run(()=>cache.Get(p.Map));
                    if(!active || ticket!=no)return;
                    var checkedBanks=banks;
                    var dest=await Task.Run(()=>{
                        if(item.Water!=null && checkedBanks!=null)return checkedBanks.Get(item.Water);
                        if(FieldLanding.Raw(p))return FieldLanding.Find(p,item.Water,mesh);
                        var next=Landing.ForPlace(p,mesh);
                        if(p.Id==0)Landing.CheckGround(mesh,next);
                        return next;
                    });
                    if(!active || ticket!=no)return;
                    if(lastMap!=p.Map){
                        sketch.Faces=mesh;sketch.Fit();lastMap=p.Map;
                        sketch.OfferSheets(host.catalog.Root,book.Index.Get(p.Map),dest??p);
                    }else if(sketch.ShowingPaper)sketch.Reveal(dest??p);
                    sketch.FrameField(p,dest,item.Water);
                    if(dest==null)unavailable="附近没有可核对的地面";
                    else if(FieldLanding.Raw(p)){
                        string distance=dest.Distance(p).ToString("0.0");
                        location.Text+="   ·   "+(item.Water==null?"目标":"水面")+" "+Bearing(p,dest)+" "+distance;
                        if(item.Water!=null && dest.Z-p.Z>4.1)location.Text+="  高岸";
                    }
                    location.ToolTip=location.Text;
                    target=dest;
                }catch(Exception ex){
                    if(ticket!=no)return;
                    unavailable=ex is FileNotFoundException || ex is DirectoryNotFoundException?"缺少本场景地形":ex.Message;
                    sketch.FrameField(p,null,item.Water);
                }finally{if(ticket==no){working=false;Buttons();}}
            }
            internal void Buttons(){
                var item=selected;var p=item==null?null:item.Pin;
                large.IsEnabled=!working && item!=null && (item.Link is SurveyLeg || p!=null && book.Index.Rooms.ContainsKey(p.Map));
                string reason=host.ObserveOnly?"只读游览":!Game?"存档或离线预览":p==null?"":map.Why(p.Map);
                if(p!=null && Game && !host.ObserveOnly && map.Here!=p.Map && !book.Index.Get(p.Map).Regular)reason="特殊场景只能同图移动";
                if(p!=null && p.Id>0 && map!=null && (map.Open.Contains(p.Id) || map.Hidden.Contains(p.Id)))reason="宝箱已开或尚未解锁";
                if(host.pending!=null)reason="正在跨图";
                capture.IsEnabled=Game && !host.ObserveOnly && host.pending==null;
                var goText=What(item);
                back.IsEnabled=Game && !host.ObserveOnly && host.history.Count>0 && host.pending==null;
                go.IsEnabled=reason=="" && target!=null && !working && p!=null;
                go.Content=goText.Length==0?"传送":goText;
                why.Text=working?"核对地面…":item==null?"请调整筛选条件":p==null?"请打开大图查看探索格":
                    unavailable!=""?unavailable+"，仅供预览":reason!=""?reason:map.Here==p.Map?"同图可前往":
                    host.DirectMode?"跨图前往已到访场景":"跨图需要在游戏中确认水晶";
                if(!working && item!=null && item.Water!=null && target!=null && !host.ObserveOnly && host.pending==null &&
                    (!Game || reason==""))why.Text=(Game?"红点岸边  ·  向蓝圈抛竿":"预览   ·   红点岸边，蓝圈水域");
                why.ToolTip=why.Text;
            }
            internal void Depart(){
                Buttons();
                if(!go.IsEnabled || target==null || selected==null || Slot==null || !Slot.InGame || host.ObserveOnly || !Game)
                    throw new IOException("请先选择当前游戏及可用的落脚点。");
                var at=host.Here();
                if(map.Here!=at.Map || map.Why(target.Map)!="" || target.Map!=selected.Pin.Map){
                    Reload();throw new IOException("场景已变化，请检查位置后重试。");
                }
                if(host.TravelTo(target)){
                    if(host.pending==null){actor=owner.PlayerSpot();PlaceActor();}
                    Buttons();
                    nextTick=DateTime.MinValue;
                }
            }
            void OpenMap(){
                if(selected==null || !large.IsEnabled || working)return;
                try{
                    var at=selected.Pin;var dest=target;var pool=selected.Water;var source=Slot;
                    var region=selected.Link as SurveyLeg;
                    if(host.ObserveOnly)host.ViewOnly(5);
                    else{host.SelectPage(5);host.ShowIsland(true);}
                    if(host.desk==null)throw new IOException("全岛图尚未就绪。");
                    host.desk.FieldView(source,at,dest,pool,region);
                }catch(Exception e){host.Say(e.Message,true);}
            }
        }
    }
}
