using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Ys8Gear {
    // Every row comes from a fixed catalog with its own write routine.
    // No generic flag/offset editor, Steam handle or live target is exposed.
    internal sealed class RecordChange {
        internal readonly int Id,Group;
        internal readonly string Name,Note,Key;
        internal readonly Action<byte[]> Apply;
        internal RecordChange(int group,int id,string name,string note,Action<byte[]> apply){
            Group=group;Id=id;Name=name;Note=note;Apply=apply;
            int family=group==8 || group==15 || group==16?2:group==26 || group==27?25:group;
            Key=family+"/"+id;
        }
        public override string ToString(){return Name;}
    }

    internal sealed partial class ProgressCopy {
        readonly Dictionary<string,RecordChange> marks=new Dictionary<string,RecordChange>();
        readonly Dictionary<int,RecordChange[]> catalog=new Dictionary<int,RecordChange[]>();
        internal IEnumerable<IGrouping<int,RecordChange>> RecordGroups{get{return marks.Values.GroupBy(x=>x.Group).OrderBy(x=>x.Key);}}
        internal int RecordCount{get{return marks.Count;}}
        internal void ClearRecords(){marks.Clear();}
        internal bool Selected(RecordChange row){return marks.ContainsKey(row.Key);}
        internal RecordChange[] Choices(int group){
            RecordChange[] rows;
            if(!catalog.TryGetValue(group,out rows)){
                rows=Voyage.Missing(Home,Source,group).ToArray();
                catalog.Add(group,rows);
            }
            return rows;
        }
        internal static bool Single(int group){return group==15 || group==17 || group==25;}
        internal void Choose(RecordChange row,bool active){
            RecordChange[] valid;
            if(row==null || !catalog.TryGetValue(row.Group,out valid) || !valid.Contains(row))throw new IOException("此记录不属于当前存档。");
            if(!active){marks.Remove(row.Key);return;}
            if(marks.ContainsKey(row.Key))return;
            if(Single(row.Group)){
                foreach(var p in marks.Values.Where(x=>x.Group==row.Group).ToArray())marks.Remove(p.Key);
            }
            marks[row.Key]=row;
        }
        internal void SelectRows(int group,IEnumerable<RecordChange> rows,bool active){
            foreach(var p in rows){if(p.Group!=group)throw new IOException("记录分类不符。");Choose(p,active);}
        }
        void ApplyRecords(byte[] data,byte[] info,List<string> diff){
            var chests=new HashSet<int>();
            foreach(var group in RecordGroups){
                foreach(var change in group){
                    change.Apply(data);
                    if(change.Group==3)chests.Add(change.Id);
                    if(change.Group==40){
                        int level=Voyage.Level(Source);
                        string old="<"+Voyage.Codes[level]+">";
                        var title=Encoding.ASCII.GetString(info,0,Math.Min(128,info.Length));
                        int start=title.IndexOf(old,StringComparison.Ordinal),end=title.IndexOf('\0');
                        if(start<0 || end<=start+old.Length-1)throw new IOException("无法同步难度标签，已取消。");
                        info[start]=(byte)'[';info[start+old.Length-1]=(byte)']';
                    }
                }
                diff.Add(Voyage.Titles[group.Key-1]+"   ·   "+group.Count()+" 项    "+string.Join("、",group.Select(x=>x.Name)));
            }
            if(chests.Count>0)IslandSave.AddChestIcons(data,chests);
        }
        internal static string RecordNote(int group){
            switch(group){
            case 2: case 8: case 15: case 16:return "只补曾获得记录，不生成装备或增加数量。";
            case 3:return "仅登记可用的主岛宝箱。不会发放奖励，可能错过箱内道具。";
            case 4:return "按人物补齐笔记，可能提前显示剧情。";
            case 5:return "学习选中的食谱，不消耗食材。";
            case 6:return "只补首次钓获和图鉴，不增加背包数量。";
            case 7:return "登记未记录的魔物，不增加总击败数。";
            case 10:return "只登记已有线索且到访过的景点。可能跳过发现动画。";
            case 12:return "补已开放的村落防卫设施，保留其他设施与材料。";
            case 14:return "只提升已加入的伙伴。可能跳过送礼事件。";
            case 17:return "选择一种普通素材，将持有量补到 888。";
            case 25:return "将一场已有胜绩的迎击战改为 S 级。";
            case 26:case 27:return "只调整已有的战绩等级，不新增关卡或发放奖励。";
            case 28:return "选中技能会习得并升至满级。";
            case 36:return "只补档内救援统计，不发奖励。第 3 项关联剧情，保留原值。";
            case 53:return "只补前五段试炼记录。最后一段和结局需在游戏中完成。";
            case 40:return "只清除当前噩梦或地狱档的难度变化记录。不会补通关。";
            default:return null;
            }
        }
        internal static int FieldId(int n){
            if(n==9)return 6976;
            if(n==18)return 538;
            if(n==19)return 526;
            if(n>=20 && n<=24)return 6977+new[]{3,2,0,1,4}[n-20];
            if(n>=29 && n<=34)return 6982+n-29;
            return n==37?6917:0;
        }
        internal static bool Supports(int n){return n==1 || FieldId(n)!=0 || RecordNote(n)!=null;}
    }

    internal static partial class Voyage {
        static void Ever(byte[] data,int id){
            if(id<1 || id>=1008)throw new IOException("道具编号超出图鉴。");
            data[0xc0b4+id/4]|=(byte)(1<<(2*(id%4)));
        }
        static string ItemName(ILookup<string,string> names,int id){
            var s=names[id.ToString()].FirstOrDefault();
            return string.IsNullOrWhiteSpace(s)?"道具 "+id:s;
        }
        // Construct candidates from immutable snapshot values; click handlers
        // cannot pass a new id, rank, raw bit mask or write address.
        internal static IEnumerable<RecordChange> Missing(string home,IslandSave save,int group){
            byte[] raw=save.Raw;
            if(group==2 || group==8 || group==15 || group==16){
                var items=Rows(home,"item").Where(r=>r.Length>1).ToLookup(r=>r[0],r=>r[1]);
                var ids=group==2?BookItems:group==8?Materials:group==15?BestWeapons:SmithChain;
                foreach(int id in ids.Distinct())if(!Obtained(save,id))
                    yield return new RecordChange(group,id,ItemName(items,id),"图鉴  ·  "+id,b=>Ever(b,id));
            }else if(group==3){
                foreach(var c in IslandData.Chests){
                    if(c[0]>=3700)continue;
                    var point=Spot.Box(c[0]);int old=save.Get(c[0]);
                    if(point==null || (old&0x200000)!=0 || !point.Available(save.Get))continue;
                    if(old!=0 && ((old&1023)!=c[1] || (old>>20)!=0x400))continue;
                    yield return new RecordChange(group,c[0],point.Name,point.Map+"  ·  "+c[0],b=>IslandSave.MarkChest(b,c,false));
                }
            }else if(group==4){
                var people=Rows(home,"drchara").Where(r=>r.Length>9 && r[0].StartsWith("DRCHA_")).ToArray();
                if(people.Length!=NoteCount.Length)throw new IOException("人物笔记版本不符。");
                for(int k=1;k<people.Length;k++){
                    int id=k;if(ParentEntry[id]>=0)continue;
                    int mask=(1<<(1+NoteCount[id]))-1,seen=Notes(save,id)&mask;
                    if(seen==mask)continue;
                    int slot=Enumerable.Range(1,people.Length-1).FirstOrDefault(i=>(i==id || ParentEntry[i]==id) &&
                        ((save.Get(6855+i/6)>>(5*(i%6)))&1)!=0);
                    if(slot==0)slot=id;
                    int at=IslandSave.Flag(6855+slot/6),value=mask<<(5*(slot%6));
                    string name=people[slot][6];
                    if(name.StartsWith("{{"))name="人物 "+id;
                    yield return new RecordChange(group,id,name,(seen==0?"未登记":"已有部分记录")+"  ·  "+(1+NoteCount[id])+" 条",
                        b=>BitConverter.GetBytes(BitConverter.ToInt32(b,at)|value).CopyTo(b,at));
                }
            }else if(group==5){
                var names=Rows(home,"item").Where(r=>r.Length>1).ToLookup(r=>r[0],r=>r[1]);
                for(int i=0;i<Recipes.Length;i++){
                    int id=i+1850;if(save.Get(id)!=0)continue;
                    yield return new RecordChange(group,id,ItemName(names,Recipes[i]),"食谱 "+(1+i),b=>BitConverter.GetBytes(1).CopyTo(b,IslandSave.Flag(id)));
                }
            }else if(group==6){
                var fish=Rows(home,"fish").Where(r=>r.Length>1).ToLookup(r=>r[0],r=>r[1]);
                foreach(var f in IslandData.Fish){
                    int id=f[0];if(BitConverter.ToUInt16(raw,0x40138+2*id)!=0)continue;
                    string key=id<25?"FISH_"+(id-1).ToString("D3"):"FISH_BIG_FISH"+(id-26).ToString("D2");
                    yield return new RecordChange(group,id,fish[key].FirstOrDefault()??key,id<25?"鱼类":"鱼王",b=>IslandSave.Catch(b,f));
                }
            }else if(group==7){
                var names=Rows(home,"monslib").Where(r=>r.Length>1).ToLookup(r=>r[0],r=>r[1]);
                foreach(int id in Bestiary){
                    if(raw[0xbfb4+id]!=0)continue;
                    var key=monsterIds[id-1];
                    yield return new RecordChange(group,id,names[key].FirstOrDefault()??key,key,b=>b[0xbfb4+id]=1);
                }
            }else if(group==10){
                foreach(var row in Locations(home,save))yield return row;
            }else if(group==12){
                foreach(var row in Construction(save))yield return row;
            }else if(group==14){
                foreach(var p in People(home,save,false)){
                    if(p.Max<=0 || p.Id==6873 || p.Done || save.Get(p.Id)<0)continue;
                    yield return new RecordChange(group,p.Id,p.Name,p.State,b=>BitConverter.GetBytes(p.Max).CopyTo(b,IslandSave.Flag(p.Id)));
                }
            }else if(group==17){
                foreach(int id in Materials){
                    Stock item;
                    if(!Stock.ById.TryGetValue(id,out item) || item.Limit<888 || item.Special)continue;
                    int qty=BitConverter.ToInt16(raw,0xb4ec+id*2);if(qty<0 || qty>=888)continue;
                    yield return new RecordChange(group,id,item.Name,qty+"  →  888",b=>{
                        BitConverter.GetBytes((short)888).CopyTo(b,0xb4ec+id*2);Ever(b,id);
                    });
                }
            }else if(group>=25 && group<=27){
                var stages=Rows(home,"intstage").Where(x=>x.Length>1 && x[0].StartsWith("INTERCEPT_STAGE")).Select(x=>x[1]).ToArray();
                var used=new HashSet<int>();
                for(int j=0;j<32;j++){
                    int pos=0x41c0c+16*j,id=raw[pos],rank=raw[pos+1]&15;
                    if((group==27?id<19 || id>27:id<1 || id>17) || !used.Add(id))continue;
                    // Do not promote an unplayed slot or a damaged result. 1 is
                    // the game's failed rank, 2..5 are completed results.
                    if(rank<1 || rank>4 || (group==25 && rank==1))continue;
                    int next=rank==1?2:5;
                    int page=id<10?id-1:id; // STAGE10 was moved after the scoring stages.
                    string name=page<stages.Length?stages[page]:"战斗 "+id;
                    yield return new RecordChange(group,id,name,next==5?"已有胜绩  →  S":"未通过  →  C",
                        b=>b[pos+1]=(byte)((b[pos+1]&240)|next));
                }
            }else if(group==28){
                for(int a=0;a<6;a++)for(int j=0;j<SkillTable.Names[a].Length;j++){
                    int id=a*62+j+1,at=0x684+a*0x19c+j*12;
                    if(BitConverter.ToInt16(raw,at)!=id)continue;
                    int learned=BitConverter.ToInt16(raw,at+2),rank=BitConverter.ToInt32(raw,at+4),xp=BitConverter.ToInt32(raw,at+8);
                    if(learned<0 || learned>1 || rank<0 || rank>=3 || xp< -1 || xp>99999999)continue;
                    int limit=Math.Max(SkillTable.Max(j),xp);
                    yield return new RecordChange(group,id,SkillTable.Names[a][j],units[a]+"  ·  "+(learned==1?"Lv. "+rank:"未习得"),
                        b=>{
                            BitConverter.GetBytes((short)1).CopyTo(b,at+2);BitConverter.GetBytes(3).CopyTo(b,at+4);
                            BitConverter.GetBytes(limit).CopyTo(b,at+8);
                        });
                }
            }else if(group==36){
                // The third trophy bit is also a quest completion predicate.
                // The other nine have separate event flags. Never write those.
                var records=Rows(home,"quest").Where(r=>r.Length>10 && r[0]=="[QUEST]" &&
                    r[1]=="GF_DUMMY_ZERO" && r[10].Contains("SPIRIT")).ToArray();
                if(records.Length!=10 || records[2][10]!="GF_TROPHY_ETERNIASPIRIT_03")yield break;
                for(int i=0;i<records.Length;i++){
                    int id=7410+i;
                    if(i==2 || save.Get(id)!=0 || !records[i][10].Contains("SPIRIT"+(char)('A'+i)))continue;
                    string name=System.Text.RegularExpressions.Regex.Replace(records[i][5],@"#\d+[cC]","");
                    yield return new RecordChange(group,id,name,"救援统计  ·  "+(i+1),b=>BitConverter.GetBytes(1).CopyTo(b,IslandSave.Flag(id)));
                }
            }else if(group==53){
                // The final scene grants a trophy directly. Do not synthesize
                // that scene, the final marker or any of the monolith events.
                for(int i=0;i<5;i++){
                    int id=7402+i;if(save.Get(id)!=0)continue;
                    yield return new RecordChange(group,id,"地下试炼  ·  第 "+(i+1)+" 段","仅登记进度",
                        b=>BitConverter.GetBytes(1).CopyTo(b,IslandSave.Flag(id)));
                }
            }else if(group==40 && Level(save)>=3 && save.Get(559)==1){
                yield return new RecordChange(group,559,"清除难度变化记录",Difficulty(save),b=>BitConverter.GetBytes(0).CopyTo(b,IslandSave.Flag(559)));
            }
        }

        // Map script marker numbers contain a cancelled entry between 14
        // and 16. The location journal itself omits that number.
        static readonly int[] ActiveSites={1,2,3,4,5,8,9,10,11,13,16,17,18,19,21,22,23,24,25,27,28,32,33,34};
        static IEnumerable<RecordChange> Locations(string home,IslandSave save){
            var rows=Rows(home,"maplctbl").Where(x=>x.Length>1 && x[0].StartsWith("LOCATION_MP")).ToArray();
            if(rows.Length!=33 || rows[0][0]!="LOCATION_MP1112" || rows[14][0]!="LOCATION_MP3102")yield break;
            var markers=new byte[1600*36];Buffer.BlockCopy(save.Raw,0xc1b0,markers,0,markers.Length);
            var map=new MapIndex(home);
            foreach(int number in ActiveSites){
                int id=number+1050,idx=number-(number>=16?2:1);
                var area=map.Get(rows[idx][0].Substring(9).ToLowerInvariant());
                if(!area.Regular || !area.Visited(markers) || save.Get(1300+number)!=0)continue;
                int pos=-1;
                for(int a=0;a<markers.Length;a+=36){
                    if(BitConverter.ToUInt16(markers,a+2)!=id)continue;
                    int kind=BitConverter.ToUInt16(markers,a);
                    if(kind==0)continue;
                    if(pos!=-1 || kind!=32 || BitConverter.ToInt32(markers,a+32)!=id ||
                        BitConverter.ToInt32(markers,a+12)!=area.PageId || BitConverter.ToInt32(markers,a+28)!=area.Scene){pos=-1;break;}
                    pos=0xc1b0+a;
                }
                if(pos<0)continue;
                yield return new RecordChange(10,number,rows[idx][1],area.Title,b=>{
                    BitConverter.GetBytes(1).CopyTo(b,IslandSave.Flag(1300+number));
                    b[pos]=14;BitConverter.GetBytes(idx).CopyTo(b,pos+32);
                });
            }
        }

        // One 12-bit field per defense type (quantity, upgrade, option).
        // The third field straddles the two words. Preserve the top nibble.
        static IEnumerable<RecordChange> Construction(IslandSave save){
            ulong value=(uint)save.Get(6923)|((ulong)(uint)save.Get(6924)<<32);
            if((value&15)!=1 || ((value>>4)&15)<1)yield break;
            string[] names={"防卫栅栏","诱饵","路障","投石器","昏眩铜锣"};
            int[] maximum={0x091,0x144,0x144,0x141,0x121};
            int[] first={932,940,949,958,964},last={939,948,957,963,967};
            for(int i=0;i<5;i++){
                int shift=12*i,was=(int)(value>>shift)&4095,level=maximum[i];
                if(was==level || (was&15)>(level&15) || (was&240)>(level&240) || (was&3840)>(level&3840))continue;
                int lo=first[i],hi=last[i];
                yield return new RecordChange(12,i,names[i],"补全建设与强化",b=>{
                    int p=IslandSave.Flag(6923);
                    ulong v=BitConverter.ToUInt64(b,p);
                    v=(v&~(4095UL<<shift))|((ulong)(uint)level<<shift);
                    BitConverter.GetBytes(v).CopyTo(b,p);
                    for(int id=lo;id<=hi;id++)Ever(b,id);
                });
            }
        }
    }
}
