using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Diagnostics;

namespace Ys8Gear
{
    internal sealed class IslandSave
    {
        internal readonly byte[] Raw;
        internal readonly string Folder;
        internal static readonly int[] CampIds={1205,1206,1207,1208,1213,1215,1216,1217,1218,1219,1220,1221,1222,1223,1224};
        internal static readonly string[] Facilities={"锻造所","道具店","诊疗所","厨房","聚落","造船所","农场","农场围栏","许愿树","帕罗栖木","营地室内","床铺","布帘","裁缝铺","防卫栅栏"};
        // First four bounds from tes1201b.scp, remaining display levels from mp1201.scp.
        internal static readonly int[] Ranges={5,4,5,4,7,10,3,3,4,1,3,2,1,2,2};
        internal const int FlagBase=0x284c;
        internal static int Flag(int index){return FlagBase+index*4;}
        internal int Get(int id){return BitConverter.ToInt32(Raw,Flag(id));}
        internal static void Verify(byte[] b,bool update){
            if(b.Length!=819200 || BitConverter.ToUInt32(b,0)!=0x01002800 || BitConverter.ToUInt32(b,409600)!=0x01002800)
                throw new IOException("存档版本或大小不符。");
            uint a=0,c=0;
            unchecked{
                for(int i=0;i<b.Length-8;i+=4){
                    uint w=BitConverter.ToUInt32(b,i);
                    a+=w;c+=~w;
                }
            }
            if(update){BitConverter.GetBytes(a).CopyTo(b,b.Length-8);BitConverter.GetBytes(c).CopyTo(b,b.Length-4);}
            else if(BitConverter.ToUInt32(b,b.Length-8)!=a || BitConverter.ToUInt32(b,b.Length-4)!=c)
                throw new IOException("存档校验失败，请换一份原档。");
        }
        internal readonly long Manager,World,Actor;
        internal IslandSave(long manager,long world,long actor,bool journeyOnly=false,bool overviewOnly=false){
            Raw=new byte[overviewOnly?Flag(7420):journeyOnly?0x41e0c:819200];Manager=manager;World=world;Actor=actor;
        }
        internal IslandSave(string folder){
            Folder=folder;
            using(var stream=File.OpenRead(Path.Combine(folder,"savedata.dat"))){
                if(stream.Length!=819200)throw new IOException("存档长度与当前游戏版本不符。");
                using(var input=new BinaryReader(stream))Raw=input.ReadBytes(819200);
            }
            Verify(Raw,false);
        }
        // A memory-only snapshot cannot be used as a source slot.
        internal IslandSave(byte[] buffer){
            Raw=(byte[])buffer.Clone();
            Verify(Raw,false);
        }
        static void Give(byte[] b,int id,int amount){
            var s=Stock.ById[id];
            int at=0xb4ec+2*id,was=BitConverter.ToInt16(b,at);
            if(was<0 || was>9999)throw new IOException("物品数量异常："+s.Name);
            int total=Math.Max(was,Math.Min(s.Limit,was+amount));
            BitConverter.GetBytes((short)total).CopyTo(b,at);
            if(total>0)b[0xc0b4+id/4]|=(byte)(1<<(2*(id%4)));
        }
        internal int FishCount{get{return IslandData.Fish.Count(f=>BitConverter.ToUInt16(Raw,0x40138+2*f[0])>0);}}
        internal int ChestCount{get{return IslandData.Chests.Count(c=>c[0]<3700 && (Get(c[0])&0x200000)!=0);}}
        internal int Regions{get{return Enumerable.Range(0,Exploration.Count).Count(i=>(Raw[Exploration.Seals+i/8]&(1<<(i%8)))!=0);}}
        // Open flags and map annotations are separate. Only use empty annotation slots.
        internal static void AddChestIcons(byte[] b,HashSet<int> only=null){
            var free=new Queue<int>();
            var known=new List<int>();
            for(int i=0;i<1600;i++){
                int a=0xc1b0+i*36;
                int kind=BitConverter.ToInt16(b,a);
                if(kind==27)known.Add(a);
                else if(kind==0 && Enumerable.Range(a,36).All(j=>b[j]==0))free.Enqueue(a);
            }
            foreach(var m in IslandData.ChestMarks){
                if(only!=null && !only.Contains(m[0]))continue;
                if(m[3]<0 || m[4]<0 || known.Any(a=>BitConverter.ToInt32(b,a+12)==m[3] &&
                    Math.Abs((long)BitConverter.ToInt32(b,a+4)-m[1])<=1 && Math.Abs((long)BitConverter.ToInt32(b,a+8)-m[2])<=1))continue;
                if(free.Count==0)throw new IOException("地图图标空间不足，请保留原档。");
                int dest=free.Dequeue();
                int[] fields={unchecked((int)0xffff001b),m[1],m[2],m[3],0,0,0,m[4],-1};
                Buffer.BlockCopy(fields,0,b,dest,36);
                BitConverter.GetBytes((float)m[1]).CopyTo(b,dest+20);
                BitConverter.GetBytes((float)m[2]).CopyTo(b,dest+24);
                known.Add(dest);
            }
        }
        internal static void MarkChest(byte[] b,int[] c,bool reward){
            int mark=BitConverter.ToInt32(b,Flag(c[0]));
            if((mark&0x200000)!=0)return;
            if(mark!=0 && ((mark&1023)!=c[1] || (mark>>20)!=0x400))
                throw new IOException("宝箱记录不匹配，编号 "+c[0]+"。");
            int qty=mark==0?c[2]:(mark>>10)&1023;
            if(qty<=0 || qty>999)throw new IOException("宝箱数量异常。");
            if(reward)Give(b,c[1],qty);
            BitConverter.GetBytes(0x40300000|c[1]).CopyTo(b,Flag(c[0]));
        }
        internal static void Catch(byte[] b,int[] f){
            int n=f[0],at=0x40138+2*n;
            if(BitConverter.ToUInt16(b,at)!=0)return;
            BitConverter.GetBytes((ushort)1).CopyTo(b,at);
            BitConverter.GetBytes((ushort)f[1]).CopyTo(b,0x402f8+n*8);
            BitConverter.GetBytes((ushort)f[2]).CopyTo(b,0x409f8+n*2);
            b[0xc0b4+f[3]/4]|=(byte)(1<<(2*(f[3]%4)));
        }
        internal byte[] Build(bool map,bool chest,bool extra,bool fish,bool supplies,Dictionary<int,int> camp){
            // The second half is a separate retry snapshot. Preserve it byte for byte.
            byte[] b=(byte[])Raw.Clone();
            foreach(var change in camp){
                int i=Array.IndexOf(CampIds,change.Key);
                if(i<0 || change.Value<0 || change.Value>Ranges[i])throw new IOException("设施等级越界。");
                BitConverter.GetBytes(change.Value).CopyTo(b,Flag(change.Key));
            }
            if(supplies)foreach(var s in IslandData.Goods.Where(x=>x.Group=="村落素材" || x.Group=="食材" || x.Id==628))
                Give(b,s.Id,s.Limit);
            if(map)Exploration.Fill(b);
            if(chest || extra)foreach(var c in IslandData.Chests){
                if(!(c[0]<3700?chest:extra))continue;
                MarkChest(b,c,true);
            }
            if(chest)AddChestIcons(b);
            if(fish)foreach(var f in IslandData.Fish){
                Catch(b,f);
            }
            if(Raw.SequenceEqual(b))throw new IOException("所选数据没有变化。");
            if(Manager!=0)return b;
            Verify(b,true);
            Verify(b,false);
            return b;
        }
        static void Offline(){
            var games=Process.GetProcessesByName("ys8");
            foreach(var game in games)game.Dispose();
            if(games.Length>0)throw new IOException("请退出游戏后再创建新存档，原档不会改动。");
        }
        internal string Publish(byte[] b){
            if(Manager!=0)throw new IOException("请先选择存档。");
            return PublishTo(b,Directory.GetParent(Folder).FullName,false);
        }
        internal string PublishTo(byte[] b,string root,bool archive){
            if(Manager!=0)throw new IOException("请先选择存档。");
            Offline();
            Verify(b,false);
            if((File.GetAttributes(root)&FileAttributes.ReparsePoint)!=0)throw new IOException("存档目录不能为链接。");
            string dest=Enumerable.Range(1,254).Select(n=>Path.Combine(root,"data"+n.ToString("0000")))
                .FirstOrDefault(d=>!Directory.Exists(d) && !File.Exists(d));
            if(dest==null)throw new IOException("没有空存档槽。");
            string temp=Path.Combine(root,"ys8_pending_"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temp);
            try{
                foreach(string name in new[]{"info.txt","icon0.jpg"})File.Copy(Path.Combine(Folder,name),Path.Combine(temp,name));
                if(Get(404)!=BitConverter.ToInt32(b,Flag(404)) || Get(488)!=BitConverter.ToInt32(b,Flag(488)) || Get(559)!=BitConverter.ToInt32(b,Flag(559)))Voyage.Label(Path.Combine(temp,"info.txt"),b);
                string file=Path.Combine(temp,"savedata.dat");
                File.WriteAllBytes(file,b);
                byte[] check=File.ReadAllBytes(file);
                Verify(check,false);
                if(!check.SequenceEqual(b) || !Raw.SequenceEqual(File.ReadAllBytes(Path.Combine(Folder,"savedata.dat"))))
                    throw new IOException("原档已变化或新档校验失败。");
                if(archive){
                    File.Copy(Path.Combine(Folder,"sha256.txt"),Path.Combine(temp,"sha256.txt"));
                    Archive45.Check(temp);
                    File.Delete(Path.Combine(temp,"sha256.txt"));
                }
                Offline();
                Directory.Move(temp,dest);
                return Path.GetFileName(dest);
            }finally{
                if(Directory.Exists(temp)){
                    foreach(string name in new[]{"info.txt","icon0.jpg","savedata.dat"})File.Delete(Path.Combine(temp,name));
                    Directory.Delete(temp);
                }
            }
        }
    }
}
