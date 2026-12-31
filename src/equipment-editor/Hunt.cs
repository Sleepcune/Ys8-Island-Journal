using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
namespace Ys8Gear {
 internal static partial class Voyage {
    static readonly string[] units={"亚特鲁","兰可莎","萨哈德","胡麦尔","莉歌塔","丹娜"};
    static readonly string[] monsterIds={"M0100","M0101","M0102","M0103","M0104","M0105","M0106","M0107","M0108","M0109","M0110","M0111","M0112","M0113","M0120","M0121","M0122","M0123","M0124","M0140","M0141","M0142","M0143","M0144","M0145","M0146","M0147","M0148","M0149","M0150","M0151","M0200","M0201","M0202","M0203","M0220","M0221","M0222","M0223","M0224","M0225","M0226","M0240","M0241","M0300","M0301","M0302","M0303","M0340","M0341","M0400","M0401","M0402","M0403","M0440","M0441","M0442","M0500","M0501","M0502","M0503","M0504","M0600","M0601","M0602","M0603","M0604","M0605","M0620","M0621","M0622","M0623","M0640","M0641","M0642","M0643","M0644","M0660","M0661","M0662","M0663","M0664","M0680","M0700","M0701","M0800","M0801","M0805","M0806","M0810","M0811","M0815","M0816","M0830","M0831","M0840","M0841","M0850","M0851","M0860","M0861","M0870","M0871","M0881","M0882","M0883","M0884","M0885","M0886","M0887","M0888","M0889","M0890","M0901","M0902","M0903","M0910","M0911","M0915","M0916","M0920","M0925","M0926","M0930","M0931","M0935","M0936","M0940","M0941","M0942","M0945","M0960","M1000","M1001","M1003","M1004","M1005","M1007","M1009","M1010","M1011","M1012","M1013","M1014","M1015","M1020","M1021","M1022","M1030","M1031","M1040","M1041","M1042","M1100","M1101","M1102","M1103","M1104","M1105","M1200","M1201","M1202","M1203","M1300","M1301","M1400","M1401","M1402","M1403","M1404","M1405","M1406","M1407","M1408","M1409","M2100","M2101","M2102","M2103","M1600","M1601","M1602","M1603","M1604","M1605","M1610","M1611","M1612","M1613","B000","B001","B002","B003","B004","B005","B006","B007","B008","B008BIT","B009","B010","B011","B012","B013","B020","B021","B022","B023","B024","B025","B100","B101","B101B","B102","B103","B104","B105","B106","B110","B111","B112","B150","B150B","B154","B154B","B151","B152","B153","B155","B161","B162","B163","B164","B165","B170","B030"};
    internal static List<LogItem> Gaps(string root,IslandSave s,int group){
        var list=new List<LogItem>();
        if(group==0){
            for(int i=0;i<6;i++)for(int j=0;j<SkillTable.Names[i].Length;j++){
                int at=0x684+0x19c*i+12*j;
                int rank=BitConverter.ToInt16(s.Raw,at)==i*62+j+1?BitConverter.ToInt32(s.Raw,at+4):0;
                list.Add(new LogItem(SkillTable.Names[i][j],units[i],rank>0?"Lv. "+rank:"未习得",rank>=3));
            }
        }else if(group==4){
            var table=Rows(root,"monslib").Where(r=>r.Length>1 && r[0]!="").ToLookup(r=>r[0],r=>r[1]);
            foreach(int id in Bestiary){
                var key=monsterIds[id-1];int n=s.Raw[0xbfb4+id];
                bool ok=n>0 && n<128;
                list.Add(new LogItem(table[key].FirstOrDefault()??key,"魔物图鉴  ·  "+key,ok?"已登记":"未登记",ok));
            }
        }else{
            var names=Rows(root,"item").Where(r=>r.Length>1).ToLookup(r=>r[0],r=>r[1]);
            var ids=group==1?Materials:group==2?BookItems:SmithChain;
            foreach(int id in ids){
                bool yes=Obtained(s,id);
                string key=id.ToString(),label=names[key].FirstOrDefault();
                list.Add(new LogItem(String.IsNullOrWhiteSpace(label)?"道具 "+key:label,"编号 "+key,yes?"曾获得":"未获得",yes,id));
            }
        }
        return list;
    }
 }
 internal sealed partial class Workshop {
    readonly TextBlock radar=T("读档后显示附近宝箱",14);
    readonly CheckBox chainMode=Check("连续寻宝");
    int waitingBox;
    readonly HashSet<int> passedBoxes=new HashSet<int>();
    volatile int huntSession;
    bool seekingBox;
    Button skipBox;
    Spot routedChest;
    DateTime jumpAgain;
    static string Bearing(Spot p,Spot from){
        string[] directions={"→","↗","↑","↖","←","↙","↓","↘"};
        int n=(int)Math.Round(Math.Atan2(p.Y-from.Y,p.X-from.X)*4/Math.PI);
        return p.Distance(from)<.05?"◎":directions[(n+8)%8];
    }
    static Spot[] Nearby(Spot at,IEnumerable<Spot> boxes){
        return boxes.Where(b=>b.Map==at.Map).OrderBy(b=>Math.Pow(b.Distance(at),2)+Math.Pow(b.Z-at.Z,2)).ThenBy(b=>b.Id).ToArray();
    }
    void DisplayRadar(){
        var at=terrain.Player;
        var options=at==null?new Spot[0]:Nearby(at,terrain.Boxes);
        string line=at==null?"等待读档":options.Length==0?"本图暂无未开宝箱":"附近宝箱   ·   "+options.Length;
        if(line!=radar.Text)radar.Text=line;
        if(nextBox!=null){
            nextBox.IsEnabled=at!=null && pending==null && (options.Length!=0 || chainMode.IsChecked==true);
            chainMode.IsEnabled=chainMode.IsChecked==true || at!=null;
        }
        for(int i=0;i<nearButtons.Length;i++){
            var button=nearButtons[i];if(button==null)continue;
            var box=i<options.Length?options[i]:null;
            if(button.Tag!=box){
                button.Tag=box;button.ToolTip=box==null?null:box.Name+"   ·   点击放大并选择箱旁地面";
            }
            button.Visibility=box==null?System.Windows.Visibility.Collapsed:System.Windows.Visibility.Visible;
            if(box==null)continue;
            var label=Bearing(box,at)+"   "+box.Delta(at)+"   ·   "+Stock.ById[Spot.Rewards[box.Id][1]].Name;
            if(!Equals(button.Content,label))button.Content=label;
        }
        RefreshHunt();
    }
    void RefreshHunt(){
        if(waitingBox!=0 && Ready){
            var old=Spot.Box(waitingBox);
            if(old!=null && live.ChestOpened(old)){
                waitingBox=0;Say("宝箱已开，可前往下一箱。");
            }
        }
        if(skipBox!=null){
            skipBox.IsEnabled=chainMode.IsChecked==true && pending==null && (waitingBox!=0 || passedBoxes.Count>0);
            skipBox.Content=waitingBox!=0?"跳过":"重置";
            skipBox.ToolTip=waitingBox!=0?"跳过这一箱，本轮不再推荐":"恢复本轮跳过的宝箱";
        }
    }
    void SkipTreasure(){
        if(pending!=null)throw new IOException("正在跨图，请稍后再试。");
        if(waitingBox!=0){passedBoxes.Add(waitingBox);waitingBox=0;Say("本轮已跳过。按下一箱继续。");}
        else{passedBoxes.Clear();Say("已恢复跳过的宝箱。");}
        DisplayRadar();
    }
    void BeginChain(){
        try{Here();waitingBox=0;passedBoxes.Clear();huntSession++;DisplayRadar();Say("先搜本图，再去已到访区域。每次只到一箱，请自行开箱。");}
        catch(Exception e){chainMode.IsChecked=false;Say(e.Message,true);}
    }
    internal static Spot[] OtherTreasure(MapIndex index,IslandSurvey survey,Spot at,HashSet<int> skipped){
        if(survey.Locked || survey.Here!=at.Map)return new Spot[0];
        var here=index.Get(at.Map);
        return Spot.Boxes.Where(b=>b.Id!=3759 && b.Map!=at.Map && survey.Visited.Contains(b.Map) &&
                !survey.Open.Contains(b.Id) && !survey.Hidden.Contains(b.Id) && !skipped.Contains(b.Id))
            .GroupBy(b=>b.Map).OrderByDescending(g=>index.Get(g.Key).Page==here.Page)
            .ThenByDescending(g=>g.Count()).ThenBy(g=>g.Key,StringComparer.Ordinal)
            .SelectMany(g=>g.OrderBy(b=>b.Id)).ToArray();
    }
    void HuntNext(bool hotkey){
        if(DateTime.UtcNow<jumpAgain || seekingBox)throw new IOException("请等落点稳定。");
        var at=Here();
        if(pending!=null)throw new IOException("请先取消跨图目标。");
        bool chain=chainMode.IsChecked==true;
        if(hotkey && !chain)throw new IOException("请先在地图传送页开启连续寻宝。");
        RefreshHunt();
        if(waitingBox!=0)throw new IOException("请先手动开箱，也可在地图页跳过本箱。");
        var status=live.OpenChests();
        var options=Nearby(at,Spot.Boxes.Where(b=>!status.Contains(b.Id) && !passedBoxes.Contains(b.Id) && b.Map==at.Map && live.BoxVisible(b)));
        if(options.Length>0){
            var mesh=region==at.Map && terrain.Faces.Count>0?terrain.Faces:surfaces.Get(at.Map);
            foreach(var box in options.OrderBy(b=>b.Id==3759)){
                if(box.Id==3759 && (hotkey || chain))continue;
                Spot dest;
                try{dest=Landing.Near(box,mesh);}catch(IOException){continue;}
                if(Here().Map!=at.Map || live.ChestOpened(box))throw new IOException("地图或宝箱状态发生变化。");
                if(at.Distance(dest)>.18 || Math.Abs(at.Z-dest.Z)>.23){
                    if(!TravelChecked(dest,true))return;
                }
                jumpAgain=DateTime.UtcNow.AddMilliseconds(1200);
                if(chain){waitingBox=box.Id;RefreshHunt();}
                Notice(box.Name+"    ·    请手动开箱");
                return;
            }
        }
        if(!chain)throw new IOException("本图暂无可定位宝箱。勾选连续寻宝可前往其他已到访区域。");
        FindOtherTreasure(at);
    }
    async void FindOtherTreasure(Spot at){
        int session=huntSession;var game=live;seekingBox=true;var last=DateTime.UtcNow.AddSeconds(6);
        try{
            Say("正在查找已到访区域的下一箱…");
            var index=await LoadSurveyIndex();
            if(session!=huntSession || game!=live || !Ready || pending!=null)return;
            var survey=live.ReadIsland(index);
            if(survey.Locked)throw new IOException("剧情期间无法跨图，已保留连续寻宝。");
            var options=OtherTreasure(index,survey,at,passedBoxes);
            var result=await System.Threading.Tasks.Task.Run(()=>{
                foreach(var group in options.GroupBy(b=>b.Map)){
                    if(session!=huntSession || DateTime.UtcNow>=last)break;
                    try{
                        var mesh=surfaces.Get(group.Key);
                        foreach(var box in group)try{return Landing.Near(box,mesh);}catch(IOException){}
                    }catch(IOException){}
                }
                return null;
            });
            if(session!=huntSession || game!=live || !Ready || pending!=null)return;
            if(result==null)throw new IOException("到访区域暂无可自动定位的宝箱。机关石柱需手动确认，跳过的宝箱可重置。");
            var now=Here();
            if(now.Map!=at.Map || now.Distance(at)>3 || DateTime.UtcNow>=last)
                throw new IOException("位置已变化或等待过久，请重新按下一箱。");
            if(TravelChecked(result,false))routedChest=result;
        }catch(Exception error){Notice(error.Message,true);}
        finally{seekingBox=false;RefreshSkip();}
    }
    void RefreshSkip(){if(skipBox!=null)skipBox.IsEnabled=chainMode.IsChecked==true && pending==null && (waitingBox!=0 || passedBoxes.Count>0);}
    void JumpFromGap(int id){
        SelectPage(0);groups.SelectedIndex=holding.SelectedIndex=0;search.Text=id.ToString();
        goods.SelectedIndex=Array.FindIndex(filtered,x=>x.Id==id);
    }
 }
}
