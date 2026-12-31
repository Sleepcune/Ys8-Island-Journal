using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Ys8Gear {
    internal sealed partial class Workshop {
        internal Window Atlas(Spot place){
            if(place==null)throw new IOException("请先选择地点。");
            var area=catalog.Maps.Get(place.Map);
            var mesh=ChartFor(place.Map);
            var panel=new MapPanel{Faces=mesh};
            var at=Ready?Here():null;
            bool local=at!=null && at.Map==place.Map;
            if(local)panel.Player=at;
            var trail=place.Trail;
            bool previewOnly=place.Story!=null && trail==null && !place.Story.Visited && !local;
            var flags=Ready?live.OpenChests():null;
            panel.Boxes=Spot.Boxes.Where(p=>p.Map==place.Map && (flags==null || (!flags.Contains(p.Id) && live.BoxVisible(p)))).ToArray();
            panel.Marks=bookmarks.Where(p=>p.Map==place.Map).Concat(place.Id==0 && (place.Story==null || trail!=null)?new[]{place}:new Spot[0]).Distinct().ToArray();
            if(place.Story!=null && trail==null)panel.StoryPins=new[]{place};
            panel.Fit();
            var hint=T("",14);
            var height=new ComboBox{DisplayMemberPath="Elevation"};
            var window=new Window{Owner=this,WindowStartupLocation=WindowStartupLocation.CenterOwner,Title=area.Title+"   ·   地图预览",
                Width=Math.Min(1020,SystemParameters.WorkArea.Width-12),Height=Math.Min(770,SystemParameters.WorkArea.Height-12),
                MinWidth=650,MinHeight=430,Background=Background,FontFamily=FontFamily,FontSize=FontSize,Resources=Resources};
            var go=B(at==null?"等待读档":previewOnly?"尚未到访":local?"传送到此":"设为跨图目标",()=>{
                try{
                    if(panel.Goal==null)throw new IOException("先选择地面。");
                    if(at==null || Here().Map!=at.Map)throw new IOException("场景已变化，请重新预览。");
                    if(TravelTo(panel.Goal))window.Close();
                }catch(Exception ex){hint.Text=ex.Message;}
            },true);
            go.IsEnabled=false;
            height.SelectionChanged+=(s,e)=>{
                panel.Goal=height.SelectedItem as Spot;
                go.IsEnabled=panel.Goal!=null && at!=null && !previewOnly && pending==null;
                height.IsEnabled=height.Items.Count>1;
                panel.InvalidateVisual();
            };
            Action<string> clear=message=>{
                height.ItemsSource=null;panel.Goal=null;go.IsEnabled=false;hint.Text=message;panel.InvalidateVisual();
            };
            panel.ChangedSheet=()=>clear("底图已切换，请重新选择落点。");
            panel.Pick=(x,y)=>{
                try{
                    var options=panel.Options(place.Map,mesh,x,y,place.Z);
                    height.ItemsSource=options;height.SelectedIndex=0;
                    hint.Text=options.Length>1?"多层地面，请选择高度。":"已选择地面，请避开边缘和障碍物。";
                }catch(Exception ex){clear(ex.Message);}
            };
            panel.BoxPick=panel.MarkPick=panel.StoryPick=b=>{
                try{
                    if(b.Id!=0 && flags!=null && flags.Contains(b.Id))throw new IOException("此箱已开，可另选附近地面。");
                    var point=Landing.ForPlace(b,mesh);
                    height.ItemsSource=new[]{point};height.SelectedIndex=0;
                    hint.Text=b.Type=="标记"?"红点是保存的位置。滚轮缩放，右键拖动。":b.Name+(b.Id==0?"":"  ·  箱旁落点");
                    if(previewOnly)hint.Text="目标尚未到访。回到「剧情目标」点「看路线」，查找已探索一侧的路口。";
                    else if(b.Trail!=null)hint.Text="绿色标记是路口，红点是建议落脚处。请自行过门，任务或机关可能封路。";
                    else if(b.Story!=null)hint.Text=b.Story.IsTrigger?"虚线圈是剧情预留范围，红点在圈外。靠近前建议存档。":"红点为建议落点。靠近可能触发剧情，请先存档。";
                }catch(Exception ex){clear(ex.Message);}
            };
            string label=place.Type=="标记"?place.BookmarkTitle:place.Name;
            var title=T(label.Contains(area.Title)?label:area.Title+"    ·    "+label,18);
            SingleLine(title);title.FontWeight=FontWeights.SemiBold;
            title.Margin=new Thickness(0,0,0,6);
            var head=Stack(title);
            if(trail!=null){
                title.Text="剧情路线   /   从"+area.Title+"出发    ·    还需经过 "+(trail.Steps.Length-1)+" 个路口";
                var route=T(trail.Label,14);
                route.Foreground=Editor.ColorOf("#116C73");route.Margin=new Thickness(0,5,0,6);
                route.TextWrapping=TextWrapping.Wrap;
                head.Children.Add(route);
            }
            var bar=MapBar(panel,trail==null?"地点":"路口",()=>panel.FocusPlace(place));
            bar.Margin=new Thickness(0,0,0,10);head.Children.Add(bar);
            var foot=Row("*,155,150",hint,height,go);
            var dock=new DockPanel();
            MapDock(dock,head,Dock.Top,0);MapDock(dock,foot,Dock.Bottom,10);
            dock.Children.Add(panel);
            var card=Editor.Card(dock);card.Margin=new Thickness(15);window.Content=card;
            window.Loaded+=(s,e)=>{
                panel.OfferSheets(catalog.Root,area,place);
                panel.MarkPick(place);panel.FocusPlace(place);
            };
            window.Closed+=(s,e)=>panel.UnloadGround();
            return window;
        }
    }
}
