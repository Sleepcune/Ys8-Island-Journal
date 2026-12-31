using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace Ys8Gear {
    internal sealed partial class Workshop {
        internal sealed partial class FieldDesk {
            bool Known(string code){return map!=null && (map.Here==code || map.Visited.Contains(code));}
            string Visit(string code){
                return map!=null && map.Here==code?(map.Live?"当前":"存档"):Known(code)?"已到访":"";
            }
            int Rank(Spot p){return map!=null && p.Map==map.Here?0:Known(p.Map)?1:2;}
            string AreaName(string code){
                IslandRoom room;
                return book.Index.Rooms.TryGetValue(code,out room)?room.Area.Title:book.Index.Get(code).Title;
            }
            static Entry Item(object value,string title,string tag,string note){
                return new Entry{Title=title,Tag=tag,Note=note,Link=value};
            }
            string[] MarkGroups(){
                groupOptions=new[]{"所有分组","仅收藏","未分组"}.Concat(host.bookmarks.Select(p=>p.Group)
                    .Where(g=>g.Length>0).Distinct().OrderBy(s=>s).Select(s=>"组 · "+s)).ToArray();
                return groupOptions;
            }
            void RefreshGroups(){
                string old=filterMark;
                setting=true;
                try{
                    filter.ItemsSource=MarkGroups();
                    filter.SelectedIndex=Math.Max(0,Array.IndexOf(groupOptions,old));
                }finally{setting=false;}
            }
            void Capture(){
                if(host.ObserveOnly || !Game || mode!=3 || host.pending!=null)
                    throw new IOException("请先选择当前游戏。");
                host.RecordPosition(false);
                var added=host.selectedMark;
                query.Clear();debounce.Stop();
                filterMark="";RefreshGroups();RenderRows();
                master.SelectedItem=master.Items.Cast<Entry>().FirstOrDefault(q=>q.Link==added);
                if(master.SelectedItem!=null)master.ScrollIntoView(master.SelectedItem);
            }
            void SaveNote(){
                if(selected==null || selected.Pin==null || mode!=3 || host.ObserveOnly)return;
                var saved=selected.Pin;
                host.UpdateNote(saved,group.Text,memo.Text,tint.SelectedIndex,star.IsChecked==true);
                filterMark="";RefreshGroups();RenderRows();
                master.SelectedItem=master.Items.Cast<Entry>().FirstOrDefault(q=>q.Link==saved);
                host.Say("已保存标记。");
            }
            void BuildFish(){
                fishes.Children.Clear();fishActions.Children.Clear();
                var buttons=Row("*,*,*,*",B("查缺",()=>SetMask(FishPlans.Missing(snapshot),false)),
                    B("全部",()=>SetMask(FishPlans.All,true)),B("鱼王",()=>SetMask(FishPlans.Kings,true)),B("清空",()=>SetMask(0,true)));
                foreach(var b in buttons.Children.OfType<Button>()){b.FontSize=13;b.Height=28;b.Padding=new Thickness(1);}
                fishActions.Children.Add(buttons);
                for(int i=0;i<28;i++){
                    int bit=1<<i;
                    var c=species[i]=Check(book.Fish[i]);c.FontSize=14;c.MinHeight=26;
                    c.Click+=(s,e)=>SetMask(c.IsChecked==true?EffectiveMask|bit:EffectiveMask&~bit,true);
                    var just=B("单选",()=>SetMask(bit,true));just.Height=24;just.FontSize=12;just.Padding=new Thickness(1);just.BorderThickness=new Thickness(0);
                    just.ToolTip="只查 "+book.Fish[i];
                    var line=Row("*,42",c,just);line.Margin=new Thickness(0,0,3,3);fishes.Children.Add(line);
                }
            }
            void DefaultMask(){
                int gap=FishPlans.Missing(snapshot);
                mask=mode==0 && first>0 && first<=28?1<<(first-1):gap==0?FishPlans.All:gap;
                if(mode==0){specified=first!=0;first=0;}
            }
            void SetMask(int bits,bool manual){
                mask=bits;specified=manual;query.Clear();debounce.Stop();RenderRows();
            }
            int EffectiveMask;
            void FishRows(string search){
                int match=0;
                for(int i=0;i<28;i++)if(search!="" && FieldCatalog.Fits(book.Fish[i],search))match|=1<<i;
                EffectiveMask=match!=0?match:mask;
                for(int i=0;i<28;i++){
                    var box=species[i];int flag=1<<i;
                    bool have=snapshot!=null && fishHeld[i]>0;
                    box.IsChecked=(EffectiveMask&flag)!=0;
                    box.Foreground=Editor.ColorOf(have?"#68828D":"#155068");
                    box.Content=book.Fish[i]+(have?"  · "+fishHeld[i]:"");
                    box.ToolTip=(i>=24?"鱼王   ":"")+(snapshot==null?"未读图鉴":have?"已钓 "+fishHeld[i]+" 条":"尚未钓到");
                    ((FrameworkElement)fishes.Children[i]).Visibility=match==0 || (match&flag)!=0?Visibility.Visible:Visibility.Collapsed;
                }
                var visited=map==null?null:new HashSet<string>(map.Visited);
                if(visited!=null)visited.Add(map.Here);
                var checkedOnly=shore.IsChecked==true;
                if(checkedOnly && banks==null){
                    FillPlaces(new List<Entry>());middleHead.Text="正在核对岸边…";status.Text="可随时关闭「有岸边」";
                    CheckBanks();return;
                }
                var rows=FishPlans.Options(book,EffectiveMask,visited,seen.IsChecked==true,filter.SelectedIndex==1,
                    match==0?search:"",filter.SelectedIndex>=2?filter.SelectedIndex:0,checkedOnly?banks:null);
                if(only.IsChecked==true)rows=FishPlans.Itinerary(rows);
                int covered=rows.Aggregate(0,(a,w)=>a|w.Mask);
                leftHead.Text=(snapshot==null?"目标鱼种":"图鉴  "+snapshot.FishCount+" / 28")+"     已选 "+FishPlans.Count(EffectiveMask);
                int gap=EffectiveMask&~covered;
                status.Text=gap==0?(snapshot==null?"可单选鱼种查看钓区":"点击查缺恢复图鉴筛选"):"筛选外 "+FishPlans.Count(gap)+" 种";
                status.ToolTip=gap==0?null:book.FishNames(gap);
                var options=new List<Entry>();
                int current=0;
                foreach(var room in rows.OrderByDescending(m=>map!=null && m.Map==map.Here)){
                    current++;
                    var peers=book.Waters.Where(n=>n.Center.Map==room.Map).ToArray();
                    foreach(var w in room.Waters.OrderByDescending(v=>FishPlans.Count(v.Mask&EffectiveMask))){
                        int bits=w.Mask&EffectiveMask;
                        string label=w.Name.Split('‧')[0].Replace("（夜晚）","")+(peers.Length>1?"  · "+(1+Array.IndexOf(peers,w)):"");
                        string info=string.Join(" · ",new[]{Visit(room.Map),w.Special,w.Kind,w.Night?"夜晚":"",book.FishNames(bits)}.Where(s=>s!=""));
                        var e=Item(w,(only.IsChecked==true?current+". ":"")+label,FishPlans.Count(bits)+" 种",info);
                        e.Pin=w.Center;e.Water=w;e.Details=w.Cast(bits,book.Fish);
                        options.Add(e);
                    }
                }
                middleHead.Text=(only.IsChecked==true?"最少 ":"")+rows.Length+" 场景   ·   "+(only.IsChecked==true?"建议 ":"")+options.Count+" 钓区";
                FillPlaces(options);
            }
            IEnumerable<FieldSource> ByDrop(int id){
                return book.ByItem[id].Where(v=>(seen.IsChecked!=true || Known(v.Center.Map)) &&
                    (filter.SelectedIndex==1?v.Beast==null:filter.SelectedIndex==2?v.Beast!=null:true));
            }
            static bool SameItem(object a,object b){
                if(Equals(a,b))return true;
                if(a is SurveyLeg && b is SurveyLeg)return ((SurveyLeg)a).Zone==((SurveyLeg)b).Zone;
                var before=a as FieldSource[];var after=b as FieldSource[];
                return before!=null && after!=null && before.Length>0 && after.Length>0 && before[0].Beast==after[0].Beast;
            }
            void RenderRows(){
                if(book==null || setting)return;
                try{
                    string q=query.Text.Trim();bool visited=seen.IsChecked==true;
                    if(mode==0){FishRows(q);return;}
                    var rows=new List<Entry>();
                    if(mode==1){
                        foreach(int id in book.ByItem.Keys.OrderBy(i=>i)){
                            bool have=snapshot!=null && id<972 && Voyage.Obtained(snapshot,id);
                            if(filter.SelectedIndex==3 && (have || snapshot==null))continue;
                            if(first>0 && first!=id || !FieldCatalog.Fits(book.Item(id)+" "+id,q))continue;
                            var available=ByDrop(id).ToList();
                            if(available.Count==0 && first!=id)continue;
                            int drops=available.Count(s=>s.Beast!=null);
                            rows.Add(Item(id,book.Item(id),have?"已得":"",id+"   ·   采集 "+(available.Count-drops)+"   掉落 "+drops));
                        }
                        leftHead.Text="物品   "+rows.Count;
                        status.Text=first>0 && rows.Count==0?"此物未列入采集或掉落表":"按本机采集与掉落表整理";
                        if(first>0){setting=true;query.Text=first.ToString();setting=false;first=0;}
                    }else if(mode==2){
                        var legs=SurveyLeg.Plan(book,map,snapshot,actor,visited,filter.SelectedIndex,q);
                        int number=0;
                        foreach(var l in legs)rows.Add(Item(l,(++number)+". "+l.Zone.Name,l.Rate,
                            (l.Here?"当前   ":l.Visited?"已访   ":"")+l.Summary));
                        leftHead.Text="建议顺序   "+rows.Count+" 区";
                        status.Text=map==null?"请先选择进度来源":"按到访记录和全岛图距离排序";
                    }else if(mode==3){
                        int k=filter.SelectedIndex;
                        foreach(var p in host.bookmarks.AsEnumerable().Reverse().OrderByDescending(m=>m.Star)){
                            if(!FieldCatalog.Fits(p.SearchMark,q) || visited && !Known(p.Map) || k==1 && !p.Star ||
                               k==2 && p.Group!="" || k>=3 && groupOptions[k]!="组 · "+p.Group)continue;
                            rows.Add(Item(p,(p.Star?"★ ":"")+p.Title,p.Group,p.Page+"  ·  "+(p.Memo==""?p.Map:p.Memo)));
                        }
                        leftHead.Text="标记   "+rows.Count;
                        status.Text=rows.Count==0?"暂无匹配标记":rows.Count(x=>((Spot)x.Link).Star)+" 个收藏    ·    "+(groupOptions.Length-3)+" 个分组";
                    }else{
                        int k=filter.SelectedIndex;
                        var list=book.Sources.Values.SelectMany(s=>s).Where(s=>s.Beast!=null && (!visited || Known(s.Center.Map)))
                            .GroupBy(s=>s.Beast).OrderBy(m=>m.Min(s=>Rank(s.Center))).ThenBy(m=>m.Key.Level);
                        foreach(var a in list){
                            var be=a.Key;
                            if(!FieldCatalog.Fits(be.Id+" "+be.Name+" "+book.DropText(be),q) || k==1 && be.Weak=="" ||
                                k>=2 && !be.Weak.Contains("斩打射".Substring(k-2,1)))continue;
                            rows.Add(Item(a.ToArray(),be.Name,be.Weak==""?"":be.Weak+"弱",be.Id+"   ·   "+book.DropText(be)));
                        }
                        leftHead.Text="魔物   "+rows.Count;
                        status.Text="仅列有地图位置的种类";
                    }
                    object old=master.SelectedItem==null?null:((Entry)master.SelectedItem).Link;
                    setting=true;master.ItemsSource=rows;
                    master.SelectedItem=rows.FirstOrDefault(x=>SameItem(x.Link,old))??rows.FirstOrDefault();
                    setting=false;Details();
                }catch(Exception ex){setting=false;ShowError(ex);}
            }
            Entry Source(FieldSource v){
                var p=v.Center;
                string items=string.Join("、",v.Drops.Select(book.Item));
                string point=actor!=null && actor.Map==p.Map?Bearing(p,actor)+" "+p.Distance(actor).ToString("0.0"):
                    p.X.ToString("0.0")+", "+p.Y.ToString("0.0");
                string visit=Visit(p.Map);
                var entry=Item(v,AreaName(p.Map),point,(visit==""?"":visit+" · ")+v.Kind+"   "+(v.Beast==null?items:v.Beast.Name+"   "+items));
                entry.Pin=p;
                entry.Details=v.Beast==null?v.Kind+"   "+items:v.Beast.Name+"   ·   "+v.Beast.Combat+"\n"+v.Beast.Status+
                    "   ·   眩晕耐性 "+v.Beast.Stun+"\n掉落   "+book.DropText(v.Beast);
                return entry;
            }
            IEnumerable<FieldSource> SceneOptions(IEnumerable<FieldSource> rows){
                var available=rows.OrderBy(p=>Rank(p.Center)).ThenBy(p=>p.Center.Map,StringComparer.Ordinal).ToList();
                var choices=new List<KeyValuePair<string,string>>{new KeyValuePair<string,string>("","全部场景")};
                foreach(var group in available.GroupBy(p=>p.Center.Map)){
                    string name=AreaName(group.Key);
                    choices.Add(new KeyValuePair<string,string>(group.Key,group.Key.Substring(2)+" · "+name));
                }
                if(!choices.Any(p=>p.Key==sceneFilter))sceneFilter="";
                setting=true;
                try{scenes.ItemsSource=choices;scenes.SelectedValue=sceneFilter;scenes.IsEnabled=choices.Count>2;}
                finally{setting=false;}
                return available.Where(v=>sceneFilter.Length==0 || v.Center.Map==sceneFilter);
            }
            void Details(){
                try{
                    var current=master.SelectedItem as Entry;
                    if(mode==0)return;
                    var list=new List<Entry>();
                    if(current!=null){
                        if(mode==3){
                            var mark=(Spot)current.Link;
                            var e=Item(mark,mark.Title,Visit(mark.Map),mark.Page+"   ·   "+mark.Map);
                            e.Pin=mark;e.Details=host.ObserveOnly?mark.Memo:"";list.Add(e);
                        }else if(mode==2){
                            var leg=(SurveyLeg)current.Link;
                            int f=filter.SelectedIndex;
                            if((f==0 || f==1) && leg.MissingCells>0){
                                var focus=Item(leg,leg.Zone.Name,leg.Rate,"尚余 "+leg.MissingCells+" 个探索格");
                                focus.Details="在大地图中查看缺少的探索格，再按地形选点。";list.Add(focus);
                            }
                            if(f==0 || f==2)foreach(var b in leg.Boxes){
                                var e=Item(b,b.RewardLabel,Visit(b.Map),AreaName(b.Map)+"  ·  "+b.Map);e.Pin=b;
                                e.Details=b.Id==3759?"石柱机关需先确认仍然完整。":"请在抵达后自行开箱。";list.Add(e);
                            }
                            if(f==0 || f==3)foreach(var w in leg.Pools){
                                var e=Item(w,w.Name,Visit(w.Center.Map),book.FishNames(w.Mask&leg.HeaderFish));
                                e.Pin=w.Center;e.Water=w;e.Details=w.Cast(leg.HeaderFish,book.Fish);list.Add(e);
                            }
                            if(f==0 || f==4)list.AddRange(leg.Sources.Select(Source));
                            if(list.Count==0 && leg.Blocked>0)status.Text="有 "+leg.Blocked+" 箱等待剧情解锁";
                        }else{
                            var points=mode==1?ByDrop((int)current.Link):(FieldSource[])current.Link;
                            list.AddRange(SceneOptions(points).OrderBy(p=>Rank(p.Center)).ThenBy(p=>p.Beast!=null)
                                .ThenBy(p=>actor!=null && actor.Map==p.Center.Map?p.Center.Distance(actor):0)
                                .ThenBy(p=>p.Center.Map).Select(Source));
                        }
                    }
                    if(current==null && (mode==1 || mode==4))SceneOptions(new FieldSource[0]);
                    middleHead.Text=mode==3?"标记详情":(mode==2?"待收集":"位置")+"   "+list.Count;
                    FillPlaces(list);
                }catch(Exception e){ShowError(e);}
            }
            void FillPlaces(List<Entry> items){
                setting=true;
                var old=selected==null?null:selected.Link;
                places.ItemsSource=items;
                places.SelectedItem=items.FirstOrDefault(x=>SameItem(x.Link,old))??items.FirstOrDefault();
                setting=false;
                if(places.SelectedItem!=null)places.ScrollIntoView(places.SelectedItem);
                Select(places.SelectedItem as Entry);
            }
        }
    }
}
