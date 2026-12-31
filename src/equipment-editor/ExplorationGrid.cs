using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Ys8Gear {
    // Steam 9885278 stores a fine footprint bitfield per minimap layer.
    // The survey mask is coarser (4x4 bits per scored cell) and starts at
    // the opposite Y edge. Visibility seals and travel permits are separate.
    internal struct SurveyCell {
        internal readonly int Bit;
        internal readonly byte Layer,Column,Row;
        internal SurveyCell(int bit,int layer,int column,int row){
            Bit=bit;Layer=(byte)layer;Column=(byte)column;Row=(byte)row;
        }
    }
    internal sealed class SurveyRegion {
        internal readonly string Page;
        internal readonly int PageId;
        internal string Title;
        readonly int pitch;
        readonly SurveyCell[] cells;
        internal readonly int Layers;
        internal int Count{get{return cells.Length;}}
        internal readonly int Start,End; // exclusive end in the save bitmap
        internal int Left,Bottom;
        internal bool Located;
        internal SurveyRegion(string page,int id,int width,int layers,SurveyCell[] values){
            Page=Title=page;PageId=id;pitch=width;Layers=layers;cells=values;
            if(cells.Length!=0){Start=cells.Min(c=>c.Bit)>>3;End=(cells.Max(c=>c.Bit)>>3)+pitch*3+1;}
        }
        // The map-range table has world coordinates. Round outward to 25-unit
        // cells. If local metadata disagrees, omit the overlay, never guess.
        internal void Locate(string[] row,int width,int height){
            int x1,x2,y1,y2;
            if(row==null || row.Length<7 || !int.TryParse(row[1],out x1) || !int.TryParse(row[2],out y1) ||
               !int.TryParse(row[4],out x2) || !int.TryParse(row[5],out y2) || x1>=x2 || y1>=y2 ||
               x1< -100000 || x2>100000 || y1< -100000 || y2>100000)return;
            Left=(int)Math.Floor(x1/25.0)*25;Bottom=(int)Math.Floor(y1/25.0)*25;
            Located=(int)Math.Ceiling(x2/25.0)*25-Left==width && (int)Math.Ceiling(y2/25.0)*25-Bottom==height;
        }
        internal IEnumerable<SurveyCell> Missing(bool[] visited,int layer){
            if(!Located || visited.Length!=cells.Length || layer<0 || layer>=Layers)yield break;
            for(int i=0;i<cells.Length;i++)if(!visited[i] && cells[i].Layer==layer)yield return cells[i];
        }
        bool Seen(byte[] raw,int key){
            int p=key>>3,mask=15<<(key&7);
            return ((raw[p]|raw[p+pitch]|raw[p+2*pitch]|raw[p+3*pitch])&mask)!=0;
        }
        internal int Covered(byte[] raw,bool[] visited){
            int hit=0;
            for(int i=0;i<cells.Length;i++)if(visited[i]=Seen(raw,cells[i].Bit))hit++;
            return hit;
        }
        internal int Complete(byte[] raw,int limit){
            if(limit<=0)return 0;
            int count=0;
            foreach(var entry in cells){
                int cell=entry.Bit;
                if(Seen(raw,cell))continue;
                int p=cell>>3;byte mask=(byte)(15<<(cell&7));
                for(int dy=0;dy<4;dy++)raw[p+dy*pitch]|=mask;
                if(++count==limit)break;
            }
            return count;
        }
        internal string Percent(int hit){
            return (hit*1000/Count/10m).ToString("0.0",CultureInfo.InvariantCulture)+"%";
        }
    }

    internal sealed class SurveyScore {
        internal readonly int Total;
        internal readonly Dictionary<string,int> Hits=new Dictionary<string,int>();
        readonly Dictionary<string,bool[]> visited=new Dictionary<string,bool[]>();
        internal IEnumerable<SurveyCell> Missing(SurveyRegion r,int layer){return r.Missing(visited[r.Page],layer);}
        internal SurveyScore(SurveyGrid grid,byte[] raw){
            foreach(var r in grid.Areas){
                var bits=new bool[r.Count];visited.Add(r.Page,bits);
                int seen=r.Covered(raw,bits);Hits.Add(r.Page,seen);Total+=seen;
            }
        }
        internal string Rate(SurveyRegion r){return r==null?"":r.Percent(Hits[r.Page]);}
    }

    internal sealed class SurveyGrid {
        internal const int Total=5495;
        internal readonly SurveyRegion[] Areas;
        internal readonly Dictionary<string,SurveyRegion> Names;
        SurveyGrid(IEnumerable<SurveyRegion> areas){
            Areas=areas.ToArray();Names=Areas.ToDictionary(r=>r.Page);
        }
        internal static string Percent(int hit){
            return (hit*100m/Total).ToString("0.000",CultureInfo.InvariantCulture)+"%";
        }
        // Use the local files only. Fail closed on changed table layout, overlaps,
        // missing pages or an unknown footprint geometry. Browsing stays available.
        internal static SurveyGrid Load(string root,Dictionary<string,int> pages,IEnumerable<string[]> mini,IEnumerable<string[]> definitions,IEnumerable<string[]> ranges){
            var file=new FileInfo(Path.Combine(root,@"text\mapmmsr.dat"));
            if(!file.Exists || file.Length!=9270)return null;
            byte[] src=File.ReadAllBytes(file.FullName);
            if(src.Length!=9270 || BitConverter.ToUInt32(src,0)!=0x52534d4d || BitConverter.ToInt32(src,4)!=65536 ||
                BitConverter.ToInt32(src,8)!=75 || BitConverter.ToInt32(src,12)!=6850 || BitConverter.ToUInt32(src,9266)!=0x464f45)return null;
            // Only the 51 scoring areas in mapainfo precede the smaller side maps.
            var main=new HashSet<string>(definitions.Where(x=>x.Length>=7 && x[0].StartsWith("PAGE_")).Take(51).Select(x=>x[0]));
            if(main.Count!=51 || !main.Contains("PAGE_MP230x") || !main.Contains("PAGE_MP749x"))return null;
            var rows=new Dictionary<int,string[]>();
            foreach(var m in mini){
                int id;
                if(m.Length<3 || !main.Contains(m[0]) || !pages.TryGetValue(m[0],out id))continue;
                if(rows.ContainsKey(id))return null;
                rows.Add(id,m);
            }
            if(rows.Count!=51)return null;
            var bounds=new Dictionary<int,string[]>();
            foreach(var row in ranges){
                int page;
                if(row.Length>0 && int.TryParse(row[0],out page))bounds[page]=bounds.ContainsKey(page)?null:row;
            }
            var used=new HashSet<int>();var list=new List<SurveyRegion>();
            const int body=16+75*32;
            for(int i=0;i<75;i++){
                int at=16+i*32;
                int id=BitConverter.ToInt32(src,at);
                string[] m;if(!rows.TryGetValue(id,out m))continue;
                int layers=BitConverter.ToInt32(src,at+4),w=BitConverter.ToInt32(src,at+8),h=BitConverter.ToInt32(src,at+12);
                int stride=BitConverter.ToInt32(src,at+16),height=BitConverter.ToInt32(src,at+20),size=BitConverter.ToInt32(src,at+24);
                int offset=BitConverter.ToInt32(src,at+28),sheets,n;
                if(!int.TryParse(m[1],out sheets) || !int.TryParse(m[2],out n) || n!=layers || id<1 || id>575 ||
                    n<1 || n>15 || sheets<1 || sheets>32 || id+sheets*n>577 || w<25 || w>2000 || w%25!=0 ||
                    h<25 || h>2000 || h%25!=0 || stride!=(w/25+7)/8 || height!=h/25 || size<1 || size>1000 ||
                    offset<0 || offset>6850-stride*height*n)return null;
                int width=w/25,pitch=(width+1)/2;
                if(height*4*pitch>sheets*128)return null;
                var active=new List<SurveyCell>(size);
                for(int floor=0;floor<n;floor++){
                    int first=id+floor*sheets;
                    for(int j=0;j<sheets;j++)if(!used.Add(first+j))return null;
                    for(int y=0;y<height;y++)for(int x=0;x<width;x++){
                        int pos=body+offset+(floor*height+y)*stride+x/8;
                        if((src[pos]&(1<<(x%8)))==0)continue;
                        int start=Exploration.Offset+32+first*128+(height-1-y)*4*pitch;
                        active.Add(new SurveyCell(start*8+x*4,floor,x,y));
                    }
                }
                if(active.Count!=size)return null;
                var region=new SurveyRegion(m[0],id,pitch,layers,active.ToArray());
                string[] row;
                if(bounds.TryGetValue(id,out row))region.Locate(row,w,h);
                list.Add(region);
            }
            if(list.Count!=51 || list.Sum(z=>z.Count)!=Total || !list.Any(r=>r.PageId==261 && r.Page=="PAGE_MP230x" && r.Count==164))return null;
            return new SurveyGrid(list);
        }
        internal int Project(SurveyScore source,HashSet<string> chosen,int target){
            if(target<0 || target>Total || chosen.Any(x=>!Names.ContainsKey(x)))throw new IOException("探索范围无效。");
            return Math.Max(target,source.Total+chosen.Sum(x=>Names[x].Count-source.Hits[x]));
        }
        internal int Apply(byte[] copy,SurveyScore source,HashSet<string> chosen,int target){
            int expected=Project(source,chosen,target);
            int left=expected-source.Total;
            foreach(var r in Areas.OrderByDescending(x=>chosen.Contains(x.Page)).ThenByDescending(x=>source.Hits[x.Page]>0)){
                if(left==0)break;
                left-=r.Complete(copy,left);
            }
            if(left!=0 || new SurveyScore(this,copy).Total!=expected)throw new IOException("探索格回读与目标不符。");
            return expected;
        }
    }
}
