using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
namespace Ys8Gear {
    // A spawn or centre in fisharea.csv can be under water, high in the air
    // or inside an object. Such a pin never doubles as a destination.
    internal static class FieldLanding {
        internal static bool Raw(Spot p){
            return p!=null && (p.Type=="水域" || p.Type=="采集" || p.Type=="魔物");
        }
        static bool Close(FloorFace f,double x,double y,double r){
            return Math.Min(f.A.X,Math.Min(f.B.X,f.C.X))<x+r && Math.Max(f.A.X,Math.Max(f.B.X,f.C.X))>x-r &&
                   Math.Min(f.A.Y,Math.Min(f.B.Y,f.C.Y))<y+r && Math.Max(f.A.Y,Math.Max(f.B.Y,f.C.Y))>y-r;
        }
        // Distance from the centre to the perimeter along this ray.
        internal static double Edge(FishingWater water,double bearing){
            if(!water.Rect)return water.Radius;
            return Math.Min(water.HalfWidth/Math.Max(.0001,Math.Abs(Math.Cos(bearing-water.Turn))),
                            water.HalfDepth/Math.Max(.0001,Math.Abs(Math.Sin(bearing-water.Turn))));
        }
        // Limit repeated point tests to triangles touching one eight-unit cell.
        // The index is transient, contains references only, and is discarded
        // before the next water. At the edge use the same barycentric tolerance.
        sealed class Patch {
            const int Width=8;
            readonly int x0,y0,columns,rows;
            readonly List<FloorFace>[] bins;
            readonly List<FloorFace> empty=new List<FloorFace>();
            static int Cell(double p){return (int)Math.Floor(p/Width);}
            internal Patch(Spot p,double r,List<FloorFace> area){
                x0=Cell(p.X-r);y0=Cell(p.Y-r);columns=Cell(p.X+r)-x0+1;rows=Cell(p.Y+r)-y0+1;
                bins=new List<FloorFace>[columns*rows];
                foreach(var f in area){
                    int x1=Math.Max(0,Cell(Math.Min(f.A.X,Math.Min(f.B.X,f.C.X))-.05)-x0);
                    int y1=Math.Max(0,Cell(Math.Min(f.A.Y,Math.Min(f.B.Y,f.C.Y))-.05)-y0);
                    int x2=Math.Min(columns-1,Cell(Math.Max(f.A.X,Math.Max(f.B.X,f.C.X))+.05)-x0);
                    int y2=Math.Min(rows-1,Cell(Math.Max(f.A.Y,Math.Max(f.B.Y,f.C.Y))+.05)-y0);
                    for(int y=y1;y<=y2;y++)for(int x=x1;x<=x2;x++){
                        int i=y*columns+x;
                        if(bins[i]==null)bins[i]=new List<FloorFace>();
                        bins[i].Add(f);
                    }
                }
            }
            internal List<double> Heights(double x,double y){
                int a=Cell(x)-x0,b=Cell(y)-y0;
                var part=(a<0 || b<0 || a>=columns || b>=rows)?null:bins[b*columns+a];
                return Terrain.Levels(part??empty,x,y);
            }
        }
        static bool Pad(Patch mesh,double x,double y,double z,bool shore,double level){
            for(int i=0;i<8;i++){
                double a=i*Math.PI/4,step=shore?1.18:.83;
                var floor=mesh.Heights(x+Math.Cos(a)*step,y+Math.Sin(a)*step);
                if(!floor.Any(h=>Math.Abs(h-z)<.51 && (!shore || h>level+.06)))return false;
                if(floor.Any(h=>h>z+.61 && h<z+2.35 || shore && h<z-.45 && h>level-8))return false;
            }
            return true;
        }
        internal static Spot Find(Spot pin,FishingWater water,List<FloorFace> faces){
            if(!Raw(pin) || !pin.Valid || (water!=null && water.Center!=pin) || (water==null && pin.Type=="水域"))
                throw new IOException("没有可用的参照点。");
            bool shore=water!=null,enemy=pin.Type=="魔物";
            double limit=shore?52:enemy?13:4.5;
            var area=faces.Where(f=>Close(f,pin.X,pin.Y,limit+2)).ToList();
            if(area.Count==0)return null;
            var local=new Patch(pin,limit+2,area);
            double reference=pin.Z;
            if(pin.Hanging){
                var floors=Terrain.Levels(area,pin.X,pin.Y).Where(f=>f<=pin.Z+.2 && f>=pin.Z-7.5).ToArray();
                if(floors.Length==0)return null;
                reference=floors.Max();
            }
            double best=double.PositiveInfinity;
            Spot candidate=null;
            int rays=shore?72:32;
            for(int i=0;i<rays;i++){
                double angle=i*Math.PI*2/rays,ux=Math.Cos(angle),uy=Math.Sin(angle);
                double edge=shore?Edge(water,angle):0;
                double start=shore?Math.Max(edge+1.7,5.2):enemy?6:1.7;
                double end=shore?Math.Min(limit,edge+49):limit;
                double prefer=shore?Math.Max(edge+3.1,10):enemy?9:2.3;
                for(double radius=start;radius<=end;radius+=shore?.82:enemy?.95:.39){
                    double score=Math.Abs(radius-prefer)*(shore?.32:.44);
                    if(score>best)continue;
                    double x=pin.X+ux*radius,y=pin.Y+uy*radius;
                    var levels=local.Heights(x,y);
                    foreach(double z in levels){
                        double h=z-reference;
                        if(shore?(h<.61 || h>9.3):Math.Abs(h)>(enemy?3.8:2.1))continue;
                        double price=score+Math.Abs(h-(shore?1.35:0))*(shore?1:1.5);
                        if(price>=best || levels.Any(k=>k>z+.6 && k<z+2.35 || shore && k<z-.45 && k>pin.Z-8))continue;
                        if(!Pad(local,x,y,z,shore,pin.Z))continue;
                        var p=new Spot(0,shore?"钓点岸边":pin.Title+"附近",pin.Map,pin.Page,x,y,z){Type="落点"};
                        if(!Landing.Supported(area,p))continue;
                        if(shore){
                            // Avoid throwing through an intervening bank or a
                            // higher floor. Docks above the water are valid.
                            bool blocked=false;
                            for(double d=1.5;d<radius-.6;d+=1){
                                var ahead=local.Heights(x-ux*d,y-uy*d);
                                if(ahead.Any(k=>k>z+.72 && k<z+5.5)){blocked=true;break;}
                            }
                            if(blocked)continue;
                        }else if(!enemy && !Landing.Walkable(area,x,y,z,pin.X,pin.Y,reference,radius))continue;
                        best=price;candidate=p;
                    }
                }
            }
            if(candidate!=null)Landing.CheckGround(faces,candidate);
            return candidate;
        }
    }
}
