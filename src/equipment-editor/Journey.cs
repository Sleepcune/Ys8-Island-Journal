using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using System.Windows.Input;

namespace Ys8Gear {
 internal sealed partial class Workshop {
    Journey journey;
    void OpenJourney(){SelectPage(8);}
    void LocateBox(int id){
        SelectPage(4);missing.IsChecked=false;keyword.Clear();kind.SelectedIndex=1;FindPlaces();
        targets.SelectedIndex=Array.FindIndex(shown,x=>x.Id==id);
        if(targets.SelectedIndex>=0)targets.ScrollIntoView(targets.SelectedItem);
        Activate();
    }
    internal sealed class Journey:UserControl {
        readonly Workshop host;
        readonly Grid deckPages=new Grid();
        internal ProgressDesk copies;
        internal void ShowCopies(){
            if(copies==null){
                copies=new ProgressDesk(host,home,LeaveCopies);
                deckPages.Children.Add(copies);
            }
            accountPoll.Stop();
            deckPages.Children[0].Visibility=Visibility.Collapsed;
            copies.Visibility=Visibility.Visible;
            if(!copies.Pending)copies.Reload(Current);
        }
        void LeaveCopies(){
            if(copies==null)return;
            copies.Visibility=Visibility.Collapsed;
            deckPages.Children[0].Visibility=Visibility.Visible;
            if(IsVisible)accountPoll.Start();
        }
        readonly string home;
        readonly ComboBox gap=Pick("角色技能","收集素材","计入道具","强化路线","魔物图鉴");
        readonly string[] sections={"旅程概览","Steam 成就","村落任务","丹娜篇","漂流者","钓鱼图鉴","料理食谱","宝箱清单","伙伴好感","战斗统计","成就查缺"};
        readonly StackPanel body=new StackPanel();
        readonly TextBlock foot=T("",13),heading=T("",19),sourceLine=T("",12);
        readonly DispatcherTimer accountPoll=new DispatcherTimer{Interval=TimeSpan.FromSeconds(6)};
        readonly TextBox query=new TextBox{MaxLength=50};
        readonly CheckBox left=Check("仅未完成"),veil=Check("隐藏剧情"),reset=Check("清除难度变更记录");
        readonly ComboBox slot=new ComboBox(),level=Pick(Voyage.Difficult);
        readonly TextBox fame=new TextBox{MaxLength=3};
        readonly List<string> paths=new List<string>();
        readonly ScrollViewer scroll=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        readonly Button commit,undo,discard;
        readonly Grid tools;
        internal IslandSave data;
        AchievementCache steam;
        readonly Dictionary<int,int> plan=new Dictionary<int,int>();
        int page,chosen=-1;
        bool busy;
        List<LogItem> filteredRows;
        int drawn;
        void DrawMore(){
            if(filteredRows==null)return;
            int limit=Math.Min(drawn+12,filteredRows.Count);
            while(drawn<limit)DrawRow(filteredRows[drawn++]);
        }
        readonly List<Button> menu=new List<Button>();
        static TextBlock Ink(string label,int size,string color){var t=T(label,size);t.Foreground=Editor.ColorOf(color);return t;}
        static Border Tile(UIElement child,int pad=14){
            var b=Editor.Card(child);b.Padding=new Thickness(pad);b.CornerRadius=new CornerRadius(13);b.Margin=new Thickness(0,0,0,9);return b;
        }
        static Border Metric(string label,string value,string color){
            var s=new StackPanel();s.Children.Add(T(label,13));s.Children.Add(Ink(value,23,color));
            return Tile(s);
        }
        internal Journey(Workshop owner,string root){
            host=owner;home=root;Resources=owner.Resources;
            FontFamily=owner.FontFamily;FontSize=14;Foreground=owner.Foreground;UseLayoutRounding=true;
            Background=Brushes.Transparent;
            var deck=new DockPanel{MinWidth=866,MinHeight=555};
            var outer=new ScrollViewer{HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Content=deck};
            outer.ScrollChanged+=(s,e)=>{if(outer.ViewportHeight>0)deck.Height=Math.Max(555,Math.Floor(outer.ViewportHeight));if(outer.ViewportWidth>0)deck.Width=Math.Max(866,Math.Floor(outer.ViewportWidth));};
            deckPages.Children.Add(outer);Content=deckPages;
            var copyLink=B("进度副本",ShowCopies,true);
            copyLink.ToolTip="先离线试算游玩时间、探索率与成就进度。可另存到游戏槽位之外。";
            SingleLine(sourceLine);
            var top=Tile(Row("154,*,199,68,108",T("难度与成就",22),sourceLine,slot,B("刷新",()=>Load(null)),copyLink));
            DockPanel.SetDock(top,Dock.Top);deck.Children.Add(top);
            commit=B("生成新档",Apply,true);undo=B("撤销实时",Undo);discard=B("放弃更改",()=>Load(Current));
            var bottom=Row("*,94,94,144",foot,discard,undo,commit);
            DockPanel.SetDock(bottom,Dock.Bottom);deck.Children.Add(bottom);
            var strip=new System.Windows.Controls.Primitives.UniformGrid{Rows=1,Columns=sections.Length};
            strip.Margin=new Thickness(0,1,0,13);DockPanel.SetDock(strip,Dock.Top);deck.Children.Add(strip);
            for(int i=0;i<sections.Length;i++){
                int k=i;var item=B(sections[i],()=>Go(k));item.Margin=new Thickness(1,0,1,0);item.Height=34;item.FontSize=13;item.Padding=new Thickness(2,0,2,0);
                menu.Add(item);strip.Children.Add(item);
            }
            var main=new DockPanel();deck.Children.Add(main);
            var opt=new Grid();opt.Children.Add(veil);opt.Children.Add(gap);
            gap.SelectionChanged+=(o,e)=>{if(!busy && page==10)Draw();};
            tools=Row("*,178,103,120",heading,WithHint(query,"搜索名称或地点"),left,opt);
            tools.Margin=new Thickness(3,0,2,10);DockPanel.SetDock(tools,Dock.Top);main.Children.Add(tools);
            scroll.Content=body;main.Children.Add(scroll);
            scroll.ScrollChanged+=(s,e)=>{
                if(e.OriginalSource==scroll && scroll.VerticalOffset+scroll.ViewportHeight+200>=scroll.ExtentHeight)DrawMore();
            };
            veil.IsChecked=true;
            slot.SelectionChanged+=(s,e)=>{
                if(busy || slot.SelectedIndex<0)return;
                if(!CanSwitch()){busy=true;slot.SelectedIndex=chosen;busy=false;return;}
                Read();
            };
            level.SelectionChanged+=(s,e)=>{if(!busy && data!=null && level.SelectedIndex>=0)Sync();};
            fame.TextChanged+=(s,e)=>{if(!busy && data!=null)Sync();};
            reset.Click+=(s,e)=>Sync();
            query.TextChanged+=(s,e)=>{if(!busy)Draw();};left.Click+=(s,e)=>Draw();veil.Click+=(s,e)=>Draw();
            IsVisibleChanged+=(s,e)=>{if(IsVisible && (copies==null || copies.Visibility!=Visibility.Visible))accountPoll.Start();else accountPoll.Stop();};
            accountPoll.Tick+=(s,e)=>{
                if(!IsVisible || host.WindowState==WindowState.Minimized || (page!=0 && page!=1) || data==null || plan.Count>0)return;
                if(!steam.Changed(home))return;
                var updated=new AchievementCache(home);
                if(updated.Results.Count!=54)return;
                steam=updated;sourceLine.Text=(Current=="@"?"实时快照":"存档快照")+"    ·    "+steam.Status;
                double at=scroll.VerticalOffset;int previous=drawn;Draw();
                while(filteredRows!=null && drawn<Math.Min(previous,filteredRows.Count))DrawMore();
                scroll.ScrollToVerticalOffset(at);
            };
            Load("");
        }
        internal bool Pending{get{return plan.Count!=0 || (copies!=null && copies.Pending);}}
        internal void Resume(){
            if(copies!=null && copies.Visibility==Visibility.Visible)return;
            if(!Pending && (Current=="@" || host.Ready!=paths.Contains("@")))Load(host.Ready?"@":Current);
        }
        internal void Finish(){accountPoll.Stop();}
        string Current{get{return chosen>=0 && chosen<paths.Count?paths[chosen]:"";}}
        bool CanSwitch(){return plan.Count==0 || MessageBox.Show(host,"放弃尚未应用的修改？","成就与旅程",MessageBoxButton.YesNo,MessageBoxImage.Question)==MessageBoxResult.Yes;}
        void Load(string prefer){
            if(prefer==null){if(!CanSwitch())return;prefer=Current;}
            busy=true;
            try{
                var labels=new List<string>();paths.Clear();
                if(host.Ready){paths.Add("@");labels.Add("实时游戏   ·   当前队伍");}
                foreach(var choice in SaveChoice.List(home)){paths.Add(choice.PathName);labels.Add(choice.Label);}
                slot.ItemsSource=labels;slot.SelectedIndex=paths.Count==0?-1:Math.Max(0,paths.IndexOf(prefer));
                steam=new AchievementCache(home);
            }finally{busy=false;}
            Read();
        }
        void Read(){
            chosen=slot.SelectedIndex;busy=true;data=null;plan.Clear();
            try{
                if(chosen<0)throw new IOException("请读档后刷新，或选择一个手动存档。");
                data=Current=="@"?host.live.ReadVoyage():new IslandSave(Current);
                level.SelectedIndex=Voyage.Level(data);fame.Text=data.Get(6917).ToString();reset.IsChecked=false;
                sourceLine.Text=(Current=="@"?"实时快照":"存档快照")+"    ·    "+steam.Status;
                foot.Text=Current=="@"?"应用前会核对原值，切换场景后请刷新。":"保留原档，退出游戏后可另存到空槽。";
            }catch(Exception e){sourceLine.Text="未读取";foot.Text=e.Message;}
            finally{busy=false;}
            Go(page);UpdateButtons();
        }
        void UpdateButtons(){
            undo.IsEnabled=Current=="@" && plan.Count==0 && data!=null;
            discard.IsEnabled=plan.Count>0;commit.IsEnabled=data!=null && plan.Count>0;
            commit.Content=(Current=="@"?"应用到游戏":"生成新档")+(plan.Count>0?"  ·  "+plan.Count:"");
        }
        void Set(int id,int v){if(v==data.Get(id))plan.Remove(id);else plan[id]=v;}
        void Sync(){
            if(data==null)return;
            int n;
            if(!int.TryParse(fame.Text,out n))n=-1;
            Set(6917,n);
            if(level.SelectedIndex>=0){
                if(level.SelectedIndex==Voyage.Level(data)){plan.Remove(404);plan.Remove(488);}
                else Voyage.Mode(data,level.SelectedIndex,false,plan);
            }
            Set(559,reset.IsChecked==true?0:data.Get(559));
            UpdateButtons();
        }
        void Apply(){
            try{
                Voyage.Build(data,plan);
                var changes=plan.Where(p=>p.Value!=data.Get(p.Key)).Select(p=>Label(p.Key)+"   "+data.Get(p.Key)+"  →  "+p.Value);
                string desc=string.Join("\n",changes.Take(10))+(changes.Count()>10?"\n…":"");
                if(plan.ContainsKey(404))desc+="\n目标难度   "+Voyage.Difficult[level.SelectedIndex];
                if(plan.ContainsKey(559) || plan.ContainsKey(404))desc+="\n不会修改结局，无法保证 Steam 发奖。";
                if(plan.Any(x=>x.Key>=6870 && x.Key<=6898))desc+="\n直接调整好感可能跳过送礼或剧情。";
                if(MessageBox.Show(host,desc+"\n\n"+(Current=="@"?"写入当前游戏？":"备份原档并另建一个存档？"),"确认更改",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
                var result=Voyage.Save(home,data,plan,host.live);
                Load(result==null?"@":Path.Combine(home,@"savedata\steamsave",result));
                if(data!=null)foot.Text=result==null?"已写入，保存游戏前可撤销上一笔。":"新档 "+result+" 已校验，原档保留。";
            }catch(Exception e){foot.Text=e.Message;}
        }
        string Label(int id){
            if(id>=6977 && id<=6987)return Voyage.Counters[id-6977];
            if(id>=6870 && id<=6898)return Voyage.People(home,data,false).First(x=>x.Id==id).Name+" 好感计数";
            return id==404?"基础难度":id==488?"地狱模式":id==559?"变更记录":"名声";
        }
        void Undo(){try{host.live.UndoVoyage();Load("@");foot.Text="已撤销上一次实时更改。";}catch(Exception e){foot.Text=e.Message;}}
        internal void Go(int k){
            if(k==11){ShowCopies();return;}
            if(copies!=null && copies.Visibility==Visibility.Visible)LeaveCopies();
            busy=true;page=k;query.Clear();left.IsChecked=k==10;busy=false;
            for(int i=0;i<menu.Count;i++){
                menu[i].Background=i==k?Editor.ColorOf("#066B86"):Brushes.Transparent;
                menu[i].BorderBrush=Brushes.Transparent;
                menu[i].Foreground=i==k?Brushes.White:Editor.ColorOf("#265578");
            }
            Draw();
        }
        void Draw(){
            foreach(FrameworkElement el in new FrameworkElement[]{level,reset,fame})if(el.Parent is Panel)((Panel)el.Parent).Children.Remove(el);
            filteredRows=null;drawn=0;body.Children.Clear();scroll.ScrollToTop();tools.Visibility=page==0?Visibility.Collapsed:Visibility.Visible;
            gap.Visibility=page==10?Visibility.Visible:Visibility.Collapsed;
            veil.Visibility=page==1?Visibility.Visible:Visibility.Collapsed;
            left.Visibility=page==9?Visibility.Collapsed:Visibility.Visible;
            heading.Text=sections[page];
            if(data==null){body.Children.Add(Tile(T(foot.Text)));return;}
            try{
                if(page==0){Overview();return;}
                var rows=new List<LogItem>();
                switch(page){
                    case 10:rows=Voyage.Gaps(home,data,gap.SelectedIndex);break;
                    case 1:
                        for(int i=1;i<=54;i++){
                            bool win;bool known=steam.Results.TryGetValue(i,out win);
                            string name=i>=41 && veil.IsChecked==true && !win?"隐藏剧情":Voyage.Titles[i-1];
                            rows.Add(new LogItem(i.ToString("D2")+"    "+name,name=="隐藏剧情"?"取消隐藏可查看剧情进度":Voyage.Hint(data,i),!known?"未知":win?"已解锁":"未解锁",win));
                        }break;
                    case 2:case 3:rows=Voyage.Quests(home,data,page==3);break;
                    case 4:case 8:rows=Voyage.People(home,data,page==4);break;
                    case 9:
                        for(int i=0;i<11;i++){
                            int id=6977+i,v=data.Get(id);bool stat=i<5;
                            rows.Add(new LogItem(Voyage.Counters[i],stat?"目标  "+Voyage.Goals[i]:"操控 "+ProgressField.FormatTime(v)+"  ·  目标 05:00:00",v.ToString("N0"),stat?v>=Voyage.Goals[i]:v>=540000,id,Voyage.Bound(id)));
                        }break;
                    default:rows=Voyage.Collection(home,data,page);break;
                }
                heading.Text+="   "+(page==1?steam.Count:page==9?"":rows.Count(x=>x.Done)+" / "+rows.Count);
                if(page==1){
                    var monitored=rows.Count(x=>x.Detail!=Voyage.CacheOnly);
                    body.Children.Add(Tile(T("存档进度  "+monitored+" 项     ·     解锁状态来自本机 Steam 缓存",13),10));
                }
                if(page==8)body.Children.Add(Tile(T("请只调整已加入的伙伴。提升好感可能跳过送礼或相关事件。",13),10));
                filteredRows=rows.Where(x=>(left.IsChecked!=true || !x.Done) && (x.Name+" "+x.Detail+" "+x.State).IndexOf(query.Text.Trim(),StringComparison.OrdinalIgnoreCase)>=0).ToList();
                DrawMore();
                if(filteredRows.Count==0)body.Children.Add(Tile(T("没有符合条件的记录。")));
            }catch(Exception e){body.Children.Add(Tile(T(e.Message)));}
        }
        void DrawRow(LogItem r){
            var col=new StackPanel();col.Children.Add(T(r.Name,15));col.Children.Add(Ink(r.Detail,12,"#51758A"));
            var state=Ink(r.State,14,r.Done?"#007A69":r.Rank<2 && page==2?"#AB5015":"#456887");
            if(page==5 && r.Id>0){
                body.Children.Add(Tile(Row("*,85,86",col,state,B("查钓点",()=>host.OpenFields(0,r.Id,
                    new SaveChoice{InGame=Current=="@",PathName=Current=="@"?null:Current}))),10));return;
            }
            if(page==10 && r.Id>0 && Stock.ById.ContainsKey(r.Id)){
                body.Children.Add(Tile(Row("*,85,86",col,state,B("查背包",()=>host.JumpFromGap(r.Id))),10));return;
            }
            if(page==1 && r.Name.Length>=2){
                int id;
                if(int.TryParse(r.Name.Substring(0,2),out id)){
                    int k=id==3?7:id==5?6:id==6?5:id==11?4:id==13?2:id==14?8:id==28||id==8||id==2||id==16||id==7?10:0;
                    var check=B("查缺",()=>{
                        if(k==10){busy=true;gap.SelectedIndex=id==28?0:id==8?1:id==2?2:id==16?3:4;busy=false;}
                        Go(k);left.IsChecked=true;Draw();
                    });
                    if(ProgressCopy.Supports(id)){
                        var edit=B("改副本",()=>{
                            ShowCopies();copies.Browse(id);
                            if(Current=="@")host.Say("副本基于已保存的存档，请核对右上角来源。");
                        });
                        edit.ToolTip="仅调整进度副本，不更改当前游戏。";
                        body.Children.Add(Tile(k==0?Row("*,84,80",col,state,edit):Row("*,84,72,80",col,state,check,edit),10));return;
                    }
                    if(k!=0){body.Children.Add(Tile(Row("*,90,76",col,state,check),10));return;}
                }
            }
            if(page==7 && r.Rank!=9){
                body.Children.Add(Tile(Row("*,75,86",col,state,B("定位",()=>{host.LocateBox(r.Id);})),10));return;
            }
            if(r.Max>0){
                int v=plan.ContainsKey(r.Id)?plan[r.Id]:data.Get(r.Id);
                var field=new TextBox{Text=(page==8?v+1:v).ToString(),MaxLength=9};
                field.TextChanged+=(s,e)=>{int n;if(!int.TryParse(field.Text,out n))n=-1;
                    if(page==8)n--;Set(r.Id,n);field.Foreground=Editor.ColorOf(n<0 || n>r.Max?"#B84927":"#145779");UpdateButtons();};
                var quick=B(page==8?"最高":r.Id<=6981?"差一次":"差一点",()=>{
                    field.Text=(page==8?r.Max+1:r.Id<=6981?Math.Max(data.Get(r.Id),Voyage.Goals[r.Id-6977]-1):Math.Max(data.Get(r.Id),539999)).ToString();});
                body.Children.Add(Tile(Row("*,110,114,80",col,state,field,quick),10));
            }else body.Children.Add(Tile(Row("*,110",col,state),11));
        }
        void Overview(){
            var s=data;
            var quests=Voyage.Quests(home,s,false);
            body.Children.Add(Row("*,*,*,*",Metric("当前难度",Voyage.Difficulty(s),"#125080"),Metric("名声  /  真结局",s.Get(6917)+" / 198","#007768"),
                Metric("Steam  已解锁",steam.Count,"#295296"),Metric("村落任务",quests.Count(x=>x.Done)+" / "+quests.Count,"#74572C")));
            var options=new StackPanel();
            int change=s.Get(559);
            reset.IsEnabled=change==1;
            var status=Ink(change==0?"✓   无难度变更记录":"变更标记异常，请刷新",14,change==0?"#047062":"#A64F20");
            status.FontWeight=FontWeights.SemiBold;
            options.Children.Add(Row("*,155,203",T("难度与结局",18),level,change==1?(FrameworkElement)reset:status));
            var desc=T("噩梦成就    ·    "+(change==1?"有变更记录，勾选后请应用修改。":change==0?"记录条件已满足。":"请核实存档。")+(s.Get(1202)!=0?"已有真结局标记。":"还需在噩梦难度达成真结局。"),13);
            desc.Margin=new Thickness(0,9,0,15);options.Children.Add(desc);
            options.Children.Add(Row("*,85,125,126",T("名声   0 – 255",15),fame,B("真结局  198",()=>fame.Text="198"),B("成就  200",()=>fame.Text="200")));
            var meter=new ProgressBar{Height=5,Maximum=200,Value=Math.Min(200,s.Get(6917)),Foreground=Editor.ColorOf("#07918C"),Background=Editor.ColorOf("#DCEBF1"),BorderThickness=new Thickness(0),Margin=new Thickness(0,14,0,0)};
            options.Children.Add(meter);body.Children.Add(Tile(options,18));
            var next=quests.Where(x=>x.Rank<2).ToList();
            var reminder=new StackPanel();
            reminder.Children.Add(Row("*,115",T("近期任务   "+next.Count,18),B("查看全部",()=>Go(2))));
            foreach(var x in next.Take(3))reminder.Children.Add(Row("*,180,116",T(x.Name),T(x.Detail,13),Ink(x.State,14,"#A9581A")));
            if(!next.Any())reminder.Children.Add(T("当前没有待处理的村落任务记录。",13));
            body.Children.Add(Tile(reminder,16));
            body.Children.Add(Row("*,*,*",B("主区宝箱   "+s.ChestCount+" / 271",()=>Go(7)),B("钓鱼   "+s.FishCount+" / 28",()=>Go(5)),B("可选救援   "+Voyage.Rescue.Count(i=>s.Get(i)!=0)+" / 10",()=>Go(4))));
        }
    }
 }
}
