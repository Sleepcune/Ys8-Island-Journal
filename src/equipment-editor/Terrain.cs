using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Input;

namespace Ys8Gear {
    internal struct Vertex {
        internal double X,Y,Z;
        internal Vertex(double x,double y,double z){X=x;Y=y;Z=z;}
    }
    internal sealed class FloorFace {
        internal Vertex A,B,C;
        internal double Den,Height;
        internal double? At(double x,double y){
            double b=((x-A.X)*(C.Y-A.Y)-(y-A.Y)*(C.X-A.X))/Den;
            double c=((B.X-A.X)*(y-A.Y)-(B.Y-A.Y)*(x-A.X))/Den;
            if(b<-.00001 || c<-.00001 || c+b>1.00001)return null;
            return A.Z+(B.Z-A.Z)*b+(C.Z-A.Z)*c;
        }
    }
    internal static class Terrain {
        // Older VPA9 maps store independent flag streams. Bounds are per chunk.
        static byte[] Legacy(BinaryReader r,int size,int packed){
            if(packed<10 || packed>33554432 || r.ReadInt32()!=size)throw new InvalidDataException();
            int chunks=r.ReadInt32(),pos=0;
            var data=r.ReadBytes(packed-8);
            if(data.Length!=packed-8 || chunks<1 || chunks>2048)throw new InvalidDataException();
            var result=new byte[size];int j=0;
            while(chunks-->0 && pos<size){
                int start=pos,end=j+BitConverter.ToUInt16(data,j);
                if(end>data.Length || end<j+4 || data[j+2]!=0)throw new InvalidDataException();
                int flags=data[j+3],left=8;j+=4;
                Func<int> bit=()=>{
                    if(left==0){flags=BitConverter.ToUInt16(data,j);j+=2;left=16;}
                    int b=flags&1;flags>>=1;left--;return b;
                };
                Func<int,int> take=count=>{int val=0;while(count-->0)val=2*val+bit();return val;};
                while(j<=end && pos<size){
                    if(bit()==0){result[pos++]=data[j++];continue;}
                    bool large=bit()!=0;
                    int back=(large?take(5)*256:0)+data[j++];
                    if(large && back==0)break;
                    if(large && back<=2){
                        int ext=bit(),n=take(4);
                        if(ext!=0)n=n*256+data[j++];
                        n+=14;byte fill=data[j++];
                        if(n>size-pos)throw new InvalidDataException();
                        while(n-->0)result[pos++]=fill;
                    }else{
                        int n=2;
                        while(n<6 && bit()==0)n++;
                        if(n==6)n=bit()==0?14+data[j++]:6+take(3);
                        if(back<1 || back>pos-start || n>size-pos)throw new InvalidDataException();
                        while(n-->0){result[pos]=result[pos-back];pos++;}
                    }
                }
                if(j>end || pos==start)throw new InvalidDataException();
                j=end;
                if(pos<size && data[j++]==0)throw new InvalidDataException();
            }
            if(pos!=size)throw new InvalidDataException();
            return result;
        }
        internal static byte[] Block(BinaryReader r,int size){
            if(size<=0 || size>16777216)throw new InvalidDataException();
            uint kind=r.ReadUInt32();
            if(kind!=0x80000001){
                var merged=new byte[size];int used=0;
                while(used<size){
                    int segment=r.ReadInt32();r.BaseStream.Position-=4;
                    if(segment<1 || segment>size-used)throw new InvalidDataException();
                    Buffer.BlockCopy(Legacy(r,segment,(int)kind),0,merged,used,segment);
                    used+=segment;if(used<size)kind=r.ReadUInt32();
                }
                return merged;
            }
            int count=r.ReadInt32(); r.ReadInt64();
            if(count<1 || count>1024 || r.ReadInt32()!=size)throw new InvalidDataException();
            byte[] output=new byte[size]; int pos=0;
            for(int k=0;k<count;k++){
                int bytes=r.ReadInt32()-4,n=r.ReadInt32(),type=r.ReadInt32();
                if(bytes<0 || bytes>16777216 || n<0 || n>size-pos)throw new InvalidDataException();
                if(bytes>r.BaseStream.Length-r.BaseStream.Position)throw new InvalidDataException();
                int end=pos+n;
                if(type==0){
                    if(n>bytes)throw new InvalidDataException();
                    // Read uncompressed chunks straight into the output. The overview
                    // has 64 of these, each larger than the large object heap threshold.
                    while(pos<end){
                        int read=r.Read(output,pos,end-pos);
                        if(read<=0)throw new InvalidDataException();
                        pos+=read;
                    }
                    if(n!=bytes)r.BaseStream.Position+=bytes-n;
                }else if(type==8){
                    byte[] d=r.ReadBytes(bytes);
                    if(d.Length!=bytes)throw new InvalidDataException();
                    int i=0;
                    while(i<bytes && pos<end){
                        if(bytes-i<2)throw new InvalidDataException();
                        int run=d[i++],offset=d[i++];
                        if(run==0){
                            if(offset>end-pos || offset>bytes-i)throw new InvalidDataException();
                            Buffer.BlockCopy(d,i,output,pos,offset);
                            pos+=offset;i+=offset;
                        }else{
                            int from=pos-offset-1;
                            if(from<end-n || run>=end-pos || i>=bytes)throw new InvalidDataException();
                            for(int t=0;t<run;t++)output[pos++]=output[from++];
                            output[pos++]=d[i++];
                        }
                    }
                    if(pos!=end)throw new InvalidDataException();
                }else throw new InvalidDataException();
            }
            if(pos!=size)throw new InvalidDataException();
            return output;
        }
        static void Mesh(BinaryReader r,List<FloorFace> faces,float[] mat){
            int parts=r.ReadInt32();
            if(parts<1 || parts>512)throw new InvalidDataException();
            var verts=new List<Vertex[]>();
            for(int p=0;p<parts;p++){
                byte[] data=Block(r,r.ReadInt32());
                if(BitConverter.ToInt32(data,0)!=0x43415056)throw new InvalidDataException();
                int count=BitConverter.ToInt32(data,56),bytes=BitConverter.ToInt32(data,60);
                if(count<1 || count>65536 || bytes>data.Length-364 || bytes/count<12 || bytes%count!=0)throw new InvalidDataException();
                int stride=bytes/count;
                var list=new Vertex[count];
                for(int j=0;j<count;j++){
                    int at=364+j*stride;
                    double x=BitConverter.ToSingle(data,at),y=BitConverter.ToSingle(data,at+4),z=BitConverter.ToSingle(data,at+8);
                    list[j]=new Vertex(x*mat[0]+y*mat[4]+z*mat[8]+mat[12],x*mat[1]+y*mat[5]+z*mat[9]+mat[13],x*mat[2]+y*mat[6]+z*mat[10]+mat[14]);
                }
                verts.Add(list);
            }
            foreach(var list in verts){
                int n=r.ReadInt32();
                if(n<1 || n>2000000 || n%3!=0)throw new InvalidDataException();
                byte[] indices=Block(r,2*n);
                for(int j=0;j<n*2;j+=6){
                    Vertex a=list[BitConverter.ToUInt16(indices,j)],b=list[BitConverter.ToUInt16(indices,j+2)],c=list[BitConverter.ToUInt16(indices,j+4)];
                    double dx=b.X-a.X,dy=b.Y-a.Y,dz=b.Z-a.Z,ex=c.X-a.X,ey=c.Y-a.Y,ez=c.Z-a.Z;
                    double det=dx*ey-dy*ex,nx=dy*ez-dz*ey,ny=dz*ex-dx*ez;
                    if(!(Math.Abs(b.X)+Math.Abs(b.Y)+Math.Abs(b.Z)<30000 && Math.Abs(c.X)+Math.Abs(c.Y)+Math.Abs(c.Z)<30000 && det<-.002 && nx*nx+ny*ny<1.35*det*det && Math.Abs(a.X)+Math.Abs(a.Y)+Math.Abs(a.Z)<30000))continue;
                    faces.Add(new FloorFace{A=a,B=b,C=c,Den=det,Height=(a.Z+b.Z+c.Z)/3});
                    if(faces.Count>150000)throw new IOException("当前地图过大。");
                }
            }
        }
        // The Seal Chamber places its pillar pieces through ADDNODE. Only take the top
        // face of the intact collision mesh at the height of the chest.
        static void SealPlatform(string root,string arg,List<FloorFace> floors){
            var path=Path.Combine(root,@"map\addnode\gimobj02.it3");
            if(!File.Exists(path) || !File.Exists(arg))return;
            var pieces=new List<FloorFace>();
            using(var r=new BinaryReader(File.OpenRead(path))){
                string tag="";float[] tr=null;
                while(r.BaseStream.Position+8<=r.BaseStream.Length){
                    int code=r.ReadInt32(),size=r.ReadInt32();long end=r.BaseStream.Position+size;
                    if(size<0 || end>r.BaseStream.Length)return;
                    if(code==0x4f464e49 && size>=128){
                        tag=Encoding.ASCII.GetString(r.ReadBytes(64)).Split('\0')[0];
                        tr=Enumerable.Range(0,16).Select(j=>r.ReadSingle()).ToArray();
                    }
                    if(tag=="ata" && code==0x58415056 && tr!=null){
                        Mesh(r,pieces,tr);if(r.BaseStream.Position!=end)return;break;
                    }
                    r.BaseStream.Position=end;
                }
            }
            foreach(var line in File.ReadLines(arg,Encoding.ASCII)){
                var p=Regex.Split(line.Trim(),@"\s+");
                if(p.Length<8 || p[0]!="ADDNODE" || p[1]!="\"CA_rocks24\"" || p[2]!="\"map/addnode/gimobj02.it3\"")continue;
                double[] xyz=new double[4];
                if(!Enumerable.Range(0,4).All(j=>double.TryParse(p[j+4].TrimEnd('f','F'),System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture,out xyz[j])))continue;
                if(Math.Abs(xyz[0]-12)>4.1 || Math.Abs(xyz[1]-144)>4.1 || xyz[2]!=8 || xyz[3]!=0)continue;
                Func<Vertex,Vertex> move=v=>new Vertex(v.X+xyz[0],v.Y+xyz[1],v.Z+xyz[2]);
                foreach(var a in pieces.Where(x=>Math.Abs(x.Height-4)<.05))
                    floors.Add(new FloorFace{A=move(a.A),B=move(a.B),C=move(a.C),Height=a.Height+xyz[2],Den=a.Den});
            }
        }
        // Region outlines are drawn in 2D world-map units. Never pass these faces to Jump.
        internal static Dictionary<string,List<FloorFace>> WorldZones(string root){
            var table=new Dictionary<string,List<FloorFace>>(StringComparer.OrdinalIgnoreCase);
            string file=Path.Combine(root,@"visual\map\wmaparea.it3");
            if(!File.Exists(file))return table;
            var unit=new float[]{1,0,0,0,0,1,0,0,0,0,1,0,0,0,0,1};
            using(var r=new BinaryReader(File.OpenRead(file))){
                string tag="";var stream=r.BaseStream;
                if(stream.Length>4*1024*1024)throw new InvalidDataException();
                while(stream.Position+8<=stream.Length){
                    int code=r.ReadInt32(),length=r.ReadInt32();
                    long end=stream.Position+length;
                    if(length<0 || end>stream.Length)throw new InvalidDataException();
                    if(code==0x4f464e49)tag=Encoding.ASCII.GetString(r.ReadBytes(Math.Min(length,64))).Split('\0')[0];
                    if(code==0x58415056 && Regex.IsMatch(tag,@"^(?:f|mp)[a-zA-Z0-9]{3,9}$")){
                        var set=new List<FloorFace>();
                        Mesh(r,set,unit);
                        if(stream.Position!=end || set.Count>4096 || table.Count>120)throw new InvalidDataException();
                        if(set.Count!=0)table[tag]=set;
                    }
                    stream.Position=end;
                }
            }
            return table;
        }
        // The minimap is a schematic. Use it to suggest a floor, never to write a height.
        internal static Dictionary<string,List<FloorFace>> Trails(string root,MapSheet sheet){
            var paths=new Dictionary<string,List<FloorFace>>(StringComparer.OrdinalIgnoreCase);
            string file=Path.Combine(root,"map","minimap",sheet.Mini+".it3");
            if(!File.Exists(file))return paths;
            var unit=new float[]{1,0,0,0,0,1,0,0,0,0,1,0,0,0,0,1};
            using(var r=new BinaryReader(File.OpenRead(file))){
                int layer=0;
                string tag="";
                var stream=r.BaseStream;
                while(stream.Position+8<=stream.Length){
                    int code=r.ReadInt32(),length=r.ReadInt32();
                    long end=stream.Position+length;
                    if(length<0 || end>stream.Length)throw new InvalidDataException();
                    if(code==0x4f464e49){
                        tag=Encoding.ASCII.GetString(r.ReadBytes(Math.Min(length,64))).Split('\0')[0].ToLowerInvariant();
                        int level;
                        if(tag.StartsWith("layer") && int.TryParse(tag.Substring(5),out level))layer=level-1;
                    }
                    if(code==0x58415056 && layer==sheet.Layer &&
                       ((tag.Length>=6 && tag.StartsWith("mp")) || (sheet.Mini=="mp6301" && tag.StartsWith("start")))){
                        string room=sheet.Mini=="mp6301"?sheet.Scenes.Trim():tag.Substring(0,6);
                        if(tag.StartsWith("mp") && tag.Length>6 && char.IsDigit(tag[6]))room="";
                        if(MapIndex.IsCode(room) && sheet.Includes(room)){
                            var batch=new List<FloorFace>();
                            Mesh(r,batch,unit);
                            if(stream.Position==end && batch.Count>0){
                                List<FloorFace> part;
                                if(!paths.TryGetValue(room,out part))paths.Add(room,part=new List<FloorFace>());
                                part.AddRange(batch);
                            }
                        }
                    }
                    stream.Position=end;
                }
            }
            return paths;
        }

        internal static List<FloorFace> Load(string root,string map){
            if(!Regex.IsMatch(map,@"^mp[0-9]{4}[a-z0-9]*$"))throw new IOException("无法识别地图。");
            var floors=new List<FloorFace>();var secondary=new List<FloorFace>();
            string file=Path.Combine(root,"map",map,map+".it3");
            var arg=Path.Combine(root,"map",map,map+".arg");
            if(File.Exists(arg)){
                var match=Regex.Match(File.ReadAllText(arg,Encoding.ASCII),@"(?i)\[MAP\]\s*(?://[^\r\n]*\s*)*""map/(mp[0-9]{4}[a-z0-9]*)/([a-z0-9_]+\.it3)""");
                if(match.Success)file=Path.Combine(root,"map",match.Groups[1].Value,match.Groups[2].Value);
            }
            // In the five subterranean boss rooms, the arena floor belongs
            // to ca_wall. Accept only horizontal triangles at the scripted floor.
            Spot arena=map.Length==7 && map.EndsWith("9m",StringComparison.Ordinal)?
                Spot.Boxes.FirstOrDefault(p=>p.Map==map && p.Id>=3747 && p.Id<=3751):null;
            using(var r=new BinaryReader(File.OpenRead(file))){
                var stream=r.BaseStream;
                string tag="";float[] transform=null;float[] parent=null;
                while(stream.Position+8<=stream.Length){
                    int code=r.ReadInt32(),length=r.ReadInt32();
                    long end=stream.Position+length;
                    if(length<0 || end>stream.Length)break;
                    if(code==0x4f464e49 && length>=128){tag=Encoding.ASCII.GetString(r.ReadBytes(Math.Min(length,64))).Split('\0')[0].ToUpperInvariant();
                        transform=Enumerable.Range(0,16).Select(i=>r.ReadSingle()).ToArray();
                        if((map=="mp6305" || map=="mp6308") && tag==map.ToUpperInvariant())parent=transform;
                    }
                    if((code==0x58415056 || code==0x39415056) && transform!=null && (tag.StartsWith("CA") || tag.StartsWith("_CA") || tag.StartsWith("CY_")) && !tag.Contains("TOP") && (!tag.Contains("WALL") || ((map=="mp1304" || map=="mp6561" || arena!=null) && tag=="CA_WALL"))){
                        var batch=new List<FloorFace>();
                        try{
                            // VPAX field meshes are baked in world space except the vertically stacked tower floors.
                            var matrix=code==0x39415056 || map.StartsWith("mp632",StringComparison.Ordinal)?transform:
                                new float[]{1,0,0,0,0,1,0,0,0,0,1,0,0,0,0,1};
                            if(parent!=null){
                                matrix=(float[])matrix.Clone();
                                for(int i=12;i<15;i++)matrix[i]+=parent[i];
                            }
                            Mesh(r,batch,matrix);
                            if(arena!=null && tag=="CA_WALL")
                                batch.RemoveAll(t=>Math.Abs(t.A.Z-arena.Z)>.05 || Math.Abs(t.B.Z-arena.Z)>.05 ||
                                    Math.Abs(t.C.Z-arena.Z)>.05 || Math.Abs((t.A.Y+t.B.Y+t.C.Y)/3-arena.Y)>43);
                            if(stream.Position==end)(tag.StartsWith("CY")?secondary:floors).AddRange(batch);
                        }catch(InvalidDataException){}catch(IndexOutOfRangeException){}catch(ArgumentException){}
                    }
                    stream.Position=end;
                }
            }
            if(floors.Count==0)floors=secondary;
            if(map=="mp6522m")SealPlatform(root,arg,floors);
            if(floors.Count==0)throw new IOException("本场景没有可识别的地形，可用已记录的标记。");
            return floors.OrderBy(f=>f.Height).ToList();
        }
        internal static List<double> Levels(IEnumerable<FloorFace> mesh,double x,double y){
            var z=new List<double>();
            foreach(var f in mesh){
                var v=f.At(x,y);
                if(!v.HasValue || Math.Abs(v.Value)>=10000 || Double.IsNaN(v.Value))continue;
                bool duplicate=false;
                for(int k=0;k<z.Count;k++)if(Math.Abs(z[k]-v.Value)<.25){duplicate=true;break;}
                if(!duplicate)z.Add(v.Value);
            }
            if(z.Count>1)z.Sort((a,b)=>b.CompareTo(a));return z;
        }
    }
}
