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
            var mesh=Terrain.Load(catalog.Root,place.Map);
            var panel=new MapPanel{Faces=mesh,Boxes=Spot.Boxes.Where(p=>p.Map==place.Map && (!haveMarks || !p.Opened)).ToArray()};
            var at=Ready?Here():null;
            if(at!=null && at.Map==place.Map)panel.Player=at;
            panel.Marks=new[]{place};
            panel.Fit();
            var hint=T("金色圆点是所选地点。点击地面或宝箱，再核对高度。",14);
            var height=new ComboBox{DisplayMemberPath="Elevation"};
            var window=new Window{Owner=this,WindowStartupLocation=WindowStartupLocation.CenterOwner,Title=place.Title+"   ·   "+place.Map,
                Width=Math.Min(1020,SystemParameters.WorkArea.Width-12),Height=Math.Min(770,SystemParameters.WorkArea.Height-12),
                MinWidth=650,MinHeight=430,Background=Background,FontFamily=FontFamily,FontSize=FontSize,Resources=Resources};
            var go=B(at!=null && at.Map==place.Map?"传送到此":"设为跨图目标",()=>{
                try{
                    if(panel.Goal==null)throw new IOException("先选择地面。");
                    if(at==null || Here().Map!=at.Map)throw new IOException("场景已变化，请重新预览。");
                    if(TravelTo(panel.Goal))window.Close();
                }catch(Exception ex){hint.Text=ex.Message;}
            },true);
            go.IsEnabled=false;
            height.SelectionChanged+=(s,e)=>{
                panel.Goal=height.SelectedItem as Spot;go.IsEnabled=panel.Goal!=null && at!=null;
                panel.InvalidateVisual();
            };
            panel.Pick=(x,y)=>{
                var options=Terrain.Levels(mesh,x,y).Select(z=>new Spot(0,place.Title,place.Map,place.Page,x,y,z)).ToArray();
                height.ItemsSource=options;
                if(options.Length==0){hint.Text="此处没有地面，请移向平台内部。";return;}
                height.SelectedItem=options.OrderBy(t=>Math.Abs(t.Z-place.Z)).First();
                hint.Text=options.Length>1?"多层地面，请选择高度。":"已选择地面，请避开边缘和障碍物。";
            };
            panel.BoxPick=b=>{
                height.ItemsSource=null;
                try{
                    var point=Landing.Near(b,mesh);height.ItemsSource=new[]{point};height.SelectedIndex=0;
                    hint.Text=b.Name+"  ·  箱旁落点";
                }catch(Exception ex){hint.Text=ex.Message;}
            };
            var head=Row("*,55,55,80,86",T(place.Title+"   ·   "+place.Map,18),Do("−",()=>panel.Enlarge(.625)),
                Do("＋",()=>panel.Enlarge(1.6)),Do("全图",panel.Fit),Do("地点",()=>panel.FocusPlace(place)));
            var foot=Row("*,155,150",hint,height,go);head.Margin=new Thickness(0,0,0,12);foot.Margin=new Thickness(0,12,0,0);
            var dock=new DockPanel();
            DockPanel.SetDock(head,Dock.Top);DockPanel.SetDock(foot,Dock.Bottom);
            dock.Children.Add(head);dock.Children.Add(foot);dock.Children.Add(panel);
            var card=Editor.Card(dock);card.Margin=new Thickness(15);window.Content=card;
            window.Loaded+=(s,e)=>panel.FocusPlace(place);
            return window;
        }
    }
}
