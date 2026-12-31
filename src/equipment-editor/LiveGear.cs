using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Microsoft.Win32.SafeHandles;

namespace Ys8Gear
{
    // Only the JP Steam build for which the five slots and all item fields were verified.
    public sealed partial class LiveGear : IDisposable
    {
        internal const string GameHash="9DC6D0E5EEF4EEBA6F776F2DDEF9713F4DA8CD2FF65F7CE77A6B25B702F32E65";
        const int EngineRva=0x4f90c8;
        const int Table=0x2e0b88;
        const int Leader=0x2e61f8;
        const int Equipment=0x37b8;
        const int FirstSlot=0x150;
        const int Stride=0x58;
        const int Weapon=0;
        static readonly int[] WeaponFields={14,28,31,34,29,32,35};
        static readonly int[] OtherFields={14,15};
        static readonly string[] Categories={"武器","防具","腕具","饰品"};
        static readonly Dictionary<int,string> Names=Effects.Codes.ToDictionary(p=>p.Value,p=>p.Key);
        readonly SafeProcessHandle handle;
        readonly long module;
        readonly Catalog catalog;
        readonly Dictionary<int,Gear> disk;
        long engine,table,leader,equipment;
        public readonly List<Gear> Items=new List<Gear>();
        public int[] Worn {get; private set;}
        public bool Active {get {return Worn!=null;}}
        public bool Alive {get {return WaitForSingleObject(handle,0)==258;}}

        [DllImport("kernel32.dll")] static extern SafeProcessHandle OpenProcess(int access,bool inherit,int pid);
        [DllImport("kernel32.dll")] static extern int WaitForSingleObject(SafeProcessHandle h,int timeout);
        [DllImport("kernel32.dll")] static extern bool ReadProcessMemory(SafeProcessHandle h,IntPtr address,byte[] data,IntPtr size,out IntPtr copied);
        [DllImport("kernel32.dll")] static extern bool WriteProcessMemory(SafeProcessHandle h,IntPtr address,byte[] data,IntPtr size,out IntPtr copied);

        public LiveGear(Process game,Catalog source,bool view=false)
        {
            catalog=source;
            string file=Path.Combine(source.Root,"ys8.exe");
            if(!String.Equals(game.MainModule.FileName,file,StringComparison.OrdinalIgnoreCase))
                throw new IOException("请从当前游戏目录打开修改器。");
            using(var sha=SHA256.Create())
            using(var stream=File.OpenRead(file))
                if(BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","")!=GameHash)
                    throw new IOException("游戏版本与实时装备不匹配。");
            module=game.MainModule.BaseAddress.ToInt64();
            disk=source.Items.ToDictionary(g=>g.Id);
            ViewMode=view;
            handle=OpenProcess(Rights(view),false,game.Id);
            if(handle.IsInvalid || game.HasExited)
            {
                handle.Dispose();
                throw new IOException("无法连接游戏。");
            }
        }
        public void Dispose(){try{if(ViewMode)return;if(Armed && Alive)ResetRoute();if(ToolMode!=0 && Alive)try{ToggleTools(0);}catch(IOException){} if(Previewing)RestoreRule();}finally{handle.Dispose();}}

        byte[] Read(long at,int size)
        {
            var bytes=new byte[size];
            IntPtr copied;
            if(at<0x10000 || at>0x7fffffffffff-size ||
                !ReadProcessMemory(handle,new IntPtr(at),bytes,new IntPtr(size),out copied) || copied.ToInt64()!=size)
                throw new IOException("场景正在变化，稍后重试。");
            return bytes;
        }
        long Pointer(long at){return BitConverter.ToInt64(Read(at,8),0);}
        int[] ReadSlots(long record)
        {
            var ids=Read(record+FirstSlot,10);
            var result=new int[5];
            for(int i=0;i<5;i++)result[i]=BitConverter.ToInt16(ids,i*2);
            return result;
        }

        public bool Poll()
        {
            bool wasActive=Active;
            try
            {
                long world=Pointer(module+EngineRva);
                if(world==0)return Clear();
                long current=Pointer(world+Leader);
                long entries=Pointer(world+Table);
                if(current==0 || entries==0)return Clear();
                long record=Pointer(current+Equipment);
                if(record==0)return Clear();
                var slots=ReadSlots(record);
                int index=BitConverter.ToInt32(Read(current+0x3550,4),0)-1;
                if(index<0 || index>=20 || Pointer(world+0x2ebc28+index*0x78)!=current ||
                    BitConverter.ToInt32(Read(current+0x78,4),0)!=1 || !disk.ContainsKey(slots[0]))
                    return Clear();
                for(int i=0;i<5;i++)
                {
                    Gear item;
                    if(slots[i]>0 && (!disk.TryGetValue(slots[i],out item) ||
                        item.Category!=Categories[Math.Min(i,3)]))return Clear();
                }
                bool rebuild=!wasActive || engine!=world || table!=entries;
                bool changed=rebuild || leader!=current || equipment!=record || !Worn.SequenceEqual(slots);
                if(rebuild || leader!=current || equipment!=record){backPlan=null;DiscardIsland();}
                engine=world;
                table=entries;
                leader=current;
                equipment=record;
                Worn=slots;
                if(rebuild)
                {
                    Items.Clear();
                    foreach(var item in catalog.Items)Items.Add(Load(item));
                }
                if(!Current())return Clear();
                return changed;
            }
            catch(IOException)
            {
                Clear();
                throw;
            }
        }
        bool Clear()
        {
            bool changed=Active;
            backPlan=null;DiscardIsland();
            Worn=null;
            Items.Clear();
            return changed;
        }
        bool Current()
        {
            return Active && Alive && Pointer(module+EngineRva)==engine && Pointer(engine+Table)==table &&
                   Pointer(engine+Leader)==leader && Pointer(leader+Equipment)==equipment &&
                   ReadSlots(equipment).SequenceEqual(Worn);
        }
        long Record(Gear g)
        {
            var header=Read(table+g.Id*Stride+0x48,16);
            int category=BitConverter.ToInt32(header,0);
            long at=BitConverter.ToInt64(header,8);
            if(category<Weapon || category>=Categories.Length || Categories[category]!=g.Category ||
                at<0x10000 || (at&3)!=0)
                throw new IOException("装备类型有变化，请重新读档。");
            return at;
        }
        static int[] Stats(Gear g){return g.Weapon?WeaponFields:OtherFields;}
        static byte[] Encode(Gear g,string[] data)
        {
            var fields=new List<int>();
            for(int i=16;i<28;i+=2)
            {
                fields.Add(Effects.Codes[data[i]]);
                fields.Add(int.Parse(data[i+1]));
            }
            foreach(int column in Stats(g))fields.Add(int.Parse(data[column]));
            byte[] bytes=new byte[fields.Count*4];
            Buffer.BlockCopy(fields.ToArray(),0,bytes,0,bytes.Length);
            return bytes;
        }
        Gear Load(Gear source)
        {
            var gear=new Gear {Id=source.Id,Category=source.Category,Name=source.Name,Row=source.Row,
                Original=source.Data,Data=(string[])source.Data.Clone()};
            int[] stats=Stats(source);
            var bytes=Read(Record(source),48+stats.Length*4);
            for(int slot=0;slot<6;slot++)
            {
                int key=BitConverter.ToInt32(bytes,slot*8);
                int value=BitConverter.ToInt32(bytes,slot*8+4);
                string name;
                if(!Names.TryGetValue(key,out name)||!Effects.Valid(name,value) ||
                    ((name=="ZOKU_SCRAPENABLE")!=(source.Data[16+slot*2]=="ZOKU_SCRAPENABLE")))
                    throw new IOException("装备 "+source.Id+" 的效果与版本不匹配。");
                gear.Data[16+slot*2]=name;
                gear.Data[17+slot*2]=value.ToString();
            }
            for(int n=0;n<stats.Length;n++)
            {
                int stat=BitConverter.ToInt32(bytes,48+n*4);
                if(stat < -999 || stat > 9999 || (gear.Weapon && n==0 && stat.ToString()!=source.Data[14]))
                    throw new IOException("装备 "+source.Id+" 的属性异常。");
                gear.Data[stats[n]]=stat.ToString();
            }
            return gear;
        }
        sealed class Change
        {
            public Gear Item;
            public long At;
            public byte[] Before,After;
            public string[] Fields;
        }
        void Check(Change change,byte[] expected)
        {
            if(!Current() || Record(change.Item)!=change.At || !Read(change.At,expected.Length).SequenceEqual(expected))
                throw new IOException("角色或装备已变化，请核对后重试。");
        }
        void Write(Change change,byte[] bytes)
        {
            IntPtr written;
            if(!StoreMemory(new IntPtr(change.At),bytes,new IntPtr(bytes.Length),out written) ||
                written.ToInt64()!=bytes.Length || !Read(change.At,bytes.Length).SequenceEqual(bytes))
                throw new IOException("写入后校验失败，请核对当前数值。");
        }
        // Preserve any existing scene bonus and apply only the change from equipped gear.
        List<Change> SpeedChanges(List<Change> plan){
            const string speed="ZOKU_ABILITY_SPEEDUP";
            var changes=new List<Change>();
            if(!plan.Any(p=>p.Fields.Contains(speed) || p.Item.Data.Contains(speed)))return changes;
            long m=Bag();
            foreach(int index in Party()){
                long actor=ActorAt(index),slot=Pointer(actor+Equipment);
                if(slot!=m+0x1e6e4+index*0x1dc)continue;
                var ids=ReadSlots(slot);int old=0,next=0;
                if(!plan.Any(p=>ids.Contains(p.Item.Id)))continue;
                foreach(int id in ids.Where(v=>v>0)){
                    var item=Items.FirstOrDefault(q=>q.Id==id);
                    if(item==null)throw new IOException("无法核对角色移速。");
                    var data=plan.FirstOrDefault(p=>p.Item.Id==id);
                    var updated=data==null?item.Data:data.Fields;
                    for(int i=16;i<28;i+=2){
                        if(item.Data[i]==speed)old+=int.Parse(item.Data[i+1]);
                        if(updated[i]==speed)next+=int.Parse(updated[i+1]);
                    }
                }
                if(old==next)continue;
                var extra=Read(actor+0x10b0,12);
                for(int i=0;i<12;i+=2)if(extra[i]==51){old+=(sbyte)extra[i+1];next+=(sbyte)extra[i+1];}
                var c=Part(slot+0x13f,new[]{(byte)Math.Max(0,Math.Min(127,next))});
                int actual=c.Before[0];
                int extraSpeed=actual-Math.Min(127,old);
                if(actual>127 || extraSpeed<0)continue;
                if(extraSpeed+next>127)throw new IOException("角色总移速加成超过 127，请降低档位。");
                c.After[0]=(byte)(extraSpeed+next);changes.Add(c);
            }
            return changes;
        }
        public void Apply(Gear item,string[] data)
        {
            if(!Current())throw new IOException("请在稳定的游戏场景中操作。");
            var targets=item==null?Items.Where(g=>g.Modified):new[]{item};
            var plan=new List<Change>();
            foreach(var g in targets)
            {
                if(!Items.Contains(g) || !Current())throw new IOException("请重新选择当前装备。");
                var fields=data??g.Original;
                var part=new Change { Item=g, At=Record(g), Before=Encode(g,g.Data), After=Encode(g,fields), Fields=fields };
                try{Check(part,part.Before);}
                catch(IOException){Clear();throw;}
                plan.Add(part);
            }
            var speed=SpeedChanges(plan);
            var attempted=new Stack<Change>();
            try
            {
                foreach(var part in plan)
                {
                    Check(part,part.Before);
                    attempted.Push(part);
                    Write(part,part.After);
                }
                foreach(var part in plan)Check(part,part.After);
                foreach(var c in speed){
                    if(!Current() || !Read(c.At,1).SequenceEqual(c.Before))continue;
                    attempted.Push(c);
                    Write(c,c.After);
                }
            }
            catch(IOException)
            {
                bool failed=false;
                foreach(var part in attempted)
                {
                    try
                    {
                        if(!Alive || Pointer(module+EngineRva)!=engine || Pointer(engine+Table)!=table ||
                            (part.Item!=null?Record(part.Item)!=part.At:!Current())){failed=true;continue;}
                        var seen=Read(part.At,part.After.Length);
                        if(seen.SequenceEqual(part.Before))continue;
                        if(!seen.SequenceEqual(part.After)){failed=true;continue;}
                        Write(part,part.Before);
                    }
                    catch(IOException){failed=true;}
                }
                Clear();
                if(failed)throw new IOException("部分改动未能确认还原，请重新检查装备。");
                throw;
            }
            foreach(var part in plan)part.Item.Data=part.Fields;
        }
    }
}
