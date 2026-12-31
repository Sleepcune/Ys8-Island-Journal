using System;
using System.Linq;
using System.Diagnostics;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Text;
using System.Windows.Threading;
using System.Threading;

namespace Ys8Gear {
    // Local integration checks. These use only the supplied game tables and read-only save copies.
    internal static class MapChecks {
        static void Check(bool pass,string text){
            if(!pass)throw new Exception(text);
            Console.WriteLine("PASS "+text);
        }
        static void Measure(string name,int count,Action run){
            run();run();
            var times=new List<double>(count);
            for(int i=0;i<count;i++){
                var watch=Stopwatch.StartNew();run();watch.Stop();times.Add(watch.Elapsed.TotalMilliseconds);
            }
            times.Sort();
            Console.WriteLine("{0} median {1:F2} ms p95 {2:F2} ms",name,times[times.Count/2],times[(int)(times.Count*.95)]);
        }
        [STAThread] public static int Main(string[] args){
            try{
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
                Test(args[0],args[1],args.Contains("--all"));
                if(args.Contains("--saves"))CheckObjectives(args[0],args[Array.IndexOf(args,"--saves")+1]);
                return 0;
            }
            catch(Exception e){Console.WriteLine(e);return 1;}
        }
        // Opt-in only. Report aggregate counts without slot names, user paths or coordinates.
        static void CheckObjectives(string root,string saveRoot){
            var index=new MapIndex(root);
            int saves=0,total=0,resolved=0,volumes=0;
            int unknown=0,trails=0,stages=0;
            foreach(var folder in Directory.GetDirectories(Path.Combine(saveRoot,@"savedata\steamsave"),"data????")){
                var file=Path.Combine(folder,"savedata.dat");
                if(!File.Exists(file))continue;
                var original=new IslandSave(folder);
                var data=original.Raw;
                var markers=new byte[1600*36];
                Buffer.BlockCopy(data,0xc1b0,markers,0,markers.Length);
                int mission=BitConverter.ToInt32(data,0x284c+544*4);
                saves++;
                foreach(var goal in index.Objectives(markers,mission)){
                    total++;
                    if(!goal.StillActive(markers,mission))throw new Exception("incorrect mission binding");
                    var current=Encoding.ASCII.GetString(data,8,16).Split('/')[0];
                    if(!goal.Visited && current!=goal.Area.Code){
                        unknown++;
                        var trail=index.TrailTo(goal,markers,current);
                        if(trail!=null){
                            trails++;
                            if(trail.Pin.Map==goal.Area.Code || !trail.Pin.RawPin ||
                               (current!=trail.Pin.Map && !trail.Steps[0].Visited(markers)))throw new Exception("route skips a visit");
                            var known=Terrain.Load(root,trail.Pin.Map);
                            Spot approach=null;
                            try{approach=Landing.ForPlace(trail.Pin,known);}
                            catch(IOException){Console.WriteLine("No confirmed approach for "+trail.Pin.Map);}
                            if(approach!=null){
                                if(approach.RawPin || approach.Distance(trail.Pin)<6 || approach.Story!=goal)throw new Exception("unsafe exit approach");
                                Landing.CheckGround(known,approach);
                                stages++;
                            }
                        }
                    }
                    var mesh=Terrain.Load(root,goal.Area.Code);
                    Spot dest;
                    try{dest=goal.Approach(mesh);}
                    catch(IOException){continue;} // unresolved height or unsafe margin: preview only
                    Landing.CheckGround(mesh,dest);
                    if(goal.IsTrigger){
                        double dx=dest.X-goal.EventX,dy=dest.Y-goal.EventY;
                        if(dx*dx+dy*dy<=goal.MarginRadius*goal.MarginRadius)throw new Exception("inside event buffer");
                        volumes++;
                    }
                    resolved++;
                }
            }
            Check(stages<=trails && trails<=unknown,"unknown goals "+unknown+"; paths "+trails+"; staging points "+stages);
            Check(saves>0,"historical slots "+saves+"; objectives "+total+"; landings "+resolved+
                "; outside event buffers "+volumes+"; preview only "+(total-resolved));
        }
        static void Loaded(MapPanel panel){
            var sw=Stopwatch.StartNew();
            while(panel.PaperImage==null && panel.Sheet!=null && sw.ElapsedMilliseconds<5000){
                panel.Dispatcher.Invoke(DispatcherPriority.Background,new Action(()=>{}));Thread.Sleep(4);
            }
        }
        static void Test(string root,string dest,bool full){
            var rooms=new MapIndex(root);
            var forest=rooms.Get("mp2303");var village=rooms.Get("mp1201");
            Console.WriteLine("{0} {1} {2} / {3} {4} {5}",forest.Title,forest.Scene,forest.PageId,village.Title,village.Scene,village.PageId);
            Check(forest.Regular && forest.Scene==32 && forest.PageId==261 && village.Regular && village.Scene==12 && village.PageId==243,"village and jungle route identity");
            Check(!rooms.Get("mp1212").Regular && !rooms.Get("mp1201t1").Regular,"ambiguous interior and event variants blocked");
            var old=IslandData.ChestMarks.Where(r=>r[4]>0).Join(Spot.Boxes,r=>r[0],b=>b.Id,(r,b)=>new{Row=r,Box=b}).Where(v=>v.Box.Map.Length==6).ToArray();
            Check(old.All(v=>{var x=rooms.Get(v.Box.Map);return x.Regular && x.Scene==v.Row[4] && x.PageId==v.Row[3];}),"all previous numbered chest scenes");
            var regular=Directory.GetDirectories(Path.Combine(root,"map"),"mp????").Select(Path.GetFileName).Where(s=>s.Length==6 && s.Skip(2).All(char.IsDigit)).Select(rooms.Get).Where(r=>r.Regular).ToArray();
            Console.WriteLine("Scene IDs: "+old.Select(v=>v.Box.Map).Distinct().Count()+" -> "+regular.Length);
            Check(regular.GroupBy(a=>new{a.Scene,a.PageId}).All(g=>g.Count()==1),"unique ordinary scene identities");
            byte[] markers=new byte[1600*36];
            Check(!forest.Visited(markers),"reject unvisited");
            BitConverter.GetBytes(32).CopyTo(markers,28);BitConverter.GetBytes(261).CopyTo(markers,12);
            markers[0]=27;
            Check(!forest.Visited(markers),"completed chest alone cannot prove visit");
            markers[0]=13;
            Check(forest.Visited(markers) && !village.Visited(markers),"matching scene and page required");
            if(full){
                int covered=0,requested=0;
                foreach(var s in MapSheet.All){
                    var traces=Terrain.Trails(root,s);
                    int named=s.Scenes.Trim().Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries).Length;
                    covered+=traces.Count;requested+=named;
                    if(traces.Count<named)Console.WriteLine("TRACES "+s.FileId+" "+traces.Count+"/"+named);
                }
                Check(covered==requested && covered>0,"map road sections "+covered+"/"+requested);
            }
            int decoded=0;
            var pages=new HashSet<string>();
            int totalRooms=0;
            var matched=new HashSet<MapSheet>();
            foreach(var folder in Directory.GetDirectories(Path.Combine(root,"map"),"mp*")){
                var code=Path.GetFileName(folder);
                if(!MapIndex.IsCode(code))continue;
                var scene=rooms.Get(code);
                var entries=MapSheet.All.Where(s=>s.Page==scene.Page && s.Includes(code)).ToArray();
                if(entries.Length==0)continue;
                totalRooms++;
                foreach(var s in entries){matched.Add(s);pages.Add(s.Page);}
            }
            Check(matched.Count==MapSheet.All.Length,"mapped all "+matched.Count+" layers on "+pages.Count+" pages for "+totalRooms+" scene codes");
            Check(MapSheet.All.Any(s=>s.Page==rooms.Get("mp1304t2").Page && s.Includes("mp1304t2")) && !rooms.Get("mp1304t2").Regular,"optional floor can share a drawing without permitting cross-map writes");
            markers[0]=4;
            Check(!forest.Visited(markers),"story icons alone do not unlock routes");
            foreach(var sheet in MapSheet.All.GroupBy(s=>s.FileId).Select(g=>g.First())){
                if(!full && !new[]{"230x","120x","130x1","430x","f001"}.Contains(sheet.FileId))continue;
                BitmapSource image;
                try{image=sheet.Decode(root);}
                catch(Exception ex){Console.WriteLine("DECODE FAILED "+sheet.FileId+" "+ex.Message);continue;}
                if(!image.IsFrozen || image.PixelWidth!=sheet.Width || image.PixelHeight!=sheet.Height)throw new Exception("Invalid sheet size");
                decoded++;
            }
            Check(decoded==(full?MapSheet.All.Select(x=>x.FileId).Distinct().Count():5),"decode "+decoded+" distinct local maps");
            foreach(var code in new[]{"mp1201","mp2303","mp1304","mp4308","mp2305"}){
                var area=rooms.Get(code);

                var mesh=Terrain.Load(root,code);
                var panel=new MapPanel{Faces=mesh};
                var timer=Stopwatch.StartNew();
                panel.OfferSheets(root,area);Loaded(panel);
                Console.WriteLine("OPEN {0} {1:F2} ms",code,timer.Elapsed.TotalMilliseconds);
                Check(panel.ShowingPaper && panel.Roads!=null,code+" decoded with scene roads");
                Console.WriteLine("{0}: {1} terrain, {2} road triangles",code,mesh.Count,panel.Roads.Count);
                panel.Fit();
                if(code=="mp2303"){
                    var spot=rooms.Places.First(a=>a.Type=="传送点" && a.Map==code);
                    var lane=panel.Options(code,mesh,spot.X,spot.Y,spot.Z);
                    Check(lane.Any(v=>Math.Abs(spot.Z-v.Z)<.7),code+" reference crystal on road");
                    string file=Path.Combine(root,@"Ys8-ModProject\equipment\locations.txt");
                    if(File.Exists(file)){
                        int tested=0;
                        foreach(var line in File.ReadLines(file)){
                            var f=line.Split('\t');
                            if(f.Length!=5 || f[0]!=code)continue;
                            double x,y,z;var culture=System.Globalization.CultureInfo.InvariantCulture;
                            var style=System.Globalization.NumberStyles.Float;
                            if(!double.TryParse(f[2],style,culture,out x)||!double.TryParse(f[3],style,culture,out y)||!double.TryParse(f[4],style,culture,out z))continue;
                            try{
                                var selected=panel.Options(code,mesh,x,y,z);
                                if(selected.Length==0 || !(Math.Abs(selected[0].Z-z)<.4))continue;
                                Landing.CheckGround(mesh,selected[0]);tested++;
                                Console.WriteLine("MARK delta {0:F4} floors {1} -> {2}",Math.Abs(selected[0].Z-z),Terrain.Levels(mesh,x,y).Count,selected.Length);
                            }catch(IOException){Console.WriteLine("Optional mark is outside supported ground");}
                        }
                        Console.WriteLine("Local jungle marks passing height and edge checks "+tested);
                    }
                }
                var size=new Size(600,540);
                panel.Measure(size);panel.Arrange(new Rect(size));panel.UpdateLayout();
                var p=new Point(267,246);
                var at=panel.World(p);
                panel.ZoomAt(p,3.5);
                Check((panel.World(p)-at).Length<.0001 && (panel.ToPoint(at.X,at.Y)-p).Length<.0001,code+" cursor anchored");
                panel.Fit();
                var target=new RenderTargetBitmap(600,540,96,96,PixelFormats.Pbgra32);
                int n=0;
                Measure(code+" with paper",14,()=>{
                    panel.Enlarge((n++%2==0)?1.3:1/1.3);panel.Arrange(new Rect(size));panel.UpdateLayout();target.Clear();target.Render(panel);
                });
                var encoder=new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(target));
                using(var stream=File.Create(Path.Combine(dest,code+".png")))encoder.Save(stream);
                if(code=="mp1304"){
                    var lower=Spot.Boxes.First(t=>t.Id==3049);
                    int manualChanges=0;
                    panel.ChangedSheet=()=>manualChanges++;
                    panel.Reveal(lower);Loaded(panel);
                    Check(panel.Sheet.Layer==1,"chest selects lower floor");
                    panel.Reveal(Spot.Boxes.First(t=>t.Id==3046));Loaded(panel);
                    Check(panel.Sheet.Layer==0,"chest selects upper floor");
                    Check(manualChanges==0,"automatic target centering does not clear the highlighted point");
                }
                panel.SheetPicker.SelectedIndex=panel.SheetPicker.Items.Count-1;
                Check(panel.Sheet==null && panel.PaperImage==null && panel.Paths==null && panel.ScaleText.Text!="载入中",code+" release texture on terrain");
                panel.OfferSheets(root,area);panel.UnloadGround();Loaded(panel);
                Check(panel.PaperImage==null && panel.Roads==null && panel.Faces.Count==0,code+" cancel obsolete sheet");
                if(code=="mp1201"){
                    panel.OfferSheets(dest,area);Loaded(panel);
                    Check(panel.PaperImage==null && panel.Sheet==null && panel.ScaleText.Text!="载入中","failed decode goes back to terrain");
                }
            }
        }
    }
}
