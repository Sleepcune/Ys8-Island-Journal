using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;

namespace Ys8Gear
{
    internal sealed class Growth
    {
        readonly float[] data;
        readonly int[] floor=new int[100];
        internal Growth(byte[] bytes)
        {
            data=Enumerable.Range(0,8).Select(i=>BitConverter.ToSingle(bytes,i*4)).ToArray();
            if(!data.All(x=>x>0 && x<=600000) || data[6]<50 || data[6]>200 || data[7]<400000)
                throw new IOException("角色成长表无效。");
            float sum=0;
            for(int i=2;i<=99;i++){
                float unit=(i-2)/98f;
                float cost=data[6]+(data[7]-data[6])*(float)Math.Pow(unit,2.5f);
                sum+=cost;
                floor[i]=(int)(sum+0.5f);
            }
        }
        internal int Floor(int lv){return floor[lv];}
        internal int Max{get{return floor[99];}}
        internal int Level(float xp){
            if(!(xp>=0 && xp<=Max))throw new IOException("累计经验范围为 0 至 "+Max+"。");
            int lv=1;
            while(lv<99 && xp>=floor[lv+1])++lv;
            return lv;
        }
        internal float Stat(int lv,int i){
            int k=i*2;
            float x=(float)Math.Pow((lv-1)/98f,i==0?1.15f:1.03f);
            return data[k]+(data[k+1]-data[k])*x;
        }
    }
    internal sealed class Hero
    {
        internal int Index,Level,Weapon;
        internal long World,Actor,Slots,Manager;
        internal float Hp,Bonus,Exp;
        internal Growth Curve;
        internal float[] Values;
        internal int[] Skill,Rank;
        internal Hero Copy(){
            var copy=(Hero)MemberwiseClone();
            copy.Values=(float[])Values.Clone();
            copy.Skill=(int[])Skill.Clone();
            copy.Rank=(int[])Rank.Clone();
            return copy;
        }
        internal bool Same(Hero h){
            return h!=null && World==h.World && Manager==h.Manager && Actor==h.Actor &&
                Index==h.Index && Slots==h.Slots && Weapon==h.Weapon;
        }
        internal bool Matches(Hero h){
            return Same(h) && Level==h.Level && Exp==h.Exp && Values.SequenceEqual(h.Values) &&
                Skill.SequenceEqual(h.Skill) && Rank.SequenceEqual(h.Rank);
        }
        internal float Maximum(float basis){return Math.Min(9999,basis+Bonus);}
        internal void Validate(){
            if(Level<1 || Level>99 || !(Exp>=0 && Exp<=99999999) || !Values.All(x=>x>=0.5f && x<=9999))
                throw new IOException("角色属性超出可编辑范围。");
            if(!(Hp>=1 && Hp<=9999 && Math.Abs(Bonus)<=100000 && Maximum(Values[0])>=1))
                throw new IOException("角色暂时无法编辑，请先恢复生命。");
        }
        internal void SetProgress(float xp){
            int lv=Curve.Level(xp);
            if(lv!=Level)for(int i=0;i<3;++i)Values[i]=Curve.Stat(lv,i);
            Level=lv;
            Exp=xp;
        }
        internal void Learn(int n){
            if(Skill[n]!=-1 || Rank[n]!=0 || Index>=6)throw new IOException("该技能当前不能习得。");
            Skill[n]=1;
            Rank[n]=1;
        }
        internal void SetSkill(int n,int value){
            if(Skill[n]<0 || value<0 || value>SkillTable.Max(n))throw new IOException("请核对技能熟练度范围。");
            Skill[n]=value;
            Rank[n]=SkillTable.Rank(n,value);
        }
    }
    public sealed partial class LiveGear
    {
        internal int LeaderIndex{get{return BitConverter.ToInt32(Read(leader+0x3550,4),0)-1;}}
        int Num(long at){return BitConverter.ToInt32(Read(at,4),0);}
        long ActorAt(int index){return Pointer(engine+0x2ebc28+index*0x78);}
        bool Stable(Hero h){
            return Current() && engine==h.World && Num(engine+0x2c717c)==0 &&
                Pointer(module+0x4f90d0)==h.Manager && Pointer(h.Manager+0x1e00)==engine &&
                ActorAt(h.Index)==h.Actor && Num(h.Actor+0x3550)==h.Index+1 && Num(h.Actor+0x78)==1 &&
                Pointer(h.Actor+Equipment)==h.Slots && h.Slots==h.Manager+0x1e6e4+0x1dc*h.Index &&
                (h.Index<6 || h.Actor==leader) && ReadSlots(h.Slots)[0]==h.Weapon;
        }
        internal int[] Party(){
            if(!Current())return new int[0];
            var result=new List<int>();
            int current=LeaderIndex;
            for(int i=0;i<10;i++){
                if(i>=6 && i!=current)continue;
                long a=ActorAt(i);
                if(a==0 || Num(a+0x3550)!=i+1 || Num(a+0x78)!=1)continue;
                long e=Pointer(a+Equipment);
                if(e==0)continue;
                int w=ReadSlots(e)[0];
                if(w>0 && disk.ContainsKey(w) && disk[w].Weapon)result.Add(i);
            }
            return result.ToArray();
        }
        internal Hero Inspect(int index){
            if(!Current() || index<0 || index>=10)throw new IOException("等待读档或切换角色完成。");
            long a=ActorAt(index);
            if(a==0)throw new IOException("这位队友暂时不在队中。");
            long e=Pointer(a+Equipment);
            var worn=ReadSlots(e);
            var h=new Hero{Index=index,World=engine,Actor=a,Slots=e,Manager=Pointer(module+0x4f90d0),Weapon=worn[0]};
            if(h.Weapon<=0 || !disk.ContainsKey(h.Weapon) || !disk[h.Weapon].Weapon || !Stable(h))
                throw new IOException("队伍正在变化，请等场景稳定。");
            h.Curve=new Growth(Read(h.Manager+0x180778+32*index,32));
            var raw=Read(a+0x1080,44);
            h.Level=BitConverter.ToInt32(raw,0);
            h.Hp=BitConverter.ToSingle(raw,8);
            h.Exp=BitConverter.ToSingle(raw,40);
            h.Values=new[]{BitConverter.ToSingle(raw,4),BitConverter.ToSingle(raw,12),BitConverter.ToSingle(raw,16)};
            var bonus=Read(a+0x10c0,8);
            h.Bonus=BitConverter.ToSingle(bonus,0);
            if(BitConverter.ToSingle(bonus,4)!=0)throw new IOException("当前生命加成暂不支持编辑。");
            if(Read(e+0x127,1)[0]!=0)foreach(int id in worn.Where(i=>i>0)){
                if(!disk.ContainsKey(id))throw new IOException("装备已改变。");
                var effects=Read(Record(disk[id]),48);
                for(int i=0;i<48;i+=8)if(BitConverter.ToInt32(effects,i)==27)h.Bonus+=10f*BitConverter.ToInt32(effects,i+4);
            }
            var skills=Read(e,144);
            h.Skill=Enumerable.Repeat(-2,12).ToArray();
            h.Rank=new int[12];
            for(int n=0;n<12;n++){
                int offset=n*12,rank=BitConverter.ToInt32(skills,offset+4),points=BitConverter.ToInt32(skills,offset+8);
                if(BitConverter.ToInt16(skills,offset)!=Math.Min(5,index)*62+n+1)continue;
                int learned=BitConverter.ToInt16(skills,offset+2);
                if(index<6 && learned==0 && rank==0 && points==-1)h.Skill[n]=-1;
                if(learned!=1 || rank<1 || rank>3 || points<0 || points>99999999)continue;
                h.Skill[n]=points;
                h.Rank[n]=rank;
            }
            h.Validate();
            if(!Stable(h))throw new IOException("队伍已变化。");
            return h;
        }
        bool Assigned(Hero h,int n){
            var buttons=Read(h.Slots+0xf0,8);
            return Enumerable.Range(0,4).Any(i=>BitConverter.ToInt16(buttons,2*i)==n);
        }
        static byte[] Pack(int rank,int xp){return BitConverter.GetBytes(rank).Concat(BitConverter.GetBytes(xp)).ToArray();}
        internal Hero CommitHero(Hero before,Hero target,bool allowClamp,Hero undoSource){
            Hero now=Inspect(before.Index);
            if(!before.Matches(now) || !before.Same(target))throw new IOException("读数已变化，请重新读取后再试。");
            target.Validate();
            bool undo=target.Matches(undoSource);
            if(!undo && (target.Level!=before.Level || target.Exp!=before.Exp) &&
                target.Level!=now.Curve.Level(target.Exp))throw new IOException("等级和经验不匹配。");
            var plan=new List<Change>();
            Action<long,byte[],byte[]> add=(at,oldValue,newValue)=>{
                if(!oldValue.SequenceEqual(newValue))plan.Add(new Change{At=at,Before=oldValue,After=newValue});
            };
            for(int n=0;n<12;n++){
                if(before.Skill[n]==target.Skill[n] && before.Rank[n]==target.Rank[n])continue;
                bool remove=target.Skill[n]==-1;
                if(before.Skill[n]<-1 || target.Skill[n]<-1 ||
                    (remove && (!undo || target.Rank[n]!=0)) ||
                    (!undo && (target.Skill[n]>SkillTable.Max(n) || SkillTable.Rank(n,target.Skill[n])!=target.Rank[n])))
                    throw new IOException("技能状态异常或熟练度超出范围。");
                if(remove && Assigned(now,n))throw new IOException("请先在游戏中卸下新学的技能，再撤销。");
                long at=now.Slots+12*n;
                var head=BitConverter.GetBytes((short)(Math.Min(5,now.Index)*62+n+1));
                byte[] oldBytes=head.Concat(BitConverter.GetBytes((short)(before.Skill[n]<0?0:1))).Concat(Pack(before.Rank[n],before.Skill[n])).ToArray();
                byte[] newBytes=head.Concat(BitConverter.GetBytes((short)(remove?0:1))).Concat(Pack(target.Rank[n],target.Skill[n])).ToArray();
                add(at,oldBytes,newBytes);
            }
            long st=now.Actor+0x1080;
            for(int i=1;i<=2;i++)add(st+8+4*i,BitConverter.GetBytes(now.Values[i]),BitConverter.GetBytes(target.Values[i]));
            if(now.Values[0]!=target.Values[0]){
                float max=now.Maximum(target.Values[0]);
                if(max<1)throw new IOException("生命上限无效。");
                if(max<now.Hp){
                    if(!allowClamp)throw new IOException("当前生命已变化，请重新确认。");
                    add(st+4,BitConverter.GetBytes(now.Values[0]).Concat(BitConverter.GetBytes(now.Hp)).ToArray(),
                        BitConverter.GetBytes(target.Values[0]).Concat(BitConverter.GetBytes(max)).ToArray());
                }else add(st+4,BitConverter.GetBytes(now.Values[0]),BitConverter.GetBytes(target.Values[0]));
            }
            add(st+40,BitConverter.GetBytes(now.Exp),BitConverter.GetBytes(target.Exp));
            add(st,BitConverter.GetBytes((short)now.Level),BitConverter.GetBytes((short)target.Level));
            var attempted=new List<Change>();
            try{
                foreach(var part in plan){
                    if(!Stable(now) || Num(st)!=now.Level || !Read(part.At,part.Before.Length).SequenceEqual(part.Before))
                        throw new IOException("角色状态已变化，请重新读取。");
                    if(part.Before.Length==12 && BitConverter.ToInt16(part.After,2)==0 &&
                        Assigned(now,(int)((part.At-now.Slots)/12)))throw new IOException("请先卸下新学的技能。");
                    attempted.Add(part);
                    Write(part,part.After);
                }
                var result=Inspect(now.Index);
                if(!result.Matches(target))throw new IOException("游戏刷新了数值，请重新读取。");
                return result;
            }catch(Exception ex){
                bool incomplete=false;
                attempted.Reverse();
                foreach(var part in attempted){
                    try{
                        if(!Stable(now) || (Num(st)!=now.Level && !(part.At==st && Num(st)==target.Level)))
                        {incomplete=true;continue;}
                        var actual=Read(part.At,part.After.Length);
                        if(actual.SequenceEqual(part.After))Write(part,part.Before);
                        else if(!actual.SequenceEqual(part.Before))incomplete=true;
                    }catch(IOException){incomplete=true;}
                }
                if(incomplete)throw new IOException("无法完整撤回，请核对属性。",ex);
                throw;
            }
        }
    }
}
