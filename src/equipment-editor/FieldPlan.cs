using System;
using System.Collections.Generic;
using System.Linq;
namespace Ys8Gear {
    // One step is a region, not a claimed walkable path between two points.
    internal sealed class SurveyLeg {
        internal IslandZone Zone;
        internal bool Here,Visited;
        internal Spot[] Boxes;
        internal FishingWater[] Pools;
        internal FieldSource[] Sources;
        internal int MissingCells,HeaderFish,MaterialCount,Blocked;
        internal string Rate;
        internal string Summary{
            get{
                var parts=new List<string>();
                if(MissingCells>0)parts.Add("探索格 "+MissingCells);
                if(Boxes.Length>0)parts.Add("宝箱 "+Boxes.Length);
                if(HeaderFish!=0)parts.Add("鱼种 "+FishPlans.Count(HeaderFish));
                if(MaterialCount!=0)parts.Add("素材 "+MaterialCount);
                if(Blocked!=0)parts.Add("待解锁宝箱 "+Blocked);
                return string.Join("   ",parts);
            }
        }
        internal static SurveyLeg[] Plan(FieldCatalog book,IslandSurvey map,IslandSave data,Spot actor,bool known,int mode,string query){
            if(map==null || data==null)return new SurveyLeg[0];
            int missing=FishPlans.Missing(data);
            var materials=new HashSet<int>(book.ByItem.Keys.Where(i=>i>0 && i<972 && !Voyage.Obtained(data,i)));
            var zones=book.Index.Zones;var list=new List<SurveyLeg>();
            Func<Spot,int> priority=p=>p.Map==map.Here?0:map.Visited.Contains(p.Map)?1:2;
            foreach(var region in zones){
                var rooms=new HashSet<string>(region.Rooms.Select(r=>r.Area.Code));
                bool here=rooms.Contains(map.Here),seen=here || rooms.Overlaps(map.Visited);
                if(known && !seen || !FieldCatalog.Fits(region.Name+" "+region.Page,query) && !region.Rooms.Any(s=>s.Named(query)))continue;
                var step=new SurveyLeg{Zone=region,Here=here,Visited=seen,Rate="—"};
                var grid=region.Grid;
                if(grid!=null && map.Score!=null){
                    step.MissingCells=grid.Count-map.Score.Hits[grid.Page];step.Rate=map.Score.Rate(grid);
                }
                var unopened=region.Rooms.SelectMany(r=>r.Boxes).Where(b=>!map.Open.Contains(b.Id) && (!known || priority(b)<2)).ToArray();
                step.Blocked=unopened.Count(b=>map.Hidden.Contains(b.Id));
                step.Boxes=unopened.Where(b=>!map.Hidden.Contains(b.Id)).OrderBy(priority)
                    .ThenBy(b=>b.Id==3759).ThenBy(b=>actor!=null && b.Map==actor.Map?b.Distance(actor):0).ThenBy(b=>b.Id).ToArray();
                step.Pools=book.Waters.Where(w=>rooms.Contains(w.Center.Map) && (missing&w.Mask)!=0 && (!known || priority(w.Center)<2))
                    .OrderBy(w=>priority(w.Center)).ThenByDescending(w=>FishPlans.Count(missing&w.Mask)).ToArray();
                step.HeaderFish=step.Pools.Aggregate(0,(bits,w)=>bits|w.Mask)&missing;
                step.Sources=rooms.Where(book.Sources.ContainsKey).SelectMany(c=>book.Sources[c])
                    .Where(s=>s.Drops.Any(materials.Contains) && (!known || priority(s.Center)<2))
                    .OrderBy(s=>priority(s.Center)).ThenBy(s=>s.Beast!=null).ToArray();
                step.MaterialCount=step.Sources.SelectMany(s=>s.Drops).Where(materials.Contains).Distinct().Count();
                if(mode==0?step.Summary.Length>0:mode==1?step.MissingCells>0:mode==2?step.Boxes.Length>0:
                   mode==3?step.HeaderFish!=0:step.MaterialCount>0)list.Add(step);
            }
            // Greedy geographic ordering inside visit tiers. Never use world
            // map coordinates as a character destination.
            var anchor=zones.FirstOrDefault(z=>z.Rooms.Any(r=>r.Area.Code==map.Here));
            var route=new List<SurveyLeg>();
            while(list.Count>0){
                var current=anchor;
                var next=list.OrderByDescending(v=>v.Here).ThenByDescending(v=>v.Visited)
                    .ThenBy(v=>current!=null && current.Shape!=null && v.Zone.Shape!=null?(v.Zone.Center-current.Center).LengthSquared:double.MaxValue)
                    .ThenByDescending(v=>v.Boxes.Length+v.MissingCells+v.MaterialCount).ThenBy(v=>v.Zone.Page,StringComparer.Ordinal).First();
                route.Add(next);list.Remove(next);
                if(next.Zone.Shape!=null)anchor=next.Zone;
            }
            return route.ToArray();
        }
    }
}
