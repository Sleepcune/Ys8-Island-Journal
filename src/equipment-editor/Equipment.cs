using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace Ys8Gear
{
    public sealed class Gear
    {
        public int Row, Id;
        public string Category, Name;
        public string[] Data, Original;
        public bool Weapon { get { return Category == "武器"; } }
        public int StrIndex { get { return Weapon ? 28 : 14; } }
        public bool Modified { get { return !Data.SequenceEqual(Original); } }
        public string Label
        {
            get
            {
                string tier = Weapon && Data[4] != "0" ? "  +" + Data[4] : "";
                return Id.ToString("000") + "    " + Name + tier + (Modified ? "   •" : "");
            }
        }
        public override string ToString() { return Label; }

        public static string Group(string type)
        {
            if (type.StartsWith("EQ_WP_")) return "武器";
            if (type.EndsWith("_ARMOR")) return "防具";
            if (type == "EQ_ARM_BRACELET") return "腕具";
            if (type == "EQ_COMMON_ACCESSORY") return "饰品";
            return null;
        }

        public string[] Edit(int strength, int defense, string[] effects, int[] values,bool readLegacy=false)
        {
            var fields = (string[])Data.Clone();
            for (int i = 0; i < 2; ++i)
            {
                int start = StrIndex + i;
                int desired = i == 0 ? strength : defense;
                if (desired < -999 || desired > 9999)
                    throw new InvalidDataException("攻击和防御可填 −999 到 9999。");
                int diff = desired - int.Parse(Data[start]);
                for (int n = 0; n < (Weapon ? 3 : 1); n++)
                {
                    int index = start + 3 * n;
                    int result = int.Parse(Data[index]) + diff;
                    if (result < -999 || result > 9999)
                        throw new InvalidDataException("强化后的数值会越界，请缩小改动。");
                    fields[index] = result.ToString();
                }
            }
            var keys = new HashSet<string>();
            var summary = new List<string>();
            if (strength != 0) summary.Add("STR" + strength.ToString("+0;-0"));
            if (defense != 0) summary.Add("DEF" + defense.ToString("+0;-0"));
            int slot = 16;
            for (int i = 0; i < 6; i++)
            {
                string effect = effects[i];
                if (effect == "0") continue;
                if (!keys.Add(effect)) throw new InvalidDataException("同一种效果只能选一次。");
                if (effect == "ZOKU_SCRAPENABLE") continue;
                if (!Effects.Valid(effect, values[i]) || (!readLegacy && effect=="ZOKU_ABILITY_DROPUP" && values[i]>100))
                    throw new InvalidDataException("请选择游戏支持的效果强度。");
                fields[slot++] = effect;
                fields[slot++] = values[i].ToString();
                summary.Add(Effects.Brief(effect,values[i]));
            }
            for (; slot < 28; slot++) fields[slot] = "0";
            if (Original[26] == "ZOKU_SCRAPENABLE")
            {
                if (fields[26] != "0") throw new InvalidDataException("最后一格用于原有分解标记。");
                fields[26] = Original[26];
                fields[27] = Original[27];
            }
            fields[2] = Original[2];
            if (!fields.SequenceEqual(Original))
            {
                // Keep the UTF-8 effect caption within the original table's short text budget.
                var caption = String.Join(" / ",summary);
                while (Encoding.UTF8.GetByteCount(caption) > 60 && summary.Count > 0)
                {
                    summary.RemoveAt(summary.Count-1);
                    caption = String.Join(" / ",summary) + " …";
                }
                fields[2] = caption;
            }
            return fields;
        }
    }

    public static class Effects
    {
        public static readonly Dictionary<string,string> Labels = new Dictionary<string,string>();
        public static readonly Dictionary<string,int[]> Levels = new Dictionary<string,int[]>();
        public static readonly Dictionary<string,int> Codes=new Dictionary<string,int>();
        static void Add(int code,string id, string label, params int[] values)
        {
            string key = id == "0" ? id : "ZOKU_" + id;
            Codes.Add(key,code);
            Labels.Add(key,label);
            Levels.Add(key,values);
        }
        static Effects()
        {
            Add(0,"0","空",0);
            Add(10,"POISON","抗毒",50,100,-1);
            Add(42,"ABILITY_ABSORB_HP","吸血",20,40,80);
            Add(16,"RIBON","全异常抗性",50,75,100);
            Add(27,"ABILITY_HPUP","生命上限",6,10,15,20,25,30,35,40,50,80,100);
            Add(28,"ABILITY_CRITICAL","必杀率",5,10,15,20,25,30);
            Add(29,"ABILITY_AVOID","闪避率",5,10,15,25,30,100);
            Add(43,"ABILITY_SPREDUCE","SP 减耗",25,33,50);
            Add(51,"ABILITY_SPEEDUP","移动速度",15,5,10,20,25,30,40,50,60,75,100);
            Add(44,"ABILITY_ABSORB_SP","受击回 SP",5,15);
            Add(45,"ABILITY_ABSORB_EX","受击回 EX",10,30);
            Add(59,"ABILITY_DROPUP","多掉一件",20,60,100);
            Add(55,"ABILITY_ITEMDROP","稀有掉落",25,50,100);
            Add(60,"FISHING","钓鱼技巧",2,5);
            Add(38,"ABILITY_SKILLUP","技能熟练度",1,2,3,4);
            Add(36,"ABILITY_WEAKDMG","崩解率",10,25,40);
            Add(64,"ABILITY_FG_HEAL","防御回血",5,10,15,20,25,30);
            Add(56,"ABILITY_FG_LONG","延长防御",50,10,20,30,40,60,75,100);
            Add(48,"ABILITY_FM_LONG","延长闪避",10,15,20,25,30,40,50,75,100);
            Add(52,"ABILITY_FMGETEXTRA","闪避回 EX",5,10,20,30,40,50);
            Add(57,"ABILITY_ENDUREHP1","保留 1 HP",100);
            Add(53,"ABILITY_FINISHUP","击杀回 SP",100);
            Add(54,"ABILITY_DRAGONSLAYER","对龙增伤",15,25,50,75,100);
            Add(39,"ABILITY_HAZARDATK","低血增伤",5,10);
            Add(41,"ABILITY_HAZARDEX","低血增 EX",10,25);
            Add(40,"ABILITY_HAZARDSP","低血增 SP",10,20);
            Add(62,"ABILITY_STUNRNDUP","随机增晕",10);
            Add(37,"ABILITY_RANDOM","随机异常",15,30);
            Add(5,"HEALRING","站立回血",10,15,20,25,50);
            int[] resist={10,13,14,11,12,15};
            int[] afflict={30,33,34,31,32,35};
            string[] codes={"POISON","FLAME","FREEZE","PARALYZE","DARK","BLOODLOSS"};
            string[] names={"毒","燃烧","冻结","麻痹","失明","失血"};
            for(int i=0; i<codes.Length; i++)
            {
                if(i>0) Add(resist[i],codes[i],"抗"+names[i],50,100,-1);
                Add(afflict[i],"ABILITY_"+codes[i],"附加"+names[i],i==5?new[]{20}:new[]{10,20,25,40});
            }
            Add(24,"WEAK_CUTTING","追加斩击",100);
            Add(26,"WEAK_SHOOT","追加射击",100);
            Add(25,"WEAK_CRUSH","追加打击",100);
            Add(50,"ABILITY_RESURECT","全队复活",100);
            Add(49,"ABILITY_SPATKMUL","技能增伤 · 耗 SP 加倍",10);
            Add(63,"ABILITY_MOTATKMUL","创伤增强 · 减速",25);
            Add(47,"ABILITY_SPECIAL","击杀强化",100);
            Add(58,"ABILITY_SPEFAMOUS","名声强化",125);
            Add(46,"ABILITY_SPEMOVE","里程强化",100);
            Add(61,"SPIRIT_STR","理力强化",5);
            Add(66,"SCRAPENABLE","分解标记",0);
        }
        public static bool Valid(string key,int value)
        {
            return (key=="ZOKU_ABILITY_DROPUP" && (value==200 || value==400)) || (Levels.ContainsKey(key) && Levels[key].Contains(value));
        }
        public static string Level(string key,int value)
        {
            if (key=="0") return "—";
            if(key=="ZOKU_SCRAPENABLE")return "保留 · 0";
            if (key=="ZOKU_ABILITY_ABSORB_HP") return (value==80?"特强":value==40?"强":"普通")+" · "+value;
            if (key=="ZOKU_ABILITY_HPUP") return "+"+(value*10);
            if (Levels[key].Contains(-1) || key=="ZOKU_RIBON")
                return value<0?"常驻 · −1":value==100?"免疫 · 100":value+"%";
            if (key=="ZOKU_ABILITY_DROPUP") return value+"%  多 1 件";
            if (key=="ZOKU_ABILITY_SPEEDUP" || key=="ZOKU_ABILITY_AVOID" || key=="ZOKU_ABILITY_CRITICAL") return "+"+value+"%";
            if (Levels[key].Length==1) return "原值 "+value;
            return value.ToString();
        }
        public static string Brief(string key,int value)
        {
            string label=Labels[key].Split('·')[0].Trim();
            if(value==-1) return "常驻"+label.Substring(1);
            if(key=="ZOKU_ABILITY_DROPUP")return "掉落数量";
            if(key=="ZOKU_ABILITY_HPUP") return "HP+"+(value*10);
            if(key=="ZOKU_ABILITY_ABSORB_HP") return value==20?"吸血":value==40?"吸血强":"吸血特强";
            if(Levels[key].Contains(-1) && value==100) return label.Substring(1)+"免疫";
            if(key=="ZOKU_RIBON" && value==100) return "全异常免疫";
            return label;
        }
    }

    public sealed class Catalog
    {
        internal const string OriginalHash="D4785F368BD08E6E6DFCF2B85E6EFD9A0C1E2A21509B04F6423A3CD63EB0AE81";
        static readonly UTF8Encoding Utf8=new UTF8Encoding(false,true);
        public readonly string Root;
        MapIndex mapIndex;
        internal MapIndex Maps{get{return mapIndex??(mapIndex=new MapIndex(Root));}}
        readonly string path, backup;
        string[] original;
        string[] rows;
        byte[] loaded;
        List<Gear> cached;
        public List<Gear> Items{get{EnsureItems();return cached;}}
        static string Digest(byte[] bytes)
        {
            using(var sha=SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","");
        }

        public Catalog(string root)
        {
            Root=root;
            path=Path.Combine(root,@"text\ja\item.csv");
            backup=Path.Combine(root,@"Ys8-ModProject\equipment\item.original.csv");
        }
        void EnsureItems(){
            if(cached!=null)return;
            var parsed=new List<Gear>();
            loaded=File.ReadAllBytes(path);
            var source=File.Exists(backup)?File.ReadAllBytes(backup):loaded;
            if(Digest(source)!=OriginalHash) throw new InvalidDataException("装备表与支持的版本不符。请查看「冒险能力 → 版本自检」，核对汉化与原始备份。");
            original=Utf8.GetString(source).Split('\n');
            rows=source.SequenceEqual(loaded)?(string[])original.Clone():Utf8.GetString(loaded).Split('\n');
            if(rows.Length!=original.Length) throw new InvalidDataException("装备表行数已改变。");
            for(int row=0;row<rows.Length;row++)
            {
                string[] fields=original[row].TrimEnd('\r').Split('\t');
                int id;
                if(fields.Length!=52 || !int.TryParse(fields[0],out id) || id>=972 || Gear.Group(fields[5])==null)
                {
                    if(rows[row]!=original[row]) throw new InvalidDataException("检测到其他道具改动，请先核对备份。");
                    continue;
                }
                var item=new Gear {Row=row,Id=id,Name=fields[1],Category=Gear.Group(fields[5]),
                    Original=fields,Data=rows[row].TrimEnd('\r').Split('\t')};
                if(item.Data.Length!=52 || !rows[row].EndsWith("\r"))
                    throw new InvalidDataException("装备行格式异常。");
                if(item.Modified)
                {
                    var keys=Enumerable.Range(0,6).Select(i=>item.Data[16+2*i]).ToArray();
                    var values=Enumerable.Range(0,6).Select(i=>int.Parse(item.Data[17+2*i])).ToArray();
                    item.Data=fields;
                    var expected=item.Edit(int.Parse(rows[row].Split('\t')[item.StrIndex]),
                        int.Parse(rows[row].Split('\t')[item.StrIndex+1]),keys,values,true);
                    if(String.Join("\t",expected)+"\r"!=rows[row])
                        throw new InvalidDataException("有其他工具更改过装备表，请先核对文件。");
                    item.Data=expected;
                }
                parsed.Add(item);
            }
            cached=parsed;
        }

        public void Save(Gear gear,string[] fields)
        {
            EnsureItems();
            var next=(string[])rows.Clone();
            next[gear.Row]=String.Join("\t",fields)+"\r";
            Commit(next);
            gear.Data=fields;
        }
        public void Restore()
        {
            EnsureItems();
            Commit((string[])original.Clone());
            foreach(var g in Items) g.Data=g.Original;
        }
        void Commit(string[] next)
        {
            var bytes=Utf8.GetBytes(String.Join("\n",next));
            if(Process.GetProcessesByName("ys8").Length!=0)
                throw new InvalidOperationException("请先退出伊苏 VIII，再应用或还原。");
            if(!File.ReadAllBytes(path).SequenceEqual(loaded))
                throw new IOException("装备表已更新，请重新打开编辑器。");
            Directory.CreateDirectory(Path.GetDirectoryName(backup));
            if(!File.Exists(backup))
            {
                if(Digest(loaded)!=OriginalHash) throw new IOException("原始备份缺失。");
                File.Copy(path,backup,false);
            }
            if(Digest(File.ReadAllBytes(backup))!=OriginalHash)
                throw new IOException("原始备份校验失败。");
            var temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try
            {
                File.WriteAllBytes(temp,bytes);
                if(!File.ReadAllBytes(temp).SequenceEqual(bytes) || !File.ReadAllBytes(path).SequenceEqual(loaded))
                    throw new IOException("装备表发生变化，请重新打开。");
                File.Replace(temp,path,null);
                loaded=bytes;
                rows=next;
            }
            finally { if(File.Exists(temp)) File.Delete(temp); }
        }
    }
}
