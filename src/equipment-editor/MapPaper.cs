using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Ys8Gear {
    internal sealed partial class MapSheet {
        internal readonly string Page,FileId,Label,Scenes,Mini;
        internal readonly int Width,Height,Layer;
        internal readonly double X,Y,W,H;
        MapSheet(string page,string id,string title,string scenes,string mini,int layer,int width,int height,double x,double y,double w,double h){
            Page=page;Mini=mini;Layer=layer;FileId=id;Label=title;Scenes=" "+scenes+" ";Width=width;Height=height;X=x;Y=y;W=w;H=h;
        }
        internal static string BaseCode(string code){return code!=null && code.Length>6?code.Substring(0,6):code;}
        internal bool Includes(string code){return Scenes.Contains(" "+BaseCode(code)+" ");}
        public override string ToString(){return Label;}
        [DllImport("Ys8Core.dll",CallingConvention=CallingConvention.Cdecl)]
        static extern int YsMapPixels(byte[] content,int length,int width,int height,[Out]byte[] dest,int capacity);

        static readonly MapSheet Island=new MapSheet("","", "塞连岛","","",0,4096,4096,0,0,400,400);
        internal static BitmapSource Overview(string root){return Island.Decode(root);}
        internal BitmapSource Decode(string root,List<FloorFace> ink=null){
            bool overview=this==Island;
            int w=overview?Width/2:Width,h=overview?Height/2:Height;
            using(var r=new BinaryReader(File.OpenRead(Path.Combine(root,"visual","map",overview?"mp_world.itp":"am_"+FileId+".itp")))){
                // ITP v3. Accept only the pre-calibrated image size and one BC7 base layer.
                if(r.BaseStream.Length>(overview?18:12)*1024*1024 || r.ReadUInt32()!=0xff505449 || r.ReadInt32()!=0x52444849 ||
                    r.ReadInt32()!=32 || r.ReadInt32()!=32 || r.ReadInt32()!=Width || r.ReadInt32()!=Height ||
                    r.ReadInt32()!=r.BaseStream.Length || r.ReadUInt16()!=3 || r.ReadUInt16()!=10 ||
                    r.ReadUInt16()!=4 || r.ReadUInt16()!=6)throw new InvalidDataException();
                r.BaseStream.Position=44;
                while(r.BaseStream.Position+8<=r.BaseStream.Length){
                    int tag=r.ReadInt32(),length=r.ReadInt32();
                    long end=r.BaseStream.Position+length;
                    if(length<0 || end>r.BaseStream.Length)break;
                    if(tag==0x54414449){
                        if(length<28 || r.ReadInt32()!=8 || r.ReadInt32()!=0 || r.ReadUInt32()!=0x80000001)break;
                        r.BaseStream.Position-=4;
                        byte[] raw=Terrain.Block(r,Width*Height);
                        if(r.BaseStream.Position!=end)break;
                        byte[] data=new byte[w*h*4];
                        if(YsMapPixels(raw,raw.Length,Width,Height,data,data.Length)!=1)break;
                        if(ink!=null)MapPanel.Tint(data,ink,this);
                        var image=BitmapSource.Create(w,h,96,96,PixelFormats.Pbgra32,null,data,w*4);
                        image.Freeze();return image;
                    }
                    r.BaseStream.Position=end;
                }
            }
            throw new InvalidDataException();
        }
    }

    internal sealed partial class MapPanel {
        internal readonly ComboBox SheetPicker=new ComboBox{Height=31,MaxDropDownHeight=250,ToolTip="切换区域底图。落点高度在右侧单独选择。"};
        internal readonly Button Wide=Editor.ActionButton("区域",false);
        internal readonly TextBlock ScaleText=Editor.Text("",13);
        internal MapSheet Sheet;
        internal BitmapSource PaperImage;
        string sheetRoot,roomCode;
        internal Action ChangedSheet,PaperReady;
        internal bool StartWide;
        internal bool InLayer(Spot spot){
            if(!ShowingPaper || Paths==null)return roomCode==spot.Map;
            List<FloorFace> road;
            return Paths.TryGetValue(MapSheet.BaseCode(spot.Map),out road) && LayerError(road,spot)<6;
        }
        internal Dictionary<string,List<FloorFace>> Paths;
        internal List<FloorFace> Roads;
        internal bool ShowingPaper{get{return PaperImage!=null && Sheet!=null;}}
        internal bool InRoom(double x,double y){
            return !ShowingPaper || Roads==null || Roads.Any(t=>t.At(x,y).HasValue);
        }
        internal string OtherRoom(double x,double y){
            if(!ShowingPaper || Paths==null || roomCode.Length!=6 || (Roads!=null && InRoom(x,y)))return null;
            string found=null;
            foreach(var pair in Paths){
                if(pair.Key==roomCode || !pair.Value.Any(t=>t.At(x,y).HasValue))continue;
                if(found!=null)return null;
                found=pair.Key;
            }
            return found;
        }
        internal Spot[] Options(string code,List<FloorFace> faces,double x,double y,double fromHeight){
            if(Sheet!=null && !ShowingPaper)throw new IOException("正在加载底图，请稍后再选。");
            if(faces.Count==0)throw new IOException("本场景没有可识别的落点。");
            var levels=Terrain.Levels(faces,x,y);
            if(levels.Count==0)throw new IOException("此处没有地面，请选平台内部。");
            double preferred=fromHeight;
            List<FloorFace> line;
            if(ShowingPaper && Paths!=null && Paths.TryGetValue(MapSheet.BaseCode(code),out line)){
                var lanes=Terrain.Levels(line,x,y);
                if(lanes.Count==0)throw new IOException("此处不在本层道路上，请移回路面或切换到地形图核对。");
                preferred=lanes.OrderBy(z=>Math.Abs(z-fromHeight)).First();
                if(levels.All(z=>Math.Abs(z-preferred)>3))
                    throw new IOException("本层道路与地面高度不一致，请切换地形图核对。");
                // Retain genuine overpasses, but hide submerged base slabs on paper.
                levels.RemoveAll(z=>lanes.All(l=>z<l-3));
            }
            return levels.OrderBy(z=>Math.Abs(z-preferred)).Select(z=>new Spot(0,"落点",code,"",x,y,z){Type="落点"}).ToArray();
        }
        Dictionary<MapSheet,List<FloorFace>> floorsBySheet;
        // Only this room's small road meshes survive layer changes. Decoded images do not.
        Dictionary<MapSheet,Dictionary<string,List<FloorFace>>> roomTrails;
        Spot[] enabledBoxes=new Spot[0];
        static double LayerError(List<FloorFace> road,Spot place){
            if(road==null || place==null)return double.PositiveInfinity;
            double best=double.PositiveInfinity;
            foreach(var p in road){
                double? z=p.At(place.X,place.Y);
                if(z.HasValue)best=Math.Min(best,Math.Abs(z.Value-place.Z));
            }
            return best;
        }
        static MapSheet BestFloor(Dictionary<MapSheet,List<FloorFace>> candidates,Spot p){
            if(p==null || candidates==null || candidates.Count<2)return null;
            MapSheet chosen=null;
            double gap=6;
            foreach(var item in candidates){
                double score=LayerError(item.Value,p);
                if(score<gap){chosen=item.Key;gap=score;}
            }
            return chosen;
        }
        void LayerBoxes(){
            enabledBoxes=!ShowingPaper || floorsBySheet==null || floorsBySheet.Count<=1?Boxes:
                Boxes.Where(p=>{if(MapSheet.BaseCode(p.Map)!=roomCode && StartWide)return InLayer(p);var layer=BestFloor(floorsBySheet,p);return layer==null || layer==Sheet;}).ToArray();
        }
        internal void Reveal(Spot p){
            if(ShowingPaper){
                var layer=BestFloor(floorsBySheet,p);
                if(layer!=null && layer!=Sheet){
                    // Programmatic floor selection keeps its own box or objective.
                    arranging=true;
                    try{SheetPicker.SelectedItem=layer;}finally{arranging=false;}
                    ChangeSheet(layer);
                }
            }
            FocusPlace(p);
        }
        int request;
        bool arranging;
        internal static readonly SemaphoreSlim Decoder=new SemaphoreSlim(1);
        void InitSheets(){
            SheetPicker.SelectionChanged+=(o,e)=>{
                if(arranging)return;
                if(ChangedSheet!=null)ChangedSheet();
                ChangeSheet(SheetPicker.SelectedItem as MapSheet);
            };
            Wide.Padding=new Thickness(5,0,5,0);
            Wide.ToolTip="显示完整区域。青色为本场景道路，邻近场景须核对到访记录。";
            Wide.Click+=(s,e)=>FrameRegion();
            Wide.IsEnabled=false;
            ScaleText.VerticalAlignment=VerticalAlignment.Center;
            ScaleText.HorizontalAlignment=HorizontalAlignment.Center;
            ScaleText.Foreground=Editor.ColorOf("#356174");
        }
        internal void OfferSheets(string root,AreaInfo room,Spot focus=null,MapSheet prefer=null){
            arranging=true;
            try{
                roomTrails=null;sheetRoot=root;roomCode=room==null?"":room.Code;
                SheetPicker.Items.Clear();
                // An unavailable layer must never silently show a different room's sheet.
                if(room!=null)foreach(var item in MapSheet.All.Where(a=>a.Page==room.Page && a.Includes(room.Code)))
                    SheetPicker.Items.Add(item);
                SheetPicker.Items.Add("地形图");
                SheetPicker.SelectedIndex=prefer==null?0:Math.Max(0,SheetPicker.Items.IndexOf(prefer));
                SheetPicker.IsEnabled=SheetPicker.Items.Count>1;
            }finally{arranging=false;}
            ChangeSheet(SheetPicker.SelectedItem as MapSheet,focus??Player);
        }
        internal void DropPaper(bool changingLayer=false){
            if(!changingLayer)roomTrails=null;
            request++;Uncharted=null;SurveyFocus=null;PaperImage=null;Sheet=null;Paths=null;Roads=null;floorsBySheet=null;enabledBoxes=Boxes;Wide.IsEnabled=false;
            UpdateScale();
            InvalidateVisual();
        }
        async void ChangeSheet(MapSheet sheet,Spot focus=null){
            if(sheet==Sheet && PaperImage!=null)return;
            DropPaper(true);
            if(sheet==null){if(!userFramed)Fit();if(PaperReady!=null)PaperReady();return;}
            int ticket=request;
            string root=sheetRoot,room=MapSheet.BaseCode(roomCode);
            Sheet=sheet;
            var layers=SheetPicker.Items.OfType<MapSheet>().ToArray();
            ScaleText.Text="载入中";
            await Decoder.WaitAsync();
            try{
                if(ticket!=request)return;
                var floors=new Dictionary<MapSheet,List<FloorFace>>();
                Dictionary<string,List<FloorFace>> paths=null;
                var traces=roomTrails??new Dictionary<MapSheet,Dictionary<string,List<FloorFace>>>();
                var next=await Task.Run(()=>{
                    foreach(var candidate in layers){
                        Dictionary<string,List<FloorFace>> batch;
                        if(!traces.TryGetValue(candidate,out batch)){
                            batch=Terrain.Trails(root,candidate);
                            traces.Add(candidate,batch);
                        }
                        List<FloorFace> road;
                        if(batch.TryGetValue(room,out road))floors.Add(candidate,road);
                    }
                    sheet=BestFloor(floors,focus)??sheet;
                    if(!traces.TryGetValue(sheet,out paths))throw new InvalidDataException();
                    return sheet.Decode(root,floors[sheet]);
                });
                if(ticket!=request)return;
                Sheet=sheet;roomTrails=traces;Paths=paths;floorsBySheet=floors;Roads=floors[sheet];
                arranging=true;
                try{SheetPicker.SelectedItem=sheet;}finally{arranging=false;}
                PaperImage=next;LayerBoxes();Wide.IsEnabled=true;
                if(Roads!=null){
                    roadBounds=BoundsOf(Roads);
                    if(!userFramed){if(StartWide)FrameRegion();else Fit();}
                }
                FitFeature();
                SheetPicker.ToolTip="浅青色标出本场景道路。定位与高度按实际地形核对。";
            }catch(Exception){
                if(ticket!=request)return;
                // A failed background decode is not a user-requested layer change.
                    // Retain the validated landing and return to the same mesh.
                    arranging=true;
                    try{SheetPicker.SelectedIndex=SheetPicker.Items.Count-1;}finally{arranging=false;}
                    DropPaper(true);
                    if(!userFramed)Fit();
                    if(PaperReady!=null)PaperReady();
                SheetPicker.ToolTip="当前底图不可用，已切回地形图。";
            }finally{
                Decoder.Release();
                if(ticket==request){UpdateScale();InvalidateVisual();if(PaperReady!=null)PaperReady();}
            }
        }
        internal void FrameRegion(){
            if(Sheet!=null && PaperImage!=null){followFeature=false;userFramed=true;Frame(Sheet.X,Sheet.Y-Sheet.H,Sheet.W,Sheet.H);}
        }
        internal void UpdateScale(){
            if(Sheet!=null && PaperImage==null)return;
            ScaleText.Text=(zoom*100).ToString("0")+"%";
        }
    }
}
