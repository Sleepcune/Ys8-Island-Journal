using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Ys8Gear {
    internal sealed class IslandCanvas : FrameworkElement {
        internal IslandZone[] Zones=new IslandZone[0];
        internal IslandRoom Player,Selected;
        internal IslandSurvey Survey;
        internal Spot[] Marks=new Spot[0];
        internal Action<IslandRoom,bool> Select;
        internal Action<string> Status;
        internal Action ScaleChanged;
        internal double Zoom=1;
        internal bool Labels=true,ShowProgress=true;
        Point center=new Point(200,200),first,last;
        bool grabbed;
        IslandRoom hover;
        BitmapSource image;
        Brush sea;
        internal BitmapSource Image {
            get{return image;}
            set{
                image=value;sea=null;
                if(value==null){boxes.Clear();captions.Clear();hover=null;}
                if(value!=null){
                    var edge=new ImageBrush(value){Viewbox=new Rect(0,.08,.065,.6),TileMode=TileMode.FlipXY,
                        Viewport=new Rect(0,0,76,415),ViewportUnits=BrushMappingMode.Absolute,Stretch=Stretch.Fill};
                    edge.Freeze();sea=edge;
                }
                InvalidateVisual();
            }
        }
        static Brush Paint(string hex){var color=(SolidColorBrush)new BrushConverter().ConvertFromString(hex);color.Freeze();return color;}
        static Pen Line(Brush b,double n){var p=new Pen(b,n);p.Freeze();return p;}
        static readonly Brush Paper=Paint("#D3CDBB"),Sea=Paint("#FB103F50"),Jade=Paint("#F004756F"),Orange=Paint("#D97422"),
            White=Paint("#FFFBEE"),Muted=Paint("#D347453D"),Highlight=Paint("#738BF0D5"),Fog=Paint("#6FDAD6C8"),
            Current=Paint("#218AD0"),Hover=Paint("#70FFE18D"),Contour=Paint("#6D718975"),Gold=Paint("#FFD070");
        static readonly Pen Halo=Line(White,1.8),Edge=Line(Sea,1.5),LabelFrame=Line(Paint("#65FFF6DB"),1),LineSoft=Line(Paint("#4B54543C"),.65);
        static readonly Typeface Face=new Typeface(new FontFamily("Microsoft YaHei UI"),FontStyles.Normal,FontWeights.Medium,FontStretches.Normal);
        readonly HashSet<IslandZone> done=new HashSet<IslandZone>();
        double textDpi;
        readonly Dictionary<string,FormattedText> captions=new Dictionary<string,FormattedText>();
        readonly List<KeyValuePair<Rect,IslandRoom>> boxes=new List<KeyValuePair<Rect,IslandRoom>>();
        FormattedText Label(string text){
            FormattedText value;
            if(!captions.TryGetValue(text,out value)){
                if(captions.Count>=384)captions.Clear();
                value=new FormattedText(text,CultureInfo.CurrentUICulture,FlowDirection.LeftToRight,Face,12.5,White,textDpi);
                captions[text]=value;
            }
            return value;
        }
        internal IslandCanvas(){
            Cursor=Cursors.Hand;ClipToBounds=true;Focusable=true;
            RenderOptions.SetBitmapScalingMode(this,BitmapScalingMode.LowQuality);
            MouseWheel+=(s,e)=>{ZoomAt(e.GetPosition(this),Math.Pow(1.26,e.Delta/120.0),true);e.Handled=true;};
            MouseDown+=(s,e)=>{
                if(e.ChangedButton!=MouseButton.Left && e.ChangedButton!=MouseButton.Right)return;
                first=last=e.GetPosition(this);grabbed=false;CaptureMouse();e.Handled=true;
                if(e.ChangedButton==MouseButton.Left && e.ClickCount==2){
                    grabbed=true;var room=Hit(first);
                    ReleaseMouseCapture();
                    if(room!=null && Select!=null)Select(room,true);
                }
            };
            MouseMove+=(s,e)=>{
                var p=e.GetPosition(this);
                if(IsMouseCaptured){
                    if(!grabbed && (p-first).Length<4)return;
                    grabbed=true;center-=(p-last)/Scale;last=p;Limit();InvalidateVisual();return;
                }
                var room=Hit(p);
                if(room==hover)return;
                hover=room;
                if(Status!=null)Status(room==null?"":room.Name);
                InvalidateVisual();
            };
            MouseUp+=(s,e)=>{
                if(!IsMouseCaptured)return;
                ReleaseMouseCapture();e.Handled=true;
                if(grabbed || e.ChangedButton!=MouseButton.Left)return;
                var p=e.GetPosition(this);var room=Hit(p);
                if(room!=null && Select!=null)Select(room,false);
            };
            MouseLeave+=(s,e)=>{hover=null;InvalidateVisual();if(Status!=null)Status("");};
        }
        double Scale{get{return Math.Max(.01,Math.Min(ActualWidth,ActualHeight)/400*Zoom);}}
        internal Point Screen(Point p){return new Point(ActualWidth*.5,ActualHeight*.5)+(p-center)*Scale;}
        internal Point Address(Point p){return center+(p-new Point(ActualWidth*.5,ActualHeight*.5))/Scale;}
        internal IslandRoom Hit(Point p){
            foreach(var k in boxes)if(k.Key.Contains(p))return k.Value;
            Point at=Address(p);
            IslandRoom winner=null;double best=double.MaxValue;
            foreach(var z in Zones){
                if(!z.Contains(at))continue;
                var room=z.Nearest(at);
                if(room==null)continue;
                var d=(room.Anchor-at).LengthSquared;
                if(d<best){best=d;winner=room;}
            }
            if(winner==null){
                double near=13*13/(Scale*Scale);
                foreach(var z in Zones)foreach(var r in z.Rooms)if(r.Anchored){
                    double d=(r.Anchor-at).LengthSquared;
                    if(d<near){near=d;winner=r;}
                }
            }
            return winner;
        }
        void Limit(){
            double w=Math.Min(200,ActualWidth*.42/Scale),h=Math.Min(200,ActualHeight*.42/Scale);
            center=new Point(Math.Max(w,Math.Min(400-w,center.X)),Math.Max(h,Math.Min(400-h,center.Y)));
        }
        void Changed(){Limit();InvalidateVisual();if(ScaleChanged!=null)ScaleChanged();}
        internal void Frame(){center=new Point(200,200);Zoom=1;Changed();}
        internal void FocusRoom(IslandRoom room){
            if(room==null || room.Anchor==new Point())return;
            center=room.Anchor;Zoom=Math.Max(2.25,Zoom);Changed();
        }
        internal void ZoomAt(Point p,double ratio,bool allowEnter){
            if(ratio>1 && allowEnter && Zoom>=3.05){
                var room=Hit(p);
                if(room!=null && Select!=null){Select(room,true);return;}
            }
            Point before=Address(p);
            Zoom=Math.Max(1,Math.Min(6,Zoom*ratio));
            center+=before-Address(p);
            if(Zoom<=1)center=new Point(200,200);
            Changed();
        }
        internal void Step(double ratio){
            var pivot=Selected==null?new Point(-1,-1):Screen(Selected.Anchor);
            if(!new Rect(RenderSize).Contains(pivot))pivot=new Point(ActualWidth/2,ActualHeight/2);
            if(ratio>1 && Zoom>=3.05 && Selected!=null && Select!=null && pivot==Screen(Selected.Anchor)){
                Select(Selected,true);return;
            }
            ZoomAt(pivot,ratio,false);
        }
        Spot TagAt(IslandRoom r){
            foreach(var marker in Marks)if(marker.Map==r.Area.Code)return marker;
            return null;
        }
        bool Objective(IslandRoom r){
            if(Survey!=null)foreach(var item in Survey.Goals)if(item.Area.Code==r.Area.Code)return true;
            return false;
        }
        bool Blocked(Rect area){
            foreach(var pair in boxes)if(pair.Key.IntersectsWith(area))return true;
            return false;
        }
        void Pin(DrawingContext dc,IslandRoom room,string caption,Brush ink,bool force){
            if(room==null || room.Anchor==new Point())return;
            Point p=Screen(room.Anchor);
            if(!new Rect(2,2,Math.Max(0,ActualWidth-4),Math.Max(0,ActualHeight-4)).Contains(p))return;
            var text=Label(caption);
            double w=Math.Ceiling(text.Width)+18,h=24;
            if(!force)foreach(var pair in boxes)if(pair.Key.Contains(p))return;
            Rect bounds=Rect.Empty;
            for(int k=0;k<4;k++){
                var v=k<2?new Vector(-w/2,k==0?-h-10:10):new Vector(k==2?12:-w-12,-h/2);
                var candidate=new Rect(Math.Round(p.X+v.X),Math.Round(p.Y+v.Y),w,h);
                if(candidate.Left<6 || candidate.Top<6 || candidate.Right>ActualWidth-6 || candidate.Bottom>ActualHeight-6)continue;
                var guard=Rect.Inflate(candidate,3,3);
                if(Blocked(guard))continue;
                bounds=candidate;break;
            }
            if(bounds.IsEmpty && !force)return;
            if(room==Selected)dc.DrawEllipse(null,Edge,p,9,9);
            dc.DrawEllipse(room==Player?Current:Objective(room)?Gold:TagAt(room)!=null?Jade:ink,Halo,p,force?5.5:3.9,force?5.5:3.9);
            boxes.Add(new KeyValuePair<Rect,IslandRoom>(new Rect(p.X-8,p.Y-8,16,16),room));
            if(bounds.IsEmpty)return;
            dc.DrawRoundedRectangle(ink,LabelFrame,bounds,6,6);
            dc.DrawText(text,new Point(bounds.Left+9,bounds.Top+(h-text.Height)/2));
            boxes.Add(new KeyValuePair<Rect,IslandRoom>(bounds,room));
        }
        protected override void OnRender(DrawingContext dc){
            double dpi=VisualTreeHelper.GetDpi(this).PixelsPerDip;
            if(textDpi!=dpi){captions.Clear();textDpi=dpi;}
            var view=new Rect(RenderSize);
            dc.PushClip(new RectangleGeometry(view,11,11));boxes.Clear();
            double scale=Scale;var corner=Screen(new Point(0,0));
            var paper=new Rect(corner,new Size(400*scale,400*scale));
            // FlipXY is relatively expensive in the software renderer. The opaque
            // world covers the entire viewport during most pans and zooms.
            if(image==null || !paper.Contains(view))dc.DrawRectangle(sea??Paper,null,view);
            if(image!=null)dc.DrawImage(image,paper);
            dc.PushTransform(new MatrixTransform(scale,0,0,scale,corner.X,corner.Y));
            foreach(var z in Zones)if(z.Shape!=null){
                Brush tint=Image==null?Contour:ShowProgress && Survey!=null && !z.Rooms.Any(Survey.Known)?Fog:null;
                if(tint!=null)dc.DrawGeometry(tint,null,z.Shape);
            }
            if(Selected!=null && Selected.Zone.Shape!=null)dc.DrawGeometry(Highlight,null,Selected.Zone.Shape);
            if(hover!=null && hover.Zone.Shape!=null && (Selected==null || Selected.Zone!=hover.Zone))dc.DrawGeometry(Hover,null,hover.Zone.Shape);
            dc.Pop();
            done.Clear();
            if(Selected!=null){Pin(dc,Selected,Selected.Name,Jade,true);done.Add(Selected.Zone);}
            if(Player!=null && Player!=Selected){Pin(dc,Player,Player.Area.Title,Sea,true);done.Add(Player.Zone);}
            if(hover!=null && hover!=Player && hover!=Selected){Pin(dc,hover,hover.Name,Muted,true);done.Add(hover.Zone);}
            foreach(var z in Zones)foreach(var r in z.Rooms){
                if(r==Selected || r==Player || r==hover)continue;
                bool goal=Objective(r);var tag=TagAt(r);
                if(goal || tag!=null){Pin(dc,r,goal?"剧情 · "+r.Area.Title:tag.Title.StartsWith(tag.Map+" · ",StringComparison.Ordinal)?r.Area.Title+" · 标记":tag.Title,goal?Orange:MapPanel.FlagColors[tag.Tint],false);done.Add(z);}
            }
            if(Labels){
                // BuildAtlas sorted by ascending footprint once. Empty outlines are skipped.
                for(int i=Zones.Length-1;i>=0;i--){
                    var z=Zones[i];
                    if(z.Shape==null || done.Contains(z) || z.Size*Zoom*Zoom<480)continue;
                    var room=z.LabelRoom;
                    string name=z.Name;
                    if(name.Length>11)name=name.Substring(0,10)+"…";
                    if(ShowProgress && Zoom>=1.75 && z.Grid!=null && Survey!=null && Survey.Score!=null)
                        name+="   "+Survey.Score.Rate(z.Grid);
                    Pin(dc,room,name,Survey!=null && z.Rooms.Any(Survey.Known)?Sea:Muted,false);
                }
                if(Zoom>=2.0)foreach(var z in Zones)foreach(var room in z.Rooms){
                    if(!room.Anchored || room==Selected || room==Player || room==hover || (Zoom<2.9 && room.Stones.Length==0))continue;
                    Pin(dc,room,room.Area.Code.Substring(2),room.Stones.Length>0?Sea:Muted,false);
                }
            }
            dc.DrawRoundedRectangle(null,LineSoft,view,10,10);dc.Pop();
        }
    }
}
