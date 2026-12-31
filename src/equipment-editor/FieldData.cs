using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
namespace Ys8Gear {
    internal sealed class FishingWater {
        internal string Name,Kind,Special;
        internal Spot Center;
        internal int Mask,Inside,Outside;
        internal double Radius,HalfWidth,HalfDepth,Turn;
        internal bool Rect{get{return HalfDepth>0;}}
        internal bool Night;
        internal string Cast(int wanted,string[] names){
            var info=new List<string>();
            int both=wanted&Inside&Outside;
            Action<int,string> part=(bits,label)=>{
                if(bits!=0)info.Add(label+"   "+FishPlans.Label(bits,names));
            };
            part(wanted&Inside&~both,"鱼影内");part(wanted&Outside&~both,"鱼影外");part(both,"内外均可");
            return string.Join("\n",info);
        }
    }
    internal sealed class FishRoom {
        internal string Map,Title;
        internal bool Seen,Ordinary;
        internal FishingWater[] Waters;
        internal int Mask,Penalty;
    }
    internal static class FishPlans {
        internal const int All=(1<<28)-1,Kings=15<<24;
        internal static int Count(int mask){int n=0;for(;mask!=0;mask&=mask-1)n++;return n;}
        internal static string Label(int mask,string[] names){
            return string.Join("、",names.Where((s,i)=>(mask&(1<<i))!=0));
        }
        internal static int Id(int i){return i<24?i+1:i+2;}
        internal static int Missing(IslandSave source){
            if(source==null)return All;
            int bits=0;
            for(int i=0;i<28;i++)if(BitConverter.ToUInt16(source.Raw,0x40138+2*Id(i))==0)bits|=1<<i;
            return bits;
        }
        internal static FishRoom[] Options(FieldCatalog book,int mask,HashSet<string> visits,bool visited,bool ordinary,string search,int period=0,ShoreIndex shores=null){
            var list=new List<FishRoom>();
            foreach(var area in book.Waters.GroupBy(w=>w.Center.Map)){
                var a=book.Index.Get(area.Key);bool known=visits!=null && visits.Contains(area.Key);
                bool basic=book.Index.Rooms.ContainsKey(area.Key) && a.Regular;
                if(visited && !known || ordinary && !basic)continue;
                var rows=area.Where(w=>(shores==null || shores.Includes(w)) && (period==0 || (period==2?w.Night:!w.Night)) && (mask&w.Mask)!=0 && FieldCatalog.Fits(area.Key+" "+a.Title+" "+w.Name+" "+w.Kind+" "+w.Special,search)).ToArray();
                if(rows.Length==0)continue;
                int available=rows.Aggregate(0,(b,w)=>b|w.Mask)&mask;
                int regular=rows.Where(w=>w.Special=="" || w.Special=="鱼王").Aggregate(0,(b,w)=>b|w.Mask);
                list.Add(new FishRoom{Map=area.Key,Title=rows[0].Name.Split('‧')[0].Replace("（夜晚）",""),Waters=rows,Seen=known,Ordinary=basic,Mask=available,
                    Penalty=(known?0:2000)+(basic?0:10)+(rows[0].Night?2:0)+Count(available&~regular)*3});
            }
            return list.OrderByDescending(a=>a.Seen).ThenByDescending(a=>Count(a.Mask)).ThenBy(a=>a.Penalty).ThenBy(a=>a.Map).ToArray();
        }
        // With 28 species, recurse on the rarest remaining species. A menu filter can
        // leave gaps. Report them separately instead of inventing a visit.
        internal static FishRoom[] Itinerary(FishRoom[] pool){
            var rooms=Fewest(pool);
            // With the scenes fixed, solve the much smaller water choice.
            // Group by scene again so the player never has to revisit it.
            var waters=rooms.SelectMany(r=>r.Waters.Select(w=>new FishRoom{
                Map=r.Map,Waters=new[]{w},Mask=w.Mask&r.Mask,
                Penalty=w.Special==""?0:w.Special=="鱼王"?1:4
            })).ToArray();
            var stops=Fewest(waters);
            return rooms.Select(r=>{
                var group=stops.Where(s=>s.Map==r.Map).ToArray();
                return new FishRoom{Map=r.Map,Title=r.Title,Seen=r.Seen,Ordinary=r.Ordinary,Penalty=r.Penalty,
                    Mask=group.Aggregate(0,(a,s)=>a|s.Mask),Waters=group.Select(s=>s.Waters[0]).ToArray()};
            }).ToArray();
        }
        internal static FishRoom[] Fewest(FishRoom[] pool){
            var memo=new Dictionary<int,FishRoom[]>{{0,new FishRoom[0]}};
            var options=Enumerable.Range(0,28).Select(i=>pool.Where(m=>(m.Mask&(1<<i))!=0).ToArray()).ToArray();
            Func<int,FishRoom[]> best=null;
            best=need=>{
                FishRoom[] found;
                if(memo.TryGetValue(need,out found))return found;
                FishRoom[] choices=null;
                for(int i=0;i<28;i++)if((need&(1<<i))!=0 && (choices==null || options[i].Length<choices.Length))choices=options[i];
                int cost=int.MaxValue;
                foreach(var map in choices){
                    var tail=best(need&~map.Mask);
                    int score=tail.Sum(m=>m.Penalty)+map.Penalty;
                    if(found==null || tail.Length+1<found.Length || (tail.Length+1==found.Length && score<cost)){
                        found=(new[]{map}).Concat(tail).ToArray();cost=score;
                    }
                }
                return memo[need]=found;
            };
            var result=best(pool.Aggregate(0,(b,m)=>b|m.Mask));
            return pool.Where(m=>result.Contains(m)).ToArray();
        }
    }
    internal sealed class FieldSource {
        internal Spot Center;
        internal string Kind,Spawn;
        internal Beast Beast;
        internal int[] Drops;
    }
    internal sealed class Beast {
        internal string Id,Name,Weak,Guard,Status;
        internal int Level,Stun;
        internal int[] Drops;
        internal string Combat{get{return (Weak.Length==0?"无标注弱点":"弱点 "+Weak)+"   ·   "+Guard;}}
    }
    internal sealed class FieldCatalog {
        internal readonly MapIndex Index;
        internal readonly List<FishingWater> Waters=new List<FishingWater>();
        internal readonly Dictionary<string,Beast> Monsters=new Dictionary<string,Beast>(StringComparer.OrdinalIgnoreCase);
        internal readonly Dictionary<int,string> Items=new Dictionary<int,string>();
        internal readonly Dictionary<string,List<FieldSource>> Sources=new Dictionary<string,List<FieldSource>>();
        internal readonly Dictionary<int,List<FieldSource>> ByItem=new Dictionary<int,List<FieldSource>>();
        internal readonly string[] Fish=new string[28];
        internal string Issues="";
        internal static bool Fits(string label,string part){return string.IsNullOrEmpty(part) || label.IndexOf(part,StringComparison.OrdinalIgnoreCase)>=0;}
        internal string Item(int id){string name;return Items.TryGetValue(id,out name)?name:"编号 "+id;}
        internal string DropText(Beast monster){return monster.Drops.Length==0?"未列出掉落":string.Join("、",monster.Drops.Select(Item));}
        internal string FishNames(int mask){return FishPlans.Label(mask,Fish);}
        internal FieldCatalog(string root,MapIndex index){
            Index=index;
            try{ReadFish(root);}catch(IOException e){Issues="钓区数据未载入。"+e.Message;}
            try{ReadSources(root);}catch(IOException e){Issues+=" 素材数据未载入。"+e.Message;}
        }
        static IEnumerable<string[]> Rows(string root,string table){
            string path=Path.Combine(root,"text","ja",table+".csv");
            if(!File.Exists(path))yield break;
            foreach(string line in File.ReadLines(path)){
                if(line.Length<2 || line.StartsWith("//"))continue;
                yield return line.Split('\t');
            }
        }
        static int Number(string s){int v;return int.TryParse(s,out v)?v:0;}
        static double Val(string s){
            double v;
            return double.TryParse(s.Trim().TrimEnd('f','F'),NumberStyles.Float,CultureInfo.InvariantCulture,out v) && Math.Abs(v)<100000?v:double.NaN;
        }
        void ReadFish(string root){
            var ids=new Dictionary<string,int>();
            for(int i=0;i<28;i++){
                ids[i<24?"FISH_"+i.ToString("D3"):"FISH_BIG_FISH"+(i-24).ToString("D2")]=i;
                Fish[i]="鱼种 "+(i+1);
            }
            int idx;
            foreach(var r in Rows(root,"fish"))if(r.Length>1 && ids.TryGetValue(r[0],out idx))Fish[idx]=r[1].Trim();
            var byPoint=new Dictionary<string,FishingWater>();
            foreach(var r in Rows(root,"fisharea")){
                if(r.Length<25 || !r[0].StartsWith("FISH_AREA_") || !MapIndex.IsCode(r[4]))continue;
                int inside=0,outside=0;
                for(int i=22;i+2<r.Length;i+=3){
                    if(!ids.TryGetValue(r[i],out idx) || Number(r[i+1])<=0)continue;
                    if(!r[i+2].Contains("O"))inside|=1<<idx;
                    if(!r[i+2].Contains("S"))outside|=1<<idx;
                }
                if((inside|outside)==0)continue;
                var center=new Spot(0,r[1],r[4],"",Val(r[6]),Val(r[7]),Val(r[8])){Type="水域"};
                double radius=r[5]=="FISH_AREA_CIRCLE"?Val(r[9]):Math.Max(Val(r[9]),Val(r[10]));
                if(!center.Valid || !(radius>0 && radius<500))continue;
                string k=r[4]+"/"+r[6]+"/"+r[7]+"/"+r[8];
                FishingWater water;
                if(!byPoint.TryGetValue(k,out water)){
                    water=new FishingWater{Center=center,Name=r[1],Kind=r[2],Night=r[1].Contains("夜晚") || r[1].Contains("夜间"),Radius=radius,
                        HalfWidth=Val(r[9])*.5,HalfDepth=r[5]=="FISH_AREA_RECTANGLE"?Val(r[10])*.5:0,Turn=Val(r[11])*Math.PI/180,
                        Special=r[0].StartsWith("FISH_AREA_BIG")?"鱼王":r[0].StartsWith("FISH_AREA_QS")?"任务":r[0].StartsWith("FISH_AREA_MONS")?"特殊":""};
                    byPoint.Add(k,water);Waters.Add(water);
                }
                water.Inside|=inside;water.Outside|=outside;water.Mask=water.Inside|water.Outside;
            }
        }
        static readonly Regex Icon=new Regex(@"^\s*#define\s+(ICON3D_\w+)\s+(\d+)\b",RegexOptions.CultureInvariant);
        static readonly Regex Spawn=new Regex(@"^\s*(MONS|OBJ)\s+(?<spawn>""[^""]*""|\S+)\s+(?:""[^""]*""|\S+)\s+(\S+)\s+(\S+)\s+(\S+)\s+(\S+)\s+(\S+)",RegexOptions.CultureInvariant);
        static readonly string[] effects={"斩","打","射"};
        static readonly string[] weakKeys={"ZOKU_WEAK_SLASH","ZOKU_WEAK_CRUSH","ZOKU_WEAK_SHOOT"};
        static Beast BeastRow(string[] row){
            var weak=new List<string>();var status=new List<string>();
            for(int i=63;i<=73;i+=2){
                int at=Array.IndexOf(weakKeys,row[i]);
                if(at>=0)weak.Add(effects[at]);
                if(row[i]=="ZOKU_RIBON")status.Add(Number(row[i+1])==100?"全异常免疫":"异常抗性 "+row[i+1]);
            }
            return new Beast{Id=row[0],Name=row[1].Trim(),Level=Number(row[2]),Stun=Number(row[46]),Weak=string.Join("/",weak),
                Guard=string.Join("  ",Enumerable.Range(0,3).Select(i=>effects[i]+" ×"+row[i+12])),
                Status=status.Count==0?"异常抗性未标注":string.Join("、",status)};
        }
        void ReadSources(string root){
            foreach(var row in Rows(root,"item")){
                if(row.Length<2 || string.IsNullOrWhiteSpace(row[1]))continue;
                int id=Number(row[0]);if(id>0)Items[id]=row[1].Trim();
            }
            var icons=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
            string file=Path.Combine(root,"inc","3dicon.h");
            if(File.Exists(file))foreach(string l in File.ReadLines(file,Encoding.ASCII)){
                var match=Icon.Match(l);if(match.Success)icons[match.Groups[1].Value]=Number(match.Groups[2].Value);
            }
            Func<string,int> icon=k=>{int v;return icons.TryGetValue(k,out v)?v:0;};
            var points=new Dictionary<string,int[]>(StringComparer.OrdinalIgnoreCase);
            foreach(var row in Rows(root,"itempt")){
                if(row.Length<10 || !row[0].StartsWith("IP_"))continue;
                points[row[0]]=new[]{1,6,8}.Where(i=>i==1 || Val(row[i+1])>0)
                    .Select(i=>icon(row[i])).Where(Items.ContainsKey).Distinct().ToArray();
            }
            foreach(var row in Rows(root,"status")){
                if(row.Length<75 || !Regex.IsMatch(row[0],@"^[MB]\d\w*$") || row[1].Length==0)continue;
                var beast=BeastRow(row);
                beast.Drops=new[]{53,57,59,61}.Where(i=>Val(row[i+1])>0).Select(i=>icon(row[i])).Where(Items.ContainsKey).Distinct().ToArray();
                Monsters[beast.Id]=beast;
            }
            foreach(var map in Directory.EnumerateDirectories(Path.Combine(root,"map"),"mp*")){
                string code=Path.GetFileName(map),arg=Path.Combine(map,code+".arg");
                if(!MapIndex.IsCode(code) || !File.Exists(arg) || (File.GetAttributes(map)&FileAttributes.ReparsePoint)!=0)continue;
                var sources=new List<FieldSource>();
                foreach(string line in File.ReadLines(arg,Encoding.ASCII)){
                    if(line.IndexOf("HAGI_",StringComparison.Ordinal)<0 && line.IndexOf("MONS",StringComparison.Ordinal)<0)continue;
                    var m=Spawn.Match(line);
                    if(!m.Success)continue;
                    string id=m.Groups[2].Value.Trim('"'),name;
                    Beast monster=null;int[] drops;
                    if(m.Groups[1].Value=="MONS"){
                        if(!Monsters.TryGetValue(id,out monster))continue;
                        drops=monster.Drops;name=monster.Name;
                    }else{
                        if(!id.StartsWith("HAGI_") || !points.TryGetValue(m.Groups[3].Value,out drops))continue;
                        name="采集点";
                    }
                    var p=new Spot(0,name,code,"",Val(m.Groups[4].Value),Val(m.Groups[5].Value),Val(m.Groups[6].Value)){Type=monster==null?"采集":"魔物",Hanging=id=="HAGI_FALL"};
                    if(!p.Valid)continue;
                    var entry=new FieldSource{Center=p,Spawn=m.Groups["spawn"].Value.Trim('"'),Kind=monster==null?(id=="HAGI_FALL"?"拾取":"采集"):"掉落",Beast=monster,Drops=drops};
                    sources.Add(entry);
                    foreach(int item in drops){
                        List<FieldSource> list;
                        if(!ByItem.TryGetValue(item,out list))ByItem[item]=list=new List<FieldSource>();
                        list.Add(entry);
                    }
                }
                if(sources.Count!=0)Sources[code]=sources;
            }
        }
    }
    internal sealed partial class Workshop {
        Task<FieldCatalog> fieldData;
        internal Task<FieldCatalog> GetFieldCatalog(){
            if(fieldData==null || fieldData.IsFaulted)fieldData=ReadFields();
            return fieldData;
        }
        async Task<FieldCatalog> ReadFields(){
            var index=await LoadSurveyIndex();
            string root=catalog.Root;
            return await Task.Run(()=>new FieldCatalog(root,index));
        }
    }
}
