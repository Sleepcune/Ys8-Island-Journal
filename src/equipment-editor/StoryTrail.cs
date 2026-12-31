using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Ys8Gear {
    // Local connectivity only. An .ent record describes a physical exit, not whether
    // an event, a barrier, or the current party will let the player walk through it.
    internal sealed partial class MapIndex {
        sealed class Exit {
            internal string Next;
            internal int Pair;
            internal double X,Y,Z,Depth,Angle;
        }
        readonly Dictionary<string,Exit[]> exits=new Dictionary<string,Exit[]>();
        Exit[] Connections(string code){
            Exit[] rows;
            if(exits.TryGetValue(code,out rows))return rows;
            var file=Path.Combine(root,"map","entry",code+".ent");
            rows=new Exit[0];
            if(File.Exists(file))try{
                using(var reader=new BinaryReader(File.OpenRead(file))){
                    int n=reader.ReadInt32();
                    if(n<1 || n>256 || reader.BaseStream.Length>1048576)throw new InvalidDataException();
                    byte[] raw=Terrain.Block(reader,n*84);
                    if(reader.BaseStream.Position!=reader.BaseStream.Length)throw new InvalidDataException();
                    rows=new Exit[n];
                    for(int i=0;i<n;i++){
                        int at=i*84;
                        if(BitConverter.ToInt32(raw,at+32)!=1)continue;
                        string next=Encoding.ASCII.GetString(raw,at+64,16).TrimEnd('\0');
                        if(!IsCode(next) || next.Length!=6 || next==code)continue;
                        var row=new Exit{Next=next,Pair=BitConverter.ToInt32(raw,at+80),
                            X=BitConverter.ToSingle(raw,at+36),Y=BitConverter.ToSingle(raw,at+40),
                            Z=BitConverter.ToSingle(raw,at+44),Depth=BitConverter.ToSingle(raw,at+52),
                            Angle=BitConverter.ToSingle(raw,at+60)};
                        if(Math.Abs(row.X)<10000 && Math.Abs(row.Y)<10000 && Math.Abs(row.Z)<10000 &&
                           row.Depth>0 && row.Depth<=12 && Math.Abs(row.Angle)<=6.29)rows[i]=row;
                    }
                }
            }catch(InvalidDataException){rows=new Exit[0];}
            catch(IOException){rows=new Exit[0];}
            catch(ArgumentException){rows=new Exit[0];}
            catch(IndexOutOfRangeException){rows=new Exit[0];}
            return exits[code]=rows;
        }
        internal StoryTrail TrailTo(StoryGoal goal,byte[] markers,string current){
            // Search backwards, accepting only reciprocal active pairs. Stop at the
            // first known scene on a path. Prefer the current room at equal distance.
            var queue=new Queue<AreaInfo[]>();
            queue.Enqueue(new[]{goal.Area});
            var seen=new HashSet<string>{goal.Area.Code};
            StoryTrail best=null;
            while(queue.Count>0 && seen.Count<=128){
                var path=queue.Dequeue();
                if(path.Length>5 || (best!=null && path.Length>=best.Steps.Length))break;
                var links=Connections(path[0].Code);
                for(int i=0;i<links.Length;i++){
                    var edge=links[i];
                    if(edge==null || seen.Contains(edge.Next))continue;
                    var other=Connections(edge.Next);
                    if(edge.Pair<0 || edge.Pair>=other.Length)continue;
                    var back=other[edge.Pair];
                    if(back==null || back.Next!=path[0].Code || back.Pair!=i)continue;
                    var from=Get(edge.Next);
                    if(!from.Regular)continue;
                    seen.Add(from.Code);
                    var steps=new[]{from}.Concat(path).ToArray();
                    if(from.Code!=current && !from.Visited(markers)){queue.Enqueue(steps);continue;}
                    var trail=new StoryTrail(root,goal,steps,back.X,back.Y,back.Z,back.Depth,back.Angle);
                    if(from.Code==current)return trail;
                    if(best==null)best=trail;
                }
            }
            return best;
        }
    }

    internal sealed class StoryTrail {
        internal readonly AreaInfo[] Steps;
        internal readonly Spot Pin;
        readonly string root;
        readonly double depth,angle;
        internal string Label{get{return String.Join("  →  ",Steps.Select(s=>s.Title+" ("+s.Code+")"));}}
        internal StoryTrail(string folder,StoryGoal goal,AreaInfo[] steps,double x,double y,double z,double margin,double heading){
            root=folder;Steps=steps;depth=margin;angle=heading;
            Pin=new Spot(0,"通往"+steps[1].Title+"的路口",steps[0].Code,steps[0].Page,x,y,z){Type="路口",Story=goal,Trail=this};
        }
        internal Spot Approach(List<FloorFace> mesh){
            // Move back along the exit normal into known ground. Require both the
            // local road and the collision mesh. If either is missing, show only a pin.
            var roads=new List<FloorFace>();
            foreach(var sheet in MapSheet.All.Where(s=>s.Page==Pin.Page && s.Includes(Pin.Map))){
                List<FloorFace> room;
                if(Terrain.Trails(root,sheet).TryGetValue(Pin.Map,out room))roads.AddRange(room);
            }
            foreach(double gap in new[]{7.0,9.0,11.0}){
                double distance=depth+gap;
                double x=Pin.X-distance*Math.Sin(angle),y=Pin.Y-distance*Math.Cos(angle);
                var lanes=Terrain.Levels(roads,x,y);
                foreach(double z in Terrain.Levels(mesh,x,y).OrderBy(h=>Math.Abs(h-Pin.Z))){
                    if(Math.Abs(z-Pin.Z)>5 || !lanes.Any(h=>Math.Abs(z-h)<2))continue;
                    var to=new Spot(0,Pin.Title,Pin.Map,Pin.Page,x,y,z){Type=Pin.Type,Story=Pin.Story,Trail=this};
                    if(Landing.Supported(mesh,to) && Landing.Walkable(mesh,x,y,z,Pin.X,Pin.Y,Pin.Z,distance))return to;
                }
            }
            throw new IOException("路口附近的地面无法核对，仅显示入口。请在已到访一侧手动选点。");
        }
    }
}
