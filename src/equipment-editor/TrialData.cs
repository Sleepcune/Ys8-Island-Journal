using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;

namespace Ys8Gear {
    internal sealed class TrialFrame {
        internal int Stage,Rank,Mode,Retry,Sp,Actor;
        internal bool Rush,Wiped,TitleMode;
        internal long World,Owner,Unit;
        internal float Hp;
        internal short[] Items;
        internal static readonly int[] Drugs=Stock.ById.Values.Where(x=>x.Group=="药品" || x.Group=="果实" || x.Group=="料理").Select(x=>x.Id).OrderBy(x=>x).ToArray();
        internal bool Used(TrialFrame last){
            return Items.Where((n,i)=>n<last.Items[i]).Any();
        }
        internal string RuleBreak(TrialFrame prev,int rules){
            if((rules&4)!=0 && Mode!=2 && Mode!=3)return "非单人模式";
            if(prev==null || prev.Stage!=Stage || prev.World!=World)return null;
            if(Rush && Retry>prev.Retry)return "车轮战重试";
            if((rules&1)!=0 && Actor==prev.Actor && Hp<prev.Hp)return "受到伤害";
            if((rules&2)!=0 && Used(prev))return "消耗了药品、果实或料理";
            return null;
        }
    }
    public sealed partial class LiveGear {
        int TrialFlag(int id){return Num(engine+0x2c6a10+4*id);}
        internal TrialFrame TrialRead(){
            bool rush;
            int n=TrialStage(out rush);
            if(n<2 || n==35 || !Current() || TrialFlag(493)!=0)return null;
            long m=Bag();
            var f=new TrialFrame{TitleMode=TrialFlag(492)==1,World=engine,Owner=m,Unit=leader,Stage=n,Rush=rush,Mode=TrialFlag(6974),Rank=TrialFlag(6971),
                Retry=TrialFlag(6973),Sp=Num(m+0x20e58),Actor=LeaderIndex,Hp=BitConverter.ToSingle(Read(leader+0x1088,4),0)};
            if(!(f.Hp>=0 && f.Hp<=9999) || f.Rank<0 || f.Rank>4 || f.Mode<0 || f.Mode>3 || f.Sp<0 || f.Sp>20000)return null;
            if(f.Hp==0 && f.Mode<=2){
                if(f.Mode==2)f.Wiped=true;
                else{
                    int[] party=Party();
                    f.Wiped=party.Length==3-f.Mode && party.Contains(f.Actor) &&
                        party.All(i=>BitConverter.ToSingle(Read(ActorAt(i)+0x1088,4),0)==0);
                }
            }
            var bag=Read(m+0x20f34,972*2);
            f.Items=TrialFrame.Drugs.Select(id=>BitConverter.ToInt16(bag,2*id)).ToArray();
            if(f.Items.Any(x=>x<0 || x>999) || !Current() || TrialFlag(6972)!=n || TrialFlag(456)!=1)return null;
            return f;
        }
        // Only on a user click. Never touch story data or the game's stage selector.
        internal void Relay(TrialFrame from,int expected,bool rest){
            var f=TrialRead();
            if(from==null || !from.TitleMode || f==null || f.Stage!=expected || from.Stage==expected || f.World!=from.World ||
                f.Owner!=from.Owner || f.Actor!=from.Actor || f.Mode!=from.Mode || f.Rank!=from.Rank ||
                f.Hp<1 || from.Hp<1 || TrialFlag(492)!=1)throw new IOException("只支持标题计时战中相同角色、难度和模式的下一场。");
            var h=Inspect(f.Actor);
            if(h.Actor!=f.Unit || h.Hp!=f.Hp)throw new IOException("角色状态变化，请稍后重试。");
            var plan=new List<Change>();
            float hp=Math.Min(h.Maximum(h.Values[0]),rest?9999f:from.Hp);
            int spMax=100*Math.Max(100,Math.Min(200,TrialFlag(451)));
            int sp=rest?spMax:Math.Min(spMax,from.Sp);
            if(!(hp>=1 && hp<=9999))throw new IOException("生命上限异常。");
            if(f.Hp!=hp)plan.Add(new Change{At=f.Unit+0x1088,Before=BitConverter.GetBytes(f.Hp),After=BitConverter.GetBytes(hp)});
            if(f.Sp!=sp)plan.Add(new Change{At=f.Owner+0x20e58,Before=BitConverter.GetBytes(f.Sp),After=BitConverter.GetBytes(sp)});
            for(int j=0;j<f.Items.Length;j++){
                int id=TrialFrame.Drugs[j];
                short left=from.Items[j];
                if(left==f.Items[j] || left>Stock.ById[id].Limit || left<0)continue;
                plan.Add(new Change{At=f.Owner+0x20f34+2*id,Before=BitConverter.GetBytes(f.Items[j]),After=BitConverter.GetBytes(left)});
            }
            Func<bool> valid=()=>Current() && f.World==engine && f.Unit==leader && f.Owner==Bag() && TrialFlag(456)==1 &&
                TrialFlag(492)==1 && TrialFlag(6972)==expected && TrialFlag(493)==0 && TrialFlag(6974)==f.Mode && TrialFlag(6971)==f.Rank;
            var done=new Stack<Change>();
            try{
                foreach(var p in plan){
                    if(!valid() || !Read(p.At,p.Before.Length).SequenceEqual(p.Before))throw new IOException("场景或数值正在变化。");
                    done.Push(p);Write(p,p.After);
                }
                if(!valid() || plan.Any(p=>!Read(p.At,p.After.Length).SequenceEqual(p.After)))throw new IOException("游戏已刷新数值。");
            }catch(IOException ex){
                bool ok=true;
                foreach(var p in done)try{
                    if(!valid()){ok=false;continue;}
                    var bytes=Read(p.At,p.After.Length);
                    if(bytes.SequenceEqual(p.After))Write(p,p.Before);else if(!bytes.SequenceEqual(p.Before))ok=false;
                }catch(IOException){ok=false;}
                throw new IOException(ex.Message+(ok?" 未完成接续。":" 请退出计时战核对数值。"));
            }
        }
    }

    internal sealed class TrialRecord {
        internal string Route,Grade,Date,Source,Reason;
        internal int Rules,Rank,Mode,Wins;
        internal long Ticks;
        internal long[] Splits;
        internal bool Won{get{return Grade!="—";}}
        internal static string GradeFor(bool won,long ticks,long best){
            if(!won)return "—";
            if(best<=0)return "A";
            return ticks<=best?"S":ticks<=1.1*best?"A":ticks<=1.25*best?"B":"C";
        }
        internal string Line(){
            return String.Join("\t",Route,Rules,Rank,Mode,Wins,Ticks,Grade,Date,Source,Reason,String.Join(",",Splits));
        }
        internal static IEnumerable<TrialRecord> Read(string path){
            if(!File.Exists(path))yield break;
            foreach(string line in File.ReadLines(path)){
                var p=line.Split('\t');
                if(p.Length==4)p=new[]{"G"+p[0],"0","-1","-1",p[3].Split(',').Length.ToString(),p[1],"A",p[2],"R36 手动","通关",p[3]};
                if(p.Length!=11 || p[7].Length<16)continue;
                var r=new TrialRecord{Route=p[0],Grade=p[6],Date=p[7],Source=p[8],Reason=p[9]};
                if(!int.TryParse(p[1],out r.Rules) || !int.TryParse(p[2],out r.Rank) || !int.TryParse(p[3],out r.Mode) ||
                   !int.TryParse(p[4],out r.Wins) || !long.TryParse(p[5],out r.Ticks) || r.Ticks<0 || r.Wins<0 || r.Wins>40)continue;
                var a=p[10].Length==0?new string[0]:p[10].Split(',');
                r.Splits=new long[a.Length];
                if(a.Length!=r.Wins || a.Where((v,i)=>!long.TryParse(v,out r.Splits[i]) || r.Splits[i]<0 || r.Splits[i]>r.Ticks || (i>0 && r.Splits[i]<r.Splits[i-1])).Any())continue;
                yield return r;
            }
        }
    }
}
