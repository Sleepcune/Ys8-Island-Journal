using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Ys8Gear {
    internal sealed partial class MapIndex {
        Dictionary<int,string> eventNames,missionNames;
        readonly Dictionary<int,string> sceneCodes=new Dictionary<int,string>();
        static Dictionary<int,string> Numbered(string header,string anchor){
            var rows=new Dictionary<int,string>();
            var body=Regex.Match(header,@"\{\s*"+anchor+@"\s*=[^{}]*\}");
            if(!body.Success)return rows;
            int n=0;
            foreach(string part in body.Value.Trim('{','}').Split(',')){
                string item=part.Trim();
                if(item=="")continue;
                var m=Regex.Match(item,@"^(\w+)(?:\s*=\s*(-?\d+))?$");
                if(!m.Success)break;
                if(m.Groups[2].Success && !int.TryParse(m.Groups[2].Value,out n))break;
                rows[n++]=m.Groups[1].Value;
            }
            return rows;
        }
        void LoadStoryTable(){
            if(eventNames!=null)return;
            string file=Path.Combine(root,@"inc\scr_inc.h");
            string source=File.Exists(file)?Strip(File.ReadAllText(file,Encoding.ASCII)):"";
            var events=Numbered(source,"MARKER_EV_M01S010");
            var missions=Numbered(source,"MS_NONE");
            var labels=new Dictionary<string,string>();
            file=Path.Combine(root,@"text\ja\mapmstbl.csv");
            if(File.Exists(file))foreach(var line in File.ReadLines(file)){
                var fields=line.Split('\t');
                if(fields.Length>1 && fields[0].StartsWith("MS_"))labels[fields[0]]=fields[1].Trim();
            }
            foreach(var tag in scenes){
                var m=Regex.Match(tag.Key,@"_(MP\d{4})$");
                if(m.Success)sceneCodes[tag.Value]=m.Groups[1].Value.ToLowerInvariant();
            }
            missionNames=missions.Where(x=>labels.ContainsKey(x.Value)).ToDictionary(x=>x.Key,x=>labels[x.Value]);
            eventNames=events;
        }
        internal string MissionTitle(int id){
            LoadStoryTable();
            string title;
            return missionNames.TryGetValue(id,out title)?title:"";
        }
        internal StoryGoal[] Objectives(byte[] markers,int mission){
            LoadStoryTable();
            var found=new List<StoryGoal>();
            if(markers==null || markers.Length!=1600*36)return found.ToArray();
            for(int offset=0;offset<markers.Length;offset+=36){
                int kind=BitConverter.ToUInt16(markers,offset);
                if(kind!=28 && kind!=4 && kind!=9)continue;
                int id=BitConverter.ToInt16(markers,offset+2),scene=BitConverter.ToInt32(markers,offset+28);
                int x=BitConverter.ToInt32(markers,offset+4),y=BitConverter.ToInt32(markers,offset+8);
                string code,token;
                if(!sceneCodes.TryGetValue(scene,out code) || !eventNames.TryGetValue(id,out token) ||
                    !token.StartsWith("MARKER_EV_",StringComparison.Ordinal))continue;
                var area=Get(code);
                if(!area.Regular || area.Scene!=scene || area.PageId!=BitConverter.ToInt32(markers,offset+12) ||
                   x<=-10000 || x>=10000 || y<=-10000 || y>=10000 || found.Any(z=>z.Id==id && z.Area==area))continue;
                found.Add(new StoryGoal(area,mission,kind,id,token,x,y,area.Visited(markers),root));
                if(found.Count>=24)break;
            }
            return found.ToArray();
        }
    }

    internal sealed class StoryGoal {
        internal readonly AreaInfo Area;
        internal readonly int Mission,Kind,Id,X,Y;
        internal readonly string Code;
        internal readonly bool Visited;
        internal readonly Spot Pin;
        internal string Label{get{return (Kind==28?"主线":Kind==9?"丹娜":"剧情")+"  ·  "+Area.Title;}}
        public override string ToString(){return Area.Title;}
        readonly string root;
        double cx,cy,height=double.NaN,radius;
        bool loaded;
        internal bool IsTrigger{get{return radius>0;}}
        // The script marker can be beyond the actual event. This is the conservative
        // buffer used for approach selection, never a claim about the exact trigger.
        internal double MarginRadius{get{return radius;}}
        internal double EventX{get{return cx;}}
        internal double EventY{get{return cy;}}
        internal StoryGoal(AreaInfo area,int mission,int kind,int id,string token,int x,int y,bool visited,string folder){
            Area=area;Mission=mission;Kind=kind;Id=id;Code=token;X=x;Y=y;Visited=visited;root=folder;
            Pin=new Spot(0,Label,area.Code,area.Page,x,y,0){Type="剧情",Story=this};
        }
        internal bool StillActive(byte[] markers,int mission){
            if(mission!=Mission || markers==null || markers.Length!=1600*36)return false;
            for(int i=0;i<markers.Length;i+=36)
                if(BitConverter.ToUInt16(markers,i)==Kind && BitConverter.ToInt16(markers,i+2)==Id &&
                    BitConverter.ToInt32(markers,i+4)==X && BitConverter.ToInt32(markers,i+8)==Y &&
                    BitConverter.ToInt32(markers,i+12)==Area.PageId && BitConverter.ToInt32(markers,i+28)==Area.Scene)return true;
            return false;
        }
        // On this build the village pursuit greys out all warps without setting SF_WARP_DISABLED.
        internal static bool VillageLock(byte[] markers,int mission){
            if(mission!=36 || markers.Length!=1600*36)return false;
            for(int j=0;j<markers.Length;j+=36)
                if(BitConverter.ToUInt16(markers,j)==28 && BitConverter.ToInt16(markers,j+2)==36 &&
                    BitConverter.ToInt32(markers,j+12)==243 && BitConverter.ToInt32(markers,j+28)==12)return true;
            return false;
        }
        static bool Number(string text,out double value){
            return double.TryParse(text.Trim().TrimEnd('f','F'),NumberStyles.Float,CultureInfo.InvariantCulture,out value)
                && Math.Abs(value)<10000;
        }
        void Resolve(){
            if(loaded)return;
            cx=X;cy=Y;
            var tag=Code.Substring("MARKER_EV_".Length);
            var arg=Path.Combine(root,"map",Area.Code,Area.Code+".arg");
            double best=45*45;
            foreach(var line in File.ReadLines(arg,Encoding.ASCII)){
                var active=line.Split(new[]{"//"},StringSplitOptions.None)[0].Trim();
                if(!active.StartsWith("EV",StringComparison.Ordinal) || !Regex.IsMatch(active,@"\b(?:evb2_|evc_|EV_)"+Regex.Escape(tag)+@"\b",RegexOptions.IgnoreCase))continue;
                var a=Regex.Split(active,@"\s+");
                if(a.Length<9 || (a[0]!="EVBOX2" && a[0]!="EVCIRCLE"))continue;
                double x,y,z,w,h;
                if(!Number(a[3],out x) || !Number(a[4],out y) || !Number(a[5],out z) || !Number(a[6],out w) ||
                   !Number(a[7],out h) || w<=0 || h<=0)continue;
                double d=(x-X)*(x-X)+(y-Y)*(y-Y);
                if(d>=best)continue;
                best=d;cx=x;cy=y;height=z;
                radius=a[0]=="EVCIRCLE"?w:Math.Sqrt(w*w+h*h);
            }
            // NPC-driven goals may have no volume. An exact marker statement supplies the missing height.
            var script=Path.Combine(root,"script",Area.Code+".scp");
            if(!IsTrigger && File.Exists(script)){
                foreach(var line in File.ReadLines(script,Encoding.ASCII)){
                    var s=line.Trim();
                    if(!s.StartsWith("SetMapMarker",StringComparison.Ordinal) || !s.Contains(Code))continue;
                    var a=s.Split(',');
                    double x,y,z;
                    if(a.Length<9 || a[1].Trim()!=Area.Page || a[2].Trim()!=Code || !Number(a[3],out x) ||
                        !Number(a[4],out y) || !Number(a[5],out z) || Math.Abs(x-X)>1.1 || Math.Abs(y-Y)>1.1)continue;
                    cx=x;cy=y;height=z;break;
                }
            }
            loaded=true;
        }
        internal Spot Approach(List<FloorFace> faces){
            Resolve();
            if(radius>36)throw new IOException("这个事件区域过大，请在地图上手动选点。");
            var levels=Terrain.Levels(faces,cx,cy);
            if(double.IsNaN(height)){
                if(levels.Count!=1)throw new IOException("剧情点的高度不确定，请在预览里手动选择。");
                height=levels[0];
            }
            // Start outside the conservative bounding circle, on the approach side of the marker.
            double heading=Math.Atan2(cy-Y,cx-X);
            bool directional=IsTrigger && Math.Abs(cx-X)+Math.Abs(cy-Y)>1;
            foreach(double distance in new[]{Math.Max(5.5,radius+3),Math.Max(7,radius+5),Math.Max(10,radius+8)}){
                for(int j=0;j<(directional?15:32);j++){
                    int step=(j%2==0?-j:j+1)/2;
                    double a=heading+step*Math.PI/16;
                    double x=cx+distance*Math.Cos(a),y=cy+distance*Math.Sin(a);
                    foreach(double floor in Terrain.Levels(faces,x,y).OrderBy(z=>Math.Abs(z-height))){
                        if(Math.Abs(floor-height)>Math.Min(5,distance*.55))continue;
                        var goal=new Spot(0,Label,Area.Code,Area.Page,x,y,floor){Type="剧情",Story=this};
                        if(!Landing.Supported(faces,goal))continue;
                        if(levels.Count>0 && !Landing.Walkable(faces,x,y,floor,cx,cy,height,distance))continue;
                        return goal;
                    }
                }
            }
            throw new IOException("未找到剧情点外侧的同层地面，请预览后手动选择。");
        }
    }
    public sealed partial class LiveGear {
        internal byte[] TravelMarkers(out int mission){
            long m=IslandRoot();
            mission=Num(engine+0x2c6a10+544*4);
            var data=Read(m+0x22f84,1600*36);
            if(m!=IslandRoot() || mission!=Num(engine+0x2c6a10+544*4))throw new IOException("正在切换任务，请稍候。");
            return data;
        }
        internal void VerifyObjective(Spot to){
            if(to.Story==null)return;
            int mission;
            var markers=TravelMarkers(out mission);
            if(to.RawPin || !to.Story.StillActive(markers,mission))throw new IOException("剧情目标已变化，请刷新后再试。");
        }
    }
    internal sealed partial class Workshop {
        readonly ComboBox storyList=new ComboBox{MaxDropDownHeight=208};
        readonly TextBlock mapRestriction=T("剧情限制  ·  水晶移动暂不可用。同图传送和标记仍可使用。",13);
        readonly TextBlock missionText=T("读档后显示当前目标",13);
        StoryGoal[] storyRows=new StoryGoal[0];
        Button storyGo,storyView;
        Grid storyActions;
        DateTime nextStory;
        bool pursuit;
        StoryGoal CurrentStory{get{return storyList.SelectedItem as StoryGoal;}}
        StackPanel StoryTools(){
            var heading=Row("*,62",T("剧情目标",18),Do("刷新",()=>RefreshStory(true)));
            storyView=Do("预览",ViewStory);
            storyGo=Do("传送到附近",()=>GoStory(),true);
            storyList.SelectionChanged+=(o,e)=>StoryButtons();
            storyActions=Row("*,63,103",storyList,storyView,storyGo);
            var panel=Stack(heading,missionText,storyActions);
            foreach(FrameworkElement f in panel.Children)f.Margin=new Thickness(0,0,0,6);
            foreach(var b in new[]{storyView,storyGo}){b.Padding=new Thickness(3,0,3,0);b.FontSize=14;}
            storyList.FontSize=13;
            SingleLine(missionText);
            StoryButtons();return panel;
        }
        void StoryButtons(){
            var item=CurrentStory;
            bool known=item!=null;
            bool active=known && (region==item.Area.Code || !pursuit);
            storyActions.Visibility=known?Visibility.Visible:Visibility.Collapsed;
            storyList.IsEnabled=storyView.IsEnabled=known;
            storyGo.IsEnabled=active && pending==null;
            storyGo.Content=!known?"暂无目标":item.Area.Code==region?"传送到附近":pursuit?"剧情限制":!item.Visited?"看路线":"跨图前往";
            storyGo.ToolTip=known && !item.Visited && item.Area.Code!=region?
                "目标尚未到访。找已到访一侧的路口，过门仍需自行操作。":"选择同层地面，优先停在事件范围外。靠近前建议存档。";
            storyList.ToolTip=known?item.Label+" · "+item.Area.Code:"游戏暂未给出可定位的主线图标。";
        }
        void RefreshStory(bool report){
            nextStory=DateTime.UtcNow.AddSeconds(6);
            int mission=0;
            var raw=Ready && region!=""?live.TravelMarkers(out mission):null;
            var current=CurrentStory;
            var rows=raw==null?new StoryGoal[0]:catalog.Maps.Objectives(raw,mission)
                .OrderBy(x=>x.Area.Code==region?0:x.Visited?1:2).ThenByDescending(x=>x.Kind==28).ToArray();
            pursuit=raw!=null && region=="mp1201" && StoryGoal.VillageLock(raw,mission);
            mapRestriction.Visibility=pursuit?Visibility.Visible:Visibility.Collapsed;
            BookmarkActions();ShowHistory();TargetText();
            string label=raw==null?"读档后显示当前目标":catalog.Maps.MissionTitle(mission);
            if(label.Length==0)label=rows.Length==0?"当前没有可定位的主线图标":"根据游戏的剧情标记定位";
            missionText.Text=label;missionText.ToolTip=label+(pursuit?"  ·  追击剧情中，跨图暂不可用。":"");
            if(storyRows.Length!=rows.Length || !storyRows.Zip(rows,(a,b)=>a.Id==b.Id && a.Area==b.Area &&
                a.X==b.X && a.Y==b.Y && a.Mission==b.Mission && a.Visited==b.Visited && a.Kind==b.Kind).All(ok=>ok)){
                storyRows=rows;storyList.ItemsSource=rows;
                if(rows.Length>0)storyList.SelectedIndex=Math.Max(0,Array.FindIndex(rows,x=>current!=null && x.Id==current.Id && x.Area==current.Area));
                if(terrain.Goal!=null && terrain.Goal.Story!=null)ClearGoal();
            }
            var pins=storyRows.Where(z=>z.Area.Code==region).Select(z=>z.Pin).ToArray();
            if(!pins.SequenceEqual(terrain.StoryPins)){terrain.StoryPins=pins;terrain.InvalidateVisual();}
            if(region!="" && raw!=null){
                var area=catalog.Maps.Get(region);
                bool unlocked=false;
                for(int i=0;i<raw.Length;i+=36){
                    if(BitConverter.ToUInt16(raw,i)==13 && BitConverter.ToInt32(raw,i+28)==area.Scene &&
                        BitConverter.ToInt32(raw,i+12)==area.PageId){unlocked=true;break;}
                }
                var points=unlocked?catalog.Maps.Places.Where(x=>x.Map==region && x.Type=="传送点")
                    .GroupBy(x=>new{x.X,x.Y}).Select(a=>a.Last()).ToArray():new Spot[0];
                if(!points.SequenceEqual(terrain.Crystals)){terrain.Crystals=points;terrain.InvalidateVisual();}
            }else terrain.Crystals=new Spot[0];
            StoryButtons();
            if(report)Say(rows.Length==0?"当前任务没有可定位的主线图标。":"已读取 "+rows.Length+" 个目标。点「预览」检查落点。");
        }
        void ViewStory(){
            var selected=CurrentStory;
            if(selected==null)throw new IOException("当前任务没有可定位的剧情标记。");
            if(selected.Area.Code==region)PickStory(selected.Pin);
            else Atlas(selected.Pin).ShowDialog();
        }
        void PickStory(Spot pin){
            try{
                storyList.SelectedItem=pin.Story;
                var to=pin.Story.Approach(terrain.Faces);SelectTravel(to);
                terrain.FocusPlace(pin);Say(pin.Story.IsTrigger?"虚线圈是剧情预留范围，红点在圈外。靠近前建议存档。":"已选剧情图标附近的地面，靠近可能开始剧情。");
            }catch(Exception e){ClearGoal();terrain.FocusPlace(pin);Say(e.Message,true);}
        }
        void GoStory(){
            if(CurrentStory==null)throw new IOException("当前没有可定位的剧情目标。");
            var item=CurrentStory;
            if(item.Visited || item.Area.Code==region){GoSpot(item.Pin);return;}
            int mission;
            var at=Here();
            var data=live.TravelMarkers(out mission);
            if(!item.StillActive(data,mission) || item.Area.Visited(data) || at.Map!=region){
                RefreshStory(false);throw new IOException("地图或任务发生变化，请重新选择。");
            }
            var trail=catalog.Maps.TrailTo(item,data,at.Map);
            if(trail==null)throw new IOException("附近没有可核对的已到访路口。点击预览查看目标方向。");
            Atlas(trail.Pin).ShowDialog();
        }
    }
}
