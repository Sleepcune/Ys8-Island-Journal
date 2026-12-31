using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Ys8Gear {
    // Reads the game's own tables and an isolated save. All test edits are
    // made on in-memory copies, never on a character or a save file.
    internal static class FieldChecks {
        static void Check(bool ok,string what){
            if(!ok)throw new Exception(what);
            Console.WriteLine("PASS "+what);
        }
        static bool Refused(Action work){
            try{work();return false;}catch(IOException){return true;}
        }
        static int Coverage(IEnumerable<FishRoom> rooms){return rooms.Aggregate(0,(a,r)=>a|r.Mask);}
        static FloorFace Sheet(double height){
            return new FloorFace{A=new Vertex(-180,-180,height),B=new Vertex(180,-180,height),
                C=new Vertex(0,180,height),Den=129600,Height=height};
        }
        static void Water(FieldCatalog book,string game){
            int all=FishPlans.All;
            Check(book.Issues.Length==0 && book.Waters.Count==165,"165 merged fishing waters");
            Check(book.Fish.Distinct().Count()==28 && !book.Fish.Any(n=>n.StartsWith("鱼种 ")),"28 local species");
            var pool=FishPlans.Options(book,all,null,false,false,"");
            Check(pool.Length==87 && Coverage(pool)==all && pool.Sum(r=>r.Waters.Length)==book.Waters.Count,"87 scenes cover 28 species");
            Check(book.Waters.All(w=>w.Mask!=0 && w.Mask==(w.Inside|w.Outside) && FieldLanding.Raw(w.Center)),"fish shadow flags preserved");
            var example=new FishingWater{Inside=3,Outside=6};
            var desc=example.Cast(7,book.Fish);
            Check(desc.Contains("鱼影内   "+book.Fish[0]) && desc.Contains("鱼影外   "+book.Fish[2]) && desc.Contains("内外均可   "+book.Fish[1]),"shadow inside, outside and both");
            var open=FishPlans.Fewest(pool);
            Check(open.Length==4 && Coverage(open)==all,"exact four scene plan");
            Check(!pool.Any(a=>pool.Any(b=>pool.Any(c=>(a.Mask|b.Mask|c.Mask)==all))),"independent exhaustive lower bound");
            var trials=new Random(5661);
            bool exact=true;
            for(int t=0;t<80;t++){
                var sub=pool.OrderBy(x=>trials.Next()).Take(9).Select(x=>new FishRoom{
                    Mask=x.Mask&trials.Next(),Penalty=trials.Next(100)}).ToArray();
                var best=FishPlans.Fewest(sub);
                int goal=Coverage(sub),price=best.Length*1000+best.Sum(x=>x.Penalty);
                if(Coverage(best)!=goal)exact=false;
                for(int m=0;m<512;m++){
                    int cost=0,hits=0;
                    for(int i=0;i<9;i++)if((m&(1<<i))!=0){cost+=1000+sub[i].Penalty;hits|=sub[i].Mask;}
                    if(hits==goal && cost<price)exact=false;
                }
            }
            Check(exact,"80 brute-force route and tie break comparisons");
            Check(FishPlans.Fewest(FishPlans.Options(book,0,null,false,false,"")).Length==0,"empty goal");
            Check(Coverage(FishPlans.Options(book,FishPlans.Kings,null,false,false,""))==FishPlans.Kings && FishPlans.Count(FishPlans.Kings)==4,"all four kings");
            var night=FishPlans.Options(book,all,null,false,false,"",2).SelectMany(r=>r.Waters);
            var day=FishPlans.Options(book,all,null,false,false,"",3).SelectMany(r=>r.Waters);
            Check(night.Any() && night.All(w=>w.Night) && day.All(w=>!w.Night) && night.Count()+day.Count()==book.Waters.Count,"day and night disjoint");
            Check(FishPlans.Options(book,all,null,true,false,"").Length==0,"no false visit without evidence");
            var village=FishPlans.Options(book,all,new HashSet<string>{"mp1201"},true,true,"MP1201").Single();
            Check(village.Ordinary && village.Seen && village.Waters.Length==2,"visit filter and scene code search");
            var wet=village.Waters[0];
            Check(Refused(()=>FieldLanding.Find(wet.Center,null,new List<FloorFace>())) && Refused(()=>FieldLanding.Find(wet.Center,village.Waters[1],new List<FloorFace>())),"water needs its own record");
            Check(FieldLanding.Find(wet.Center,wet,new List<FloorFace>())==null,"no terrain no shore");
            var fake=new FishingWater{Center=new Spot(0,"","mp1201","",0,0,0){Type="水域"},Radius=9};
            var mesh=new List<FloorFace>{Sheet(1.4)};
            Check(FieldLanding.Find(fake.Center,fake,mesh)!=null,"supported flat bank");
            mesh.Add(Sheet(-1));
            Check(FieldLanding.Find(fake.Center,fake,mesh)==null,"overlapping phantom dock rejected");
            mesh[1]=Sheet(2.6);
            Check(FieldLanding.Find(fake.Center,fake,mesh)==null,"low headroom rejected");
            var cancel=new CancellationTokenSource();
            bool stopped=false;
            try{ShoreIndex.Scan(book,s=>{cancel.Cancel();return new List<FloorFace>();},cancel.Token);}catch(OperationCanceledException){stopped=true;}
            Check(stopped,"stop shore scan between waters");
            cancel.Dispose();
            int loads=0;
            var index=ShoreIndex.Scan(book,s=>{loads++;return Terrain.Load(game,s);},CancellationToken.None);
            Check(index.Count==133 && loads==pool.Length,"133 static candidates with one mesh load per scene");
            var safe=FishPlans.Options(book,all,null,false,false,"",0,index);
            var route=FishPlans.Fewest(safe);
            Check(route.Length==5 && Coverage(route)==all && safe.Sum(s=>s.Waters.Length)==index.Count,"five scene shore-only coverage");
            var stops=FishPlans.Itinerary(safe);
            var pins=stops.SelectMany(t=>t.Waters).ToArray();
            Check(stops.Length==route.Length && Coverage(stops)==all && pins.All(index.Includes) &&
                  stops.All(g=>g.Waters.Any() && g.Waters.All(w=>w.Center.Map==g.Map)),"water itinerary preserves scenes and species");
            Check(pins.All(p=>pins.Where(t=>t!=p).Aggregate(0,(b,w)=>b|w.Mask)!=all),"no redundant stops in compact route");
            Console.WriteLine("Itinerary: "+stops.Length+" scenes / "+pins.Length+" waters");
            Check(village.Waters.All(w=>index.Get(w)!=null) &&
                village.Waters.OrderBy(w=>w.Center.X).Select(w=>index.Get(w)).Zip(new[]{-25.23,16.50},(p,x)=>Math.Abs(p.X-x)<.05).All(v=>v),
                "two in-game village banks unchanged");
            Check(book.Waters.Where(index.Includes).All(w=>{
                var p=index.Get(w);var c=w.Center;
                return p.Valid && p.Type=="落点" && p.Map==c.Map && p.Z-c.Z>.6 && p.Z-c.Z<=9.3 && p.Distance(c)<=52.001 &&
                    p.Distance(c)>FieldLanding.Edge(w,Math.Atan2(p.Y-c.Y,p.X-c.X))+1.69;
            }),"all banks above water and beyond rotated boundary");
            Check(book.Waters.Where(w=>!index.Includes(w)).All(w=>index.Get(w)==null),"failed banks never fall back to water coordinates");
            var blocked=ShoreIndex.Scan(book,s=>{throw new IOException();},CancellationToken.None);
            Check(blocked.Count==0 && FishPlans.Options(book,all,null,false,false,"",0,blocked).Length==0,"absent maps leave an empty bank list");
        }
        static byte[] XYZ(float x,float y,float z){
            return BitConverter.GetBytes(x).Concat(BitConverter.GetBytes(y)).Concat(BitConverter.GetBytes(z)).ToArray();
        }
        static void Monsters(FieldCatalog book,string game){
            var all=book.Sources.Values.SelectMany(v=>v).ToArray();
            Check(book.ByItem.Count==86 && all.Count(s=>s.Kind=="采集")==795 && all.Count(s=>s.Kind=="拾取")==113,"86 material groups and 908 field spots");
            Check(book.ByItem.All(k=>book.Items.ContainsKey(k.Key) && k.Value.Distinct().Count()==k.Value.Count && k.Value.All(p=>p.Drops.Contains(k.Key))),"item index agrees with source drops");
            Check(all.Count(s=>s.Beast!=null)==4069 && book.Monsters.Count==244,"monster catalog and scene placements");
            Check(all.All(s=>FieldLanding.Raw(s.Center)),"monster and material markers are never landing destinations");
            var jungle=book.Sources["mp2303"];
            var mesh=Terrain.Load(game,"mp2303");
            var honey=jungle.Where(s=>s.Center.Hanging).Select(s=>FieldLanding.Find(s.Center,null,mesh)).Where(p=>p!=null);
            Check(honey.Any(p=>Math.Abs(p.X-99.14)<.15 && Math.Abs(p.Y-44.53)<.15),"hanging item floor matches field check");
            var at=new Spot(0,"","mp2303","",0,0,0);
            var monster=book.Monsters["M0221"];
            Check(jungle.Any(s=>s.Beast==monster) && book.Sources["mp1102"].Any(s=>s.Beast==book.Monsters["M0107"]),"both observed field species map correctly");
            var valid=XYZ(0,414.62f,289.15f);BitConverter.GetBytes(26).CopyTo(valid,0);
            var xyz=XYZ(3,4,0);
            var reading=LiveGear.DecodeEnemy(monster,at,xyz,valid);
            Check(reading!=null && reading.Level==26 && reading.Species==monster && reading.Distance==5 && reading.Current<reading.Maximum,"focus health, distance and level");
            Check(LiveGear.DecodeEnemy(monster,at,XYZ(float.NaN,1,0),valid)==null && LiveGear.DecodeEnemy(monster,at,XYZ(0,0,97),valid)==null &&
                LiveGear.DecodeEnemy(monster,at,new byte[8],valid)==null,"reject NaN, out of range or short positions");
            foreach(float hp in new[]{float.NaN,float.PositiveInfinity,0f,-5f,500f}){
                BitConverter.GetBytes(hp).CopyTo(valid,8);
                Check(LiveGear.DecodeEnemy(monster,at,xyz,valid)==null,"reject corrupt target HP "+hp);
            }
        }
        static void Travel(FieldCatalog book,string sandbox){
            var folders=Archive45.List(sandbox,false);
            var folder=folders.FirstOrDefault(p=>Path.GetFileName(p)=="data0025")??folders.First();
            var s=new IslandSave(folder);var saved=(byte[])s.Raw.Clone();
            var index=book.Index;
            var at=new Spot(0,"","mp1201","",0,0,0);
            var survey=new IslandSurvey(index,s,at.Map,"test",false);
            var known=SurveyLeg.Plan(book,survey,s,at,true,0,"");
            Check(known.All(t=>t.Visited && t.Sources.Select(v=>v.Center).Concat(t.Pools.Select(v=>v.Center)).Concat(t.Boxes)
                .All(p=>p.Map==at.Map || survey.Visited.Contains(p.Map))),"known route stays in visited rooms");
            Check(known.All(t=>t.Boxes.All(b=>!survey.Open.Contains(b.Id) && !survey.Hidden.Contains(b.Id))),"no opened or locked boxes in plan");
            Check(known.Select(t=>t.Zone).Distinct().Count()==known.Length && !known.SkipWhile(t=>t.Here).Any(t=>t.Here),"regional ordering and uniqueness");
            Check(SurveyLeg.Plan(book,null,null,at,false,0,"").Length==0 && SurveyLeg.Plan(book,survey,s,at,false,0,"_nonexistent_").Length==0,"no invented route without matching data");
            var candidates=Workshop.OtherTreasure(index,survey,at,new HashSet<int>());
            Check(candidates.All(b=>b.Map!=at.Map && b.Id!=3759 && !survey.Hidden.Contains(b.Id) && !survey.Open.Contains(b.Id) && survey.Visited.Contains(b.Map)),"cross-area hunt respects conditions");
            Check(Workshop.OtherTreasure(index,survey,at,new HashSet<int>(candidates.Select(b=>b.Id))).Length==0,"skipped boxes stay skipped");
            Check(Workshop.OtherTreasure(index,survey,new Spot(0,"","mp1102","",1,1,1),new HashSet<int>()).Length==0,"stale current scene cancels hunt");
            Check(saved.SequenceEqual(s.Raw),"route planning is read-only");
            var copy=new IslandSave(saved);
            for(int i=0;i<28;i++)BitConverter.GetBytes((ushort)1).CopyTo(copy.Raw,0x40138+2*FishPlans.Id(i));
            Check(FishPlans.Missing(copy)==0 && SurveyLeg.Plan(book,survey,copy,at,false,3,"").Length==0,"complete book has no fish route");
            for(int i=0;i<28;i++)BitConverter.GetBytes((ushort)0).CopyTo(copy.Raw,0x40138+2*FishPlans.Id(i));
            Check(FishPlans.Missing(copy)==FishPlans.All && FishPlans.Id(23)==24 && FishPlans.Id(24)==26,"fish indices skip non-book entry");
            Check(saved.SequenceEqual(new IslandSave(folder).Raw),"sandbox input unchanged");
        }
        static void Features(){
            var code=BindingKeys.Factory();
            Check(code.Length==26 && code[25]==0,"previous stop is opt-in");
            foreach(int count in new[]{8,18,19,25,26}){
                var old=code.Take(count).ToArray();old[count-1]=66;
                var revised=BindingKeys.Validated(string.Join(" ",old));
                Check(revised!=null && revised.Take(count).SequenceEqual(old) && revised.Length==26,"migrate "+count+" controls");
            }
            code[25]=code[8];
            Check(BindingKeys.Validated(string.Join(" ",code))==null,"reject duplicate previous stop hotkey");
            var q=QuickGrid.Default();
            Check(QuickGrid.Labels.Length==26 && QuickGrid.Icons.Length==QuickGrid.Labels.Length && QuickGrid.Labels.Distinct().Count()==26,"F2 action names and glyphs");
            QuickGrid.Swap(q,1,5);QuickGrid.Swap(q,8,11);
            Check(q[5]==1 && q[1]==5 && q[8]==11 && QuickGrid.Parse(q.Select(n=>n.ToString()).ToArray()).SequenceEqual(q),"swap and serialize quick actions");
            q[0]=q[8];
            Check(QuickGrid.Parse(q.Select(n=>n.ToString()).ToArray()).SequenceEqual(QuickGrid.Default()),"bad quick layout falls back as a unit");
            Check(LiveGear.Rights(true)==0x100010 && (LiveGear.Rights(false)&0x28)==0x28,"observer handle has no write/operation rights");
            int reads=0;
            var cache=new SurfaceCache(k=>{Interlocked.Increment(ref reads);return new List<FloorFace>();});
            var batch=Enumerable.Range(0,12).Select(i=>Task.Run(()=>cache.Get("mp1201"))).ToArray();
            Task.WaitAll(batch);var first=batch[0].Result;
            Check(reads==1 && batch.All(v=>v.Result==first),"parallel preview and confirmation share one surface");
            var second=cache.Get("mp1102");
            cache.Get("mp1201");cache.Get("mp2303");
            Check(cache.Get("mp1201")==first && cache.Get("mp1102")!=second && reads==4,"two-surface LRU");
            cache.Clear();
            Check(cache.Get("mp1201")!=first && Refused(()=>cache.Get("../bad")),"release and reject invalid map code");
            int attempts=0;
            cache=new SurfaceCache(k=>{if(++attempts==1)throw new IOException();return new List<FloorFace>();});
            Check(Refused(()=>cache.Get("mp1201")) && cache.Get("mp1201")!=null && attempts==2,"failed surface can retry");
            var history=Enumerable.Range(0,30).Select(i=>"A_"+i).ToArray();
            Check(Archive45.AtLimit(history) && !Archive45.AtLimit(history.Skip(1).Concat(new[]{"M_demo"})),"manual archives do not occupy automatic slots");
        }
        [STAThread] static int Main(string[] args){
            try{
                Features();
                var map=new MapIndex(args[0]);map.BuildAtlas();
                var book=new FieldCatalog(args[0],map);
                Water(book,args[0]);Monsters(book,args[0]);Travel(book,args[1]);return 0;
            }catch(Exception e){Console.Error.WriteLine(e);return 1;}
        }
    }
}
