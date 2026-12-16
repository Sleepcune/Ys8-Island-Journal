using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Ys8Gear {
 internal static partial class Voyage {
    internal static IEnumerable<string[]> Rows(string root,string file){
        return File.ReadLines(Path.Combine(root,@"text\ja",file+".csv")).Where(x=>x.Length>0 && !x.StartsWith("//")).Select(x=>x.Split('\t').Select(y=>y.Trim()).ToArray());
    }
    internal static int Value(IslandSave s,string key){int id;return Keys.TryGetValue(key,out id)?s.Get(id):0;}
    internal static List<LogItem> Quests(string root,IslandSave s,bool past){
        var result=new List<LogItem>();
        foreach(var x in Rows(root,"quest").Where(x=>x.Length>10 && x[0]=="[QUEST]")){
            if((x[1]=="GF_DUMMY_ZERO")!=past)continue;
            int start=Value(s,x[7]),mid=Value(s,x[8]),shortTime=Value(s,x[9]),end=Value(s,x[10]);
            string name=Regex.Replace(x[5],@"#\d+[cC]","");
            if(past){
                result.Add(new LogItem(name,"丹娜篇 · 事件记录",end!=0?"已记录":shortTime!=0?"进行中":"未记录",end!=0,0,0,end!=0?5:shortTime!=0?0:3));
            }else{
                int v=Value(s,x[1]);bool done=v==98,expired=v==3 || (!done && end!=0),active=!expired && !done && (v>0 || start!=0);
                string limit=x[10]==""?"未标期限":shortTime!=0?"期限短":mid!=0?"期限中":"期限长";
                string state=done?"已完成":expired?"已过期":v==1?"公告板":v>=2?"进行中":active?"检查公告板":"尚未开放";
                result.Add(new LogItem(name,"任务 "+x[1].Substring(9)+(active?"   ·   "+limit:""),state,done,0,0,done?6:expired?3:active?(shortTime!=0?0:1):5));
            }
        }
        return result.OrderBy(x=>x.Rank).ToList();
    }
    internal static List<LogItem> People(string root,IslandSave s,bool drift){
        var list=new List<LogItem>();
        foreach(var x in Rows(root,"drchara").Where(x=>x.Length>9)){
            int id;
            if(!Bond.TryGetValue(Regex.Replace(x[9],"^NPC_(PARAM_)?",""),out id) || list.Any(r=>r.Id==id))continue;
            string name=x[6].StartsWith("{{")?(id==6875?"凯瑟琳":x[9]):x[6];
            int rIndex=Array.IndexOf(RescueWho,id);
            if(drift){
                if(rIndex<0)continue;
                bool found=s.Get(Rescue[rIndex])!=0;
                list.Add(new LogItem(name+(id==6874?" · 再会":""),"可选救援",found?"已救援":"未记录",found,id));
                continue;
            }
            int max=Bound(id),v=s.Get(id);
            bool future=rIndex>=0 && id!=6874 && s.Get(Rescue[rIndex])==0;
            int join=id>=6894?414+id-6894:id==6872?713:id==6873?717:id==6875?725:id==6876?743:id==6877?744:0;
            if(join!=0 && s.Get(join)==0)future=true;
            list.Add(new LogItem(name,future?"尚未加入":id==6873?"图鉴上限 · 不计全好感":id>=6894?"战斗伙伴":"漂流村","Lv. "+(v+1)+" / "+(max+1),v>=max,id,future?0:max,future?2:0));
        }
        return list.OrderBy(x=>x.Rank).ThenBy(x=>x.Done).ToList();
    }
    internal static List<LogItem> Collection(string root,IslandSave s,int page){
        var list=new List<LogItem>();
        if(page==5){
            var fish=Rows(root,"fish").Where(x=>x.Length>=4 && Regex.IsMatch(x[0],@"^FISH_(\d{3}|BIG_FISH\d\d)$")).ToDictionary(x=>x[0]);
            foreach(var f in IslandData.Fish){
                int n=f[0];string key=n<25?"FISH_"+(n-1).ToString("D3"):"FISH_BIG_FISH"+(n-26).ToString("D2");
                var row=fish[key];int count=BitConverter.ToUInt16(s.Raw,0x40138+n*2);
                list.Add(new LogItem(row[1],row[3].Replace("\\n"," "),count>0?"钓获 "+count:"未钓获",count>0));
            }
        }else if(page==6){
            var names=Rows(root,"item").Where(x=>x.Length>=2).ToLookup(x=>x[0],x=>x[1]);
            int i=0;
            foreach(int id in new[]{550,551,552,553,554,555,560,561,562,563,564,565,559}){
                bool yes=s.Get(1850+i++)!=0;
                list.Add(new LogItem(names[id.ToString()].First(),"食谱 "+i.ToString("D2"),yes?"已学习":"未学习",yes));
            }
        }else{
            var special=new Dictionary<int,string>{{3129,"mp5102"},{3179,"mp0405"},{3279,"mp2304"},{3280,"mp4306"},{3747,"mp6519m"},{3748,"mp6529m"},{3749,"mp6539m"},{3750,"mp6549m"},{3751,"mp6559m"}};
            foreach(var kv in special){
                bool open=(s.Get(kv.Key)&0x200000)!=0;
                var row=IslandData.Chests.First(r=>r[0]==kv.Key);
                list.Add(new LogItem(kv.Value+"  ·  "+Stock.ById[row[1]].Name+" ×"+row[2],"特殊宝箱 · 暂无落点",open?"已开启":"未开启",open,kv.Key,0,9));
            }
            foreach(var box in Spot.Boxes){
                bool yes=(s.Get(box.Id)&0x200000)!=0;
                list.Add(new LogItem(box.Name,box.Map+"   ·   "+(box.Id<3700?"主线区域":"附加区域"),yes?"已开启":"未开启",yes,box.Id));
            }
        }
        return list.OrderBy(x=>x.Done).ToList();
    }
    internal const string CacheOnly="仅 Steam 状态";
    internal static string Hint(IslandSave s,int n){
        if(n==13)return "村落任务记录 "+Keys.Count(x=>x.Key.StartsWith("GF_QUEST_") && s.Get(x.Value)==98)+" / 38";
        if(n==14)return "好感达到上限 "+Bond.Count(x=>x.Value!=6873 && s.Get(x.Value)>=Bound(x.Value))+" / 27 人";
        if(n==17)return "当前单品最大持有 "+Stock.ById.Keys.Max(i=>(int)BitConverter.ToInt16(s.Raw,0xb4ec+i*2))+" / 888";
        if(n==35)return "耶坦尼亚支线 "+new[]{2111,2124,2125,2134,2136,2145,2155,2157,2170,2172,2192}.Count(i=>s.Get(i)!=0)+" / 11";
        if(n==36)return "精灵救援 "+Enumerable.Range(7410,10).Count(i=>s.Get(i)!=0)+" / 10";
        if(n>=43 && n<=52){
            int id=new[]{656,724,741,778,832,894,915,942,960,1032}[n-43];
            return s.Get(id)!=0?"当前档有章节或首领记录":"当前档未见对应剧情记录";
        }
        if(n==54)return s.Get(1202)!=0?"当前档已有真结局标记":"当前档尚无真结局标记";
        if(n==1)return "区域记录 "+s.Regions+" / 308";
        if(n==3)return "主区宝箱 "+s.ChestCount+" / 271";
        if(n==5)return "已学食谱 "+Enumerable.Range(1850,13).Count(i=>s.Get(i)!=0)+" / 13";
        if(n==6)return "钓获 "+s.FishCount+" / 28";
        if(n==9)return "移动距离 "+(s.Get(6976)/100000.0).ToString("0.00")+" / 300";
        if(n==11)return "可选救援 "+Rescue.Count(i=>s.Get(i)!=0)+" / 10";
        if(n>=20 && n<=24){int k=new[]{3,2,0,1,4}[n-20];return s.Get(6977+k)+" / "+Goals[k];}
        if(n>=29 && n<=34)return "操控计数 "+s.Get(6982+n-29).ToString("N0")+" / 540,000";
        if(n==37)return s.Get(6917)+" / 200";
        if(n==40)return Difficulty(s)+"  ·  "+(s.Get(559)==0?"无变更记录":"有变更记录")+"  ·  "+(s.Get(1202)>0?"真结局标记已设置":"尚无真结局标记");
        return ExtraHint(s,n);
    }
 }
}
