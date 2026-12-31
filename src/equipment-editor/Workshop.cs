using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;

namespace Ys8Gear
{
    internal sealed partial class Workshop:Window
    {
        readonly Catalog catalog;
        readonly TextBlock state=Editor.Text("等待游戏",14),note=Editor.Text("",14);
        readonly Grid pages=new Grid();
        readonly DispatcherTimer poll=new DispatcherTimer(),motion=new DispatcherTimer();
        readonly ListBox goods=new ListBox(),looks=new ListBox();
        readonly TextBox search=new TextBox(),amount=new TextBox{Text="1",MaxLength=3},title=new TextBox{MaxLength=20};
        readonly ComboBox groups=new ComboBox(),sources=new ComboBox();
        readonly TextBlock detail=Editor.Text("",16),count=Editor.Text("",14),current=Editor.Text("",15);
        readonly TextBlock outfit=Editor.Text("",16),summary=Editor.Text("",14),boostText=Editor.Text("",14);
        readonly Dictionary<int,TextBox> levels=new Dictionary<int,TextBox>();
        readonly Dictionary<string,int[]> presets=new Dictionary<string,int[]>();
        readonly CheckBox map=Check("地图探索与区域解锁（实验）"),chests=Check("主宝箱及奖励（271 个）"),extra=Check("额外宝箱及奖励（58 个）"),
            fish=Check("钓鱼图鉴（28 种）"),resources=Check("补满村落素材、食材和钓饵"),buildings=Check("写入设施等级");
        readonly CheckBox dash=Check("冲刺立即满速"),move=Check("移动速度 +15%"),dodge=Check("连续闪避"),run=Check("自动冲刺");
        readonly ComboBox multiple=Pick("游戏默认","2 倍","3 倍"),
            drop=Pick("游戏默认","20%","60%","100%"),
            rare=Pick("游戏默认","25","50","100"),avoid=Pick("闪避不变","闪避 10%","闪避 25%","闪避 30%","闪避 100%"),
            dodgeKey=Pick("Shift","空格","E","X","C","V","Z","Q","B","R"),
            dashKey=Pick("Shift","空格","E","X","C","V","Z","Q","B","R");
        readonly int[] keys={16,32,69,88,67,86,90,81,66,82};
        readonly TextBlock trigger=T("",14);
        LiveGear live;
        IslandSave source;
        Dictionary<int,int> amounts=new Dictionary<int,int>();
        Stock[] filtered=new Stock[0];
        Gear boost;
        string[] folders=new string[0];
        int held,tabIndex;
        long pulse;
        bool repeating;
        string FileName{get{return Path.Combine(catalog.Root,@"Ys8-ModProject\equipment\loadouts-r32.txt");}}
        bool Ready{get{return live!=null && live.Active;}}
        static CheckBox Check(string label){return new CheckBox{Content=label,VerticalContentAlignment=VerticalAlignment.Center,MinHeight=29,VerticalAlignment=VerticalAlignment.Center};}
        static ComboBox Pick(params string[] labels){return new ComboBox{ItemsSource=labels,SelectedIndex=0,MaxDropDownHeight=310};}
        static TextBlock T(string s,int size=15){return Editor.Text(s,size);}
        static Button B(string label,Action act,bool primary=false){
            var b=Editor.ActionButton(label,primary);
            b.Padding=new Thickness(8,0,8,0);
            b.Click+=(o,e)=>act();
            return b;
        }
        static Grid Row(string sizes,params FrameworkElement[] cells){
            var grid=new Grid();var widths=sizes.Split(',');
            for(int i=0;i<cells.Length;i++){
                if(i>0)grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(10)});
                grid.ColumnDefinitions.Add(new ColumnDefinition{Width=widths[i]=="*"?new GridLength(1,GridUnitType.Star):new GridLength(int.Parse(widths[i]))});
                Grid.SetColumn(cells[i],2*i);grid.Children.Add(cells[i]);
            }
            return grid;
        }
        static StackPanel Stack(params FrameworkElement[] items){
            var s=new StackPanel();
            foreach(var item in items){item.Margin=new Thickness(0,0,0,12);s.Children.Add(item);}
            return s;
        }
        static Grid WithHint(TextBox field,string message){
            var grid=new Grid();
            var hint=T(message,14);
            hint.Foreground=Editor.ColorOf("#637F94");
            hint.IsHitTestVisible=false;
            hint.Margin=new Thickness(13,0,0,0);
            field.TextChanged+=(o,e)=>hint.Visibility=field.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
            grid.Children.Add(field);grid.Children.Add(hint);
            return grid;
        }
        static ListBox ListStyle(ListBox box){
            box.Background=Brushes.Transparent;box.BorderThickness=new Thickness(0);
            box.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            ScrollViewer.SetHorizontalScrollBarVisibility(box,ScrollBarVisibility.Disabled);
            var style=new Style(typeof(ListBoxItem));
            style.Setters.Add(new Setter(Control.PaddingProperty,new Thickness(8,7,6,7)));
            style.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty,HorizontalAlignment.Stretch));
            box.ItemContainerStyle=style;
            return box;
        }
        void Say(string text,bool error=false){
            note.Text=text;
            note.Foreground=Editor.ColorOf(error?"#953922":"#12536D");
        }
        Button Do(string label,Action action,bool primary=false){
            return B(label,()=>{try{action();}catch(Exception ex){Say(ex.Message,true);}},primary);
        }
        internal Workshop(Catalog cat,int start=0,bool runCore=false,bool offline=false,bool observe=false){
            catalog=cat;
            surfaces=new SurfaceCache(map=>Terrain.Load(cat.Root,map));
            MinWidth=650;MinHeight=445;WindowStartupLocation=WindowStartupLocation.CenterScreen;
            FontFamily=new FontFamily("Segoe UI, Microsoft YaHei UI, Microsoft YaHei");FontSize=15;
            TextOptions.SetTextFormattingMode(this,TextFormattingMode.Display);
            TextOptions.SetTextRenderingMode(this,TextRenderingMode.Grayscale);
            Foreground=Editor.ColorOf("#174662");UseLayoutRounding=true;
            using(var style=typeof(Editor).Assembly.GetManifestResourceStream("Fields.xaml"))
                Resources=(ResourceDictionary)System.Windows.Markup.XamlReader.Load(style);
            ObserveOnly=observe;
            if(observe){BuildReader(start);return;}
            if(offline){BuildOffline();return;}
            BuildHub(start);
            if(runCore)InitStandby();
            InitJournal();InitQuick();InitAssist();BindingKeys.Reload();UpdateBindings();
            poll.Interval=TimeSpan.FromMilliseconds(650);
            poll.Tick+=(o,e)=>Observe();
            motion.Interval=TimeSpan.FromMilliseconds(30);
            motion.Tick+=(o,e)=>Move();
            Closing+=(o,e)=>{
                if(Confirming){e.Cancel=true;Say("正在切换场景，请稍后关闭。");return;}
                if(updating || !ConfirmExit()){e.Cancel=true;return;}
                try{CancelRoute();}catch(Exception ex){Say(ex.Message,true);e.Cancel=true;return;}
                if(live!=null && live.Alive && live.DropOn){
                    try{live.StopDrops();}
                    catch(Exception error){
                        e.Cancel=MessageBox.Show(this,error.Message+"\n掉落设置可能未还原，重启游戏可恢复。仍要关闭吗？",Title,MessageBoxButton.YesNo)!=MessageBoxResult.Yes;
                    }
                }
                if(!e.Cancel)try{EndTools();}catch(Exception err){
                    e.Cancel=MessageBox.Show(this,err.Message+"\n冒险能力未确认还原，重启游戏可恢复。仍要退出吗？",Title,MessageBoxButton.YesNo)!=MessageBoxResult.Yes;
                }
                if(!e.Cancel && !EndCore())e.Cancel=true;
            };
            Closed+=(o,e)=>{huntSession++;poll.Stop();motion.Stop();Release();EndWatcher();if(fields!=null)fields.Suspend();FinishHub();if(live!=null)live.Dispose();};
        }
        void Observe(){
            try{
                if(BindingKeys.Reload())UpdateBindings();
                BackgroundStep();
                if(live!=null && !live.Alive){
                    chainMode.IsChecked=false;huntSession++;EndWatcher();GameEndedTools();air.IsChecked=evade.IsChecked=parry.IsChecked=false;
                    if(pending!=null)CancelRoute();ClearTrip();live.Dispose();live=null;boost=null;boostText.Text="";dropState.Text="独立掉落";
                    StopMotion();extraBar.IsChecked=false;Reload();ShowLook();
                }
                if(live==null){
                    var games=Process.GetProcessesByName("ys8");
                    try{
                        if(games.Length==1){
                            if(standby && IsLoaded)StartCore();
                            live=new LiveGear(games[0],catalog);
                        }
                        if(games.Length>1)throw new IOException("请仅运行一份游戏。");
                    }finally{foreach(var p in games)p.Dispose();}
                }
                bool change=live!=null && live.Poll();
                TickTools();
                if(tabIndex==3 && online && ((!Ready && source!=null) || (Ready && (source==null || change))))RefreshSource();
                if(tabIndex==5 && WindowState!=WindowState.Minimized)RefreshTravel();
                if(tabIndex==16 && fields!=null && WindowState!=WindowState.Minimized)fields.Poll();
                if(tabIndex==4 && WindowState!=WindowState.Minimized){
                    if(change || haveMarks!=Ready)ReadMarks();
                    else if(Ready && DateTime.UtcNow>=nextGuidePoll)ReadMarks(true);
                    else Follow();
                }
                if(Ready && live.DropOn)live.RefreshDrops();
                if(tabIndex==10 && WindowState!=WindowState.Minimized)UpdateBanner();
                if(tabIndex==12 || tabIndex==10)ShowActive();
                state.Text=Ready?"●  "+Editor.Character(live.Items.First(g=>g.Id==live.Worn[0]))+"  ·  已读档":live==null?"游戏未启动":"等待读档";
                if(change || (tabIndex==0 && Ready!=(amounts.Count!=0))){
                    if(!Ready)StopMotion();
                    if(tabIndex==0 || !Ready)Reload();
                    if(tabIndex==1)ShowLook();
                }else if(tabIndex==0 && Ready && WindowState!=WindowState.Minimized)ReadStock(true);
            }catch(Exception ex){state.Text="等待稳定场景";StopMotion();if(tabIndex!=3)Say(ex.Message,true);}
        }
        void Need(){if(!Ready)throw new IOException("请先进入可操作的游戏场景。");}
        readonly ComboBox holding=Pick("全部状态","已持有","未持有","可补满");
        readonly TextBlock stockMeta=T("",14),stockTotal=T("",24),stockInfo=T("",13);
        readonly ProgressBar gauge=new ProgressBar{Height=5,Foreground=Editor.ColorOf("#0B8992"),Background=Editor.ColorOf("#DAEBEF"),BorderThickness=new Thickness(0)};
        readonly Brush hasTint=Editor.ColorOf("#08737C"),emptyTint=Editor.ColorOf("#648098");
        Button setCount,appendCount,fillHeld,fillAll,undoStock,allSupplies;
        Grid increments;
        HashSet<int> blocked=new HashSet<int>();
        bool filtering;
        FrameworkElement StockPage(){
            var list=new DockPanel();
            goods.ItemTemplate=(DataTemplate)Resources["StockItem"];
            VirtualizingPanel.SetIsVirtualizing(goods,true);
            VirtualizingPanel.SetVirtualizationMode(goods,VirtualizationMode.Recycling);
            VirtualizingPanel.SetScrollUnit(goods,ScrollUnit.Pixel);
            groups.ItemsSource=new[]{"全部物品"}.Concat(IslandData.Goods.Select(x=>x.Group).Distinct()).ToArray();
            groups.SelectedIndex=0;groups.MaxDropDownHeight=350;
            var top=Stack(Row("*,142,56",T("实时背包",23),count,Do("刷新",Reload)),
                Row("*,112,110",WithHint(search,"名称、别名或编号"),groups,holding));
            search.ToolTip="可搜素材小类、别名或编号，例如 兽骨、库鲁丰果、530";
            DockPanel.SetDock(top,Dock.Top);
            list.Children.Add(top);list.Children.Add(ListStyle(goods));
            goods.ItemContainerStyle=(Style)Resources["GoodsRow"];
            groups.SelectionChanged+=(o,e)=>Filter();search.TextChanged+=(o,e)=>Filter();
            holding.SelectionChanged+=(o,e)=>Filter();
            goods.SelectionChanged+=(o,e)=>{if(!filtering)ShowGood();};
            detail.FontSize=21;detail.FontWeight=FontWeights.Bold;
            stockTotal.Foreground=hasTint;stockTotal.FontFamily=new FontFamily("Segoe UI, Microsoft YaHei UI");
            stockMeta.Foreground=emptyTint;
            amount.TextAlignment=TextAlignment.Center;
            amount.GotKeyboardFocus+=(o,e)=>amount.SelectAll();
            amount.PreviewKeyDown+=(o,e)=>{
                if(e.Key==System.Windows.Input.Key.Enter && setCount.IsEnabled){
                    e.Handled=true;
                    setCount.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }
            };
            setCount=Do("设为数量",()=>WriteItem(0),true);
            appendCount=Do("追加",()=>WriteItem(-1));
            increments=Row("*,*,*,*",Do("+1",()=>WriteItem(1)),Do("+10",()=>WriteItem(10)),Do("+100",()=>WriteItem(100)),Do("补满",()=>WriteItem(999)));
            fillHeld=Do("补满已持有",()=>Fill(Candidates(true)));
            fillAll=Do("补满筛选结果",()=>Fill(Candidates(false)));
            allSupplies=Do("补满村落素材、食材和钓饵",Supplies);
            undoStock=Do("撤销上次操作",Undo);
            undoStock.ToolTip="撤销上次背包或换装操作";
            var originButton=Do("查来源",()=>{if(priorStock>0)OpenFields(1,priorStock);});originButton.Height=29;originButton.FontSize=13;
            var controls=Stack(Row("*,80",stockMeta,originButton),detail,stockTotal,gauge,stockInfo,
                Row("*,105,74",amount,setCount,appendCount),increments);
            var batch=Stack(T("批量补充",18),Row("*,*",fillHeld,fillAll),allSupplies,undoStock);
            var right=new Grid();
            right.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
            right.RowDefinitions.Add(new RowDefinition());
            var lower=Editor.Card(batch);Grid.SetRow(lower,1);lower.Margin=new Thickness(0,14,0,0);
            right.Children.Add(Editor.Card(controls));right.Children.Add(lower);
            return Row("*,350",Editor.Card(list),right);
        }
        void Reload(){if(setCount!=null)ReadStock(false);}
        byte[] stockFrame;
        void ReadStock(bool polling){
            var frame=Ready?live.StockFrame():null;
            if(polling && LiveGear.SameStock(stockFrame,frame)){
                undoStock.IsEnabled=Ready && live.MayUndo;
                return;
            }
            stockFrame=frame;
            amounts=LiveGear.StockView(frame,out blocked);
            var scroll=goods.Template==null?null:FindScroll(goods);
            double offset=scroll==null?0:scroll.VerticalOffset;
            Filter(true);
            if(scroll!=null)scroll.ScrollToVerticalOffset(offset);
        }
        static ScrollViewer FindScroll(DependencyObject o){
            if(o is ScrollViewer)return (ScrollViewer)o;
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(o);i++){
                var child=FindScroll(VisualTreeHelper.GetChild(o,i));
                if(child!=null)return child;
            }
            return null;
        }
        int Held(Stock s){int n;return amounts.TryGetValue(s.Id,out n)?n:-1;}
        bool CanFill(Stock s){return !s.Special && !blocked.Contains(s.Id) && Held(s)>=0 && Held(s)<s.Limit;}
        Stock[] Candidates(bool owned){return filtered.Where(s=>CanFill(s) && (!owned || Held(s)>0)).ToArray();}
        void Filter(bool preserve=false){
            int index=goods.SelectedIndex;
            Stock old=index<0 || index>=filtered.Length?null:filtered[index];
            string q=search.Text.Trim();
            int mode=holding.SelectedIndex;
            filtered=IslandData.Goods.Where(s=>(groups.SelectedIndex<=0 || s.Group==(string)groups.SelectedItem) &&
                s.Matches(q) && (mode==0 || (mode==1 && Held(s)>0) || (mode==2 && Held(s)==0) || (mode==3 && CanFill(s)))).ToArray();
            filtering=true;
            try{
                goods.ItemsSource=filtered.Select(s=>new {Label=s.Label,Group=s.Group,Tint=Held(s)>0?hasTint:emptyTint,
                    Amount=blocked.Contains(s.Id)?"待核对":Held(s)==0?"未持有":(Held(s)<0?"—":Held(s).ToString())+"  /  "+s.Limit}).ToArray();
                int match=Array.IndexOf(filtered,old);
                goods.SelectedIndex=filtered.Length==0 || (preserve && old!=null && match<0)?-1:Math.Max(0,match);
                if(goods.SelectedIndex>=0)goods.ScrollIntoView(goods.SelectedItem);
            }finally{filtering=false;}
            count.Text=filtered.Length+" 项"+(Ready?"  ·  "+filtered.Count(s=>Held(s)>0)+" 已有":"");
            int n=Candidates(true).Length;
            fillHeld.IsEnabled=Ready && n>0;fillAll.IsEnabled=Ready && Candidates(false).Length>0;
            fillHeld.Content="补满已有"+(n==0?"":"  "+n);
            allSupplies.IsEnabled=Ready;undoStock.IsEnabled=Ready && live.MayUndo;
            ShowGood();
        }
        int priorStock=-1;
        void ShowGood(){
            int i=goods.SelectedIndex;
            Stock s=i<0 || i>=filtered.Length?null:filtered[i];
            int n=s==null?-1:Held(s);
            int id=s==null?-1:s.Id;
            if(priorStock!=id){
                priorStock=id;
                amount.Text="1";
                if(amount.IsKeyboardFocusWithin)amount.SelectAll();
            }
            bool locked=s!=null && blocked.Contains(s.Id);
            bool ok=Ready && s!=null && n>=0 && !locked;
            detail.Text=s==null?(filtered.Length==0?"没有匹配物品":"请选择物品"):s.Name;
            stockMeta.Text=s==null?"物品详情":s.Group+"     /     № "+s.Id.ToString("000");
            stockTotal.Text=s==null?"—":(n<0?"—":n.ToString())+"  /  "+s.Limit;
            gauge.Maximum=s==null?1:s.Limit;gauge.Value=Math.Max(n,0);
            stockInfo.Text=locked?"持有标记或数量异常，请刷新":!Ready?"进入游戏并读档后可编辑":s==null?"试试其他名称或筛选条件":
                s.Incense?(n>0?"可设为 0 至 99  ·  清零保留获得记录":"未持有  ·  可生成 1 至 99 个"):
                s.Special?"特殊物品  ·  仅可逐件增加":n==0?"未持有  ·  输入数量即可生成":"输入目标数量，按回车确认";
            setCount.Content=n==0?"生成":"设为数量";
            amount.IsEnabled=setCount.IsEnabled=ok;
            appendCount.IsEnabled=ok && n>0 && n<s.Limit;
            increments.IsEnabled=ok && n<s.Limit;
        }
        bool Confirm(string message){
            return MessageBox.Show(this,message,Title,MessageBoxButton.OKCancel,MessageBoxImage.Question)==MessageBoxResult.OK;
        }
        void WriteItem(int mode){
            Need();
            if(goods.SelectedIndex<0)throw new IOException("请选择物品。");
            var s=filtered[goods.SelectedIndex];
            int n=mode;
            int was=Held(s);
            int min=mode==0?s.Minimum(was):1,max=mode==0?s.Limit:999;
            if(mode<=0 && (!int.TryParse(amount.Text,out n) || n<min || n>max))
                throw new IOException("请输入 "+min+" 至 "+max+" 的整数。");
            if(mode==0 && n==was)throw new IOException("数量没有变化。");
            var expected=amounts;
            var session=live;
            if(mode==0 && n<was && s.Special){
                if(!s.Incense)throw new IOException("贵重品和冒险具只能增加。");
                if(n==0 && MessageBox.Show(this,"清空背包里的 "+was+" 个驱虫香？\n清零后无法用它破坏蜂巢。剧情与获得记录会保留。",
                    "清空驱虫香",MessageBoxButton.OKCancel,MessageBoxImage.Warning,MessageBoxResult.Cancel)!=MessageBoxResult.OK)return;
            }else if(s.Special && !Confirm("提前获得「"+s.Name+"」可能影响剧情，请先手动另存。仍要添加吗？"))return;
            if(live!=session || !Ready || Held(s)!=was)throw new IOException("背包已变化，请刷新后重试。");
            if(mode==0)live.SetStockCount(s,n,expected);
            else live.Give(new[]{s},n,expected);
            Reload();Say(s.Name+"    现有 "+amounts[s.Id]+" 件。");
        }
        void Supplies(){Fill(IslandData.Goods.Where(s=>s.Group=="村落素材" || s.Group=="食材" || s.Id==628).ToArray());}
        void Fill(Stock[] set){
            Need();
            var changed=set.Where(CanFill).ToArray();
            if(changed.Length==0)throw new IOException("没有需要补充的普通物品。");
            var expected=amounts;
            int fresh=changed.Count(s=>Held(s)==0);
            if(!Confirm("补满 "+changed.Length+" 项物品？"+(fresh>0?"将生成 "+fresh+" 项未持有物品。":"仅补充已持有物品。")+"可撤销最近一次操作。"))return;
            live.Give(changed,999,expected);Reload();Say("已补满 "+changed.Length+" 项。");
        }
        void Undo(){Need();live.UndoWorkshop();Reload();ShowLook();Say("已撤销最近一次物品或换装操作。");}
        FrameworkElement GearPage(){
            var left=new DockPanel();
            var caption=T("我的方案",20);caption.Margin=new Thickness(0,0,0,14);DockPanel.SetDock(caption,Dock.Top);
            left.Children.Add(caption);left.Children.Add(ListStyle(looks));
            looks.SelectionChanged+=(o,e)=>ShowPreset();
            title.ToolTip="输入新方案名称";
            LoadLooks();
            return Row("290,*",Editor.Card(left),Editor.Card(Stack(T("当前穿戴",19),current,
                Row("*,140",WithHint(title,"输入方案名称"),Do("保存当前穿戴",SaveLook)),
                T("方案预览",19),outfit,Row("*,*,*",Do("切换方案",Switch,true),Do("撤销上次",Undo),Do("删除方案",DeleteLook)),
                T("记录当前主控的五个装备编号。武器可直接替换，其余装备需在背包中。",13))));
        }
        static string FullName(Gear item){return item.Name+(item.Weapon && item.Data[4]!="0"?" +"+item.Data[4]:"");}
        string Describe(int[] ids){
            return String.Join("   /   ",ids.Select(id=>id==-1?"空":FullName(catalog.Items.First(g=>g.Id==id))));
        }
        void ShowLook(){current.Text=Ready?Describe(live.Worn):"等待读档";ShowPreset();}
        void ShowPreset(){
            string key=looks.SelectedItem as string;
            if(key==null){outfit.Text="保存穿戴后，从左侧选择方案。";return;}
            var data=presets[key];
            outfit.Text=Editor.Character(catalog.Items.First(g=>g.Id==data[1]))+"   ·   "+key+"\n"+Describe(data.Skip(1).ToArray());
        }
        void LoadLooks(){
            if(File.Exists(FileName))foreach(var row in File.ReadAllLines(FileName)){
                var f=row.Split('\t');
                if(f.Length!=7 || f[0].Length==0 || f.Skip(1).Any(x=>{int v;return !int.TryParse(x,out v);}))continue;
                int[] vls=f.Skip(1).Select(int.Parse).ToArray();
                if(vls[0]<0 || vls[0]>5 || !catalog.Items.Any(g=>g.Weapon && g.Id==vls[1]) ||
                    vls.Skip(2).Any(id=>id!=-1 && !catalog.Items.Any(g=>g.Id==id)))continue;
                presets[f[0]]=vls;
            }
            RefreshPresets(null);
        }
        void RefreshPresets(string key){
            looks.ItemsSource=presets.Keys.OrderBy(k=>k).ToArray();
            if(key!=null)looks.SelectedItem=key;
            else if(looks.Items.Count>0)looks.SelectedIndex=0;
        }
        void StoreLooks(string key){
            Directory.CreateDirectory(Path.GetDirectoryName(FileName));
            string tmp=FileName+"."+Guid.NewGuid().ToString("N");
            try{
                File.WriteAllLines(tmp,presets.Select(p=>p.Key+"\t"+String.Join("\t",p.Value)),Encoding.UTF8);
                if(File.Exists(FileName))File.Replace(tmp,FileName,null);
                else File.Move(tmp,FileName);
            }finally{if(File.Exists(tmp))File.Delete(tmp);}
            RefreshPresets(key);
        }
        void SaveLook(){
            Need();
            if(live.Poll()){ShowLook();throw new IOException("装备发生变化，请核对后重试。");}
            string key=title.Text.Trim();
            if(key.Length==0 || key.Any(char.IsControl))throw new IOException("请输入方案名称。");
            int actor=live.LeaderIndex;
            if(actor<0 || actor>=6)throw new IOException("请使用常规队伍。");
            var data=new[]{actor}.Concat(live.Worn).ToArray();
            if(presets.ContainsKey(key) && !Confirm("覆盖方案「"+key+"」？"))return;
            presets[key]=data;StoreLooks(key);title.Clear();Say("已保存 "+key+"。");
        }
        void Switch(){
            Need();
            string key=looks.SelectedItem as string;
            if(key==null)throw new IOException("请选择方案。");
            var data=presets[key];
            live.Wear(data[0],data.Skip(1).ToArray());ShowLook();Reload();Say("已换装  ·  "+key);
        }
        void DeleteLook(){
            string key=looks.SelectedItem as string;
            if(key!=null && Confirm("删除方案「"+key+"」？")){presets.Remove(key);StoreLooks(null);Say("已删除。");}
        }
        readonly CheckBox extraBar=Check("自动补满 EXTRA");
        readonly DispatcherTimer extraTimer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(185)};
        FrameworkElement SupportPage(){
            extraBar.Checked+=(s,e)=>extraTimer.Start();
            extraBar.Unchecked+=(s,e)=>extraTimer.Stop();
            extraTimer.Tick+=(s,e)=>{
                try{if(Ready && live.InFront())live.RestoreExtra();}
                catch(Exception ex){extraBar.IsChecked=false;Say(ex.Message,true);}
            };
            Closed+=(s,e)=>extraTimer.Stop();
            dodge.Checked+=MotionChange;run.Checked+=MotionChange;dash.Checked+=MotionChange;
            dodge.Unchecked+=MotionChange;run.Unchecked+=MotionChange;dash.Unchecked+=MotionChange;
            return Row("*,*",Editor.Card(Stack(T("动作辅助",20),
                Row("*,*",evade,parry),Row("*,*",air,assistText),
                
                Row("*,130",dodge,trigger),Row("*,130",T("游戏闪避键"),dodgeKey),
                Row("*,130",run,dashKey),Row("*,155",dash,extraBar),
                T("完美闪避与格挡互斥，会累计游戏成就。冲刺跟随 WASD。",13),
                Do("停止移动辅助",StopMotion),
                T("游戏内面板",18),Row("*,134",journalOn,quickOn))),
                Editor.Card(Stack(dropState,Row("*,150",T("数量倍率"),multiple),Row("*,150",T("额外 1 件概率"),drop),
                Row("*,150",T("稀有加成值"),rare),
                Row("*,*",Do("应用掉落",SetDrop,true),Do("恢复默认",StopDrop)),
                T("不占装备槽。倍率替代原倍率，概率和稀有加成取较高值。",13),
                T("当前武器",18),Row("*,150",move,avoid),
                Row("*,*",Do("应用武器效果",Boost),Do("恢复武器",Unboost)),boostText)));
        }
        readonly TextBlock dropState=T("独立掉落",19);
        void SetDrop(){
            Need();
            live.SetDrops(multiple.SelectedIndex+1,new[]{0,20,60,100}[drop.SelectedIndex],new[]{0,25,50,100}[rare.SelectedIndex]);
            dropState.Text=live.DropOn?"独立掉落  ·  已启用":"独立掉落";
            Say(live.DropOn?"掉落设置已应用，关闭工坊时恢复。":"已恢复游戏默认。");
        }
        void StopDrop(){
            if(live!=null)live.StopDrops();
            multiple.SelectedIndex=drop.SelectedIndex=rare.SelectedIndex=0;dropState.Text="独立掉落";
            Say("已恢复游戏默认掉落。");
        }
        void Boost(){
            Need();
            if(boost!=null){
                var active=live.Items.FirstOrDefault(g=>g.Id==boost.Id);
                if(active!=null && active.Data.SequenceEqual(boost.Original))throw new IOException("请先恢复上一次加成。");
                boost=null;boostText.Text="";
            }
            boost=live.Boost(0,0,
                new[]{0,10,25,30,100}[avoid.SelectedIndex],move.IsChecked==true);
            boostText.Text="已应用  ·  "+FullName(live.Items.First(g=>g.Id==boost.Id));
            Say("本次游戏有效。切到「装备属性」可查看当前装备。");
        }
        void Unboost(){
            Need();if(boost==null)return;
            live.ClearBoost(boost);boost=null;boostText.Text="已恢复。";
        }
        [DllImport("user32.dll")]static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")]static extern void keybd_event(byte key,byte scan,uint flags,UIntPtr info);
        [DllImport("user32.dll")]static extern uint MapVirtualKey(uint code,uint type);
        internal static bool Down(int key){return (GetAsyncKeyState(key)&0x8000)!=0;}
        internal static void Emit(int key,bool down){
            keybd_event((byte)key,(byte)MapVirtualKey((uint)key,0),down?0u:2u,UIntPtr.Zero);
        }
        void Release(){
            if(held!=0){Emit(held,false);held=0;}
        }
        void MotionChange(object sender,RoutedEventArgs args){
            Release();pulse=0;repeating=false;
            if(dash.IsChecked==true || dodge.IsChecked==true || run.IsChecked==true)motion.Start();
            else motion.Stop();
        }
        void StopMotion(){dash.IsChecked=run.IsChecked=dodge.IsChecked=false;motion.Stop();Release();}
        internal static int PulseKey(long now,long last,int held,int key){
            if(last==0 || now-last>=340)return key;
            return held==key && now-last<66?key:0;
        }
        void Move(){
            try{
                if(!Ready || !live.InFront() || Down(91) || Down(92) || Down(18)){
                    Release();return;
                }
                if(dash.IsChecked==true)live.FullDash();
                if(Down(17)){Release();return;}
                bool repeat=dodge.IsChecked==true && BindingKeys.Held(11);
                bool sprint=run.IsChecked==true && (Down(87)||Down(65)||Down(83)||Down(68));
                int key=repeat?keys[dodgeKey.SelectedIndex]:sprint?keys[dashKey.SelectedIndex]:0;
                long now=Stopwatch.GetTimestamp()*1000/Stopwatch.Frequency;
                if(repeat!=repeating){
                    Release();repeating=repeat;pulse=0;
                }
                if(repeat)key=PulseKey(now,pulse,held,key);
                if(repeat && held!=0 && now-pulse>=340)Release();
                if(held!=key){
                    Release();
                    if(key!=0 && !Down(key) && live.InFront()){
                        Emit(key,true);held=key;pulse=now;
                    }
                }
            }catch(Exception ex){StopMotion();Say(ex.Message,true);}
        }
        readonly ComboBox mode=Pick("实时修改","存档副本");
        readonly TextBlock liveTips=T("等待读档",14),saveTips=T("",13);
        readonly Grid slotArea=new Grid();
        Button commit,undoIsland;
        bool online{get{return mode.SelectedIndex==0;}}
        void RefreshSource(){
            source=null;
            liveTips.Visibility=online?Visibility.Visible:Visibility.Collapsed;
            sources.Visibility=online?Visibility.Collapsed:Visibility.Visible;
            commit.Content=online?"应用到游戏":"创建新存档";
            undoIsland.IsEnabled=online;
            saveTips.Text=online?"请在安全处操作。图鉴和地图可重新打开查看，设施可能需要重新进村。":"退出游戏后生成独立手动档，原档保留。";
            if(online){
                if(!Ready){
                    liveTips.Text="等待读档";summary.Text="游戏未连接";
                    foreach(var field in levels.Values)field.Clear();
                    buildings.IsChecked=map.IsChecked=chests.IsChecked=extra.IsChecked=fish.IsChecked=resources.IsChecked=false;
                    return;
                }
                source=live.Snapshot();
                liveTips.Text="当前游戏  ·  "+Editor.Character(live.Items.First(g=>g.Id==live.Worn[0]));
                Populate();
            }else ListFiles();
        }
        void UndoJourney(){
            Need();live.UndoIsland();RefreshSource();Reload();Say("实时探索修改已撤销。");
        }
        FrameworkElement SavePage(){
            var box=new DockPanel();
            slotArea.Children.Add(liveTips);slotArea.Children.Add(sources);
            commit=Do("应用到游戏",MakeSave,true);
            undoIsland=Do("撤销上次",UndoJourney);
            var top=Row("142,*,70,105,132",mode,slotArea,Do("刷新",RefreshSource),undoIsland,commit);
            mode.SelectionChanged+=(o,e)=>{try{RefreshSource();Say("");}catch(Exception ex){Say(ex.Message,true);}};
            top.Margin=new Thickness(0,0,0,14);DockPanel.SetDock(top,Dock.Top);box.Children.Add(top);
            sources.SelectionChanged+=(o,e)=>{try{LoadSource();}catch(Exception ex){Say(ex.Message,true);}};
            var buildingList=new StackPanel();
            for(int j=0;j<IslandSave.CampIds.Length;j++){
                int i=j;
                var field=new TextBox{MaxLength=2,Width=68};
                levels[IslandSave.CampIds[i]]=field;
                var row=Row("*,68,75",T(IslandSave.Facilities[i],14),field,T("0 – "+IslandSave.Ranges[i],13));
                row.Margin=new Thickness(0,0,10,9);
                buildingList.Children.Add(row);
            }
            var camp=new DockPanel();
            var heading=Stack(T("漂流村设施",19),buildings,T("实验选项。填写等级后勾选，仅改设施标记。",13));
            DockPanel.SetDock(heading,Dock.Top);camp.Children.Add(heading);
            camp.Children.Add(new ScrollViewer{Content=buildingList,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
            box.Children.Add(Row("*,*",Editor.Card(Stack(T("探索与收集",19),summary,map,fish,chests,extra,resources,
                T("奖励超出上限会舍弃。提前拿到剧情道具可能影响任务。",13),
                saveTips)),Editor.Card(camp)));
            return box;
        }
        void ListFiles(){
            string root=Path.Combine(catalog.Root,@"savedata\steamsave");
            folders=Directory.GetDirectories(root,"data????").Where(d=>System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(d),"^data[0-9]{4}$") &&
                File.Exists(Path.Combine(d,"savedata.dat")) && File.Exists(Path.Combine(d,"info.txt")) && File.Exists(Path.Combine(d,"icon0.jpg")))
                .OrderByDescending(d=>File.GetLastWriteTimeUtc(Path.Combine(d,"savedata.dat"))).ToArray();
            sources.ItemsSource=folders.Select(d=>Path.GetFileName(d)+"    "+File.GetLastWriteTime(Path.Combine(d,"savedata.dat")).ToString("yyyy-MM-dd  HH:mm:ss")).ToArray();
            sources.SelectedIndex=folders.Length>0?0:-1;
        }
        void LoadSource(){
            if(online)return;
            source=null;summary.Text="请选择存档。";
            if(sources.SelectedIndex<0)return;
            source=new IslandSave(folders[sources.SelectedIndex]);
            Populate();
        }
        void Populate(){
            foreach(var pair in levels)pair.Value.Text=source.Get(pair.Key).ToString();
            summary.Text="区域 "+source.Regions+"/308    宝箱 "+source.ChestCount+"/271    钓鱼 "+source.FishCount+"/28";
            buildings.IsChecked=map.IsChecked=chests.IsChecked=extra.IsChecked=fish.IsChecked=resources.IsChecked=false;
        }
        void MakeSave(){
            if(source==null)throw new IOException(online?"请进入游戏后刷新。":"请选择有效存档。");
            var camp=new Dictionary<int,int>();
            if(buildings.IsChecked==true)foreach(var pair in levels){
                int n;if(!int.TryParse(pair.Value.Text,out n))throw new IOException("设施等级请填写整数。");
                if(n!=source.Get(pair.Key))camp.Add(pair.Key,n);
            }
            if(online){
                Need();
                var original=source;
                bool a=map.IsChecked==true,b=chests.IsChecked==true,c=extra.IsChecked==true,d=fish.IsChecked==true,f=resources.IsChecked==true;
                if(!(a||b||c||d||f) && camp.Count==0)throw new IOException("请勾选项目或更改设施等级。");
                if(!Confirm("立即修改当前游戏进度？自动存档可能保留变化，建议先手动另存。\n开箱奖励和设施等级可能影响剧情。"))return;
                Need();
                live.ApplyIsland(original,a,b,c,d,f,camp);
                RefreshSource();Reload();Say("已实时应用。重开菜单查看，游戏保存后会保留变化。");
                return;
            }
            var copy=source.Build(map.IsChecked==true,chests.IsChecked==true,extra.IsChecked==true,fish.IsChecked==true,resources.IsChecked==true,camp);
            if(!Confirm("从 "+Path.GetFileName(source.Folder)+" 生成独立的新手动档？\n新档会成为最近存档。收集与设施修改可能影响任务，请保留原档。"))return;
            string slot=source.Publish(copy);
            ListFiles();Say("已生成 "+slot+"，原档未改动。请在游戏中读取并核对。");
        }
    }
}
