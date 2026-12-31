using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace Ys8Gear {
    // World coordinates are kept separate from the two presentation layers.
    internal sealed partial class MapPanel : FrameworkElement {
        internal Spot Player,Goal;
        internal Point[] Uncharted;
        internal Point? SurveyFocus;
        static readonly Pen FocusBorder=Stroke(Paint("#064E66"),2.4);
        internal bool Highlight;
        static readonly Brush UnseenFill=Paint("#45D66D3A");
        static readonly Pen UnseenEdge=Stroke(Paint("#AD964123"),.85);
        void DrawSurvey(DrawingContext dc){
            if(!Highlight || !ShowingPaper || Uncharted==null || Uncharted.Length==0)return;
            double size=25*Scale;
            foreach(var cell in Uncharted){
                Point p=ToPoint(cell.X,cell.Y+25);
                if(p.X>ActualWidth || p.Y>ActualHeight || p.X+size<0 || p.Y+size<0)continue;
                dc.DrawRectangle(UnseenFill,UnseenEdge,new Rect(p.X,p.Y,size,size));
            }
            if(SurveyFocus.HasValue){
                var cell=SurveyFocus.Value;
                var p=ToPoint(cell.X,cell.Y+25);
                dc.DrawRectangle(null,White,new Rect(p.X-2,p.Y-2,size+4,size+4));
                dc.DrawRectangle(null,FocusBorder,new Rect(p.X,p.Y,size,size));
            }
        }
        Spot[] boxes=new Spot[0];
        internal Spot[] Boxes{get{return boxes;}set{boxes=value;LayerBoxes();}}
        internal Spot[] Marks=new Spot[0],StoryPins=new Spot[0],Crystals=new Spot[0];
        internal Action<Spot> BoxPick,MarkPick,StoryPick,CrystalPick;
        internal Action<double,double> Pick;
        internal Action<string> Hover;
        List<FloorFace> faces=new List<FloorFace>();
        BitmapSource ground;
        Rect bounds=Rect.Empty,roadBounds=Rect.Empty;
        bool userFramed;
        double cx,cy,w=100,h=100,zoom=1;
        Point pan;
        static SolidColorBrush Paint(string c){var b=Editor.ColorOf(c);b.Freeze();return b;}
        static Pen Stroke(Brush b,double w,bool dotted=false){
            var p=new Pen(b,w);if(dotted)p.DashStyle=DashStyles.Dash;p.Freeze();return p;
        }
        static readonly Brush Quest=Paint("#C74419"),BufferFill=Paint("#3FFCC456");
        static readonly Pen BufferLine=Stroke(Paint("#C37B380F"),1.7,true);
        static readonly Brush Paper=Paint("#EAF5FA"),Ink=Paint("#08567C"),Rose=Paint("#DF502E"),Gold=Paint("#FFC34E"),Leaf=Paint("#087976");
        static readonly Pen GridLine=Stroke(Paint("#DAEAF0"),1),Edge=Stroke(Paint("#784717"),1.45),
            White=Stroke(Brushes.White,2.1),Outline=Stroke(Ink,1.3),Ring=Stroke(Rose,1.8),Route=Stroke(Ink,1.6,true);
        static readonly int[] Tones={0x2D7090,0x398CAB,0x53A8BE,0x59BBC0,0x75CABC,0x93D9C5};
        internal List<FloorFace> Faces {
            get{return faces;}
            set{
                if(ReferenceEquals(faces,value))return;
                faces=value;
                ground=null;
                bounds=BoundsOf(faces);
                InvalidateVisual();
            }
        }
        static Rect BoundsOf(List<FloorFace> part){
            if(part.Count==0)return Rect.Empty;
            double x=double.MaxValue,y=x,X=double.MinValue,Y=X;
            foreach(var t in part){
                x=Math.Min(x,Math.Min(t.A.X,Math.Min(t.B.X,t.C.X)));
                y=Math.Min(y,Math.Min(t.A.Y,Math.Min(t.B.Y,t.C.Y)));
                X=Math.Max(X,Math.Max(t.A.X,Math.Max(t.B.X,t.C.X)));
                Y=Math.Max(Y,Math.Max(t.A.Y,Math.Max(t.B.Y,t.C.Y)));
            }
            return new Rect(x,y,Math.Max(3,X-x),Math.Max(3,Y-y));
        }
        internal void UnloadGround(){
            Feature=null;Pool=null;DropPaper();Faces=new List<FloorFace>();Boxes=new Spot[0];userFramed=false;
        }
        internal Action ZoomOut;
        internal MapPanel(){
            ClipToBounds=true;Cursor=Cursors.Cross;Focusable=true;
            RenderOptions.SetBitmapScalingMode(this,BitmapScalingMode.LowQuality);
            InitSheets();SizeChanged+=(s,e)=>FitFeature();
            MouseWheel+=(s,e)=>{
                if(e.Delta<0 && zoom<=1 && ZoomOut!=null)ZoomOut();
                else ZoomAt(e.GetPosition(this),Math.Pow(1.30,e.Delta/120.0));
                e.Handled=true;
            };
            MouseRightButtonDown+=(s,e)=>{pan=e.GetPosition(this);CaptureMouse();e.Handled=true;};
            MouseMove+=(s,e)=>{
                var p=e.GetPosition(this);
                if(IsMouseCaptured){
                    followFeature=false;userFramed=true;cx-=(p.X-pan.X)/Scale;cy+=(p.Y-pan.Y)/Scale;pan=p;InvalidateVisual();
                }else if(Hover!=null){
                    var box=Hit(enabledBoxes,p,11);var marker=Hit(Marks,p,9);var story=Hit(StoryPins,p,13);var crystal=Hit(Crystals,p,10);
                    var at=World(p);
                    Hover(story!=null?story.Name:box!=null?box.Name:marker!=null?"标记  ·  "+marker.Title:crystal!=null?"水晶  ·  "+crystal.Name:
                        String.Format("X  {0:0.0}    Y  {1:0.0}",at.X,at.Y));
                }
            };
            MouseLeave+=(o,e)=>{if(Hover!=null)Hover("");};
            MouseRightButtonUp+=(s,e)=>ReleaseMouseCapture();
            MouseLeftButtonDown+=(s,e)=>{
                if(Pick==null || IsMouseCaptured)return;
                var p=e.GetPosition(this);e.Handled=true;
                var box=Hit(enabledBoxes,p,11);var mark=Hit(Marks,p,9);var story=Hit(StoryPins,p,13);var crystal=Hit(Crystals,p,10);
                if(story!=null && StoryPick!=null)StoryPick(story);
                else if(box!=null && BoxPick!=null)BoxPick(box);
                else if(mark!=null && MarkPick!=null)MarkPick(mark);
                else if(crystal!=null && CrystalPick!=null)CrystalPick(crystal);
                else{var at=World(p);Pick(at.X,at.Y);}
            };
        }
        Spot Hit(Spot[] points,Point p,double radius){
            Spot result=null;
            double best=radius*radius;
            foreach(var t in points){
                double d=(ToPoint(t.X,t.Y)-p).LengthSquared;
                if(d<best){result=t;best=d;}
            }
            return result;
        }
        double Scale{get{return Math.Max(.01,Math.Min((ActualWidth-38)/w,(ActualHeight-38)/h)*zoom);}}
        internal Point ToPoint(double x,double y){return new Point(ActualWidth/2+(x-cx)*Scale,ActualHeight/2-(y-cy)*Scale);}
        internal Point World(Point p){return new Point(cx+(p.X-ActualWidth/2)/Scale,cy-(p.Y-ActualHeight/2)/Scale);}
        internal void ZoomAt(Point p,double step){
            followFeature=false;userFramed=true;var before=World(p);
            zoom=Math.Max(1,Math.Min(64,zoom*step));
            var after=World(p);
            cx+=before.X-after.X;cy+=before.Y-after.Y;
            UpdateScale();InvalidateVisual();
        }
        internal void Enlarge(double k){
            if(k<1 && zoom<=1 && ZoomOut!=null){ZoomOut();return;}
            var point=Goal==null?new Point(ActualWidth/2,ActualHeight/2):ToPoint(Goal.X,Goal.Y);
            if(point.X<0 || point.X>ActualWidth || point.Y<0 || point.Y>ActualHeight)point=new Point(ActualWidth/2,ActualHeight/2);
            ZoomAt(point,k);
        }
        void Frame(double x,double y,double width,double height){
            w=width;h=height;cx=x+w/2;cy=y+h/2;zoom=1;UpdateScale();InvalidateVisual();
        }
        internal void Fit(){
            followFeature=false;
            userFramed=false;
            Rect frame=ShowingPaper && Roads!=null?roadBounds:bounds;
            if(!frame.IsEmpty){
                if(Player!=null)frame.Union(new Point(Player.X,Player.Y));
                if(Goal!=null)frame.Union(new Point(Goal.X,Goal.Y));
                Frame(frame.X,frame.Y,frame.Width,frame.Height);
            }
            else if(Player!=null)Frame(Player.X-50,Player.Y-50,100,100);
        }
        internal void FocusPlace(Spot p){
            if(p!=null)FocusPosition(p.X,p.Y);
        }
        internal void FocusPosition(double x,double y){
            followFeature=false;userFramed=true;cx=x;cy=y;zoom=Math.Max(zoom,Math.Min(32,Math.Max(1.7,Math.Max(w,h)/110)));
            UpdateScale();InvalidateVisual();
        }
        internal void Center(){Reveal(Player);}

        // Cached visual only. Height/safety decisions always query original triangles.
        static BitmapSource Rasterize(List<FloorFace> faces,Rect bounds){
            double scale=Math.Min(15,1536/Math.Max(bounds.Width,bounds.Height));
            int width=Math.Max(1,(int)Math.Ceiling(scale*bounds.Width)),height=Math.Max(1,(int)Math.Ceiling(scale*bounds.Height));
            var pixels=new int[width*height];
            double low=faces[0].Height,span=Math.Max(1,faces[faces.Count-1].Height-low);
            Scan(faces,bounds,width,height,(face,first,last)=>{
                int band=Math.Max(0,Math.Min(5,(int)(5.99*(face.Height-low)/span)));
                int color=Tones[band]|unchecked((int)0xff000000);
                for(int j=first;j<=last;j++)pixels[j]=color;
            });
            var image=BitmapSource.Create(width,height,96,96,PixelFormats.Pbgra32,null,pixels,width*4);
            image.Freeze();return image;
        }
        // Share the scan converter. Composite the room tint once on the worker thread.
        internal static void Tint(byte[] pixels,List<FloorFace> paths,MapSheet paper){
            var mask=new bool[paper.Width*paper.Height];
            var bounds=new Rect(paper.X,paper.Y-paper.H,paper.W,paper.H);
            Scan(paths,bounds,paper.Width,paper.Height,(face,first,last)=>{
                for(int i=first;i<=last;i++){
                    if(mask[i])continue;
                    mask[i]=true;
                    int j=i*4;
                    pixels[j]=(byte)(pixels[j]*190/255+41);
                    pixels[j+1]=(byte)(pixels[j+1]*190/255+39);
                    pixels[j+2]=(byte)(pixels[j+2]*190/255+3);
                    pixels[j+3]=(byte)(pixels[j+3]*190/255+65);
                }
            });
        }
        static void Scan(List<FloorFace> faces,Rect bounds,int width,int height,Action<FloorFace,int,int> draw){
            double sx=width/bounds.Width,sy=height/bounds.Height;
            foreach(var f in faces){
                Vertex a=f.A,b=f.B,c=f.C,t;
                if(a.Y>b.Y){t=a;a=b;b=t;}
                if(b.Y>c.Y){t=b;b=c;c=t;}
                if(a.Y>b.Y){t=a;a=b;b=t;}
                if(c.Y<=a.Y)continue;
                int first=Math.Max(0,(int)Math.Floor((a.Y-bounds.Y)*sy));
                int last=Math.Min(height-1,(int)Math.Floor((c.Y-bounds.Y)*sy));
                for(int i=first;i<=last;i++){
                    double y=Math.Min(c.Y,Math.Max(a.Y,bounds.Y+(i+.5)/sy));
                    double u=a.X+(y-a.Y)*(c.X-a.X)/(c.Y-a.Y);
                    double v=y<b.Y?a.X+(y-a.Y)*(b.X-a.X)/(b.Y-a.Y):
                        (c.Y>b.Y?b.X+(y-b.Y)*(c.X-b.X)/(c.Y-b.Y):b.X);
                    int left=Math.Max(0,(int)((Math.Min(u,v)-bounds.X)*sx));
                    int right=Math.Min(width-1,(int)((Math.Max(u,v)-bounds.X)*sx));
                    int row=(height-1-i)*width;
                    if(left<=right)draw(f,row+left,row+right);
                }
            }
        }
        void DrawImage(DrawingContext dc,BitmapSource image,double x,double y,double width,double height){
            // Draw the cached bitmap inside the viewport clip without scaling its pixel buffer.
            Point top=ToPoint(x,y);
            dc.DrawImage(image,new Rect(top.X,top.Y,width*Scale,height*Scale));
        }
        protected override void OnRender(DrawingContext dc){
            dc.DrawRoundedRectangle(Paper,null,new Rect(0,0,ActualWidth,ActualHeight),12,12);
            dc.PushClip(new RectangleGeometry(new Rect(0,0,ActualWidth,ActualHeight),12,12));
            if(PaperImage!=null)DrawImage(dc,PaperImage,Sheet.X,Sheet.Y,Sheet.W,Sheet.H);
            else{
                for(int i=24;i<ActualWidth;i+=32)dc.DrawLine(GridLine,new Point(i,0),new Point(i,ActualHeight));
                for(int j=24;j<ActualHeight;j+=32)dc.DrawLine(GridLine,new Point(0,j),new Point(ActualWidth,j));
            }
            if(Sheet==null && faces.Count!=0){
                if(ground==null)ground=Rasterize(faces,bounds);
                DrawImage(dc,ground,bounds.X,bounds.Bottom,bounds.Width,bounds.Height);
            }
            DrawSurvey(dc);DrawFeature(dc);
            if(Goal!=null){
                if(Player!=null)dc.DrawLine(Route,ToPoint(Player.X,Player.Y),ToPoint(Goal.X,Goal.Y));
                var story=Goal.Story;
                if(Goal.Trail!=null){
                    var exit=Goal.Trail.Pin;
                    dc.DrawLine(BufferLine,ToPoint(Goal.X,Goal.Y),ToPoint(exit.X,exit.Y));
                }else if(story!=null && story.IsTrigger){
                    double radius=story.MarginRadius*Scale;
                    dc.DrawEllipse(BufferFill,BufferLine,ToPoint(story.EventX,story.EventY),radius,radius);
                }
            }
            foreach(var chest in enabledBoxes){
                var b=ToPoint(chest.X,chest.Y);
                dc.DrawRoundedRectangle(Gold,Edge,new Rect(b.X-8,b.Y-6,16,12),2,2);
                dc.DrawLine(Edge,new Point(b.X-8,b.Y-1),new Point(b.X+8,b.Y-1));
                dc.DrawRectangle(Brushes.White,Edge,new Rect(b.X-2,b.Y-3,4,5));
            }
            foreach(var crystal in Crystals){
                var p=ToPoint(crystal.X,crystal.Y);
                dc.PushTransform(new RotateTransform(45,p.X,p.Y));
                dc.DrawRoundedRectangle(Ink,White,new Rect(p.X-7,p.Y-7,14,14),2,2);
                dc.DrawRectangle(Paper,null,new Rect(p.X-2.5,p.Y-2.5,5,5));
                dc.Pop();
            }
            foreach(var mark in Marks){
                var p=ToPoint(mark.X,mark.Y);
                dc.DrawLine(Outline,p,new Point(p.X,p.Y-8));
                dc.DrawEllipse(mark.Tint==0?Leaf:FlagColors[mark.Tint],White,new Point(p.X,p.Y-6),mark.Star?7:5.5,mark.Star?7:5.5);
            }
            foreach(var pin in StoryPins){
                var p=ToPoint(pin.X,pin.Y);
                dc.PushTransform(new RotateTransform(45,p.X,p.Y));
                dc.DrawRoundedRectangle(Gold,Edge,new Rect(p.X-10,p.Y-10,20,20),2,2);
                dc.Pop();
                dc.DrawRoundedRectangle(Quest,null,new Rect(p.X-2,p.Y-8,4,10),1,1);
                dc.DrawEllipse(Quest,null,new Point(p.X,p.Y+6),2.1,2.1);
            }
            if(Player!=null){
                var p=ToPoint(Player.X,Player.Y);dc.DrawEllipse(Ink,White,p,7,7);
                dc.DrawEllipse(null,Outline,p,10,10);
            }
            if(Goal!=null){
                var q=ToPoint(Goal.X,Goal.Y);
                dc.DrawEllipse(Rose,White,q,6,6);dc.DrawEllipse(null,Ring,q,10.5,10.5);
            }
            dc.Pop();
        }
    }
}
