using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Ys8Gear {
    public sealed partial class LiveGear {
        internal Spot Jump(Spot to){
            long owner=IslandRoot();
            var at=PlayerSpot();
            if(at==null || to==null || to.Map!=at.Map || !new[]{to.X,to.Y,to.Z}.All(v=>Math.Abs(v)<10000))
                throw new IOException("仅能传送到当前地图内的点位。");
            if(!(BitConverter.ToSingle(Read(leader+0x1088,4),0)>0))throw new IOException("请先恢复角色生命。");
            if(at.Distance(to)<0.12 && Math.Abs(to.Z-at.Z)<.15)throw new IOException("已经在目标位置。");
            long entity=leader;
            var next=new[]{(float)to.X,(float)to.Y,(float)to.Z+.08f}.SelectMany(v=>BitConverter.GetBytes(v)).ToArray();
            var now=PlayerSpot();
            if(now==null || now.Map!=at.Map || now.Distance(at)>1 || Math.Abs(now.Z-at.Z)>1 || IslandRoot()!=owner || entity!=leader)
                throw new IOException("场景正在切换，请稍后再试。");
            IntPtr count;
            if(!WriteProcessMemory(handle,new IntPtr(entity+0x400),next,new IntPtr(12),out count) || count.ToInt64()!=12)
                throw new IOException("传送未完成。");
            return at;
        }
    }
    internal sealed class MapPanel:FrameworkElement {
        internal List<FloorFace> Faces=new List<FloorFace>();
        internal Spot Player,Goal;
        internal Spot[] Boxes=new Spot[0];
        internal Action<Spot> BoxPick;
        internal void FocusPlace(Spot point){cx=point.X;cy=point.Y;zoom=3;InvalidateVisual();}
        internal void Enlarge(double k){
            if(Goal!=null){cx=Goal.X;cy=Goal.Y;}
            zoom=Math.Min(64,Math.Max(1,zoom*k));if(zoom==1)Fit();InvalidateVisual();
        }
        internal Spot[] Marks=new Spot[0];
        internal Action<double,double> Pick;
        double cx,cy,w=100,h=100,zoom=1;
        Point pan;
        static SolidColorBrush Paint(string c){var b=Editor.ColorOf(c);b.Freeze();return b;}
        static readonly Brush Paper=Paint("#EAF5FA"),Ink=Paint("#09517A"),Rose=Paint("#E4593A"),Gold=Paint("#FAC34C");
        static readonly Brush[] Seas=new Brush[]{Paint("#3E83A9"),Paint("#519DC1"),Paint("#67B4C9"),Paint("#79CBC9"),Paint("#91D9C9"),Paint("#A3E5CF")};
        internal MapPanel(){
            ClipToBounds=true;Cursor=Cursors.Cross;Focusable=true;
            MouseWheel+=(s,e)=>{
                var pt=e.GetPosition(this);double x=cx+(pt.X-ActualWidth/2)/Scale,y=cy-(pt.Y-ActualHeight/2)/Scale;
                zoom=Math.Max(1,Math.Min(64,zoom*(e.Delta>0?1.35:1/1.35)));
                cx=x-(pt.X-ActualWidth/2)/Scale;cy=y+(pt.Y-ActualHeight/2)/Scale;
                if(zoom==1)Fit();InvalidateVisual();e.Handled=true;
            };
            MouseRightButtonDown+=(s,e)=>{pan=e.GetPosition(this);CaptureMouse();e.Handled=true;};
            MouseMove+=(s,e)=>{if(IsMouseCaptured){
                Point p=e.GetPosition(this);cx-=(p.X-pan.X)/Scale;cy+=(p.Y-pan.Y)/Scale;pan=p;InvalidateVisual();
            }};
            MouseRightButtonUp+=(s,e)=>ReleaseMouseCapture();
            MouseLeftButtonDown+=(s,e)=>{
                if(Pick==null)return;
                var p=e.GetPosition(this);
                var hit=Boxes.OrderBy(t=>(ToPoint(t.X,t.Y)-p).Length).FirstOrDefault();
                if(hit!=null && (ToPoint(hit.X,hit.Y)-p).Length<=11 && BoxPick!=null){BoxPick(hit);return;}
                Pick(cx+(p.X-ActualWidth/2)/Scale,cy-(p.Y-ActualHeight/2)/Scale);
            };
        }
        double Scale{get{return Math.Max(.01,Math.Min((ActualWidth-38)/w,(ActualHeight-38)/h)*zoom);}}
        internal Point ToPoint(double x,double y){return new Point(ActualWidth/2+(x-cx)*Scale,ActualHeight/2-(y-cy)*Scale);}
        internal void Fit(){
            zoom=1;
            if(Faces.Count!=0){
                var all=Faces.SelectMany(t=>new[]{t.A,t.B,t.C}).ToArray();
                double x=all.Min(p=>p.X),y=all.Min(p=>p.Y);
                w=Math.Max(3,all.Max(p=>p.X)-x);h=Math.Max(3,all.Max(p=>p.Y)-y);cx=x+w/2;cy=y+h/2;
            }
            InvalidateVisual();
        }
        internal void Center(){if(Player!=null){cx=Player.X;cy=Player.Y;zoom=Math.Max(zoom,3);InvalidateVisual();}}
        List<FloorFace> cachedFaces;
        readonly StreamGeometry[] bands=new StreamGeometry[Seas.Length];
        void CacheGround(){
            // All accepted triangles have the same winding. Cache the union of each elevation band in world coordinates.
            double low=Faces[0].Height,span=Math.Max(1,Faces.Last().Height-low);
            Array.Clear(bands,0,bands.Length);
            foreach(var group in Faces.GroupBy(f=>Math.Max(0,Math.Min(5,(int)(5.99*(f.Height-low)/span))))){
                var path=new StreamGeometry{FillRule=FillRule.Nonzero};
                using(var g=path.Open()){
                    foreach(var f in group){
                        g.BeginFigure(new Point(f.A.X,f.A.Y),true,true);
                        g.LineTo(new Point(f.B.X,f.B.Y),true,false);
                        g.LineTo(new Point(f.C.X,f.C.Y),true,false);
                    }
                }
                path.Freeze();bands[group.Key]=path;
            }
            cachedFaces=Faces;
        }
        protected override void OnRender(DrawingContext dc){
            dc.DrawRoundedRectangle(Paper,null,new Rect(0,0,ActualWidth,ActualHeight),12,12);
            var line=new Pen(Paint("#D9EBF3"),1);
            for(int i=24;i<ActualWidth;i+=32)dc.DrawLine(line,new Point(i,0),new Point(i,ActualHeight));
            for(int j=24;j<ActualHeight;j+=32)dc.DrawLine(line,new Point(0,j),new Point(ActualWidth,j));
            if(Faces.Count>0){
                if(cachedFaces!=Faces)CacheGround();
                double scale=Scale;
                var offset=ToPoint(0,0);
                dc.PushTransform(new MatrixTransform(scale,0,0,-scale,offset.X,offset.Y));
                for(int k=0;k<bands.Length;k++)
                    if(bands[k]!=null)dc.DrawGeometry(Seas[k],new Pen(Seas[k],.8/scale),bands[k]);
                dc.Pop();
            }
            foreach(var chest in Boxes){
                var b=ToPoint(chest.X,chest.Y);var edge=new Pen(Paint("#754618"),1.4);
                dc.DrawRoundedRectangle(Gold,edge,new Rect(b.X-8,b.Y-6,16,12),2,2);
                dc.DrawLine(edge,new Point(b.X-8,b.Y-1),new Point(b.X+8,b.Y-1));
                dc.DrawRectangle(Brushes.White,edge,new Rect(b.X-2,b.Y-3,4,5));
            }
            foreach(var mark in Marks)dc.DrawEllipse(Gold,new Pen(Ink,1.5),ToPoint(mark.X,mark.Y),5,5);
            if(Player!=null){
                var p=ToPoint(Player.X,Player.Y);
                dc.DrawEllipse(Ink,new Pen(Brushes.White,2),p,7,7);
                }
            if(Goal!=null){
                    var q=ToPoint(Goal.X,Goal.Y);
                    if(Player!=null)dc.DrawLine(new Pen(Ink,1.6){DashStyle=DashStyles.Dash},ToPoint(Player.X,Player.Y),q);
                    dc.DrawEllipse(Rose,new Pen(Brushes.White,2),q,7,7);
                    dc.DrawEllipse(null,new Pen(Rose,1.6),q,11,11);
            }
        }
    }
    internal sealed partial class Workshop {
        readonly MapPanel terrain=new MapPanel();
        readonly ComboBox layers=new ComboBox(),marks=new ComboBox();
        readonly TextBlock mapHead=T("等待读档",18),target=T("请在左侧选点",14),readout=T("",13);
        readonly TextBox tagName=new TextBox{MaxLength=18};
        readonly List<Spot> bookmarks=new List<Spot>();
        readonly CheckBox travelKeys=Check("F9 记录   ·   F10 返回标记");
        readonly System.Windows.Threading.DispatcherTimer travelTimer=new System.Windows.Threading.DispatcherTimer();
        bool pressed9,pressed10;
        DateTime nextBoxes;
        string region="";
        Spot origin;
        string MarkFile{get{return Path.Combine(catalog.Root,@"Ys8-ModProject\equipment\locations.txt");}}
        FrameworkElement TravelPage(){
            var left=new DockPanel();
            var heading=Row("*,46,46,65,65",mapHead,Do("−",()=>terrain.Enlarge(.625)),Do("＋",()=>terrain.Enlarge(1.6)),Do("全图",terrain.Fit),Do("定位",terrain.Center));
            heading.Margin=new Thickness(0,0,0,10);DockPanel.SetDock(heading,Dock.Top);left.Children.Add(heading);
            var hint=T("点击宝箱选落点   ·   滚轮缩放   ·   右键拖动",13);
            hint.Margin=new Thickness(0,8,0,0);DockPanel.SetDock(hint,Dock.Bottom);left.Children.Add(hint);
            left.Children.Add(terrain);
            terrain.Pick=ChooseGround;terrain.BoxPick=ChooseBox;SetupRoute();
            layers.SelectionChanged+=(o,e)=>{if(layers.SelectedIndex>=0){
                terrain.Goal=(Spot)layers.SelectedItem;TargetText();terrain.InvalidateVisual();
            }};
            layers.DisplayMemberPath="Elevation";
            marks.DisplayMemberPath="BookmarkTitle";
            marks.SelectionChanged+=(o,e)=>{
                var mark=marks.SelectedItem as Spot;
                if(mark!=null && mark.Map==region && tabIndex==5 && marks.IsDropDownOpen)SelectTravel(mark);
            };
            RefreshMarks();
            travelTimer.Interval=TimeSpan.FromMilliseconds(65);
            travelTimer.Tick+=(o,e)=>{
                bool a=BindingKeys.Held(12),b=BindingKeys.Held(13);
                try{
                    if(Ready && live.InFront() && !Down(17) && !Down(18) && !Down(91) && !Down(92)){
                        if(a && !pressed9)CapturePlace();
                        else if(b && !pressed10)ReturnMark();
                    }
                }catch(Exception ex){Say(ex.Message,true);}
                pressed9=a;pressed10=b;
            };
            travelKeys.Checked+=(o,e)=>travelTimer.Start();
            travelKeys.Unchecked+=(o,e)=>travelTimer.Stop();
            Closed+=(o,e)=>travelTimer.Stop();
            radar.LineHeight=21;radar.FontSize=13;radar.Foreground=Editor.ColorOf("#126979");
            chainMode.Checked+=(o,e)=>BeginChain();chainMode.Unchecked+=(o,e)=>{waitingBox=0;huntingMap=null;};
            var side=Stack(radar,Row("*,114",chainMode,Do("下一箱",()=>HuntNext(false),true)),
                T("落点高度",18),layers,target,
                Row("*,*",Do("传送到此",()=>TravelTo(terrain.Goal),true),Do("回到原位",()=>TravelTo(origin))),
                Row("*,*",Do("放大至最近宝箱",NearestBox),Do("刷新宝箱",UpdateBoxes)),
                T("我的标记",18),Row("*,95",WithHint(tagName,"标记名称（可选）"),Do("记录当前",CapturePlace)),
                marks,Row("*,78",Do("返回标记",ReturnMark,true),Do("删除",DeletePlace)),
                travelKeys,Row("*,86",nativeKey,Do("取消跨图",()=>{CancelRoute();Say("跨图已取消。");})),routeText,readout);
            foreach(FrameworkElement f in side.Children)f.Margin=new Thickness(0,0,0,7);
            routeText.MinHeight=0;
            return Row("*,344",Editor.Card(left),Editor.Card(new ScrollViewer{Content=side,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}));
        }
        void ReadBookmarks(){
            if(!File.Exists(MarkFile))return;
            foreach(var row in File.ReadLines(MarkFile)){
                var f=row.Split('\t');double x,y,z;
                if(f.Length!=5 || !double.TryParse(f[2],NumberStyles.Float,CultureInfo.InvariantCulture,out x) ||
                   !double.TryParse(f[3],NumberStyles.Float,CultureInfo.InvariantCulture,out y) ||
                   !double.TryParse(f[4],NumberStyles.Float,CultureInfo.InvariantCulture,out z) || !(Math.Abs(x)+Math.Abs(y)+Math.Abs(z)<30000))continue;
                bookmarks.Add(new Spot(0,f[1],f[0],"",x,y,z));
            }
        }
        void SaveMarks(List<Spot> next){
            Directory.CreateDirectory(Path.GetDirectoryName(MarkFile));
            string temp=MarkFile+"."+Guid.NewGuid().ToString("N");
            try{
                File.WriteAllLines(temp,next.Select(p=>string.Format(CultureInfo.InvariantCulture,"{0}\t{1}\t{2:R}\t{3:R}\t{4:R}",p.Map,p.Title,p.X,p.Y,p.Z)),Encoding.UTF8);
                if(File.Exists(MarkFile))File.Replace(temp,MarkFile,null);else File.Move(temp,MarkFile);
            }finally{if(File.Exists(temp))File.Delete(temp);}
            bookmarks.Clear();bookmarks.AddRange(next);RefreshMarks();
        }
        void RefreshMarks(){
            terrain.Marks=bookmarks.Where(p=>p.Map==region).Reverse().ToArray();
            marks.ItemsSource=terrain.Marks.Concat(bookmarks.Where(p=>p.Map!=region).Reverse()).ToArray();marks.SelectedIndex=terrain.Marks.Length==0?-1:0;
            terrain.InvalidateVisual();
        }
        Spot Here(){
            Need();var p=live.PlayerSpot();
            if(p==null)throw new IOException("暂时无法定位主控角色。");
            return p;
        }
        void CapturePlace(){
            var p=Here();
            var label=tagName.Text.Trim();
            if(label.Length==0)label=p.Map+" · "+DateTime.Now.ToString("HH:mm:ss");
            if(label.Any(char.IsControl))throw new IOException("请重新输入标记名。");
            var next=bookmarks.ToList();
            var named=next.Find(z=>z.Map==p.Map && z.Title==label);
            if(named!=null)throw new IOException("已有同名标记，请更名。");
            next.Add(new Spot(0,label,p.Map,"",p.X,p.Y,p.Z));
            SaveMarks(next);tagName.Clear();Say("已记录 "+label);
        }
        void DeletePlace(){
            var p=marks.SelectedItem as Spot;
            if(p!=null && Confirm("删除标记「"+p.Title+"」？"))SaveMarks(bookmarks.Where(m=>m!=p).ToList());
        }
        void ReturnMark(){
            var here=Here();
            var p=here.Map==region?marks.SelectedItem as Spot:null;
            if(p==null)p=bookmarks.LastOrDefault(z=>z.Map==here.Map);
            if(p==null)throw new IOException("当前地图尚无标记。");
            TravelTo(p);
        }
        void RefreshTravel(){
            var p=Ready?live.PlayerSpot():null;
            if(p==null){chainMode.IsChecked=false;radar.Text="等待读档";region="";terrain.Player=null;terrain.Boxes=new Spot[0];terrain.Faces.Clear();terrain.Goal=null;origin=null;mapHead.Text="等待读档";layers.ItemsSource=null;RefreshMarks();return;}
            var prev=terrain.Player;terrain.Player=p;
            if(meshEvicted){
                meshEvicted=false;
                if(p.Map==region){
                    try{terrain.Faces=Terrain.Load(catalog.Root,region);UpdateBoxes();terrain.InvalidateVisual();}
                    catch(Exception e){Say(e.Message,true);}
                }
            }
            if(p.Map!=region){
                region=p.Map;mapHead.Text="当前地图   "+p.Map;
                terrain.Goal=null;origin=null;layers.ItemsSource=null;
                terrain.Faces.Clear();terrain.Boxes=new Spot[0];RefreshMarks();TargetText();
                try{terrain.Faces=Terrain.Load(catalog.Root,region);terrain.Fit();UpdateBoxes();Say("F11 在游戏区域地图选点。请避开战斗、过场和地图边界。");}
                catch(Exception e){Say("无法读取地形，可用已有标记。"+e.Message,true);}
            }
            if(terrain.Faces.Count>0 && DateTime.UtcNow>=nextBoxes){
                nextBoxes=DateTime.UtcNow.AddSeconds(3);UpdateBoxes();
            }
            DisplayRadar();
            if(prev==null || p.Map!=prev.Map || p.Distance(prev)>.03 || Math.Abs(p.Z-prev.Z)>.03){
                readout.Text=string.Format("X {0:0.0}    Y {1:0.0}    高度 {2:0.0}",p.X,p.Y,p.Z);
                TargetText();terrain.InvalidateVisual();
            }
        }
        void TargetText(){
            target.Text=terrain.Goal==null || terrain.Player==null?"请在左侧选点":terrain.Goal.Delta(terrain.Player);
        }
        void ChooseGround(double x,double y){
            var p=terrain.Player;if(p==null)return;
            var levels=Terrain.Levels(terrain.Faces,x,y);
            terrain.Goal=null;layers.ItemsSource=null;
            if(levels.Count==0){TargetText();terrain.InvalidateVisual();Say("此处没有可识别地面，请在有颜色的区域重新选点。",true);return;}
            layers.ItemsSource=levels.Select(z=>new Spot(0,"落点",region,"",x,y,z)).ToArray();
            layers.SelectedIndex=levels.IndexOf(levels.OrderBy(z=>Math.Abs(z-p.Z)).First());
            Say(levels.Count>1?"该位置有多层地面，请核对高度。":"已选落点。传送后可点「回到原位」。");
        }
        void SelectTravel(Spot p){layers.ItemsSource=new[]{p};layers.SelectedIndex=0;}
        bool TravelTo(Spot p){return TravelChecked(p,false);}
        bool TravelChecked(Spot p,bool sameOnly){
            if(p==null)throw new IOException("尚未选择位置。");
            Need();
            if(pending!=null)throw new IOException("请先取消已有跨图目标。");
            if(Here().Map!=p.Map){if(sameOnly)throw new IOException("场景变化，已取消寻宝。");QueueRoute(p);return true;}
            if(p.Id==3759 && !Confirm("这个宝箱在可破坏的机关石柱上。请先确认宝箱旁的石柱完整。继续传送？"))return false;
            if(p.Id>0 && live.ChestOpened(p))throw new IOException("这个宝箱已经打开，请重新选点。");
            if(tabIndex==5 && region!=p.Map)RefreshTravel();
            origin=live.Jump(p);
            if(tabIndex==5){RefreshTravel();SelectTravel(p);}
            Say("已发送传送请求。若落点不合适，请点「回到原位」。");return true;
        }
    }
}
