using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Ys8Gear {
 internal sealed class AchievementCache {
    internal readonly Dictionary<int,bool> Results=new Dictionary<int,bool>();
    internal string Status="本机未找到成就缓存";
    internal int Won { get{return Results.Count(x=>x.Value);} }
    internal string Count {get{return Results.Count==54?Won+" / 54":"未知";}}
    static string Word(BinaryReader b){
        var v=new List<byte>();byte c;
        while((c=b.ReadByte())!=0){if(v.Count>=8192)throw new InvalidDataException();v.Add(c);}
        return Encoding.UTF8.GetString(v.ToArray());
    }
    sealed class Tree:Dictionary<string,object>{
        internal Tree Get(string k){return (Tree)this[k];}
        internal Tree(BinaryReader b,int depth){
            if(depth>12)throw new InvalidDataException();
            while(b.BaseStream.Position<b.BaseStream.Length){
                byte kind=b.ReadByte();if(kind==8)return;
                string key=Word(b);
                switch(kind){
                    case 0:this[key]=new Tree(b,depth+1);break;
                    case 1:this[key]=Word(b);break;
                    case 2:this[key]=b.ReadUInt32();break;
                    default:throw new InvalidDataException();
                }
            }
        }
    }
    static Tree Parse(string p){
        using(var b=new BinaryReader(File.Open(p,FileMode.Open,FileAccess.Read,FileShare.ReadWrite))){
            if(b.BaseStream.Length>1024*1024)throw new InvalidDataException();
            return new Tree(b,0);
        }
    }
    string stamp;
    static string Fingerprint(FileInfo schema,FileInfo user,int count){
        return user.FullName+"|"+count+"|"+schema.LastWriteTimeUtc.Ticks+"|"+schema.Length+"|"+user.LastWriteTimeUtc.Ticks+"|"+user.Length;
    }
    internal bool Changed(string root){
        try{
            string dir=Path.GetFullPath(Path.Combine(root,@"..\..\..\appcache\stats"));
            if(!Directory.Exists(dir))return stamp!=null;
            var users=new DirectoryInfo(dir).GetFiles("UserGameStats_*_579180.bin").OrderByDescending(x=>x.LastWriteTimeUtc).ToArray();
            if(users.Length==0)return stamp!=null;
            return stamp!=Fingerprint(new FileInfo(Path.Combine(dir,"UserGameStatsSchema_579180.bin")),users[0],users.Length);
        }catch(IOException){return true;}catch(UnauthorizedAccessException){return true;}
    }
    internal AchievementCache(string root){
        try{
            string dir=Path.GetFullPath(Path.Combine(root,@"..\..\..\appcache\stats"));
            if(!Directory.Exists(dir))return;
            var users=new DirectoryInfo(dir).GetFiles("UserGameStats_*_579180.bin").OrderByDescending(x=>x.LastWriteTimeUtc).ToArray();
            if(users.Length==0)return;
            string file=Path.Combine(dir,"UserGameStatsSchema_579180.bin");
            string version=Fingerprint(new FileInfo(file),users[0],users.Length);
            var schema=Parse(file).Get("579180").Get("stats");
            var stats=Parse(users[0].FullName).Get("cache");
            foreach(var k in schema.Keys){
                uint mask=(uint)stats.Get(k)["data"];
                var bits=schema.Get(k).Get("bits");
                foreach(string bit in bits.Keys){
                    int n=int.Parse(bit);
                    string name=(string)bits.Get(bit)["name"];
                    if(n<0 || n>31 || !Regex.IsMatch(name,@"^ACHIEVEMENT\d\d$"))throw new InvalidDataException();
                    Results.Add(int.Parse(name.Substring(11)),(mask&(1u<<n))!=0);
                }
            }
            if(Results.Count!=54 || Results.Keys.Min()!=1 || Results.Keys.Max()!=54)throw new InvalidDataException();
            stamp=version;
            Status=(users.Length>1?"多账号 · 最近更新的缓存":"Steam 本机缓存")+"   "+users[0].LastWriteTime.ToString("MM/dd HH:mm");
        }catch{Results.Clear();Status="缓存不可用 · 解锁状态未知";}
    }
 }
 internal sealed class LogItem {
    internal int Id,Max,Rank;
    internal string Name,Detail,State;
    internal bool Done;
    internal LogItem(string name,string detail,string state,bool done,int id=0,int max=0,int rank=0){
        Name=name;Detail=detail;State=state;Done=done;Id=id;Max=max;Rank=rank;
    }
 }
 internal static partial class Voyage {
    internal static readonly string[] Difficult={"简单","普通","困难","噩梦","地狱"};
    internal static readonly string[] Codes={"EASY","NORMAL","HARD","NIGHTMARE","INFERNO"};
    internal static readonly int[] Values={4,0,1,2,2};
    internal static readonly string[] Counters={"精准防御","精准闪避","崩解","技能终结","EXTRA 技能","亚特鲁","兰可莎","萨哈德","胡麦尔","莉歌塔","丹娜"};
    internal static readonly int[] Goals={100,100,1000,1000,100};
    internal static readonly int[] Rescue={2728,2730,2731,2733,2736,2737,2738,2739,2741,2742};
    static readonly int[] RescueWho={6888,6882,6887,6881,6889,6886,6884,6880,6879,6874};
    internal static readonly string[] Titles=("绘制完整地图|道具全收集|打开全部宝箱|完成人物笔记|完成料理图鉴|完成钓鱼图鉴|完成魔物图鉴|收集全部素材|移动 300 克里梅莱|发现全部景点|救出全部漂流者|完善村落防卫|完成漂流村任务|全员好感度最大|强化一把武器至顶级|强化全部武器|同种物品持有 888 个|击败 2,000 只魔物|击败 100 只古代种|技能终结 1,000 次|崩解 1,000 次|精准防御 100 次|精准闪避 100 次|使用 EXTRA 100 次|迎击战取得 S 级|完成全部迎击战|完成全部压制战|全部技能达到最高等级|亚特鲁的冒险|兰可莎的冒险|萨哈德的冒险|胡麦尔的冒险|莉歌塔的冒险|丹娜的冒险|完成耶坦尼亚任务|救出全部精灵|名声达到 200|征服沉默之塔|征服地下圣堂|超越噩梦|开始冒险|序章|第一部|穿越珊瑚林|穿越侵蚀谷|第二部|第三部|第四部|巴哈之塔|俄刻阿诺斯|第五部|第六部|最终试炼|尾声与真结局").Split('|');
    internal static int Level(IslandSave s){
        if(s.Get(488)==1 && s.Get(404)==2)return 4;
        return s.Get(488)==0?Array.IndexOf(Values,s.Get(404)):-1;
    }
    internal static string Difficulty(IslandSave s){int i=Level(s);return i<0?"未知":Difficult[i];}
    internal static void Mode(IslandSave s,int level,bool reset,Dictionary<int,int> plan){
        if(level<0 || level>=5 || Level(s)<0)throw new IOException("难度数据无法识别。");
        plan[404]=Values[level];plan[488]=level==4?1:0;
        if(reset)plan[559]=0;
    }
    internal static int Bound(int id){
        if(id==404)return 4;
        if(id==488 || id==559)return 1;
        if(id==6917)return 255;
        if(id>=6977 && id<=6987)return id<=6981?999999:999999999;
        if(Bond.ContainsValue(id))return id==6870?1:(id==6871 || id>=6894?3:2);
        return -1;
    }
    internal static readonly int[] BusyFlags={443,456,491,492,493,533,554};
    internal static void Guard(IslandSave s){
        if(BusyFlags.Any(i=>s.Get(i)!=0))throw new IOException("请在普通探索场景操作，避开战斗、竞速和存档。");
    }
    internal static byte[] Build(IslandSave s,Dictionary<int,int> plan){
        Guard(s);
        if(plan.ContainsKey(404)!=plan.ContainsKey(488) || (plan.ContainsKey(404) &&
           (Level(s)<0 || !Values.Contains(plan[404]) || (plan[488]!=0 && plan[404]!=2))))throw new IOException("难度组合无效。");
        var bytes=(byte[])s.Raw.Clone();bool changed=false;
        foreach(var p in plan){
            int max=Bound(p.Key);
            if(max<0 || p.Value<0 || p.Value>max || (p.Key==559 && p.Value!=0) || s.Get(p.Key)<0 || s.Get(p.Key)>max)
                throw new IOException("字段或数值超出可编辑范围。");
            if(s.Get(p.Key)==p.Value)continue;
            BitConverter.GetBytes(p.Value).CopyTo(bytes,IslandSave.Flag(p.Key));changed=true;
        }
        if(!changed)throw new IOException("没有改动。");
        if(s.Folder!=null){IslandSave.Verify(bytes,true);IslandSave.Verify(bytes,false);}
        return bytes;
    }
    internal static void Label(string path,byte[] after){
        var buf=File.ReadAllBytes(path);
        int end=Array.IndexOf(buf,(byte)0);
        if(end<1 || end>=128)return;
        string title=Encoding.UTF8.GetString(buf,0,end);
        int idx=BitConverter.ToInt32(after,IslandSave.Flag(488))==1?4:Array.IndexOf(Values,BitConverter.ToInt32(after,IslandSave.Flag(404)));
        if(idx<0)return;
        bool bracket=idx>=3 && BitConverter.ToInt32(after,IslandSave.Flag(559))==0;
        string label=bracket?"["+Codes[idx]+"]":"<"+Codes[idx]+">";
        var edit=Encoding.UTF8.GetBytes(Regex.Replace(title,@"[<\[](NORMAL|HARD|EASY|NIGHTMARE|INFERNO)[>\]]",label));
        if(edit.Length>=128 || (edit.Length>end && buf.Skip(end).Take(edit.Length-end+1).Any(x=>x!=0)))return;
        Array.Clear(buf,0,Math.Max(edit.Length,end)+1);edit.CopyTo(buf,0);File.WriteAllBytes(path,buf);
    }
    internal static string Save(string root,IslandSave s,Dictionary<int,int> plan,LiveGear live){
        byte[] after=Build(s,plan);
        var dir=Path.Combine(root,@"Ys8-ModProject\equipment\journey",DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")+"-"+Guid.NewGuid().ToString("N").Substring(0,5));
        Directory.CreateDirectory(dir);
        File.WriteAllLines(Path.Combine(dir,"changes.tsv"),new[]{"flag\tbefore\tafter"}.Concat(plan.Select(x=>x.Key+"\t"+s.Get(x.Key)+"\t"+x.Value)),Encoding.UTF8);
        if(s.Folder==null){
            if(live==null)throw new IOException("游戏已断开。");
            live.ApplyVoyage(s,plan);return null;
        }
        foreach(string f in new[]{"info.txt","icon0.jpg","savedata.dat"})File.Copy(Path.Combine(s.Folder,f),Path.Combine(dir,f));
        if(!File.ReadAllBytes(Path.Combine(dir,"savedata.dat")).SequenceEqual(s.Raw))throw new IOException("原档已变化，请重新读取。");
        return s.Publish(after);
    }
 }
 public sealed partial class LiveGear {
    internal bool RestoreExtra(){
        if(!Current() || TrialFlag(443)!=0 || TrialFlag(450)!=1 || TrialFlag(456)!=0 || TrialFlag(491)!=0 ||
           TrialFlag(492)!=0 || TrialFlag(493)!=0 || TrialFlag(554)!=0)return false;
        long at=engine+0x2c6a10+445*4;
        int value=Num(at);
        if(value<0 || value>=100000 || !(BitConverter.ToSingle(Read(leader+0x1088,4),0)>0))return false;
        long m=IslandRoot();
        var change=new Change{At=at,Before=BitConverter.GetBytes(value),After=BitConverter.GetBytes(100000)};
        if(m!=IslandRoot() || Num(at)!=value || TrialFlag(450)!=1)return false;
        Write(change,change.After);return true;
    }
        byte[] FishRows(){return Read(engine+0x2ec588+0x54,30*24);}
        void CopyFishCounts(IslandSave s){
            var rows=FishRows();
            foreach(var row in IslandData.Fish){
                int n=row[0];
                Buffer.BlockCopy(rows,n*24,s.Raw,0x40138+n*2,2);
            }
        }
        internal static bool FishChanged(byte[] old,byte[] rows){
            foreach(var row in IslandData.Fish){
                int n=row[0];
                if(BitConverter.ToUInt16(old,0x40138+n*2)!=BitConverter.ToUInt16(rows,n*24))return true;
            }
            return false;
        }
        // Sample only the visible collection page. No full map read while idle.
        internal bool FieldChanged(IslandSave old,int mode,SurveyRegion region){
            long m=IslandRoot();
            if(old.Manager!=m || old.World!=engine || old.Actor!=leader || old.Get(544)!=TrialFlag(544))return true;
            if((mode==0 || mode==2) && FishChanged(old.Raw,FishRows()))return true;
            if(mode!=1 && mode!=2)return false;
            foreach(var range in Ranges(m)){
                int start=range.Offset,size=range.Length;
                if(start==Exploration.Offset && mode==2 && region!=null && region.Count!=0){
                    start=region.Start;size=region.End-start;
                    if(start<range.Offset || size<=0 || start+size>range.Offset+range.Length)continue;
                }else if(start!=0xc0b4 && (mode!=2 || (start!=IslandSave.Flag(3017) && start!=IslandSave.Flag(3701))))continue;
                var bytes=Read(range.Address+(start-range.Offset),size);
                for(int i=0;i<size;i++)if(bytes[i]!=old.Raw[start+i])return true;
                if(range.Offset==Exploration.Offset || mode==1 && range.Offset==0xc0b4)break;
            }
            return false;
        }
        internal IslandSave ReadVoyage(bool overviewOnly=false){
        // Read-only journey view. Never include these new fields in IslandWrite.
        long m=IslandRoot();
        var s=new IslandSave(m,engine,leader,true,overviewOnly);
        if(!overviewOnly){
            Read(m+0x20f34,972*2).CopyTo(s.Raw,0xb4ec);
            Read(m+0x22b92,256+243).CopyTo(s.Raw,0xbfb4);
            Read(m+0x22f84,1600*36).CopyTo(s.Raw,0xc1b0);
            Read(m+0x5302c,39).CopyTo(s.Raw,0x3fb7c);
            Read(m+0x530bc,32*16).CopyTo(s.Raw,0x41c0c);
            CopyFishCounts(s);
            for(int i=0;i<6;i++){
                long actor=ActorAt(i);
                long slots=actor==0?m+0x1e6e4+i*0x1dc:Pointer(actor+Equipment);
                if(slots!=m+0x1e6e4+i*0x1dc)throw new IOException("队伍正在切换，请刷新。");
                Read(slots,144).CopyTo(s.Raw,0x684+0x19c*i);
            }
        }
        Read(engine+0x2c6a10,7420*4).CopyTo(s.Raw,IslandSave.Flag(0));
        if(IslandRoot()!=s.Manager || engine!=s.World || leader!=s.Actor)throw new IOException("场景已变化。");
        return s;
    }
    List<Change> voyageUndo;
    long vWorld,vActor,vManager;
    void CommitVoyage(IslandSave s,List<Change> changes,bool undo){
        var original=islandUndo;long owner=islandOwner,world=islandWorld,actor=islandActor;
        try{
            if(IslandRoot()!=s.Manager || engine!=s.World || leader!=s.Actor)throw new IOException("角色或场景已变化。");
            foreach(int i in new[]{443,456,491,492,493,533,554})if(Num(engine+0x2c6a10+4*i)!=0)throw new IOException("请回到普通探索场景。");
            IslandWrite(s.Manager,changes,undo);voyageUndo=islandUndo;
            vManager=s.Manager;vWorld=s.World;vActor=s.Actor;
        }finally{islandUndo=original;islandOwner=owner;islandWorld=world;islandActor=actor;}
    }
    internal void ApplyVoyage(IslandSave s,Dictionary<int,int> plan){
        Voyage.Build(s,plan);
        var list=plan.Where(p=>s.Get(p.Key)!=p.Value).Select(p=>new Change{At=s.World+0x2c6a10+4*p.Key,Before=BitConverter.GetBytes(s.Get(p.Key)),After=BitConverter.GetBytes(p.Value)}).ToList();
        if(plan.ContainsKey(404) && (Num(s.World+0x2c6a10+404*4)!=s.Get(404) || Num(s.World+0x2c6a10+488*4)!=s.Get(488)))throw new IOException("难度已变化，请刷新。");
        CommitVoyage(s,list,false);
    }
    internal void UndoVoyage(){
        if(voyageUndo==null)throw new IOException("没有可撤销的实时旅程修改。");
        CommitVoyage(new IslandSave(vManager,vWorld,vActor),voyageUndo,true);
    }
 }
}
