using System;
using System.Collections.Generic;
using System.Linq;
namespace Ys8Gear {
    // Collision triangles are immutable after loading. Never cache live permission,
    // current floor, story flags or an arrival decision alongside the triangles.
    internal sealed class SurfaceCache {
        readonly Dictionary<string,Lazy<List<FloorFace>>> cached=new Dictionary<string,Lazy<List<FloorFace>>>();
        readonly LinkedList<string> order=new LinkedList<string>();
        readonly Func<string,List<FloorFace>> read;
        internal SurfaceCache(Func<string,List<FloorFace>> read){this.read=read;}
        internal List<FloorFace> Get(string map){
            if(!MapIndex.IsCode(map))throw new System.IO.IOException("场景编号无效。");
            Lazy<List<FloorFace>> item;
            lock(cached){
                if(!cached.TryGetValue(map,out item)){
                    item=new Lazy<List<FloorFace>>(()=>read(map),true);
                    if(order.Count==2){cached.Remove(order.First.Value);order.RemoveFirst();}
                    cached.Add(map,item);
                }else order.Remove(map);
                order.AddLast(map);
            }
            try{return item.Value;}
            catch{
                lock(cached){
                    Lazy<List<FloorFace>> failed;
                    if(cached.TryGetValue(map,out failed) && item==failed){cached.Remove(map);order.Remove(map);}
                }
                throw;
            }
        }
        internal void Clear(){lock(cached){order.Clear();cached.Clear();}}
    }
    internal sealed partial class Workshop {
        internal readonly SurfaceCache surfaces;
    }
}
