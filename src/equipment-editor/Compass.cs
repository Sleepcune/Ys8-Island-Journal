using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
namespace Ys8Gear {
 public sealed partial class LiveGear {
    internal bool HomeVitals(out string hp,out string sp){
        hp=sp="—";
        try{
            var actor=Inspect(LeaderIndex);
            int limit=Math.Max(100,Math.Min(200,Num(engine+0x2c711c))),amount=Num(actor.Manager+0x20e58);
            if(actor.Actor!=leader || amount<0 || amount>limit*100 || !Stable(actor))return false;
            hp=actor.Hp.ToString("0.#")+" / "+actor.Maximum(actor.Values[0]).ToString("0.#");
            sp=(amount/100.0).ToString("0.00")+" / "+limit.ToString("0.00");
            return true;
        }catch(IOException){return false;}catch(InvalidOperationException){return false;}
    }
    internal string Captain(){
        var here=PlayerSpot();if(here==null)return "等待读取地图";
        int level=Num(leader+0x1080),mode=TrialFlag(404),ext=TrialFlag(488);
        int n=ext==1 && mode==2?4:ext==0?Array.IndexOf(Voyage.Values,mode):-1;
        return Editor.Character(Items.First(x=>x.Id==Worn[0]))+"   Lv. "+(level>0 && level<=99?level.ToString():"—")+"    ·    "+(n<0?"未知":Voyage.Difficult[n])+"    ·    "+here.Map.ToUpperInvariant();
    }
 }
 internal sealed class Setup {
    internal string Name;
    internal int Speed,Locks,Defense,Drop,Tools;
    internal bool Air,Extra;
    internal Setup(string name,int speed,int locks,int defense,int drop,bool air,bool extra,int tools=0){Tools=tools;
        Name=name;Speed=speed;Locks=locks;Defense=defense;Drop=drop;Air=air;Extra=extra;
    }
    internal static Setup[] Defaults(){return new[]{
        new Setup("剧情体验",0,0,0,0,false,false),new Setup("地图探索",3,3,0,0,true,false),
        new Setup("素材采集",4,3,2,2,true,false),new Setup("首领练习",0,0,0,0,true,false)};}
    internal string Line(){return string.Join("\t",Name,Speed,Locks,Defense,Drop,Air?1:0,Extra?1:0,Tools);}
    internal static Setup Parse(string line){
        var a=line.Split('\t');
        if((a.Length!=7 && a.Length!=8)||a[0].Trim().Length==0||a[0].Length>16||a[0].Any(Char.IsControl))throw new IOException("方案名称或格式无效。");
        int[] limits={6,3,2,2,1,1},v=new int[6];
        for(int i=0;i<6;i++)if(!int.TryParse(a[i+1],out v[i])||v[i]<0||v[i]>limits[i])throw new IOException("方案参数超出范围。");
        int tool=0;if(a.Length==8 && (!int.TryParse(a[7],out tool)||tool<0||tool>3))throw new IOException("冒险能力模式无效。");
        return new Setup(a[0].Trim(),v[0],v[1],v[2],v[3],v[4]==1,v[5]==1,tool);
    }
 }
 internal sealed partial class Workshop {
    readonly TextBlock heroLine=Sub("等待读档");
    readonly TextBlock servicesText=T("",14),activeText=T("",15),planFeedback=T("",14);
    readonly Border finder=new Border{Visibility=Visibility.Collapsed,Background=Editor.ColorOf("#C7D9EDF1"),CornerRadius=new CornerRadius(18)};
    readonly TextBox lookup=new TextBox();
    readonly ListBox hits=new ListBox();
    readonly Grid pinsRow=new Grid();
    readonly Button activeLink=Editor.ActionButton("辅助状态",false);
    readonly List<int> pins=new List<int>{0,5,8};
    readonly Setup[] plans=Setup.Defaults();
    readonly bool[] heldExtra=new bool[BindingKeys.Count-19];
    Dashboard lastDash;
    bool meshEvicted;
    DateTime releaseMesh=DateTime.MaxValue;
    string Preferences{get{return Path.Combine(catalog.Root,@"Ys8-ModProject\equipment");}}
    void StoreText(string name,string[] lines){
            if(ObserveOnly)throw new IOException("只读游览不会保存配置。");
        Directory.CreateDirectory(Preferences);
        string dest=Path.Combine(Preferences,name),tmp=dest+Guid.NewGuid().ToString("N")+".tmp";
        try{
            File.WriteAllLines(tmp,lines,System.Text.Encoding.UTF8);
            if(File.Exists(dest))File.Replace(tmp,dest,null);else File.Move(tmp,dest);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    readonly string[] accents={"#116D6B","#22785F","#96513F"};
    readonly string[] tintA={"#DCEDEB","#D9EFE4","#F8E6DA"},tintB={"#E9EDF3","#ECF2E9","#F1ECF4"};
    int theme;
    Grid panorama;
    void ApplyTint(int n,bool persist){
        theme=n;
        Background=new LinearGradientBrush(Editor.ColorOf(tintA[n]).Color,Editor.ColorOf(tintB[n]).Color,36);
        navButtons[tabIndex].Background=Editor.ColorOf(accents[n]);
        if(toolBackdrop!=null)toolBackdrop.ImageSource=Scene.Art(n);
        if(panorama!=null)((Image)panorama.Children[0]).Source=Scene.Art(n);
        foreach(int id in new[]{121,122,136})if(commands.ContainsKey(id)){
            commands[id].Background=commands[id].BorderBrush=Editor.ColorOf(accents[n]);
        }
        if(persist)StoreText("palette45.txt",new[]{n.ToString()});
    }
    FrameworkElement Palette(){
        var row=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,0,10,0)};
        string[] labels={"浅海蓝","薄荷绿","落日晚霞"};
        for(int i=0;i<3;i++){
            int k=i;var btn=Do("",()=>ApplyTint(k,true));btn.Width=btn.Height=23;
            btn.Margin=new Thickness(3,0,3,0);btn.Background=Editor.ColorOf(accents[k]);
            btn.BorderBrush=Brushes.White;btn.ToolTip=labels[k];System.Windows.Automation.AutomationProperties.SetName(btn,labels[k]);
            row.Children.Add(btn);
        }
        return row;
    }
    void InitCompass(){
        try{
            string choice=Path.Combine(Preferences,"palette45.txt");
            int mode;
            if(File.Exists(choice) && int.TryParse(File.ReadAllText(choice),out mode) && mode>=0 && mode<3)theme=mode;
            string p=Path.Combine(Preferences,"dashboard45.txt");
            if(File.Exists(p)){
                int[] fav=File.ReadAllLines(p).Select(int.Parse).Where(i=>i>=0 && i<names.Length && i!=10).Distinct().Take(4).ToArray();
                pins.Clear();pins.AddRange(fav);
            }
            string cfg=Path.Combine(Preferences,"plans46.txt");
            if(!File.Exists(cfg))cfg=Path.Combine(Preferences,"plans45.txt");
            if(File.Exists(cfg)){
                var saved=File.ReadAllLines(cfg).Select(Setup.Parse).ToArray();
                if(saved.Length==4)saved.CopyTo(plans,0);
            }
        }catch(Exception){Say("无法加载偏好，暂用默认配置。",true);}
        for(int i=0;i<names.Length;i++){
            int id=i;if(id==10)continue;
            string[] descriptions={"查询持有量、生成道具与修改数量","保存装备搭配与切换套装","闪避、格挡、跳跃和掉落","地图、宝箱、图鉴与设施","常用地点与宝箱导航","全岛选点、标记、宝箱与跨图传送","队友、等级、属性与技能","穿戴装备和特殊效果","难度、成就、进度副本与任务","单场练习和首领连战","","编辑键位与手柄提示","保存方案、查看已开启功能","存档备份与恢复","同时使用多种冒险能力","检查版本、迁移键位与导出报告","查缺、钓点、采集与掉落、路线、标记和魔物"};
            navButtons[id].ToolTip=descriptions[id]+"\n右键固定到首页或移除";
            navButtons[id].PreviewMouseRightButtonUp+=(s,e)=>{e.Handled=true;Pin(id);};
        }
        var dock=new DockPanel();
        var top=Row("*,80",WithHint(lookup,"搜索功能、道具、标记、地点或编号"),B("关闭",ToggleFinder));
        DockPanel.SetDock(top,Dock.Top);top.Margin=new Thickness(0,0,0,10);dock.Children.Add(top);
        var tip=Sub("Enter 打开    ·    Esc 关闭    ·    右键侧栏可固定到首页");
        DockPanel.SetDock(tip,Dock.Bottom);tip.Margin=new Thickness(0,10,0,0);dock.Children.Add(tip);
        dock.Children.Add(ListStyle(hits));hits.ItemContainerStyle=(Style)Resources["GoodsRow"];hits.Foreground=Editor.ColorOf("#214D67");
        var card=Editor.Card(dock);card.Width=580;card.MaxHeight=506;card.Margin=new Thickness(35);
        finder.Child=card;
        lookup.TextChanged+=(s,e)=>FindCommands();
        hits.MouseDoubleClick+=(s,e)=>RunHit();
        PreviewKeyDown+=(s,e)=>{
            if(capture>=0)return;
            if(e.Key==Key.K && Keyboard.Modifiers==ModifierKeys.Control){e.Handled=true;ToggleFinder();return;}
            if(finder.Visibility!=Visibility.Visible)return;
            if(e.Key==Key.Escape){e.Handled=true;ToggleFinder();}
            else if(e.Key==Key.Enter){e.Handled=true;RunHit();}
            else if(e.Key==Key.Down || e.Key==Key.Up){
                e.Handled=true;
                if(hits.Items.Count>0){hits.SelectedIndex=Math.Max(0,Math.Min(hits.Items.Count-1,hits.SelectedIndex+(e.Key==Key.Down?1:-1)));hits.ScrollIntoView(hits.SelectedItem);}
            }
        };
        InitVault();
    }
    void Pin(int id){
        var next=pins.ToList();
        if(!next.Remove(id)){
            if(next.Count>=4){Say("首页可固定 4 项，右键已固定项可移除。");return;}
            next.Add(id);
        }
        try{StoreText("dashboard45.txt",next.Select(i=>i.ToString()).ToArray());}
        catch(Exception e){Say(e.Message,true);return;}
        pins.Clear();pins.AddRange(next);ShowPins();Say((pins.Contains(id)?"已固定  ·  ":"已取消固定  ·  ")+names[id]);
    }
    void ShowPins(){
        pinsRow.Children.Clear();pinsRow.ColumnDefinitions.Clear();
        foreach(int entry in pins){
            int id=entry;
            var b=B(names[id],()=>SelectPage(id));b.Height=32;b.FontSize=14;b.Margin=new Thickness(0,0,7,0);
            b.ToolTip="右键移除";b.PreviewMouseRightButtonUp+=(s,e)=>{Pin(id);e.Handled=true;};
            Grid.SetColumn(b,pinsRow.ColumnDefinitions.Count);
            pinsRow.ColumnDefinitions.Add(new ColumnDefinition());pinsRow.Children.Add(b);
        }
        if(pins.Count==0)pinsRow.Children.Add(Sub("右键侧栏，将常用页面固定在这里"));
    }
    FrameworkElement PinStrip(){
        ShowPins();activeLink.Height=32;activeLink.FontSize=14;activeLink.Click+=(s,e)=>SelectPage(12);
        var edit=Do("布局",EditHome);edit.ToolTip="显示、隐藏或重排功能卡与常用入口";edit.Height=32;edit.FontSize=14;
        var strip=Row("61,*,76,116",Sub("常用"),pinsRow,edit,activeLink);strip.Margin=new Thickness(5,0,0,10);return strip;
    }
    void ToggleFinder(){
        if(finder.Visibility==Visibility.Visible){finder.Visibility=Visibility.Collapsed;navButtons[tabIndex].Focus();return;}
        finder.Visibility=Visibility.Visible;lookup.Clear();FindCommands();lookup.Focus();
    }
    sealed class Shortcut {
        internal string Caption;internal int Page,Item,Part;internal Spot Place;
        public override string ToString(){return Caption;}
    }
    static readonly string[] terms={
        "物品 生成 素材 添加 料理 果实","换装 保存穿戴","移动速度 自动格挡 闪避 跳跃 掉落 EXTRA 冲刺 回看 记录 对话",
        "补全 地图 设施 村落 图鉴","地标 传送点","全岛 大地图 地图缩放 雷达 宝箱 连续寻宝 跨图 标记 F11",
        "等级 经验值 人物 攻击 防御 属性 技能 熟练度 学会","武器 生成 效果 吸血 抗毒 饰品 装备",
        "噩梦 难度 成就 变更 名声","五门 Boss 首领 试炼 练习 连战 计时","锁血 锁SP 经验 倍率 加速 秒杀 回血 钓鱼 收线 继续游戏",
        "按键 改键 热键","开启 关闭 停用 方案 配置 预设","备份 存档 恢复 还原 对比","能力锁 冒险具 爬藤 攀绳 发光 夜光石 二段跳 槽位 自动恢复","版本 跳过版本 恢复提醒 更新说明 启动提醒 自动检查 一键更新 自动下载 检查更新 问题诊断 反馈 报告 配置迁移 导入 键位 许可 GitHub","钓鱼 图鉴 鱼王 岸边 素材 来源 采集 魔物 掉落 路线 收藏 分组 标记 弱点 浮窗"};
    void FindCommands(){
        string q=lookup.Text.Trim();
        var list=new List<Shortcut>();
        for(int i=0;i<names.Length;i++){
            if((names[i]+" "+terms[i]).IndexOf(q,StringComparison.OrdinalIgnoreCase)<0)continue;
            list.Add(new Shortcut{Page=i,Caption=names[i]+(q.Length==0?"":"     ·     "+terms[i])});
        }
        if(q.Length>0){
            if("进度副本 游玩时间 角色时长 成就计数 战斗统计 探索度 地图揭示".IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0)
                list.Add(new Shortcut{Page=8,Part=11,Caption="进度副本    /    游玩时间、战斗与地图探索"});
            var tabs=new[]{"","Steam 成就","村落任务","丹娜篇","漂流者","钓鱼图鉴","料理食谱","宝箱清单","伙伴好感","战斗统计","成就查缺"};
            for(int i=1;i<tabs.Length;i++)if(tabs[i].IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0)
                list.Add(new Shortcut{Page=8,Part=i,Caption="旅程     /     "+tabs[i]});
            foreach(var s in IslandData.Goods.Where(x=>x.Matches(q)))
                list.Add(new Shortcut{Page=0,Item=s.Id,Caption=s.Group+"     /     "+s.Label});
            foreach(var p in bookmarks.AsEnumerable().Reverse().Concat(catalog.Maps.Places)){
                string caption=p.Type=="标记"?p.BookmarkTitle:p.Name;
                if((caption+" "+p.Map).IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0)
                    list.Add(new Shortcut{Page=4,Place=p,Caption=p.Type+"     /     "+caption+"     ·     "+p.Map});
            }
        }
        hits.ItemsSource=list;hits.SelectedIndex=list.Count==0?-1:0;
    }
    void RunHit(){
        var h=hits.SelectedItem as Shortcut;if(h==null)return;
        SelectPage(h.Page);
        if(h.Item!=0){groups.SelectedIndex=holding.SelectedIndex=0;search.Text=h.Item.ToString();goods.SelectedIndex=Array.FindIndex(filtered,x=>x.Id==h.Item);}
        if(h.Place!=null){
            missing.IsChecked=false;kind.SelectedIndex=0;keyword.Text=h.Place.Map;
            int index=Array.IndexOf(shown,h.Place);
            if(index>=0){targets.SelectedIndex=index;targets.ScrollIntoView(targets.SelectedItem);}
        }
        if(h.Part>0 && journey!=null)journey.Go(h.Part);
    }
    void UpdateBanner(){
        string s="";
        try{if(Ready)s=live.Captain();}catch(IOException){s="场景切换中";}
        if(heroLine.Text!=s){
            heroLine.Text=s;
            heroLine.Visibility=s.Length==0?Visibility.Collapsed:Visibility.Visible;
        }
        string hp="—",sp="—";
        passiveVitals=Ready && live.HomeVitals(out hp,out sp);
        if(hpNumber.Text!=hp)hpNumber.Text=hp;
        if(spNumber.Text!=sp)spNumber.Text=sp;
    }
    void BackgroundStep(){
        bool idle=live==null || !live.Active;
        double interval=idle?1650:650;
        if(poll.Interval.TotalMilliseconds!=interval)poll.Interval=TimeSpan.FromMilliseconds(interval);
        if((quickOn.IsChecked==true || ExtraBound) && !idle && !quickTimer.IsEnabled){ResetExtraKeys();quickTimer.Start();}
        if((idle || (quickOn.IsChecked!=true && !ExtraBound)) && quick==null && quickTimer.IsEnabled)quickTimer.Stop();
        if(tabIndex!=16 && tabIndex!=5 && DateTime.UtcNow>=releaseMesh && pending==null && chainMode.IsChecked!=true){
            terrain.UnloadGround();if(desk!=null)desk.Release();if(fields!=null)fields.Release();surfaces.Clear();releaseMesh=DateTime.MaxValue;meshEvicted=true;
        }
        CheckVaultClock();
    }

    readonly TextBox planName=new TextBox{MaxLength=16};
    readonly ComboBox planTools=Pick("保持当前","原版槽位","仅已获得","全部 11 项"),planPick=new ComboBox(),pace=Pick("原速","1.25 倍","1.5 倍","2 倍","3 倍","4 倍","5 倍"),
        defense=Pick("手动防御","自动完美闪避","自动格挡"),loot=Pick("游戏默认","2 倍","3 倍");
    readonly CheckBox keepHp=Check("锁血"),keepSp=Check("锁 SP"),jumpPlan=Check("空中再跳"),extraPlan=Check("自动补 EX");
    int planIndex=-1;
    bool fillingPlans;
    Setup ReadPlan(){return new Setup(planName.Text.Trim(),pace.SelectedIndex,(keepHp.IsChecked==true?1:0)+(keepSp.IsChecked==true?2:0),
        defense.SelectedIndex,loot.SelectedIndex,jumpPlan.IsChecked==true,extraPlan.IsChecked==true,planTools.SelectedIndex);}
    bool PlanDirty{get{return planIndex>=0 && ReadPlan().Line()!=plans[planIndex].Line();}}
    void FillPlan(int i,Setup p){
        fillingPlans=true;planIndex=i;
        planPick.ItemsSource=plans.Select((s,j)=>(j+1)+"     "+s.Name+"     ·     "+BindingKeys.Name(21+j)).ToArray();
        planPick.SelectedIndex=i;planName.Text=p.Name;pace.SelectedIndex=p.Speed;loot.SelectedIndex=p.Drop;
        defense.SelectedIndex=p.Defense;keepHp.IsChecked=(p.Locks&1)!=0;keepSp.IsChecked=(p.Locks&2)!=0;
        jumpPlan.IsChecked=p.Air;extraPlan.IsChecked=p.Extra;planTools.SelectedIndex=p.Tools;fillingPlans=false;
    }
    void StorePlan(){
        var p=Setup.Parse(ReadPlan().Line());var next=plans.Select(s=>s.Line()).ToArray();
        next[planIndex]=p.Line();StoreText("plans46.txt",next);plans[planIndex]=p;FillPlan(planIndex,p);
        planFeedback.Text="已保存  ·  "+p.Name;
    }
    FrameworkElement PlanPage(){
        planPick.SelectionChanged+=(s,e)=>{
            int to=planPick.SelectedIndex;if(fillingPlans || to<0 || to==planIndex)return;
            if(PlanDirty && !Confirm("放弃当前方案的未保存更改？")){fillingPlans=true;planPick.SelectedIndex=planIndex;fillingPlans=false;return;}
            FillPlan(to,plans[to]);planFeedback.Text="";
        };
        FillPlan(0,plans[0]);
        var a=PanelCard(T("战斗方案",22),planPick,Row("85,*",T("方案名称"),planName),Row("85,*",T("游戏速度"),pace),
            Row("85,*",T("数量掉落"),loot),Row("85,*",T("防御方式"),defense),Row("85,*",T("冒险能力"),planTools),Row("*,*",keepHp,keepSp),Row("*,*",jumpPlan,extraPlan),
            Row("*,*",Do("保存方案",StorePlan),Do("立即应用",()=>ApplySetup(Setup.Parse(ReadPlan().Line())),true)),
            Row("*,*",B("还原预设",()=>FillPlan(planIndex,Setup.Defaults()[planIndex])),B("快捷键设置",()=>SelectPage(11))),
            Sub("应用时重置伤害、经验、收线与动作辅助。自动防御会计入战斗与成就。快捷键使用已保存的方案。"),planFeedback);
        activeText.LineHeight=28;
        var b=PanelCard(T("当前生效",22),Sub("总览与战斗辅助"),activeText,
            Do("停用战斗辅助",StopCombat,true),Sub("停用战斗和移动开关。冒险能力独立管理。已写入的数值、装备编辑、旅程记录及计时挑战保留。"),
            Row("*,*",B("冒险总览",()=>SelectPage(10)),B("战斗辅助",()=>SelectPage(2))),
            T("工具与记录",18),servicesText,Sub("这些工具独立运行。对话记录关闭时会清空，试炼请在原页面结束。"));
        return Row("*,*",WrapCard(a),WrapCard(b));
    }
    static Border WrapCard(Border card){
        var old=card.Child;card.Child=null;
        card.Child=new ScrollViewer{Content=old,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        return card;
    }
    void ShowActive(){
        var a=new List<string>();var v=lastDash;
        if(v.status!=null && v.status[0]!=0){
            if(v.status[2]!=0)a.Add("锁血");if(v.status[3]!=0)a.Add("锁 SP");
            if(v.status[5]!=0)a.Add("轻松收线");
            if(v.enabled[104]!=0)a.Add("游戏速度   "+v.speed);
            if(v.choice[1]>0)a.Add("经验   "+v.xp);
            if(v.choice[2]>0)a.Add("承伤   "+choices[125].SelectedItem);
            if(v.choice[3]>0)a.Add("输出   "+choices[126].SelectedItem);
        }
        foreach(var c in new[]{air,evade,parry,dodge,run,dash,extraBar})if(c.IsChecked==true)a.Add(c.Content.ToString());
        if(live!=null && live.DropOn)a.Add("独立掉落");
        if(boost!=null)a.Add("当前武器加成");
        var summary=a.Count==0?"暂无战斗辅助":string.Join("\n",a.Select(x=>"●    "+x));
        if(v.status!=null && v.status[1]!=0)summary+="\n请在总览重试还原";
        if(activeText.Text!=summary)activeText.Text=summary;
        var tools=new List<string>();
        if(quickOn.IsChecked==true)tools.Add("快捷面板");
        if(journalOn.IsChecked==true)tools.Add("对话记录");
        if(v.status!=null && v.status[4]!=0)tools.Add("恢复提示");
        if(chainMode.IsChecked==true)tools.Add("连续寻宝");
        if(nativeKey.IsChecked==true)tools.Add("地图选点");
        if(travelKeys.IsChecked==true)tools.Add("标记快捷键");
        if(Ready && live.ToolMode>0)tools.Add("冒险能力 · "+toolLabels[live.ToolMode]);
        if(autoOn)tools.Add("自动备份");
        if(trials!=null && trials.Run.Active)tools.Add("海岛试炼");
        string toolLine=tools.Count==0?"暂无运行中的工具":string.Join("   ·   ",tools);
        if(servicesText.Text!=toolLine)servicesText.Text=toolLine;
        string title="已启用  "+a.Count+"  ›";
        if((string)activeLink.Content!=title)activeLink.Content=title;
    }
    void ResetManaged(){
        air.IsChecked=evade.IsChecked=parry.IsChecked=extraBar.IsChecked=false;
        StopMotion();
    }
    bool CorePlan(int locks,int speed){
        return controller!=IntPtr.Zero && SendMessage(controller,0x8000+83,(IntPtr)locks,(IntPtr)speed)!=IntPtr.Zero;
    }
    void StopCombat(){
        ResetManaged();
        var errors=new List<string>();
        if(live!=null && live.DropOn)try{StopDrop();}catch(Exception e){errors.Add(e.Message);}
        if(boost!=null)try{Unboost();}catch(Exception e){errors.Add(e.Message);}
        Dashboard v;
        if(controller!=IntPtr.Zero && YsView(out v,Marshal.SizeOf(typeof(Dashboard)))!=0){
            if(v.status[1]!=0 || (v.status[0]!=0 && !CorePlan(0,0)))errors.Add("总览还原未确认，请检查连接");
        }
        previous=null;RefreshConsole();ShowActive();
        planFeedback.Text=errors.Count==0?"持续战斗辅助已停用":string.Join("  ·  ",errors);
        Notice(planFeedback.Text,errors.Count>0);
    }
    void ApplySetup(Setup s){
        Need();
        Dashboard v;
        if(controller==IntPtr.Zero || YsView(out v,Marshal.SizeOf(typeof(Dashboard)))==0 || v.status[0]==0 || v.status[1]!=0)
            throw new IOException("请先在冒险总览连接游戏。");
        Mount(2);
        try{
            ResetManaged();
            if(live.DropOn)StopDrop();
            if(boost!=null)Unboost();
            if(!CorePlan(s.Locks,s.Speed))throw new IOException("总览未确认切换，请核对战斗设置。");
            multiple.SelectedIndex=s.Drop;drop.SelectedIndex=rare.SelectedIndex=0;
            if(s.Drop>0)SetDrop();
            air.IsChecked=s.Air;extraBar.IsChecked=s.Extra;
            evade.IsChecked=s.Defense==1;parry.IsChecked=s.Defense==2;
            if(s.Tools>0)SetTools(s.Tools-1);
            previous=null;RefreshConsole();ShowActive();
            planFeedback.Text="已应用  ·  "+s.Name+(s.Speed==0?"":"   切回游戏后加速");
            Notice(planFeedback.Text);
        }catch(Exception ex){
            StopCombat();throw new IOException("方案未完整应用。"+ex.Message+" "+planFeedback.Text);
        }
    }
    bool ExtraBound{get{for(int i=19;i<BindingKeys.Count;i++)if(BindingKeys.Code(i)!=0)return true;return false;}}
    void ResetExtraKeys(){for(int i=0;i<heldExtra.Length;i++)heldExtra[i]=BindingKeys.Held(19+i);}
    void CheckExtraKeys(){
        for(int i=0;i<heldExtra.Length;i++){
            bool down=BindingKeys.Held(i+19),pressed=down && !heldExtra[i];heldExtra[i]=down;
            if(!pressed || !Ready || !live.InFront() || Down(16) || Down(17) || Down(18) || Down(91) || Down(92))continue;
            try{
                if(i==0){Mount(5);HuntNext(true);}
                else if(i==1)StopCombat();
                else if(i==6){Mount(5);GoBack();}
                else ApplySetup(plans[i-2]);
            }catch(Exception e){Notice(e.Message,true);}
        }
    }
 }
}
