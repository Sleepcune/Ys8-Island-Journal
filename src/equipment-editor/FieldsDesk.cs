using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
namespace Ys8Gear {
    internal sealed partial class Workshop {
        FieldDesk fields;
        FrameworkElement FieldPage(){
            return fields=new FieldDesk(this);
        }
        void OpenFields(int tab,int value=0,SaveChoice slot=null){
            if(!ObserveOnly)SelectPage(16);else ViewOnly(16);
            if(fields!=null)fields.MoveTo(tab,value,slot);
        }
        internal sealed partial class FieldDesk : Grid {
            internal sealed class Entry {
                public string Title{get;set;}
                public string Note{get;set;}
                public string Tag{get;set;}
                internal object Link;
                internal Spot Pin;
                internal FishingWater Water;
                internal string Details;
                public override string ToString(){return Title;}
            }
            static readonly string[] titles={"钓点查缺","素材来源","探索路线","我的标记","魔物观察"};
            static readonly string[] prompts={"鱼名、地区或场景","物品名称或编号","地区或场景","名称、备注或地区","魔物名称或编号"};
            readonly Workshop host;
            readonly Button[] tabs=new Button[5];
            readonly ComboBox slots=new ComboBox{MaxDropDownHeight=280},filter=new ComboBox{MaxDropDownHeight=275};
            readonly CheckBox seen=Check("已到访"),only=Check("最少场景");
            readonly TextBox query=new TextBox{MaxLength=50};
            readonly TextBlock leftHead=T("",16),middleHead=T("",16),rightHead=T("",17),status=T("",13),
                desc=T("",14),location=T("",13),why=T("",13),hint=T("",14);
            readonly DockPanel left=new DockPanel(),middle=new DockPanel(),side=new DockPanel();
            internal readonly ListBox master=new ListBox(),places=new ListBox();
            readonly Grid searchArea=new Grid(),masterPanel=new Grid();
            readonly StackPanel fishes=new StackPanel(),options=new StackPanel(),fishActions=new StackPanel();
            readonly CheckBox[] species=new CheckBox[28];
            readonly ScrollViewer fishList=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
            readonly MapPanel sketch=new MapPanel();
            readonly Button go,large,back,overlay,noteSave,capture;
            readonly Grid columns;
            readonly ComboBox scenes=new ComboBox{MaxDropDownHeight=306,Height=30,FontSize=13};
            readonly Grid listHeading;
            string sceneFilter="";
            readonly TextBox group=new TextBox{MaxLength=18},memo=new TextBox{MaxLength=100};
            readonly ComboBox tint=Pick(colors56);
            readonly CheckBox star=Check("收藏");
            readonly DispatcherTimer debounce=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(140)};
            readonly FrameworkElement markEditor;
            internal FieldCatalog book;
            IslandSave snapshot;
            IslandSurvey map;
            SaveChoice slotRequested;
            LiveGear owner;
            Spot actor,target;
            int mode,no,mask,first;
            int[] fishHeld=new int[28];
            bool setting,busy,pinned,specified,sourceReady,active;
            DateTime nextTick;
            string filterMark="";
            Entry selected;
            string[] groupOptions=new string[0];
            bool Game{get{return map!=null && map.Live && owner!=null && owner==host.live && host.Ready;}}
            SaveChoice Slot{get{return slots.SelectedItem as SaveChoice;}}
            internal FieldDesk(Workshop parent){
                host=parent;
                var top=new DockPanel();
                var bar=new UniformGrid{Rows=1};
                for(int i=0;i<5;i++){
                    int k=i;
                    tabs[i]=B(titles[i],()=>MoveTo(k,0,null));tabs[i].Margin=new Thickness(0,0,5,0);
                    tabs[i].Height=35;tabs[i].FontSize=14;bar.Children.Add(tabs[i]);
                }
                var refresh=host.Do("刷新",()=>Resume(true));refresh.Height=35;
                slots.ToolTip="存档只供预览。要传送请选择「当前游戏」。";
                scenes.DisplayMemberPath="Value";scenes.SelectedValuePath="Key";
                var nav=Row("*,181,62",bar,slots,refresh);
                MapDock(top,nav,Dock.Top,10);
                foreach(var label in new[]{leftHead,middleHead,rightHead,location,hint})SingleLine(label);
                foreach(var label in new[]{status,location,hint,why})label.Foreground=Editor.ColorOf("#4D7181");
                status.Text="正在读取本机数据…";
                hint.Margin=new Thickness(12,0,0,0);hint.IsHitTestVisible=false;
                searchArea.Children.Add(query);searchArea.Children.Add(hint);
                options.Children.Add(Row("*,121,91,91,105",searchArea,filter,seen,shore,only));
                only.ToolTip="先选能覆盖鱼种的最少场景，再精简其中的钓区。关闭可看替代水域。";
                shore.ToolTip="仅保留地形检查通过的候选岸边。初次使用会在后台检查本机各场景。";
                seen.ToolTip="仅显示能与当前进度核对到访记录的场景，含当前场景。";
                shore.Click+=(s,e)=>{if(shore.IsChecked!=true)CancelBanks();RenderRows();};
                MapDock(top,options,Dock.Top,11);
                MapDock(left,leftHead,Dock.Top,9);
                MapDock(left,fishActions,Dock.Top,7);
                MapDock(left,status,Dock.Bottom,4);
                fishList.Content=fishes;masterPanel.Children.Add(fishList);masterPanel.Children.Add(master);left.Children.Add(masterPanel);
                listHeading=Row("*,155",middleHead,scenes);
                MapDock(middle,listHeading,Dock.Top,9);middle.Children.Add(places);
                scenes.ToolTip="在当前位置列表中按场景筛选。";
                scenes.SelectionChanged+=(s,e)=>{
                    if(setting || scenes.SelectedValue==null)return;
                    sceneFilter=scenes.SelectedValue.ToString();
                    Details();
                };
                foreach(var box in new[]{master,places}){
                    box.Background=Brushes.Transparent;box.BorderThickness=new Thickness(0);
                    box.ItemContainerStyle=(Style)host.Resources["GoodsRow"];
                    box.ItemTemplate=(DataTemplate)host.Resources["AtlasEntry"];
                    ScrollViewer.SetHorizontalScrollBarVisibility(box,ScrollBarVisibility.Disabled);
                    VirtualizingStackPanel.SetVirtualizationMode(box,VirtualizationMode.Recycling);
                }
                go=host.Do("传送",Depart,true);large=host.Do("看大图",OpenMap);back=host.Do("上一步",host.GoBack);
                overlay=host.Do("开启魔物浮窗",()=>{host.ToggleBeast();OverlayText();});
                overlay.ToolTip="只在游戏前台、有可信数据时显示。再次点击可关闭。";
                noteSave=host.Do("保存",SaveNote,true);
                capture=host.Do("记录当前位置",Capture);
                DockPanel.SetDock(capture,Dock.Bottom);
                capture.Margin=new Thickness(0,9,0,3);
                left.Children.Insert(left.Children.Count-1,capture);
                markEditor=Stack(Row("*,89",WithHint(group,"分组"),tint),WithHint(memo,"备注"),Row("*,90",star,noteSave));
                foreach(FrameworkElement f in ((StackPanel)markEditor).Children)f.Margin=new Thickness(0,0,0,6);
                var sideHead=Row("*,76",rightHead,large);large.Height=31;
                MapDock(side,sideHead,Dock.Top,4);MapDock(side,location,Dock.Top,7);
                var bottom=Stack(new ScrollViewer{Content=desc,MaxHeight=110,VerticalScrollBarVisibility=ScrollBarVisibility.Auto},
                    markEditor,overlay,why,Row("87,*",back,go));
                foreach(FrameworkElement f in bottom.Children)f.Margin=new Thickness(0,8,0,0);
                MapDock(side,bottom,Dock.Bottom,0);
                sketch.MinHeight=58;sketch.Cursor=System.Windows.Input.Cursors.Hand;
                sketch.ToolTip="蓝色表示目标，红色表示落脚点。滚轮缩放，右键拖动，单击看大图。";
                sketch.Pick=(x,y)=>{if(large.IsEnabled)OpenMap();};
                side.Children.Add(sketch);
                columns=Row("242,*,338",Pane(left),Pane(middle),Pane(side));
                top.Children.Add(columns);
                Children.Add(top);
                query.TextChanged+=(s,e)=>{hint.Visibility=query.Text==""?Visibility.Visible:Visibility.Hidden;if(setting)return;debounce.Stop();debounce.Start();};
                debounce.Tick+=(s,e)=>{debounce.Stop();RenderRows();};
                slots.SelectionChanged+=(s,e)=>{if(setting)return;pinned=Slot!=null && !Slot.InGame;specified=false;Reload();};
                filter.SelectionChanged+=(s,e)=>{if(!setting){if(mode==3)filterMark=filter.SelectedItem as string;RenderRows();}};
                seen.Click+=(s,e)=>RenderRows();only.Click+=(s,e)=>RenderRows();
                master.SelectionChanged+=(s,e)=>{if(!setting){sceneFilter="";Details();}};
                places.SelectionChanged+=(s,e)=>{if(!setting)Select(places.SelectedItem as Entry);};
                MoveTo(0,0,null);
            }
            static Border Pane(FrameworkElement child){var card=Editor.Card(child);card.Padding=new Thickness(13,14,13,12);return card;}
            internal void OverlayText(){overlay.Content=host.watcher==null?"开启魔物浮窗":"关闭魔物浮窗";}
            internal void MoveTo(int tab,int value,SaveChoice file){
                if(tab<0 || tab>=titles.Length)return;
                setting=true;debounce.Stop();if(tab!=0)CancelBanks();mode=tab;first=value;specified=false;
                if(file!=null){slotRequested=file;pinned=!file.InGame;}
                try{
                    for(int i=0;i<5;i++){
                        bool on=mode==i;
                        tabs[i].Background=tabs[i].BorderBrush=Editor.ColorOf(on?"#0C6869":"#F8FCFC");
                        tabs[i].Foreground=on?Brushes.White:Editor.ColorOf("#305465");
                        tabs[i].FontWeight=on?FontWeights.SemiBold:FontWeights.Normal;
                    }
                    query.Clear();hint.Text=prompts[mode];rightHead.Text="选择位置";
                    sceneFilter="";filterMark="";
                    bool marks=mode==3,sources=mode==1 || mode==4;
                    columns.Children[1].Visibility=marks?Visibility.Collapsed:Visibility.Visible;
                    columns.ColumnDefinitions[0].Width=new GridLength(marks?324:242);
                    columns.ColumnDefinitions[2].Width=new GridLength(marks?0:1,marks?GridUnitType.Pixel:GridUnitType.Star);
                    columns.ColumnDefinitions[3].Width=new GridLength(marks?0:10);
                    columns.ColumnDefinitions[4].Width=new GridLength(marks?1:338,marks?GridUnitType.Star:GridUnitType.Pixel);
                    scenes.Visibility=sources?Visibility.Visible:Visibility.Collapsed;
                    listHeading.ColumnDefinitions[2].Width=new GridLength(sources?155:0);
                    capture.Visibility=marks && !host.ObserveOnly?Visibility.Visible:Visibility.Collapsed;
                    filter.ItemsSource=mode==0?new[]{"全部钓区","常规场景","仅夜晚","仅白天"}:
                        mode==1?new[]{"全部来源","采集与拾取","魔物掉落","尚未获得"}:
                        mode==2?new[]{"全部目标","探索格","宝箱","鱼种","素材"}:
                        mode==3?MarkGroups():new[]{"全部魔物","有弱点","斩弱点","打弱点","射弱点"};
                    filter.SelectedIndex=0;
                    master.Visibility=mode==0?Visibility.Collapsed:Visibility.Visible;
                    fishList.Visibility=fishActions.Visibility=shore.Visibility=only.Visibility=mode==0?Visibility.Visible:Visibility.Collapsed;
                    overlay.Visibility=mode==4?Visibility.Visible:Visibility.Collapsed;
                    markEditor.Visibility=mode==3 && !host.ObserveOnly?Visibility.Visible:Visibility.Collapsed;
                    leftHead.Text=new[]{"目标鱼种","物品","地区顺序","标记","魔物"}[mode];
                    middleHead.Text="";
                    OverlayText();
                }finally{setting=false;}
                if(book!=null){
                    if(file!=null)Resume(true);
                    else {if(mode==0)DefaultMask();RenderRows();}
                }
            }
            internal async void Resume(bool force=false){
                active=true;
                if(busy)return;
                busy=true;
                try{
                    if(book==null){book=await host.GetFieldCatalog();BuildFish();}
                    if(!active)return;
                    var keep=slotRequested??Slot;slotRequested=null;
                    var source=new List<SaveChoice>();
                    sourceReady=host.Ready;
                    if(sourceReady)source.Add(new SaveChoice{Label="当前游戏",InGame=true});
                    source.AddRange(SaveChoice.List(host.catalog.Root));
                    source.Add(new SaveChoice{Label="只查位置"});
                    SaveChoice pick=null;
                    if(pinned && keep!=null){
                        pick=source.FirstOrDefault(s=>!s.InGame && s.PathName==keep.PathName);
                        if(pick==null)pick=source.Last();
                    }
                    setting=true;
                    slots.ItemsSource=source;slots.SelectedItem=pick??source.First();
                    setting=false;
                    Reload();
                }catch(Exception ex){ShowError(ex);}
                finally{setting=false;busy=false;}
            }
            internal void Suspend(){active=false;no++;debounce.Stop();CancelBanks();}
            internal void Release(){
                if(active)return;
                lastMap="";target=null;working=false;go.IsEnabled=false;large.IsEnabled=false;
                sketch.UnloadGround();sketch.Player=sketch.Goal=null;
            }
            internal void Poll(){
                if(!active || busy || book==null || DateTime.UtcNow<nextTick)return;
                nextTick=DateTime.UtcNow.AddMilliseconds(1350);
                if(sourceReady!=host.Ready || (Slot!=null && Slot.InGame && owner!=host.live)){Resume(true);return;}
                if(!Game){Buttons();return;}
                try{
                    var at=owner.PlayerSpot();
                    if(at==null || at.Map!=map.Here){Reload();return;}
                    if(actor==null || actor.Distance(at)>.3){actor=at;PlaceActor();}
                    if(mode<=2){
                        IslandRoom current;
                        var grid=book.Index.Rooms.TryGetValue(at.Map,out current)?current.Zone.Grid:null;
                        if(owner.FieldChanged(snapshot,mode,grid)){Reload();return;}
                    }
                    Buttons();
                }catch(IOException){go.IsEnabled=false;}
            }
            void ShowError(Exception e){
                status.Text=e.Message;go.IsEnabled=false;host.Say(e.Message,true);
            }
            void Reload(){
                if(book==null)return;
                owner=null;map=null;snapshot=null;actor=null;
                try{
                    var slot=Slot;
                    if(slot!=null && slot.InGame && host.Ready){
                        owner=host.live;
                        map=owner.ReadIsland(book.Index,out snapshot,true);actor=owner.PlayerSpot();
                    }else if(slot!=null && slot.PathName!=null){
                        snapshot=new IslandSave(slot.PathName);
                        map=new IslandSurvey(book.Index,snapshot,SaveChoice.Scene(snapshot),slot.Label,false);
                    }
                    if(snapshot!=null)for(int i=0;i<28;i++)fishHeld[i]=BitConverter.ToUInt16(snapshot.Raw,0x40138+2*FishPlans.Id(i));
                    seen.IsEnabled=map!=null;
                    if(map==null)seen.IsChecked=false;
                    if(!specified || first>0 && mode==0)DefaultMask();
                    if(mode==3)RefreshGroups();
                    RenderRows();
                    if(book.Issues.Length>0)host.Say(book.Issues,true);
                }catch(Exception ex){Select(null);ShowError(ex);}
            }
        }
    }
}
