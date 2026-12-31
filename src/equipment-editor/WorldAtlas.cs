using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;

namespace Ys8Gear {
    // A map pin is an address on the 400-unit illustration. It has no elevation
    // and cannot be passed to the travel API. XYZ belongs to the detail view.
    internal sealed class IslandRoom {
        internal AreaInfo Area;
        internal IslandZone Zone;
        internal Point Anchor;
        internal bool Anchored;
        internal int Seal=-1;
        internal Spot[] Boxes,Stones;
        internal string Name {get{return Area.Title+"  ·  "+Area.Code.Substring(2);}}
        internal bool Named(string search){
            return search.Length==0 || (Area.Title+" "+Area.Code+" "+Zone.Name).IndexOf(search,StringComparison.OrdinalIgnoreCase)>=0 ||
                Stones.Any(p=>p.Title.IndexOf(search,StringComparison.OrdinalIgnoreCase)>=0);
        }
        internal static bool RewardMatches(Spot p,string search){
            return p.Name.IndexOf(search,StringComparison.OrdinalIgnoreCase)>=0 || p.Id.ToString()==search;
        }
        internal bool Matches(string search){return Named(search) || Boxes.Any(p=>RewardMatches(p,search));}
    }

    internal sealed class IslandZone {
        internal readonly List<IslandRoom> Rooms=new List<IslandRoom>();
        internal string Page,Name;
        internal SurveyRegion Grid;
        internal IslandRoom LabelRoom;
        internal StreamGeometry Shape;
        internal double Size;
        internal Point Center;
        internal static Point Project(Vertex v){return new Point(200+2*v.X,200-2*v.Y);}
        internal void Outline(List<FloorFace> faces){
            var shape=new StreamGeometry{FillRule=FillRule.Nonzero};
            double x=0,y=0,weight=0;
            using(var c=shape.Open()){
                foreach(var face in faces){
                    Point a=Project(face.A),b=Project(face.B),d=Project(face.C);
                    if(!new Rect(-40,-40,480,480).Contains(a))throw new InvalidDataException();
                    c.BeginFigure(a,true,true);c.LineTo(b,false,false);c.LineTo(d,false,false);
                    double w=Math.Abs(face.Den);
                    x+=(a.X+b.X+d.X)*w;y+=(a.Y+b.Y+d.Y)*w;weight+=3*w;
                }
            }
            if(weight<=0)return;
            shape.Freeze();Shape=shape;Size=weight/3;Center=new Point(x/weight,y/weight);
            if(!shape.FillContains(Center)){
                var best=faces.OrderByDescending(t=>Math.Abs(t.Den)).First();
                Center=Project(new Vertex((best.A.X+best.B.X+best.C.X)/3,(best.A.Y+best.B.Y+best.C.Y)/3,0));
            }
        }
        internal bool Contains(Point at){return Shape!=null && Shape.Bounds.Contains(at) && Shape.FillContains(at);}
        internal IslandRoom Nearest(Point at){
            IslandRoom best=null;double min=double.MaxValue;
            foreach(var room in Rooms){
                double d=(room.Anchor-at).LengthSquared;
                if(d<min || (d==min && best!=null && room.Stones.Length>best.Stones.Length)){best=room;min=d;}
            }
            return best;
        }
    }

    internal sealed partial class MapIndex {
        internal readonly Dictionary<string,IslandRoom> Rooms=new Dictionary<string,IslandRoom>(StringComparer.Ordinal);
        internal IslandZone[] Zones;
        internal SurveyGrid Chart;
        static IEnumerable<string[]> Rows(string root,string table){
            var path=Path.Combine(root,"text","ja",table+".csv");
            if(!File.Exists(path))yield break;
            foreach(var raw in File.ReadLines(path)){
                var line=raw.TrimEnd('\r','\n').TrimStart('\uFEFF');
                if(line.Length>0 && !line.StartsWith("//"))yield return line.Split('\t');
            }
        }
        static bool XY(string[] row,int column,out Point p){
            int x,y;p=new Point();
            if(row.Length<=column+1 || !int.TryParse(row[column],out x) || !int.TryParse(row[column+1],out y) ||
                x<=0 || x>=400 || y<=0 || y>=400)return false;
            p=new Point(x,y);return true;
        }
        // Built once on a background thread. No directory-wide geometry scan.
        internal void BuildAtlas(){
            if(Zones!=null)return;
            var seals=Ordinals(Path.Combine(root,@"inc\scr_inc.h"),"MAP_SEAL_START","MAP_SEAL_END","0x00100000");
            int village;
            if(seals.Count!=308 || !seals.TryGetValue("MAP_SEAL_MP1201",out village) || village!=12)seals.Clear();
            var tokens=new Dictionary<string,string>();
            foreach(var row in Rows(root,"mapname"))if(row.Length>3 && row[0].StartsWith("MN_"))tokens[row[0]]=row[3].Trim();
            var outlines=new Dictionary<string,List<FloorFace>>(StringComparer.OrdinalIgnoreCase);
            try{outlines=Terrain.WorldZones(root);}catch(IOException){}catch(InvalidDataException){}catch(IndexOutOfRangeException){}
            var regions=new Dictionary<string,IslandZone>();
            var miniRows=Rows(root,"minimap").ToArray();
            try{Chart=SurveyGrid.Load(root,pages,miniRows,Rows(root,"mapainfo"),Rows(root,"maprange"));}
            catch(IOException){Chart=null;}catch(UnauthorizedAccessException){Chart=null;}
            foreach(var row in miniRows){
                if(row.Length<7 || !pages.ContainsKey(row[0]) || regions.ContainsKey(row[0]))continue;
                string mini=Path.GetFileNameWithoutExtension(row[6]);
                if(row[0]=="PAGE_MP6401")mini="mp640x";
                var zone=new IslandZone{Page=row[0]};
                List<FloorFace> faces;
                if(row[0]!="PAGE_F034t2" && outlines.TryGetValue(mini,out faces)){
                    try{zone.Outline(faces);}catch(InvalidDataException){}
                }
                regions.Add(zone.Page,zone);
            }
            var signs=new Dictionary<string,Point>();
            foreach(var row in Rows(root,"mapopen")){
                Point at;
                if(row.Length<7 || !row[0].StartsWith("MAP_SEAL_") || signs.ContainsKey(row[0]))continue;
                if(XY(row,4,out at) || XY(row,1,out at))signs[row[0]]=at;
            }
            var stones=new Dictionary<string,Point>();
            foreach(var row in Rows(root,"mapwarp")){
                Point at;
                if(row.Length<11 || !row[10].StartsWith("WARPICON") || !XY(row,2,out at))continue;
                string code=Path.GetFileNameWithoutExtension(row[6]).ToLowerInvariant();
                if(IsCode(code) && !stones.ContainsKey(code))stones.Add(code,at);
            }
            var candidates=MapSheet.All.SelectMany(s=>s.Scenes.Trim().Split(' '))
                .Concat(names.Keys.Select(t=>Regex.Match(t,@"_MP([0-9]{4})$").Groups[1].Value).Where(t=>t.Length==4).Select(t=>"mp"+t))
                .Concat(Places.Select(p=>p.Map)).Distinct().OrderBy(t=>t,StringComparer.Ordinal);
            foreach(var code in candidates){
                if(!IsCode(code) || (code.Length!=6 && !Spot.Boxes.Any(p=>p.Map==code)))continue;
                var area=Get(code);
                if(area.PageId<=0 || area.Scene<=0)continue;
                IslandZone zone;
                if(!regions.TryGetValue(area.Page,out zone))regions.Add(area.Page,zone=new IslandZone{Page=area.Page});
                var room=new IslandRoom{Area=area,Zone=zone,Boxes=Spot.Boxes.Where(p=>p.Map==code).ToArray(),
                    Stones=Places.Where(p=>p.Map==code && p.Type=="传送点").GroupBy(p=>new{p.X,p.Y}).Select(x=>x.Last()).ToArray()};
                string token;int value;
                if(!tokens.TryGetValue(area.SceneToken,out token) || !token.StartsWith("MAP_SEAL_"))
                    token="MAP_SEAL_"+code.ToUpperInvariant();
                if(seals.TryGetValue(token,out value))room.Seal=value-1;
                if(area.Regular && (stones.TryGetValue(code,out room.Anchor) || signs.TryGetValue(token,out room.Anchor)))room.Anchored=true;
                zone.Rooms.Add(room);Rooms.Add(code,room);
            }
            Zones=regions.Values.Where(z=>z.Rooms.Count!=0).OrderBy(z=>z.Size==0?double.MaxValue:z.Size).ToArray();
            foreach(var zone in Zones){
                zone.Name=zone.Rooms.GroupBy(r=>r.Area.Title).OrderByDescending(x=>x.Count()).First().Key;
                if(zone.Page=="PAGE_MP120x")zone.Name="漂流村";
                if(Chart!=null && Chart.Names.TryGetValue(zone.Page,out zone.Grid))zone.Grid.Title=zone.Name;
                var anchors=zone.Rooms.Where(r=>r.Anchored).ToArray();
                if(zone.Shape==null && anchors.Length>0)zone.Center=new Point(anchors.Average(r=>r.Anchor.X),anchors.Average(r=>r.Anchor.Y));
                foreach(var r in zone.Rooms)if(!r.Anchored)r.Anchor=zone.Center;
                zone.LabelRoom=zone.Nearest(zone.Center);
            }
        }
    }

    internal sealed class IslandSurvey {
        internal readonly string Here,Label;
        internal readonly bool Live,Locked;
        internal readonly HashSet<int> Open=new HashSet<int>(),Revealed=new HashSet<int>(),Hidden=new HashSet<int>();
        internal readonly HashSet<string> Visited=new HashSet<string>();
        internal readonly StoryGoal[] Goals;
        internal readonly int Walked,MainCount;
        internal readonly SurveyScore Score;
        internal IslandSurvey(MapIndex map,IslandSave data,string code,string label,bool live){
            Here=code;Label=label;Live=live;
            var markers=new byte[36*1600];Buffer.BlockCopy(data.Raw,0xc1b0,markers,0,markers.Length);
            var evidence=new HashSet<long>();
            for(int i=0;i<markers.Length;i+=36){
                if(AreaInfo.VisitKind(BitConverter.ToUInt16(markers,i)))evidence.Add(((long)BitConverter.ToInt32(markers,i+12)<<32)|(uint)BitConverter.ToInt32(markers,i+28));
            }
            foreach(var room in map.Rooms.Values){
                var a=room.Area;
                if(a.Regular && evidence.Contains(((long)a.PageId<<32)|(uint)a.Scene))Visited.Add(a.Code);
            }
            int mission=data.Get(544);
            Goals=map.Objectives(markers,mission);
            Locked=Here=="mp1201" && StoryGoal.VillageLock(markers,mission);
            for(int i=0;i<308;i++)if((data.Raw[0x3fb7c+i/8]&(1<<(i%8)))!=0)Revealed.Add(i);
            foreach(var row in IslandData.Chests)if((data.Get(row[0])&0x200000)!=0)Open.Add(row[0]);
            foreach(var box in Spot.Boxes)if(box.Requirement!=0 && !box.Available(data.Get))Hidden.Add(box.Id);
            MainCount=Open.Count(id=>id<3700);
            Walked=Exploration.Cells(data.Raw);
            if(map.Chart!=null)Score=new SurveyScore(map.Chart,data.Raw);
        }
        internal bool Known(IslandRoom r){return Revealed.Contains(r.Seal) || Visited.Contains(r.Area.Code) || Here==r.Area.Code;}
        internal string Why(string code){
            if(!Live)return "离线预览";
            if(Here==code)return "";
            if(Locked)return "追击剧情暂时封锁水晶";
            return Visited.Contains(code)?"":"缺少到访记录";
        }
    }

    internal static class Exploration {
        internal const int Offset=0x1a2b4,Bytes=0x20f80,Seals=0x3fb7c,Count=308;
        static readonly byte[] Weight=Enumerable.Range(0,256).Select(v=>{
            int n=0;while(v!=0){n++;v&=v-1;}return (byte)n;}).ToArray();
        internal static void Fill(byte[] b){
            for(int i=0;i<Count;i++)b[Seals+i/8]|=(byte)(1<<(i%8));
            for(int i=0;i<Bytes;i++)b[Offset+i]=255;
        }
        internal static int Cells(byte[] b){
            int n=0;
            for(int i=Offset;i<Offset+Bytes;i++)n+=Weight[b[i]];
            return n;
        }
    }
    public sealed partial class LiveGear {
        internal IslandSurvey ReadIsland(MapIndex index){
            IslandSave unused;
            return ReadIsland(index,out unused);
        }
        internal IslandSurvey ReadIsland(MapIndex index,out IslandSave s,bool includeFish=false){
            var here=PlayerSpot();
            if(here==null)throw new IOException("等待读档。");
            long m=IslandRoot();s=new IslandSave(m,engine,leader,true);
            if(includeFish){CopyFishCounts(s);Read(m+0x22c92,243).CopyTo(s.Raw,0xc0b4);}
            int mission=TrialFlag(544);BitConverter.GetBytes(mission).CopyTo(s.Raw,IslandSave.Flag(544));
            foreach(int id in Spot.Boxes.Where(b=>b.Requirement!=0).Select(b=>b.Requirement).Concat(new[]{456,929}))
                BitConverter.GetBytes(TrialFlag(id)).CopyTo(s.Raw,IslandSave.Flag(id));
            foreach(var r in Ranges(m))if(r.Offset==IslandSave.Flag(3017) || r.Offset==IslandSave.Flag(3701) ||
                r.Offset==0xc1b0 || r.Offset==Exploration.Offset || r.Offset==Exploration.Seals)
                Read(r.Address,r.Length).CopyTo(s.Raw,r.Offset);
            var now=PlayerSpot();
            if(m!=IslandRoot() || mission!=TrialFlag(544) || now==null || here.Map!=now.Map)throw new IOException("场景变化，请刷新地图。");
            return new IslandSurvey(index,s,now.Map,"实时",true);
        }
    }
}
