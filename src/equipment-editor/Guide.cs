using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Text.RegularExpressions;
using System.Globalization;
using System.Collections.Generic;

namespace Ys8Gear {
    internal sealed partial class Spot {
        internal readonly int Id;
        public string Title{get;private set;}
        public string BookmarkTitle{
            get{
                string area=Page.Length>0?Page:Map;
                if(Title.StartsWith(Map+" · ",StringComparison.Ordinal))return Prefix+area+Title.Substring(Map.Length);
                if(Title.StartsWith(area+" · ",StringComparison.Ordinal))return Prefix+Title;
                return Prefix+Title+"   ·   "+area;
            }
        }
        public string Elevation{get{return "高度  "+Z.ToString("0.00");}}
        internal readonly string Map,Page;
        internal readonly double X,Y,Z;
        internal string Type="宝箱";
        internal bool Hanging;
        // Script-spawned chests are initially parked off-map. The condition
        // is read on selection and again at the actual transfer.
        internal int Requirement;
        internal bool Available(Func<int,int> flag){
            return Requirement==0 || (flag(Requirement)==1 && flag(456)==0 && (Id!=3179 || flag(929)==0));
        }
        internal static Spot Box(int id){return Boxes.FirstOrDefault(x=>x.Id==id);}
        internal string Gate{
            get{return Id==3129?"需先修复水路":Id==3179?"需击败船长且未读日志":Requirement==0?"":"需完成本区首领战";}
        }
        internal StoryGoal Story;
        internal StoryTrail Trail;
        internal bool RawPin{get{return Story!=null && (this==Story.Pin || (Trail!=null && this==Trail.Pin));}}
        internal static readonly Dictionary<int,int[]> Rewards=IslandData.Chests.ToDictionary(c=>c[0]);
        internal bool Valid{get{return Math.Abs(X)<10000 && Math.Abs(Y)<10000 && Math.Abs(Z)<10000;}}
        string displayName;
        internal Spot(int id,string name,string map,string page,double x,double y,double z){
            Id=id;Title=name;Map=map;Page=page;X=x;Y=y;Z=z;
        }
        internal string RewardLabel {
            get{
                if(Id==0)return Title;
                var row=Rewards[Id];
                return Stock.ById[row[1]].Name+" ×"+row[2];
            }
        }
        internal string Name {
            get{
                if(Id==0)return Title;
                if(displayName==null){
                    displayName=Title+"  ·  "+RewardLabel;
                }
                return displayName;
            }
        }
        internal static List<Spot> Points(string root){
            var items=new List<Spot>();
            string index=Path.Combine(root,@"text\ja\mapwarp.csv");
            if(File.Exists(index))foreach(var line in File.ReadLines(index)){
                var r=line.Split('\t');
                if(r.Length<11 || !r[0].Trim().StartsWith("CP_"))continue;
                var map=Path.GetFileNameWithoutExtension(r[6]).ToLowerInvariant();
                double x,y,z;
                if(!Regex.IsMatch(map,@"^mp[0-9]{4}\w*$") ||
                   !Parse(r[7],out x) || !Parse(r[8],out y) || !Parse(r[9],out z))continue;
                var spot=new Spot(0,r[1].Trim(),map,r[4].Trim(),x,y,z);
                spot.Type=r[10].StartsWith("WARPICON")?"传送点":"地标";
                items.Add(spot);
            }
            items.AddRange(Boxes);
            return items;
        }
        static bool Parse(string s,out double value){
            return double.TryParse(s.Trim().TrimEnd('f','F'),NumberStyles.Float,CultureInfo.InvariantCulture,out value) && Math.Abs(value)<20000;
        }
        internal double Distance(Spot from){
            double dx=X-from.X,dy=Y-from.Y;return Math.Sqrt(dx*dx+dy*dy);
        }
        internal string Delta(Spot from){
            double dz=Z-from.Z;
            return "平面 "+Distance(from).ToString("0.0")+"   ·   "+(Math.Abs(dz)<1?"近似同高":(dz>0?"高 ":"低 ")+Math.Abs(dz).ToString("0.0"));
        }
    }
    public sealed partial class LiveGear {
        internal Spot PlayerSpot(){
            long m=Bag();
            int slot=Num(m+0x1df4);
            if(slot<0 || slot>1)return null;
            string path=System.Text.Encoding.ASCII.GetString(Read(m+slot*0x1ce0+0x1cb5,64)).Split('\0')[0];
            var match=Regex.Match(path,@"(?:^|[/\\])(mp[0-9]{4}[a-z0-9]*)(?:\.arg|[/\\]|$)",RegexOptions.IgnoreCase);
            if(!match.Success || Pointer(Pointer(leader)+0x90)!=module+0x48320)return null;
            var b=Read(leader+0x400,12);
            var v=Enumerable.Range(0,3).Select(j=>(double)BitConverter.ToSingle(b,j*4)).ToArray();
            if(!v.All(x=>Math.Abs(x)<20000) || !Current())return null;
            return new Spot(0,"队长",match.Groups[1].Value.ToLowerInvariant(),"",v[0],v[1],v[2]);
        }
    }
    internal sealed partial class Workshop {
        readonly TextBox keyword=new TextBox();
        readonly ListBox targets=new ListBox();
        readonly ComboBox kind=Pick("全部地点","宝箱","地标","传送点","标记");
        readonly CheckBox missing=Check("只看未开宝箱");
        readonly TextBlock goal=T("选择目的地",19),coords=T("",14),distance=T("",16),via=T("",15),location=T("",14);
        List<Spot> places;
        Spot[] shown=new Spot[0];
        HashSet<int> opened=new HashSet<int>();
        bool haveMarks;
        FrameworkElement GuidePage(){
            var panel=new DockPanel();
            guideCancel=Do("取消跨图",StopRoute);guideCancel.IsEnabled=pending!=null;
            var head=Row("125,*",kind,WithHint(keyword,"地名、物品或地图编号"));
            var options=Row("*,100",missing,Do("刷新宝箱",()=>ReadMarks()));
            head.Margin=new Thickness(0,0,0,8);options.Margin=new Thickness(0,0,0,8);
            DockPanel.SetDock(head,Dock.Top);DockPanel.SetDock(options,Dock.Top);
            panel.Children.Add(head);panel.Children.Add(options);panel.Children.Add(ListStyle(targets));
            targets.SelectionChanged+=(o,e)=>ShowGoal();
            keyword.TextChanged+=(o,e)=>FindPlaces();kind.SelectionChanged+=(o,e)=>{if(kind.SelectedIndex!=1 && missing.IsChecked==true)missing.IsChecked=false;else FindPlaces();};
            missing.Checked+=(o,e)=>{kind.SelectedIndex=1;FindPlaces();};
            missing.Unchecked+=(o,e)=>FindPlaces();
            return Row("*,402",Editor.Card(panel),Editor.Card(new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Content=Stack(goal,coords,location,distance,
                Row("*,102,100",Do("传送到附近",()=>GoSpot(Target),true),Do("查看地图",()=>Atlas(Target).ShowDialog()),guideCancel),
                guideRoute,T("附近传送点",18),via,
                TravelSwitch())}));
        }
        DateTime nextGuidePoll;
        void ReadMarks(bool polling=false){
            if(places==null)places=catalog.Maps.Places;
            nextGuidePoll=DateTime.UtcNow.AddSeconds(3);
            if(Ready){
                var flags=live.OpenChests();
                if(polling && haveMarks && flags.SetEquals(opened)){Follow();return;}
                opened=flags;
            }
            haveMarks=Ready;
            missing.IsEnabled=haveMarks;
            if(!haveMarks)missing.IsChecked=false;
            FindPlaces();
        }
        void FindPlaces(){
            if(places==null)return;
            var old=Target;
            string q=keyword.Text.Trim();
            shown=bookmarks.AsEnumerable().Reverse().Concat(places).Where(x=>(missing.IsChecked==true?x.Id>0 && !opened.Contains(x.Id):kind.SelectedIndex==0 || x.Type==(string)kind.SelectedItem) &&
                (x.Name+" "+x.Map+" "+(x.Type=="标记"?x.SearchMark:"")).IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0).ToArray();
            targets.ItemsSource=shown.Select(x=>(x.Type=="标记"?x.BookmarkTitle:x.Name)+"    ·    "+(x.Id!=0 && haveMarks?(opened.Contains(x.Id)?"已开":"未开"):x.Type)).ToArray();
            if(shown.Length>0)targets.SelectedIndex=Math.Max(0,Array.IndexOf(shown,old));
            ShowGoal();
            Say(shown.Length+" 个地点  ·  距离采用游戏坐标，不代表步行路程。");
        }
        Spot Target{get{return targets.SelectedIndex<0 || targets.SelectedIndex>=shown.Length?null:shown[targets.SelectedIndex];}}
        void ShowGoal(){
            var t=Target;
            goal.Text=t==null?"没有匹配地点":t.Type=="标记"?t.BookmarkTitle:t.Name+(t.Requirement!=0?"   ·  "+t.Gate:"");
            coords.Text=via.Text=distance.Text=location.Text="";
            if(t==null)return;
            coords.Text=String.Format("{0}   ·   X {1:0.0}   Y {2:0.0}   高度 {3:0.0}",t.Map,t.X,t.Y,t.Z);
            string area=t.Type=="标记"?catalog.Maps.Get(t.Map).Page:t.Page;
            var options=places.Where(p=>p.Type=="传送点" && p!=t && p.Page==area)
                .OrderBy(p=>p.Map==t.Map?0:1).ThenBy(p=>Math.Pow(p.Distance(t),2)+Math.Pow(p.Z-t.Z,2)).Take(3)
                .Select(p=>p.Title+"  ·  "+p.Map+"\n"+t.Delta(p)).ToArray();
            via.Text=options.Length==0?"没有其他同区域传送点。":String.Join("\n\n",options);
            Follow();
        }
        void Follow(){
            var t=Target;
            if(t==null)return;
            Spot pos=null;
            try{if(Ready)pos=live.PlayerSpot();}catch(IOException){}
            location.Text=pos==null?"等待读取当前位置":"当前位置  ·  "+catalog.Maps.Get(pos.Map).Title;
            distance.Text=pos==null || pos.Map!=t.Map?"进入目标地图后可查看相对位置":
                t.Delta(pos)+String.Format("\nX {0:+0.0;-0.0;0}    Y {1:+0.0;-0.0;0}",t.X-pos.X,t.Y-pos.Y);
        }
    }
}
