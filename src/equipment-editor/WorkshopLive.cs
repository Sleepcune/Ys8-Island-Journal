using Microsoft.Win32.SafeHandles;
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Ys8Gear
{
    internal class Stock
    {
        internal readonly int Id,Limit;
        internal readonly string Name,Group;
        internal Stock(int id,string name,string group,int limit){Id=id;Name=name;Group=group;Limit=limit;}
        internal string Label {get{return Id.ToString("000")+"    "+Name;}}
        internal bool Incense {get{return Id==580;}}
        internal bool Special {get{return Group=="贵重品" || Group=="冒险具" || Incense;}}
        internal int Minimum(int held){return Incense && held>0?0:1;}
        static readonly Dictionary<int,string> words=new Dictionary<int,string>{
            {300,"兽骨 轻盈骨头"},
            {301,"兽骨 坚固骨头"},
            {302,"兽骨 凶兽骨头"},
            {303,"兽骨 上古骨头"},
            {305,"皮革 薄皮革"},
            {306,"皮革 粗厚皮革"},
            {307,"皮革 凶兽的皮革"},
            {308,"皮革 上古皮革"},
            {310,"黏液 混浊黏液"},
            {311,"黏液 清澈黏液"},
            {312,"黏液 光泽黏液"},
            {313,"黏液 上古黏液"},
            {315,"木材 柔韧小枝"},
            {316,"木材 鲜艳木材"},
            {317,"木材 温暖木材"},
            {318,"木材 上古木材"},
            {320,"草叶与花 小型草叶"},
            {321,"草叶与花 漂亮花朵"},
            {322,"草叶与花 光辉草叶"},
            {323,"草叶与花 上古花朵"},
            {325,"矿石 奇妙矿块"},
            {326,"矿石 铁矿石"},
            {327,"矿石 玻璃陨石矿"},
            {328,"矿石 理晶石"},
            {400,"稀有兽材 暴兽爪"},
            {401,"稀有兽材 风切羽"},
            {402,"稀有兽材 坚牢壳"},
            {403,"稀有兽材 柔质纤维"},
            {404,"稀有兽材 瓜拉尼加的钳"},
            {405,"稀有兽材二 布尔弗洛顿的黏液"},
            {419,"稀有采集 毛地黄叶"},
            {420,"稀有兽材二 剑尖牙"},
            {421,"稀有兽材二 斩钢羽"},
            {422,"稀有兽材二 邪纹壳"},
            {423,"稀有兽材二 光彩鳞"},
            {424,"稀有兽材二 沙罗曼蛇的皮"},
            {425,"稀有兽材三 扎斯螯蝎的尾巴"},
            {436,"稀有矿物 大颗珍珠"},
            {437,"稀有矿物 萤石"},
            {438,"稀有采集 钟乳石"},
            {439,"稀有采集 拉泰卡树脂"},
            {440,"稀有兽材三 雷霆爪"},
            {441,"稀有兽材三 苍穹羽"},
            {442,"稀有兽材三 金刚壳"},
            {443,"稀有兽材三 刚质纤维"},
            {444,"稀有兽材三 苦藤汁"},
            {445,"稀有兽材四 理力装甲"},
            {446,"稀有兽材四 龙鳞"},
            {457,"稀有植物 月光草"},
            {459,"稀有植物 里姆之花"},
            {460,"稀有兽材四 阳光牙"},
            {461,"稀有兽材四 月影翼"},
            {462,"稀有兽材四 星晶甲"},
            {463,"稀有兽材四 强酸辛苦液"},
            {464,"龙类与异界 多瓦尼库鲁的甲壳"},
            {465,"龙类与异界 丹迪尔的暴角"},
            {466,"龙类与异界 闪龙大牙"},
            {476,"稀有矿物 虹色宝石"},
            {478,"稀有矿物 龙纹岩"},
            {479,"稀有植物 大树宝枝"},
            {484,"龙类与异界 异界灵骨"},
            {485,"龙类与异界 异界灵皮"},
            {486,"龙类与异界 刚龙重壳"},
            {497,"稀有植物 里维拉的不灭花"},
            {498,"稀有矿物 纯太阳钢"},
            {499,"稀有植物 奥拉草"},
            {500,"回血 恢复药 hp 瓶装药剂 治愈药水"},
            {501,"回血 恢复药 hp 瓶装药剂 全愈药水"},
            {503,"复活药 瓶装药剂 苏生药"},
            {504,"复活药 瓶装药剂 大树露珠"},
            {505,"复活药 瓶装药剂 月之泪"},
            {506,"ex 战斗药品 奋迅水"},
            {507,"ex 战斗药品 霸王水"},
            {508,"回血 恢复药 hp 战斗药品 回复药"},
            {509,"回血 恢复药 hp 战斗药品 全愈药"},
            {510,"异常治疗 解毒药"},
            {511,"异常治疗 眼药水"},
            {512,"异常治疗 解麻药"},
            {513,"异常治疗 解冻药"},
            {514,"异常治疗 灭火药"},
            {515,"异常治疗 止血药"},
            {516,"经验与万能药 万能药"},
            {520,"经验与万能药 甘甜妙药"},
            {521,"经验与万能药 苦涩妙药"},
            {522,"经验与万能药 隐者的妙药"},
            {523,"力之灵药 力之灵药水 str 能力灵药 力量灵药"},
            {524,"守之灵药 防御力 def 能力灵药 防御灵药"},
            {525,"命之灵药 生命值 hp 能力灵药 生命灵药"},
            {526,"鬼神的灵香 sp 能力灵药 鬼神灵香"},
            {527,"升级 等级 修验者的秘药 经验与万能药 修行者的秘药"},
            {528,"战斗药品 百兽药水"},
            {530,"库鲁的果实 库鲁果 克鲁果实 庫魯果實 cruberry 回复果实 库鲁果实"},
            {531,"椰果 椰子果实 coconut 回复果实 椰子"},
            {532,"芒果 mango 回复果实 芒果"},
            {533,"龙树的果实 龙树之果 回复果实 龙树果实"},
            {535,"库鲁丰果 库鲁的丰果 成熟库鲁果 库鲁丰实 ripe 复活果实 库鲁丰果"},
            {536,"椰果 椰子果实 coconut 复活果实 完熟椰子"},
            {537,"芒果 mango 复活果实 完熟芒果"},
            {538,"龙树的果实 龙树之果 复活果实 龙树宝果"},
            {550,"料理一 海鲜汤"},
            {551,"料理一 蘑菇欧姆蛋"},
            {552,"料理一 厚肉炖蔬菜"},
            {553,"料理一 彩色煎鱼"},
            {554,"料理一 海鲜咸派"},
            {555,"料理一 包心菜卷"},
            {559,"饮品与杂货 清爽蔬菜汁"},
            {560,"料理二 肉卷蘑菇"},
            {561,"料理二 炸鱼"},
            {562,"料理二 海盗大餐"},
            {563,"料理二 豪华凉拌菜"},
            {564,"料理二 真心肉酱面"},
            {565,"料理二 国王南瓜派"},
            {580,"驱虫剂 饮品与杂货 蜂巢 蜂窝 马蜂窝 破巢"},
            {600,"基础食材 岩盐"},
            {601,"基础食材 蜂蜜"},
            {602,"基础食材 赛连麦"},
            {603,"基础食材 山鸟蛋"},
            {604,"基础食材 白露茸"},
            {605,"贝类与肉 穆阿尔贝"},
            {606,"贝类与肉 红肉"},
            {607,"贝类与肉 白肉"},
            {608,"贝类与肉 始原肉"},
            {609,"蔬菜 红椒"},
            {610,"蔬菜 茄子"},
            {611,"蔬菜 包心菜"},
            {612,"蔬菜 闪耀玉米"},
            {613,"蔬菜 女王番茄"},
            {614,"蔬菜 国王南瓜"},
            {620,"饮品与杂货 空瓶"},
            {628,"钓饵 bait 钓鱼 鱼饵"},
        };
        internal bool Matches(string q){
            string more;
            return Label.IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0 ||
                (words.TryGetValue(Id,out more) && more.IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0);
        }
        static readonly Lazy<Dictionary<int,Stock>> lookup=new Lazy<Dictionary<int,Stock>>(()=>IslandData.Goods.ToDictionary(s=>s.Id));
        internal static Dictionary<int,Stock> ById {get{return lookup.Value;}}
        public override string ToString(){return Label;}
    }
    public sealed partial class LiveGear
    {
        [DllImport("kernel32.dll")]static extern int GetProcessId(SafeProcessHandle handle);
        [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr hwnd,out int pid);
        internal bool InFront(){
            int pid;
            GetWindowThreadProcessId(GetForegroundWindow(),out pid);
            return pid!=0 && pid==GetProcessId(handle) && Alive;
        }
        long Bag(){
            long m=Pointer(module+0x4f90d0);
            if(!Current() || Pointer(m+0x1e00)!=engine || Num(engine+0x2c717c)!=0)
                throw new IOException("请在读档后的稳定场景操作。");
            return m;
        }
        internal Dictionary<int,int> StockCounts(){
            var bytes=Read(Bag()+0x20f34,972*2);
            return Stock.ById.Keys.ToDictionary(i=>i,i=>(int)BitConverter.ToInt16(bytes,2*i));
        }
        const int StockFlags=0x22c92-0x20f34;
        internal byte[] StockFrame(){
            long m=Bag();
            var bytes=Read(m+0x20f34,StockFlags+243);
            if(m!=Bag())throw new IOException("正在切换场景。");
            return bytes;
        }
        internal static bool SameStock(byte[] a,byte[] b){
            if(a==null || b==null || a.Length!=StockFlags+243 || b.Length!=a.Length)return false;
            // The bytes between amounts and ownership contain unrelated live state.
            for(int j=0;j<972*2;j++)if(a[j]!=b[j])return false;
            for(int j=StockFlags;j<a.Length;j++)if(a[j]!=b[j])return false;
            return true;
        }
        internal static Dictionary<int,int> StockView(byte[] bytes,out HashSet<int> blocked){
            blocked=new HashSet<int>();
            var seen=new Dictionary<int,int>(Stock.ById.Count);
            if(bytes==null)return seen;
            foreach(int i in Stock.ById.Keys){
                int n=BitConverter.ToInt16(bytes,2*i);
                seen.Add(i,n);
                if(n<0 || n>999 || (n>0 && !HasMark(bytes[StockFlags+i/4],i)))blocked.Add(i);
            }
            return seen;
        }
        static bool HasMark(byte value,int id){return (value&(1<<(2*(id%4))))!=0;}
        void CheckHeld(long m,int id,int n){
            if(n>0 && !HasMark(Read(m+0x22c92+id/4,1)[0],id))throw new IOException("持有标记异常，请刷新。");
        }
        internal void SetStockCount(Stock s,int count,Dictionary<int,int> seen){
            var plan=new List<Change>();
            long m=Bag();
            int was=seen[s.Id];
            if(count<s.Minimum(was) || count>s.Limit)throw new IOException("请核对物品数量。");
            if(s.Special && !s.Incense && count<was)throw new IOException("贵重品和冒险具只能增加。");
            CheckHeld(m,s.Id,was);
            Supply(m,plan,s.Id,count,was);
            Transaction(m,plan,false);
        }
        long bagOwner,bagWorld,bagLeader;
        List<Change> backPlan;
        internal bool MayUndo{get{return backPlan!=null && engine==bagWorld && leader==bagLeader;}}
        Change Part(long at,byte[] after){
            return new Change{At=at,Before=Read(at,after.Length),After=after};
        }
        void Supply(long m,List<Change> plan,int id,int count,int expected){
            Stock s;
            if(!Stock.ById.TryGetValue(id,out s) || expected<0 || expected>999 ||
                count<0 || count>Math.Max(s.Limit,expected))throw new IOException("数量越界，请刷新。");
            var q=Part(m+0x20f34+2*id,BitConverter.GetBytes((short)count));
            if(BitConverter.ToInt16(q.Before,0)!=expected)throw new IOException("物品数量已变化，请刷新。");
            if(expected==count)return;
            if(count>0)Obtained(m,plan,id);
            plan.Add(q);
        }
        void Obtained(long m,List<Change> plan,int id){
            long at=m+0x22c92+id/4;
            var flag=plan.Find(p=>p.At==at);
            if(flag==null){flag=Part(at,new byte[1]);flag.After[0]=flag.Before[0];plan.Add(flag);}
            flag.After[0]|=(byte)(1<<(2*(id%4)));
        }
        void Transaction(long m,List<Change> plan,bool swap,bool island=false){
            var attempted=new Stack<Change>();
            int[] initial=(int[])Worn.Clone();
            try{
                foreach(var p in plan){
                    if((island?IslandRoot():Bag())!=m || !Read(p.At,p.Before.Length).SequenceEqual(p.Before))throw new IOException("游戏状态已改变，请刷新。");
                    if(p.Before.SequenceEqual(p.After))continue;
                    attempted.Push(p);
                    Write(p,p.After);
                    if(swap && p.At==equipment+FirstSlot)Worn=ReadSlots(equipment);
                }
                if((island?IslandRoot():Bag())!=m || attempted.Any(p=>!Read(p.At,p.After.Length).SequenceEqual(p.After)))throw new IOException("游戏刷新了数据，未能确认修改。");
            }catch(IOException ex){
                bool failed=false;
                foreach(var p in attempted){
                    try{
                        if(!Alive || Pointer(module+EngineRva)!=engine || Pointer(module+0x4f90d0)!=m ||
                            Pointer(engine+Leader)!=leader || Pointer(leader+Equipment)!=equipment ||
                            Num(engine+0x2c717c)!=0){failed=true;continue;}
                        byte[] seen=Read(p.At,p.After.Length);
                        if(seen.SequenceEqual(p.After))Write(p,p.Before);
                        else if(!seen.SequenceEqual(p.Before))failed=true;
                    }catch(IOException){failed=true;}
                }
                Worn=initial;
                if(failed)throw new IOException("无法确认完整还原，请核对角色和背包。",ex);
                throw;
            }
            if(attempted.Count==0)throw new IOException("数值没有变化。");
            bagOwner=m;bagWorld=engine;bagLeader=leader;
            backPlan=attempted.Select(p=>new Change{At=p.At,Before=p.After,After=p.Before}).ToList();
        }
        internal void Give(Stock[] set,int amount,Dictionary<int,int> seen){
            if(amount<1)throw new IOException("请输入正整数。");
            var plan=new List<Change>();
            long m=Bag();
            foreach(var s in set.Distinct()){
                int was=seen[s.Id];
                CheckHeld(m,s.Id,was);
                Supply(m,plan,s.Id,Math.Max(was,Math.Min(s.Limit,was+Math.Min(amount,999))),was);
            }
            Transaction(m,plan,false);
        }
        internal void UndoWorkshop(){
            if(!MayUndo || Bag()!=bagOwner)throw new IOException("队伍已改变，请核对当前数据。");
            if(backPlan.Any(p=>!Read(p.At,p.After.Length).SequenceEqual(p.Before)))
                throw new IOException("物品或装备已变化，已停止撤销。");
            Transaction(bagOwner,backPlan,true);
            backPlan=null;
        }
        internal void Wear(int actor,int[] desired){
            if(desired.Length!=5 || actor<0 || actor>=6 || LeaderIndex!=actor)throw new IOException("请切换到方案对应的主控角色。");
            var hero=Inspect(actor);
            if(!Stable(hero) || WeaponSwap.Owner(disk[hero.Weapon])!=actor)throw new IOException("当前角色不匹配。");
            for(int i=0;i<5;i++){
                int id=desired[i];
                if(id==-1 && i>0)continue;
                if(!disk.ContainsKey(id) || disk[id].Category!=Categories[Math.Min(i,3)] ||
                    (i==0 && WeaponSwap.Owner(disk[id])!=actor))throw new IOException("装备类型或角色不匹配。");
                var kind=disk[id].Data[5];
                bool woman=actor==1 || actor==4 || actor==5;
                if((kind=="EQ_MAM_ARMOR" && woman) || (kind=="EQ_FAM_ARMOR" && !woman))throw new IOException("防具不适合这个角色。");
            }
            if(desired[3]>0 && desired[3]==desired[4])throw new IOException("饰品重复。");
            var plan=new List<Change>();
            long m=Bag();
            var seen=StockCounts();
            foreach(int id in Worn.Skip(1).Concat(desired.Skip(1)).Where(i=>i>0).Distinct()){
                int was=seen[id],delta=Worn.Count(v=>v==id)-desired.Count(v=>v==id);
                if(delta<0 && was==0)throw new IOException("背包缺少 "+disk[id].Name+"，请先在物品页生成。");
                if(delta!=0)Supply(m,plan,id,was+delta,was);
            }
            if(desired[0]!=Worn[0])Obtained(m,plan,desired[0]);
            var target=Part(equipment+FirstSlot,desired.SelectMany(n=>BitConverter.GetBytes((short)n)).ToArray());
            if(!target.Before.SequenceEqual(Worn.SelectMany(n=>BitConverter.GetBytes((short)n))))throw new IOException("装备已变化。");
            plan.Add(target);
            Transaction(m,plan,true);
        }
        internal void FullDash(){
            if(!Active || !InFront() || Num(engine+0x2c72a8)!=1 || (Num(leader+0x9b8)&256)==0)return;
            long m=Bag();
            long at=m+0x181584;
            float charge=BitConverter.ToSingle(Read(at,4),0);
            if(charge>0 && charge<120 && Current() && InFront() && (Num(leader+0x9b8)&256)!=0){
                IntPtr copied;
                if(!WriteProcessMemory(handle,new IntPtr(at),BitConverter.GetBytes(120f),new IntPtr(4),out copied) || copied.ToInt64()!=4)
                    throw new IOException("冲刺充能失败。");
            }
        }
        internal Gear Boost(int drop,int rare,int evade,bool move){
            if(!Current())throw new IOException("请进入游戏。");
            var g=Items.First(a=>a.Id==Worn[0]);
            string[] data=(string[])g.Data.Clone();
            string[] effects={"ZOKU_ABILITY_DROPUP","ZOKU_ABILITY_ITEMDROP","ZOKU_ABILITY_AVOID","ZOKU_ABILITY_SPEEDUP"};
            int[] levels={drop,rare,evade,move?15:0};
            for(int i=0;i<4;i++){
                if(levels[i]==0)continue;
                if(!Effects.Valid(effects[i],levels[i]))throw new IOException("效果值不受支持。");
                int k=Array.IndexOf(data,effects[i],16,12);
                if(k<0)for(int n=16;n<28;n+=2)if(data[n]=="0"){k=n;break;}
                if(k<0)throw new IOException("当前武器效果槽不足，请减少选项。");
                data[k]=effects[i];data[k+1]=levels[i].ToString();
            }
            if(data.SequenceEqual(g.Data))throw new IOException("当前武器已具备这些效果，或未选择效果。");
            var original=new Gear{Id=g.Id,Data=(string[])g.Data.Clone(),Original=data};
            Apply(g,data);
            return original;
        }
        internal void ClearBoost(Gear old){
            var current=Items.FirstOrDefault(a=>a.Id==old.Id);
            if(current==null || !current.Data.SequenceEqual(old.Original))throw new IOException("武器已另行修改，请在装备页核对。");
            Apply(current,old.Data);
        }
    }
}
