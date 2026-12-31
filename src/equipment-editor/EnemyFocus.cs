using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using System.Text;
namespace Ys8Gear {
    public sealed partial class LiveGear {
        // Supported Steam build. Match the combat focus to the leader, then
        // to a named spawn in this room. No search across process memory.
        internal BeastReading WatchEnemy(FieldCatalog book,Spot here){
            if(here==null || !Active)return null;
            List<FieldSource> entries;
            if(!book.Sources.TryGetValue(here.Map,out entries))return null;
            long m=Bag(),hero=leader,world=engine,focus=Pointer(m+0x181640);
            if(focus==0 || (focus&7)!=0 || focus!=Pointer(hero+0x8c0) && focus!=Pointer(hero+0x8d0))return null;
            if(Num(focus+0x78)!=4 || Pointer(Pointer(focus)+0x90)!=module+0x48320)return null;
            var label=Read(focus+0x18,32);
            int len=Array.IndexOf(label,(byte)0);
            if(len<=0 || len>=label.Length)return null;
            string name=Encoding.ASCII.GetString(label,0,len);
            var matches=entries.Where(t=>t.Beast!=null && string.Equals(t.Spawn,name,StringComparison.OrdinalIgnoreCase)).Take(2).ToList();
            if(matches.Count!=1)return null;
            var vitals=Read(focus+0x1080,12);
            var xyz=Read(focus+0x400,12);
            if(Pointer(m+0x181640)!=focus || hero!=leader || world!=engine || !Current() || Pointer(module+0x4f90d0)!=m)return null;
            var now=PlayerSpot();if(now==null || now.Map!=here.Map)return null;
            return DecodeEnemy(matches[0].Beast,now,xyz,vitals);
        }
        internal static BeastReading DecodeEnemy(Beast beast,Spot here,byte[] xyz,byte[] vitals){
            if(beast==null || here==null || xyz==null || xyz.Length!=12 || vitals==null || vitals.Length!=12)return null;
            float x=BitConverter.ToSingle(xyz,0),y=BitConverter.ToSingle(xyz,4),z=BitConverter.ToSingle(xyz,8);
            int level=BitConverter.ToInt32(vitals,0);
            float maximum=BitConverter.ToSingle(vitals,4),hp=BitConverter.ToSingle(vitals,8);
            if(level<1 || level>999 || !(hp>0 && maximum>=hp && maximum<1000000000))return null;
            double distance=Math.Sqrt((x-here.X)*(x-here.X)+(y-here.Y)*(y-here.Y)+(z-here.Z)*(z-here.Z));
            if(!(distance<90))return null;
            return new BeastReading{Species=beast,Source="战斗目标",Level=level,Current=hp,Maximum=maximum,Distance=distance};
        }
    }
}
