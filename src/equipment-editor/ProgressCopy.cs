using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Globalization;
using System.Collections.Generic;
using System.Security.Cryptography;

namespace Ys8Gear {
    // Reads only the three expected files. The new editor has no path to Publish,
    // game memory or the Steam API. It always creates a unique external directory.
    internal sealed class SaveChoice {
        internal string PathName,Label;
        internal bool InGame;
        internal IslandSave Snapshot;
        public override string ToString(){return Label;}
        internal static string DirectoryOf(string game){return Path.Combine(game,@"savedata\steamsave");}
        internal static SaveChoice[] List(string game){
            var root=DirectoryOf(game);
            if(!Directory.Exists(root))return new SaveChoice[0];
            return new DirectoryInfo(root).GetDirectories("data????")
                .Where(x=>Regex.IsMatch(x.Name,@"^data[0-9]{4}\z") && (x.Attributes&FileAttributes.ReparsePoint)==0 &&
                    File.Exists(Path.Combine(x.FullName,"savedata.dat")))
                .OrderBy(x=>x.Name=="data0255").ThenByDescending(x=>File.GetLastWriteTimeUtc(Path.Combine(x.FullName,"savedata.dat")))
                .Select(x=>new SaveChoice{PathName=x.FullName,Label=(x.Name=="data0255"?"自动":x.Name.Substring(4))+
                    "   ·   "+File.GetLastWriteTime(Path.Combine(x.FullName,"savedata.dat")).ToString("MM/dd  HH:mm")}).ToArray();
        }
        internal static string Scene(IslandSave s){
            string map=Encoding.ASCII.GetString(s.Raw,8,40).Split('\0','/','\\','.')[0].ToLowerInvariant();
            return MapIndex.IsCode(map)?map:"";
        }
    }
    internal sealed class ProgressField {
        internal const int Clock=-1;
        internal readonly int Id,Goal,Max;
        internal readonly string Label;
        internal bool Time{get{return Id==Clock || Id>=6982 && Id<=6987;}}
        internal int Offset{get{return Id==Clock?0x2844:IslandSave.Flag(Id);}}
        internal int Read(byte[] b){return BitConverter.ToInt32(b,Offset);}
        internal ProgressField(int id,string name,int goal,int max){Id=id;Label=name;Goal=goal;Max=max;}
        internal string Format(int n){
            if(Time)return FormatTime(n);
            if(Id==6976)return (n/100000m).ToString("0.#####",CultureInfo.InvariantCulture);
            return n.ToString(CultureInfo.InvariantCulture);
        }
        internal static string FormatTime(int n){
            if(n<0)return "—";
            int s=n/30;return string.Format(CultureInfo.InvariantCulture,"{0:00}:{1:00}:{2:00}",s/3600,s/60%60,s%60);
        }
        internal int Parse(string text,int original){
            string input=text.Trim().Replace('：',':');
            if(input==Format(original))return original; // editing another field preserves partial seconds
            int value=-1;
            if(Time){
                var m=Regex.Match(input,@"^([0-9]{1,3}):([0-5][0-9]):([0-5][0-9])\z");
                if(!m.Success)throw new IOException(Label+"请按 时:分:秒 填写，例如 05:20:00。");
                value=(int.Parse(m.Groups[1].Value)*3600+int.Parse(m.Groups[2].Value)*60+int.Parse(m.Groups[3].Value))*30;
            }else if(Id==6976){
                decimal km;
                if(Regex.IsMatch(input,@"^[0-9]{1,5}(?:\.[0-9]{1,5})?\z") && decimal.TryParse(input,NumberStyles.AllowDecimalPoint,
                    CultureInfo.InvariantCulture,out km) && km<=Max/100000m)value=(int)(km*100000m);
            }else if(!int.TryParse(input,NumberStyles.None,CultureInfo.InvariantCulture,out value))value=-1;
            if(value<0 || value>Max)throw new IOException(Label+"的范围为 0 至 "+Format(Max)+"。");
            return value;
        }
        internal static readonly ProgressField[] All=Fields().ToArray();
        internal static ProgressField ClockField{get{return All[0];}}
        static IEnumerable<ProgressField> Fields(){
            const int maxTime=(1000*3600-1)*30;
            yield return new ProgressField(Clock,"存档游玩时间",0,maxTime);
            for(int i=0;i<6;i++)yield return new ProgressField(6982+i,Voyage.Counters[i+5],540000,maxTime);
            yield return new ProgressField(6976,"移动距离（克里梅莱）",30000000,999999999);
            yield return new ProgressField(538,"击败怪物",2000,999999);
            yield return new ProgressField(526,"击败古代种",100,999999);
            for(int i=0;i<5;i++)yield return new ProgressField(6977+i,Voyage.Counters[i],Voyage.Goals[i],Voyage.Bound(6977+i));
            yield return new ProgressField(6917,"名声",200,Voyage.Bound(6917));
        }
        internal int Near{get{return Goal-(Time?30:Id==6976?1000:1);}}
    }

    internal sealed partial class ProgressCopy {
        internal readonly IslandSave Source;
        internal readonly byte[] Info,Icon;
        internal readonly string Home;
        internal readonly Dictionary<int,int> Changes=new Dictionary<int,int>();
        internal readonly HashSet<int> Reveal=new HashSet<int>();
        internal readonly HashSet<string> Regions=new HashSet<string>();
        internal int Target;
        internal SurveyGrid Chart{get;private set;}
        internal SurveyScore Score{get;private set;}
        internal void Attach(SurveyGrid grid){
            Chart=grid;Score=grid==null?null:new SurveyScore(grid,Source.Raw);
        }
        internal int Projected{get{return Chart==null?0:Chart.Project(Score,Regions,Target);}}
        internal bool Mapping{get{return Regions.Count>0 || Target!=0;}}
        internal int Total{get{return Changes.Count+Reveal.Count+RecordCount+(Mapping?1:0);}}
        static readonly Regex Stamp=new Regex(@"Play Time +([0-9]{1,3}):([0-5][0-9]):([0-5][0-9])(?=[\r\n\0])",RegexOptions.CultureInvariant);
        // On .NET Framework, Enumerable.SequenceEqual enumerates these arrays
        // one byte at a time via IEnumerator. Index the bounded buffers directly.
        static bool Same(byte[] a,byte[] b){
            if(a.Length!=b.Length)return false;
            for(int i=0;i<a.Length;i++)if(a[i]!=b[i])return false;
            return true;
        }
        static string Digest(byte[] b){using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(b)).Replace("-","");}
        static string Child(string folder,string tail,bool create){
            string path=Path.Combine(folder,tail);
            if(create)Directory.CreateDirectory(path);
            if(!Directory.Exists(path) || (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new IOException("副本路径不可用或包含目录链接。");
            return path;
        }
        static byte[] FileBytes(string dir,string name,int limit){
            var file=new FileInfo(Path.Combine(dir,name));
            if(!file.Exists || file.Length<=0 || file.Length>limit || (file.Attributes&FileAttributes.ReparsePoint)!=0)
                throw new IOException("存档文件缺失、异常或使用了链接。");
            return File.ReadAllBytes(file.FullName);
        }
        internal ProgressCopy(string home,string slot){
            Home=Path.GetFullPath(home);
            if((File.GetAttributes(Home)&FileAttributes.ReparsePoint)!=0)throw new IOException("请从游戏原目录打开。");
            var root=Child(Child(Home,"savedata",false),"steamsave",false);
            string name=Path.GetFileName(slot);
            if(!Regex.IsMatch(name??"",@"^data[0-9]{4}\z") || !string.Equals(Path.GetFullPath(slot),Child(root,name,false),StringComparison.OrdinalIgnoreCase))
                throw new IOException("请选择列表中的原始存档。");
            var info=FileBytes(slot,"info.txt",16384);
            Icon=FileBytes(slot,"icon0.jpg",8388608);
            var baseline=FileBytes(slot,"savedata.dat",819200);
            Source=new IslandSave(slot);
            if(!Same(baseline,Source.Raw))throw new IOException("正在存档，请重新读取。");
            Info=info;
        }
        internal bool OriginalSeal(int i){return i>=0 && i<Exploration.Count && (Source.Raw[Exploration.Seals+i/8]&(1<<(i%8)))!=0;}
        internal void Reset(){ClearRecords();Changes.Clear();Reveal.Clear();Regions.Clear();Target=0;}
        internal void Stage(ProgressField f,string value){
            int before=f.Read(Source.Raw);
            int next=f.Parse(value,before);
            if(next==before)Changes.Remove(f.Id);else Changes[f.Id]=next;
        }
        static byte[] StampInfo(byte[] info,int before,int after){
            var matches=Stamp.Matches(Encoding.ASCII.GetString(info));
            if(matches.Count!=1)throw new IOException("读档时间格式无法识别。");
            var m=matches[0];
            int seconds=int.Parse(m.Groups[1].Value)*3600+int.Parse(m.Groups[2].Value)*60+int.Parse(m.Groups[3].Value);
            if(before<0 || seconds!=before/30)throw new IOException("存档与读档界面的计时不一致，请刷新。");
            var stamp=Encoding.ASCII.GetBytes(string.Format(CultureInfo.InvariantCulture,"Play Time {0,3}:{1:00}:{2:00}",after/108000,after/1800%60,after/30%60));
            if(stamp.Length!=m.Length)throw new IOException("此存档的时间栏长度不兼容。");
            var next=(byte[])info.Clone();stamp.CopyTo(next,m.Index);return next;
        }
        internal byte[] Build(out byte[] info,out string[] diff){
            IslandSave.Verify(Source.Raw,false);
            var b=(byte[])Source.Raw.Clone();info=(byte[])Info.Clone();
            var changes=new List<string>();
            foreach(var pair in Changes.OrderBy(p=>p.Key)){
                var f=ProgressField.All.FirstOrDefault(x=>x.Id==pair.Key);
                if(f==null || pair.Value<0 || pair.Value>f.Max || (f.Time && pair.Value%30!=0))
                    throw new IOException("所选计数或数值超出范围。");
                int value=f.Read(b);
                if(value<0)throw new IOException("原计数异常。");
                if(pair.Value==value)continue;
                if(f.Id==ProgressField.Clock)info=StampInfo(Info,value,pair.Value);
                BitConverter.GetBytes(pair.Value).CopyTo(b,f.Offset);
                changes.Add(f.Label+"    "+f.Format(value)+"  →  "+f.Format(pair.Value));
            }
            int count=0;
            foreach(int i in Reveal){
                if(i<0 || i>=Exploration.Count)throw new IOException("揭示编号无效。");
                if(OriginalSeal(i))continue;
                b[Exploration.Seals+i/8]|=(byte)(1<<(i%8));count++;
            }
            if(count>0)changes.Add("新增揭示标记    "+count+"  ·  "+string.Join(" ",Reveal.Where(i=>!OriginalSeal(i)).OrderBy(i=>i)));
            if(Mapping){
                if(Chart==null || Score==null)throw new IOException("无法加载探索率表。");
                int after=Chart.Apply(b,Score,Regions,Target);
                if(after!=Score.Total){
                    changes.Add("主岛探索    "+SurveyGrid.Percent(Score.Total)+"  →  "+SurveyGrid.Percent(after)+
                        "    新增 "+(after-Score.Total).ToString("N0")+" 格");
                    if(Regions.Count>0)changes.Add("选定地区    "+string.Join("、",Regions.OrderBy(p=>p).Select(p=>Chart.Names[p].Title)));
                }
            }
            ApplyRecords(b,info,changes);
            if(Same(b,Source.Raw))throw new IOException("请先更改至少一项。");
            IslandSave.Verify(b,true);IslandSave.Verify(b,false);
            diff=changes.ToArray();return b;
        }
        // Parse the exact output again without creating a game slot. Never use
        // the mutable form values as a substitute for the generated bytes.
        internal IslandSave Simulate(out string[] diff){
            byte[] info;
            var result=new IslandSave(Build(out info,out diff));
            foreach(var f in ProgressField.All){
                int next;if(!Changes.TryGetValue(f.Id,out next))next=f.Read(Source.Raw);
                if(f.Read(result.Raw)!=next)throw new IOException("回读失败，计数不符。");
            }
            if(Changes.ContainsKey(ProgressField.Clock)){
                int clock=ProgressField.ClockField.Read(result.Raw);
                StampInfo(info,clock,clock);
            }
            for(int i=409600;i<result.Raw.Length-8;i++)
                if(Source.Raw[i]!=result.Raw[i])throw new IOException("重试快照不一致。");
            if(Chart!=null && new SurveyScore(Chart,result.Raw).Total!=Projected)throw new IOException("地图探索率不符。");
            return result;
        }
        void CheckOriginal(){
            if(!Same(Source.Raw,FileBytes(Source.Folder,"savedata.dat",819200)) ||
               !Same(Info,FileBytes(Source.Folder,"info.txt",16384)) || !Same(Icon,FileBytes(Source.Folder,"icon0.jpg",8388608)))
                throw new IOException("源文件已变化，请刷新后再做副本。");
        }
        internal string Export(){
            byte[] info;string[] diff;var data=Build(out info,out diff);
            CheckOriginal();
            string dir=Child(Child(Child(Home,"Ys8-ModProject",true),"equipment",true),"progress-copies",true);
            string stamp=DateTime.Now.ToString("yyyyMMdd-HHmmss-fff");
            string name=Path.GetFileName(Source.Folder).Substring(4)+"-"+stamp+"-"+Guid.NewGuid().ToString("N").Substring(0,8);
            string stage=Path.Combine(dir,".tmp-"+name),dest=Path.Combine(dir,"副本-"+name);
            if(Directory.Exists(stage) || Directory.Exists(dest))throw new IOException("目录冲突，请重试。");
            Directory.CreateDirectory(stage);
            try{
                string copy=Child(stage,"存档副本",true);
                var contents=new Dictionary<string,byte[]>{{"savedata.dat",data},{"info.txt",info},{"icon0.jpg",Icon}};
                foreach(var f in contents){
                    using(var stream=new FileStream(Path.Combine(copy,f.Key),FileMode.CreateNew,FileAccess.Write,FileShare.None))stream.Write(f.Value,0,f.Value.Length);
                    if(!Same(FileBytes(copy,f.Key,f.Value.Length),f.Value))throw new IOException("副本回读不符。");
                }
                IslandSave.Verify(File.ReadAllBytes(Path.Combine(copy,"savedata.dat")),false);
                File.WriteAllLines(Path.Combine(stage,"变更记录.txt"),new[]{
                    "伊苏 VIII  ·  进度副本    "+stamp,"来源    "+Path.GetFileName(Source.Folder),
                    "此副本未安装到游戏槽位。自行载入可能触发成就或自动存档。","",
                    "原存档 SHA-256    "+Digest(Source.Raw),"副本 SHA-256    "+Digest(data),""}.Concat(diff),Encoding.UTF8);
                CheckOriginal();
                Directory.Move(stage,dest);
            }finally{
                if(Directory.Exists(stage)){
                    var copy=Path.Combine(stage,"存档副本");
                    if(Directory.Exists(copy)){
                        foreach(var f in new[]{"savedata.dat","icon0.jpg","info.txt"})File.Delete(Path.Combine(copy,f));
                        Directory.Delete(copy);
                    }
                    File.Delete(Path.Combine(stage,"变更记录.txt"));Directory.Delete(stage);
                }
            }
            return dest;
        }
    }
}