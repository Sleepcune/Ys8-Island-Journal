using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Ys8Gear {
    internal sealed partial class Workshop {
        IslandDesk desk;
        // Only the UI thread requests the immutable index. Loading map progress
        // and the world image together must not rebuild all scene headers twice.
        Task<MapIndex> surveyIndex;
        Task<MapIndex> LoadSurveyIndex(){
            if(surveyIndex==null || surveyIndex.IsFaulted){
                string path=catalog.Root;
                surveyIndex=Task.Run(()=>{var m=new MapIndex(path);m.BuildAtlas();return m;});
            }
            return surveyIndex;
        }
        FrameworkElement localView;
        FrameworkElement NavigationPage(){
            var pages=new Grid();
            localView=TravelPage();
            pages.Children.Add(localView);
            desk=new IslandDesk(this);
            pages.Children.Add(desk);
            ShowIsland(pending==null && chainMode.IsChecked!=true && Directory.Exists(Path.Combine(catalog.Root,"visual","map")));
            return pages;
        }
        void ShowIsland(bool world){
            if(ObserveOnly){ViewOnly(world?5:16);return;}
            if(FileOnly){ShowFiles(world);return;}
            if(desk==null)return;
            desk.Visibility=world?Visibility.Visible:Visibility.Collapsed;
            localView.Visibility=world?Visibility.Collapsed:Visibility.Visible;
            if(world)desk.Resume();
            else if(tabIndex==5)RefreshTravel();
        }

        internal sealed class IslandDesk : Grid {
            internal sealed class Entry {
                internal IslandRoom Room;
                internal Spot Place;
                public string Title{get;set;}
                public string Tag{get;set;}
                public string Note{get;set;}
                public override string ToString(){return Title;}
            }
            readonly Workshop host;
            readonly string root;
            internal readonly IslandCanvas island=new IslandCanvas();
            internal readonly MapPanel ground=new MapPanel();
            internal readonly ComboBox sources=new ComboBox{MaxDropDownHeight=275},filter=Pick("按地区","已到访","未开宝箱","我的标记","剧情目标","有水晶","未揭示","全部场景","探索未满","已访未开");
            internal readonly ComboBox level=new ComboBox{DisplayMemberPath="Elevation",MinHeight=31},areas=new ComboBox{MaxDropDownHeight=275};
            internal readonly ListBox rooms=ListStyle(new ListBox()),sites=ListStyle(new ListBox());
            readonly TextBox search=new TextBox{MaxLength=50};
            readonly CheckBox labels=Check("地名"),shade=Check("揭示遮罩");
            internal readonly CheckBox missing=Check("未探索");
            readonly TextBlock heading=T("塞连岛",20),scale=T("100%",13),help=T("",13),readout=T("",13),selection=T("",18),
                detailTitle=T("",18),stats=T("",13),counts=T("",13),hint=T("",14),caption=T("",14),items=T("",14),summary=T("",13);
            internal readonly Button open,go,locate,showAll;
            readonly Grid header,top,details,overview,legend,keys;
            // One set of actions for the world and detail views. Bookmarks and
            // return history remain owned by Workshop, including F9 / F10.
            readonly Grid trips=new Grid();
            internal readonly CheckBox markKeys=Check("标记快捷键");
            readonly CheckBox directHome,directArea;
            readonly ComboBox markList=new ComboBox{DisplayMemberPath="BookmarkTitle",MaxDropDownHeight=250};
            internal readonly Button record,recall,undoTrip,cancel;
            internal readonly TextBlock directions=T("",13);
            readonly Grid shortcuts;
            readonly Border progress;
            internal readonly Button prevGap,nextGap;
            bool pickingMark,pinnedSource;
            SaveChoice previewSlot,requestedSlot;
            string wantedPage;
            internal void BrowseRegion(string page,SaveChoice file,IslandSave result){
                if(file==null)return;
                wantedPage=page;
                if(result==null)ShowOriginal(file);else Preview(result,"试算  ·  "+file.Label);
            }
            void OpenWantedRegion(){
                string page=wantedPage;wantedPage=null;
                if(page==null || survey==null || survey.Live)return;
                var zone=index.Zones.FirstOrDefault(z=>z.Page==page);
                InspectGaps(zone);
            }
            void InspectGaps(IslandZone zone){
                if(zone==null || zone.Rooms.Count==0 || survey==null)return;
                string page=zone.Page;
                // Prefer a calibrated floor that actually has missing survey cells.
                var available=MapSheet.All.Where(s=>s.Page==page && zone.Rooms.Any(r=>s.Includes(r.Area.Code))).ToArray();
                MapSheet sheet=available.OrderByDescending(s=>zone.Grid==null || survey.Score==null?0:
                    survey.Score.Missing(zone.Grid,s.Layer).Count()).FirstOrDefault();
                var room=zone.Rooms.Where(r=>sheet==null || sheet.Includes(r.Area.Code))
                    .OrderByDescending(r=>r.Area.Code==survey.Here)
                    .ThenByDescending(r=>available.Count(s=>s.Includes(r.Area.Code)))
                    .ThenByDescending(HasVisit).ThenByDescending(r=>r.Stones.Length).First();
                Choose(room,null,true);
                missing.IsChecked=ground.Highlight=true;
                Inspect(room,null,sheet);
            }
            internal void ShowOriginal(SaveChoice selected){
                if(selected==null || selected.PathName==null)return;
                pinnedSource=true;requestedSlot=selected;
                if(index!=null)LoadSources(true);
            }
            readonly DockPanel list,inspector;
            internal MapIndex index;
            internal IslandSurvey survey;
            internal IslandRoom chosen;
            internal bool detail,loading;
            bool binding,initializing,busy;
            int version,loadTicket;
            DateTime nextRead=DateTime.MinValue,changedAt=DateTime.MinValue;
            Spot requested;
            LiveGear session;
            string seenLocation="";
            const string Gesture="双击或滚轮放大进入地区";
            internal IslandDesk(Workshop host){
                this.host=host;root=host.catalog.Root;
                var map=new DockPanel();
                var view=new Grid();view.Children.Add(island);view.Children.Add(ground);
                heading.FontWeight=detailTitle.FontWeight=selection.FontWeight=FontWeights.SemiBold;
                foreach(var t in new[]{heading,scale,readout,selection,detailTitle,stats,counts,caption,items,summary,help})SingleLine(t);
                scale.HorizontalAlignment=HorizontalAlignment.Center;
                var back=B("‹  全岛",Back);back.Padding=new Thickness(4,0,4,0);
                var home=B(host.ObserveOnly?"收集导航":host.FileOnly?"进度副本":"当前场景",()=>host.ShowIsland(false));
                home.ToolTip=host.ObserveOnly?"查看钓区、素材、标记与探索路线":host.FileOnly?"返回进度副本":"切换到跟随角色的地图。可记录位置、返回标记和连续寻宝。";
                markKeys.FontSize=13;markKeys.Visibility=Visibility.Collapsed;
                if(!host.FileOnly && !host.ObserveOnly){
                    markKeys.SetBinding(CheckBox.IsCheckedProperty,new System.Windows.Data.Binding("IsChecked"){
                        Source=host.travelKeys,Mode=System.Windows.Data.BindingMode.TwoWay});
                    markKeys.SetBinding(ToolTipProperty,new System.Windows.Data.Binding("Content"){Source=host.travelKeys});
                }
                directHome=host.TravelSwitch();directArea=host.TravelSwitch();
                directHome.Visibility=directArea.Visibility=Visibility.Collapsed;
                header=Row("*,108,112,98",heading,directHome,markKeys,home);
                top=Row("78,*,108,98",back,detailTitle,directArea,B(host.ObserveOnly?"收集导航":host.FileOnly?"进度副本":"当前场景",()=>host.ShowIsland(false)));
                var heads=new Grid();heads.Children.Add(header);heads.Children.Add(top);
                MapDock(map,heads,Dock.Top,9);
                locate=B("定位",Locate);locate.ToolTip="回到角色或所选存档的场景";
                overview=Row("*,40,52,40,61,61",readout,B("−",()=>island.Step(.78)),scale,B("＋",()=>island.Step(1.28)),B("全景",()=>island.Frame()),locate);
                details=MapBar(ground,"落点",()=>{if(ground.Goal!=null)ground.FocusPlace(ground.Goal);else ground.Fit();});
                foreach(var b in overview.Children.OfType<Button>()){b.Height=32;b.Padding=new Thickness(4,0,4,0);}
                var bars=new Grid();bars.Children.Add(overview);bars.Children.Add(details);MapDock(map,bars,Dock.Top,9);
                record=host.Do("记录当前",()=>{RequireLive();host.RecordPosition(false);});
                recall=host.Do("返回标记",()=>{RequireLive();host.ReturnMark();},true);
                undoTrip=host.Do("上一步",()=>{RequireLive();host.GoBack();});
                cancel=host.Do("取消跨图",host.StopRoute);
                markList.ToolTip="选择已存位置，点「返回标记」出发。在当前场景页可改名、删除。";
                record.ToolTip="请先在平地站稳。用地名和时间保存当前位置，可在「当前场景」改名。";
                markList.SelectionChanged+=(s,e)=>{
                    var p=markList.SelectedItem as Spot;
                    if(pickingMark || p==null || host.pending!=null)return;
                    host.marks.SelectedItem=p;RefreshTrip();
                };
                shortcuts=Row("84,*,88,90",record,markList,recall,undoTrip);
                foreach(var b in new[]{record,recall,undoTrip,cancel}){b.FontSize=14;b.Height=33;b.Padding=new Thickness(4,0,4,0);}
                directions.LineHeight=19;directions.TextWrapping=TextWrapping.Wrap;
                directions.Foreground=Editor.ColorOf("#084F63");
                progress=new Border{Background=Editor.ColorOf("#D7F1EE"),CornerRadius=new CornerRadius(10),
                    Padding=new Thickness(11,6,9,6),Child=Row("*,85",directions,cancel)};
                trips.Children.Add(shortcuts);trips.Children.Add(progress);
                trips.Visibility=Visibility.Collapsed;
                MapDock(map,trips,Dock.Top,8);
                var foot=new Grid();
                labels.IsChecked=shade.IsChecked=true;
                labels.Click+=(s,e)=>{island.Labels=labels.IsChecked==true;island.InvalidateVisual();};
                shade.Click+=(s,e)=>{island.ShowProgress=shade.IsChecked==true;island.InvalidateVisual();};
                labels.FontSize=shade.FontSize=13;
                labels.ToolTip="隐藏普通地名后仍会显示当前位置、剧情和自定义标记。";
                shade.ToolTip="浅色覆盖尚未发现的区域。探索数据不会授予水晶移动权限。";
                legend=Row("*,60,99",help,labels,shade);
                missing.FontSize=13;missing.IsEnabled=false;
                missing.Click+=(s,e)=>{
                    ground.Highlight=missing.IsChecked==true;
                    if(!ground.Highlight){ground.SurveyFocus=null;UpdateGapButtons();}
                    ground.InvalidateVisual();
                };
                keys=Row("*,63,63,63,123",caption,MapLabel("▣  宝箱","#88511D"),MapLabel("◆  水晶","#075B82"),MapLabel("◎  落点","#A74825"),missing);
                foot.Children.Add(legend);foot.Children.Add(keys);MapDock(map,foot,Dock.Bottom,6);
                map.Children.Add(view);
                var side=new DockPanel();
                var refresh=B("刷新",()=>LoadSources(true));refresh.ToolTip="重新读取当前存档、到访记录和宝箱";
                MapDock(side,Row("*,66",sources,refresh),Dock.Top,10);
                sources.ToolTip="仅用作地图参考。浏览离线存档时无法传送。";
                sources.SelectionChanged+=(s,e)=>{
                    if(binding)return;
                    var slot=sources.SelectedItem as SaveChoice;
                    pinnedSource=slot!=null && !slot.InGame;
                    ReadSource();
                };
                list=new DockPanel();inspector=new DockPanel();
                var query=Row("*,117",WithHint(search,"地名、编号、道具"),filter);
                search.TextChanged+=(s,e)=>FindRooms();
                filter.ToolTip="未开宝箱按奖励逐个列出。「已访未开」仅列到访过、当前条件已符合的未开箱。";
                filter.SelectionChanged+=(s,e)=>{if(!binding)FindRooms();};
                MapDock(list,query,Dock.Top,8);
                var explore=B(host.ObserveOnly?"探索路线":"探索进度",OpenExploration);
                explore.FontSize=13;explore.Height=29;explore.Padding=new Thickness(5,0,5,0);
                explore.ToolTip=host.ObserveOnly?"查看探索计划":"打开所选存档的进度副本页。不会创建或改动正式槽位。";
                MapDock(list,Row("*,86",summary,explore),Dock.Top,6);
                foreach(var box in new[]{rooms,sites}){
                    box.ItemContainerStyle=(Style)host.Resources["GoodsRow"];
                    box.ItemTemplate=(DataTemplate)host.Resources["AtlasEntry"];
                    VirtualizingStackPanel.SetVirtualizationMode(box,VirtualizationMode.Recycling);
                }
                rooms.SelectionChanged+=(s,e)=>{var item=rooms.SelectedItem as Entry;if(!binding && item!=null)Choose(item.Room,item.Place,true);};
                rooms.MouseDoubleClick+=(s,e)=>{if(rooms.SelectedItem!=null)Enter();};
                rooms.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Enter){e.Handled=true;Enter();}};
                search.PreviewKeyDown+=(s,e)=>{
                    if(e.Key==Key.Enter && rooms.Items.Count!=0){rooms.SelectedIndex=0;Enter();e.Handled=true;}
                    else if(e.Key==Key.Escape){search.Clear();e.Handled=true;}
                };
                open=B("查看区域地图",Enter,true);
                var preview=Stack(Divider(),selection,stats,open);
                foreach(FrameworkElement f in preview.Children)f.Margin=new Thickness(0,0,0,f==open?0:7);
                MapDock(list,preview,Dock.Bottom,9);list.Children.Add(rooms);
                showAll=B("换场景",Back);
                MapDock(inspector,Row("*,80",areas,showAll),Dock.Top,8);
                MapDock(inspector,counts,Dock.Top,9);
                prevGap=B("上一格",()=>FocusGap(-1));nextGap=B("找漏格",()=>FocusGap(1));
                foreach(var b in new[]{prevGap,nextGap}){
                    b.FontSize=13;b.Height=29;b.Padding=new Thickness(3,0,3,0);b.IsEnabled=false;
                    b.ToolTip="只移动视图。橙色计分格可能覆盖悬崖或水面，传送前仍要自己选择地面。";
                }
                MapDock(inspector,Row("*,64,71",items,prevGap,nextGap),Dock.Top,6);
                areas.SelectionChanged+=(s,e)=>{var v=areas.SelectedItem as Entry;if(!binding && v!=null)Inspect(v.Room,null);};
                sites.SelectionChanged+=(s,e)=>{var item=sites.SelectedItem as Entry;if(!binding && item!=null)SelectPin(item.Place);};
                sites.MouseDoubleClick+=(s,e)=>{if(ground.Goal!=null)ground.FocusPlace(ground.Goal);};
                go=B("选择落点",Travel,true);go.IsEnabled=false;
                hint.TextWrapping=TextWrapping.Wrap;hint.LineHeight=21;hint.MinHeight=42;
                level.SelectionChanged+=(s,e)=>{if(!binding){ground.Goal=level.SelectedItem as Spot;UpdateTarget();ground.InvalidateVisual();}};
                var controls=Stack(Divider(),hint,Row("*,135",level,go));
                foreach(FrameworkElement t in controls.Children)t.Margin=new Thickness(0,0,0,7);
                MapDock(inspector,controls,Dock.Bottom,10);inspector.Children.Add(sites);
                var screens=new Grid();screens.Children.Add(list);screens.Children.Add(inspector);side.Children.Add(screens);
                Children.Add(Row("*,340",Section(map),Section(side)));
                island.ScaleChanged=()=>{
                    string percent=island.Zoom.ToString("0%");
                    if(scale.Text!=percent)scale.Text=percent;
                };
                island.Status=s=>help.Text=s.Length==0?Gesture:s;
                island.Select=(r,enter)=>{Choose(r,null,false);if(enter)Enter();};
                ground.StartWide=true;
                ground.PaperReady=()=>{if(detail && !loading && chosen!=null)DrawPins();};
                ground.ChangedSheet=()=>{
                    version++;ClearGap();missing.IsEnabled=false;
                    Clear("底图已切换，请重新选择落点。");
                };
                ground.ZoomOut=()=>{if((DateTime.UtcNow-changedAt).TotalMilliseconds>420)Back();};
                ground.Pick=SelectGround;
                ground.StoryPick=ground.BoxPick=ground.MarkPick=ground.CrystalPick=SelectPin;
                ground.Hover=s=>caption.Text=s.Length>0?s:"滚轮缩小返回全岛  ·  右键拖动";
                foreach(var t in new[]{readout,summary,help,stats,counts,items,caption})t.Foreground=Editor.ColorOf("#416979");
                SetDetail(false);RefreshBookmarks();
                heading.Text="塞连岛";readout.Text="正在读取地图…";selection.Text="在岛上选择目的地";open.IsEnabled=false;
            }
            void RequireLive(){
                if(!IsCurrent || host.pending!=null || host.Here().Map!=survey.Here)
                    throw new IOException("请等当前游戏定位完成后再试。");
            }
            bool IsCurrent{
                get{
                    var slot=sources.SelectedItem as SaveChoice;
                    return slot!=null && slot.InGame && survey!=null && survey.Live && host.Ready &&
                        session==host.live && !host.FileOnly && !host.ObserveOnly && !awaitingPosition;
                }
            }
            internal void RefreshBookmarks(){
                if(host.FileOnly)return;
                pickingMark=true;
                try{
                    island.Marks=host.bookmarks.ToArray();
                    markList.ItemsSource=island.Marks.Reverse().ToArray();
                    markList.SelectedItem=host.selectedMark;
                }finally{pickingMark=false;}
                if(index!=null && !binding){
                    if(detail && !loading && chosen!=null)BuildPins();
                    else if(!detail)FindRooms();
                    island.InvalidateVisual();
                }
                RefreshTrip();
            }
            internal void RefreshTrip(){
                if(host.FileOnly)return;
                bool moving=host.pending!=null,show=IsCurrent && !moving;
                markKeys.Visibility=show?Visibility.Visible:Visibility.Collapsed;
                directHome.Visibility=directArea.Visibility=markKeys.Visibility;
                cancel.IsEnabled=!host.Confirming;
                trips.Visibility=show || moving?Visibility.Visible:Visibility.Collapsed;
                progress.Visibility=moving?Visibility.Visible:Visibility.Collapsed;
                shortcuts.Visibility=show?Visibility.Visible:Visibility.Collapsed;
                directions.Text=host.routeText.Text;
                if(show){
                    var p=host.selectedMark;
                    if(markList.SelectedItem!=p){
                        pickingMark=true;try{markList.SelectedItem=p;}finally{pickingMark=false;}
                    }
                    string blocked=p==null?"先记录一个位置。":survey.Why(p.Map);
                    IslandRoom destination;
                    if(p!=null && p.Map!=survey.Here && blocked=="" &&
                       (index==null || !index.Rooms.TryGetValue(p.Map,out destination) || !destination.Area.Regular))
                        blocked="这个场景只允许在同图返回。";
                    markList.IsEnabled=p!=null;recall.IsEnabled=blocked=="";
                    recall.Content=p==null?"尚无标记":blocked==""?"返回标记":survey.Locked?"剧情限制":
                        !survey.Visited.Contains(p.Map)?"未到访":"仅同图";
                    recall.ToolTip=blocked!=""?blocked:p.Map==survey.Here?"回到 "+p.Title:"前往 "+host.Destination(p)+"。"+host.CrossTip;
                    ToolTipService.SetShowOnDisabled(recall,true);
                    int n=host.history.Count;
                    undoTrip.Content=n==0?"上一步":"上一步 "+n;
                    string why=n==0?"本次游戏内可返回最近 8 次传送。":survey.Why(host.history.Last().Map);
                    undoTrip.IsEnabled=why=="";
                    undoTrip.ToolTip=why!=""?why:"返回"+host.Destination(host.history.Last());
                    ToolTipService.SetShowOnDisabled(undoTrip,true);
                }
                if(detail && ground.Goal!=null)UpdateTarget();
            }
            void SetDetail(bool active){
                detail=active;changedAt=DateTime.UtcNow;
                foreach(var e in new UIElement[]{ground,top,details,inspector,keys})e.Visibility=active?Visibility.Visible:Visibility.Collapsed;
                foreach(var e in new UIElement[]{island,overview,list,header,legend})e.Visibility=active?Visibility.Collapsed:Visibility.Visible;
                help.Text=Gesture;caption.Text="滚轮缩小返回全岛  ·  右键拖动";
            }
            bool awaitingPosition;
            internal void Resume(){
                RefreshTrip();
                if(index==null || island.Image==null && !imageUnavailable)Initialize();
                else{
                    island.Marks=host.bookmarks.ToArray();
                    if(session!=null && session==host.live && !host.Ready && survey!=null && survey.Live)SuspendPosition();
                    else if(host.Ready!=(session!=null) || session!=null && session!=host.live)LoadSources(true);
                    else if(survey!=null && survey.Live)Observe(true);
                    else if(!detail)FindRooms();
                    island.InvalidateVisual();
                }
            }
            bool imageUnavailable;
            async void Initialize(){
                if(initializing)return;
                initializing=true;
                int ticket=loadTicket;
                try{
                    var data=host.LoadSurveyIndex();
                    var image=WorldImage();
                    var map=await data;
                    if(loadTicket!=ticket)return;
                    index=map;island.Zones=index.Zones;island.Marks=host.bookmarks.ToArray();
                    LoadSources(true);
                    var next=afterIndex;afterIndex=null;if(next!=null)next();
                    var page=await image;
                    if(loadTicket!=ticket)return;
                    island.Image=page;imageUnavailable=page==null;
                    if(page==null)help.Text="底图不可用，仍可搜索或选择分区。";
                }catch(Exception ex){
                    if(loadTicket==ticket){readout.Text="无法读取本机地图";help.Text=ex.Message;host.Say("全岛图读取失败，可以切换到当前场景。",true);}
                }finally{if(loadTicket==ticket)initializing=false;}
            }
            async Task<System.Windows.Media.Imaging.BitmapSource> WorldImage(){
                await MapPanel.Decoder.WaitAsync();
                try{return await Task.Run(()=>MapSheet.Overview(root));}
                catch(Exception){return null;}
                finally{MapPanel.Decoder.Release();}
            }
            internal void Release(){
                loadTicket++;version++;initializing=loading=false;
                ground.UnloadGround();ground.Goal=null;
                island.Image=null;imageUnavailable=false;
                SetDetail(false);
            }
            internal void Observe(bool force=false){
                if(index==null || Visibility!=Visibility.Visible || binding || busy)return;
                // A level load briefly clears the player pointer. Keep following
                // this session instead of silently selecting the newest save.
                if(session!=null && session==host.live && !host.Ready && survey!=null && survey.Live){
                    SuspendPosition();return;
                }
                if(host.Ready!=(session!=null) || session!=null && session!=host.live){LoadSources(true);return;}
                if(!host.Ready || sources.SelectedItem==null || !((SaveChoice)sources.SelectedItem).InGame)return;
                var now=DateTime.UtcNow;
                if(!force && now<nextRead)return;
                nextRead=now.AddSeconds(2);
                var pos=host.live.PlayerSpot();
                if(pos==null){SuspendPosition();return;}
                if(awaitingPosition)force=true;
                if(!force && survey!=null && pos.Map==seenLocation && now<refreshAt)return;
                try{
                    var data=host.live.ReadIsland(index);
                    if(data.Here!=pos.Map){SuspendPosition();return;}
                    awaitingPosition=false;
                    if(survey==null || !survey.Live || data.Here!=seenLocation){Back();ApplySurvey(data,true);}
                    else if(force || data.Walked!=survey.Walked || data.Locked!=survey.Locked || !data.Visited.SetEquals(survey.Visited) ||
                        !data.Open.SetEquals(survey.Open) || !data.Hidden.SetEquals(survey.Hidden) || !data.Revealed.SetEquals(survey.Revealed) ||
                        !data.Goals.Select(x=>x.Code).SequenceEqual(survey.Goals.Select(x=>x.Code))){
                        ApplySurvey(data,false);
                        if(detail && !loading){
                            BuildPins();
                            if(ground.Goal!=null && (ground.Goal.Story!=null || data.Open.Contains(ground.Goal.Id)))Clear("目标状态已变化，请重新选点。");
                            UpdateTarget();
                        }
                    }
                    if(detail && chosen!=null && chosen.Area.Code==pos.Map){ground.Player=pos;ground.InvalidateVisual();}
                    if(detail && ground.Goal!=null && !go.IsEnabled && refreshAt==DateTime.MinValue)UpdateTarget();
                    refreshAt=now.AddSeconds(6);
                }catch(Exception e){SuspendPosition();hint.Text=e.Message;}
            }
            void SuspendPosition(){
                if(awaitingPosition)return;
                awaitingPosition=true;go.IsEnabled=false;refreshAt=nextRead=DateTime.MinValue;
                readout.Text="正在定位角色…";RefreshTrip();
            }
            DateTime refreshAt=DateTime.MinValue;
            void LoadSources(bool keep){
                if(index==null)return;
                var old=requestedSlot??(keep?sources.SelectedItem as SaveChoice:null);
                requestedSlot=null;
                binding=true;
                try{
                    session=host.Ready?host.live:null;
                    var entries=new List<SaveChoice>();
                    if(session!=null)entries.Add(new SaveChoice{Label="当前游戏  ·  实时",InGame=true});
                    if(previewSlot!=null)entries.Add(previewSlot);
                    entries.AddRange(SaveChoice.List(root));
                    if(entries.Count==0)entries.Add(new SaveChoice{Label="仅浏览地图"});
                    sources.ItemsSource=entries;
                    // Never replace a chosen offline source with the running game.
                    SaveChoice source=null;
                    if(pinnedSource && old!=null && !old.InGame){
                        source=old.Snapshot!=null?previewSlot:entries.FirstOrDefault(s=>!s.InGame && s.Snapshot==null && s.PathName==old.PathName);
                        if(source==null){
                            source=new SaveChoice{Label=old.PathName==null?"仅浏览地图":"原档不可用 · 仅浏览",PathName=old.PathName};
                            entries.Add(source);sources.Items.Refresh();
                        }
                    }
                    sources.SelectedItem=source??entries[0];
                }catch(Exception e){host.Say(e.Message,true);sources.ItemsSource=null;}
                finally{binding=false;}
                ReadSource();
            }
            internal void Preview(IslandSave sample,string title){
                pinnedSource=true;requestedSlot=previewSlot=new SaveChoice{Label=title,Snapshot=sample};
                if(index!=null)LoadSources(false);
            }
            void ReadSource(){
                if(index==null)return;
                if(detail)Back();
                var slot=sources.SelectedItem as SaveChoice;
                var next=(IslandSurvey)null;
                try{
                    if(slot!=null && !slot.InGame && (slot.PathName!=null || slot.Snapshot!=null)){
                        var s=slot.Snapshot??new IslandSave(slot.PathName);
                        next=new IslandSurvey(index,s,SaveChoice.Scene(s),slot.Label,false);
                    }else if(slot!=null && slot.InGame && session!=null && host.Ready)next=session.ReadIsland(index);
                }catch(Exception ex){host.Say("地图进度暂不可用。"+ex.Message,true);}
                nextRead=DateTime.UtcNow.AddSeconds(2);refreshAt=DateTime.UtcNow.AddSeconds(6);
                ApplySurvey(next,true);
                OpenWantedRegion();
            }
            void ApplySurvey(IslandSurvey data,bool reset){
                awaitingPosition=false;survey=island.Survey=data;
                seenLocation=data==null?"":data.Here;
                island.Player=null;
                if(data!=null)index.Rooms.TryGetValue(data.Here,out island.Player);
                locate.IsEnabled=island.Player!=null;
                var source=sources.SelectedItem as SaveChoice;
                bool simulated=source!=null && source.Snapshot!=null;
                readout.Text=data==null?"只读浏览":(data.Live?"实时":simulated?"试算":"预览")+"   ·   "+
                    (data.Score==null?"揭示 "+data.Revealed.Count+"/308":"探索 "+SurveyGrid.Percent(data.Score.Total))+"    宝箱 "+data.MainCount+"/271";
                readout.ToolTip=data==null?"未读取档案。":(data.Score!=null?"计分格 "+data.Score.Total+" / "+SurveyGrid.Total+"，":"")+"揭示标记 "+data.Revealed.Count+"/308。到访记录单独判定。";
                island.Marks=host.bookmarks.ToArray();
                if(reset){
                    binding=true;search.Clear();filter.SelectedIndex=0;binding=false;
                    var first=island.Player??index.Rooms.Values.FirstOrDefault(r=>r.Area.Code=="mp1201")??index.Rooms.Values.FirstOrDefault();
                    Choose(first,null,false);
                }
                // Refresh the list only when it owns selection. Re-filtering a
                // newly opened chest must never change the room below a live mesh.
                if(!detail)FindRooms();
                island.InvalidateVisual();RefreshTrip();
            }
            bool HasVisit(IslandRoom r){return survey!=null && (survey.Here==r.Area.Code || survey.Visited.Contains(r.Area.Code));}
            bool Hidden(Spot p){return p.Requirement!=0 && (survey==null || survey.Hidden.Contains(p.Id));}
            bool IsOpen(Spot p){return survey!=null && survey.Open.Contains(p.Id);}
            Spot[] Keys(IslandRoom r){return island.Marks.Where(p=>p.Map==r.Area.Code).Reverse().ToArray();}
            Spot[] Pins(IslandRoom r){
                return survey==null?new Spot[0]:survey.Goals.Where(g=>g.Area.Code==r.Area.Code).Select(g=>g.Pin).ToArray();
            }
            string Visit(IslandRoom r){
                if(survey==null)return "地图";
                if(survey.Here==r.Area.Code)return survey.Live?"所在位置":"存档位置";
                if(survey.Visited.Contains(r.Area.Code))return "已到访";
                return survey.Known(r)?"已揭示":"未揭示";
            }
            string BoxText(IslandRoom r){
                if(r.Boxes.Length==0)return "";
                return survey==null?r.Boxes.Length+" 个宝箱":"宝箱 "+r.Boxes.Count(IsOpen)+"/"+r.Boxes.Length;
            }
            void OpenExploration(){
                if(host.ObserveOnly){host.OpenFields(2,0,sources.SelectedItem as SaveChoice);return;}
                var source=sources.SelectedItem as SaveChoice;
                ProgressDesk edit=host.offlineDraft;
                if(host.FileOnly)host.ShowFiles(false);
                else{
                    host.SelectPage(8);
                    if(host.journey==null)return;
                    host.journey.ShowCopies();edit=host.journey.copies;
                }
                if(!edit.Pending && source!=null && source.PathName!=null){
                    var item=edit.sourceBox.Items.Cast<SaveChoice>().FirstOrDefault(x=>x.PathName==source.PathName);
                    if(item!=null)edit.sourceBox.SelectedItem=item;
                }
                edit.Tab(2);
                if(edit.Pending)host.Say("已保留副本草稿。");
                else if(survey!=null && survey.Live)host.Say("进度副本只使用已保存的档案，请选择对应的存档。");
            }
            bool ByArea{get{return filter.SelectedIndex==8 || filter.SelectedIndex==0 && search.Text.Trim().Length==0;}}
            string Rate(IslandZone z){
                return survey==null || survey.Score==null?"":survey.Score.Rate(z.Grid);
            }
            Entry RegionEntry(IslandZone zone){
                var rep=chosen!=null && chosen.Zone==zone?chosen:zone.Rooms.OrderByDescending(x=>x==island.Player)
                    .ThenByDescending(HasVisit).ThenByDescending(x=>x.Stones.Length).ThenByDescending(r=>survey!=null && survey.Known(r)).First();
                int count=zone.Rooms.Sum(r=>r.Boxes.Length);
                int known=survey==null?0:zone.Rooms.Count(survey.Known);
                string boxes=count==0?"":"    ·    宝箱 "+(survey==null?"":zone.Rooms.Sum(x=>x.Boxes.Count(IsOpen))+"/")+count;
                string rate=Rate(zone);
                string progress=survey==null?zone.Rooms.Count+" 个场景":rate!=""?"探索 "+rate:"已知 "+known+"/"+zone.Rooms.Count;
                string tag=zone.Rooms.Contains(island.Player)?(survey.Live?"当前":"存档"):
                    zone.Rooms.Any(x=>Keys(x).Length>0)?"标记":zone.Rooms.Any(x=>Pins(x).Length>0)?"剧情":
                    zone.Shape==null?"侧图":survey==null?"":rate=="100.0%"?"已探索":known==0?"未揭示":rate!=""?"":known==zone.Rooms.Count?"已知":"探索中";
                return new Entry{Room=rep,Title=zone.Name,Tag=tag,Note=progress+boxes};
            }
            void AddChests(List<Entry> rows,IslandRoom r,string query,bool unclaimed,bool visitedOnly){
                if(visitedOnly && !HasVisit(r) || unclaimed && survey==null)return;
                bool location=r.Named(query);
                foreach(var p in r.Boxes){
                    bool gated=Hidden(p);
                    if(unclaimed && IsOpen(p) || visitedOnly && gated || !location && !IslandRoom.RewardMatches(p,query))continue;
                    rows.Add(new Entry{Room=r,Place=p,Title=p.RewardLabel,Tag=IsOpen(p)?"已开":gated?"有条件":Visit(r),
                        Note=r.Name+"   ·   #"+p.Id});
                }
            }
            void FindRooms(){
                if(binding || index==null)return;
                string q=search.Text.Trim();int f=filter.SelectedIndex;
                var rows=new List<Entry>();
                if(ByArea)rows.AddRange(index.Zones.Where(z=>f!=8 || survey!=null && survey.Score!=null && z.Grid!=null &&
                    survey.Score.Hits[z.Page]<z.Grid.Count && z.Rooms.Any(r=>r.Matches(q))).Select(RegionEntry));
                else foreach(var r in index.Rooms.Values){
                    if(f==2 || f==9){AddChests(rows,r,q,true,f==9);continue;}
                    if(f==1 && !HasVisit(r) || f==5 && r.Stones.Length==0 || f==6 && (survey==null || survey.Known(r)))continue;
                    Spot[] keys=Keys(r),pins=Pins(r);
                    bool marked=q.Length>0 && keys.Any(x=>x.Title.IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0);
                    if(!marked && !r.Named(q)){
                        if(f!=3 && f!=4)AddChests(rows,r,q,false,false);
                        continue;
                    }
                    if(f==3 || f==4 || q.Length!=0 && marked){
                        foreach(var mark in (f==4?pins:keys)){
                            if(q.Length>0 && !r.Matches(q) && mark.Title.IndexOf(q,StringComparison.OrdinalIgnoreCase)<0)continue;
                            rows.Add(new Entry{Room=r,Place=mark,Title=f==4?mark.Story.Label:mark.Title,Tag=r.Area.Code.Substring(2),Note=r.Area.Title+"   ·   "+Visit(r)});
                        }
                        continue;
                    }
                    string name=r.Area.Title;
                    if(r.Stones.Length>0 && r.Stones[0].Title.StartsWith(name) && r.Stones[0].Title.Length>name.Length)name=r.Stones[0].Title;
                    var tags=new[]{Visit(r),BoxText(r),keys.Length>0?"标记":"",pins.Length>0?"剧情":""};
                    rows.Add(new Entry{Room=r,Title=name,Tag=r.Area.Code.Substring(2),
                        Note=string.Join("   ·   ",tags.Where(t=>t.Length>0))});
                }
                var ordered=rows.OrderByDescending(x=>ByArea?x.Room.Zone.Rooms.Contains(island.Player):x.Room==island.Player)
                    .ThenByDescending(x=>ByArea?x.Room.Zone.Rooms.Any(HasVisit):HasVisit(x.Room)).ThenBy(x=>x.Room.Area.PageId)
                    .ThenBy(x=>x.Room.Area.Scene).ToArray();
                binding=true;
                rooms.ItemsSource=ordered;rooms.SelectedItem=ordered.FirstOrDefault(x=>x.Room==chosen && x.Place==requested);
                binding=false;
                summary.Text=ordered.Length==0?"没有匹配项":ordered.Length+(ByArea?" 区":" 项")+
                    (survey==null?"":survey.Score==null?"   ·   "+survey.Revealed.Count+" 个标记":"   ·   "+survey.Score.Total.ToString("N0")+" / 5,495 格");
                if(ordered.Length==0){selection.Text="未找到场景";stats.Text="可直接在左侧选点";open.IsEnabled=false;}
                else if(chosen==null || !ordered.Any(x=>x.Room==chosen && x.Place==requested)){
                    var best=ordered.FirstOrDefault(x=>x.Room==chosen)??ordered[0];
                    Choose(best.Room,best.Place,false);
                }
                else Describe();
            }
            internal void Choose(IslandRoom room,Spot place,bool focus){
                if(room==null)return;
                chosen=island.Selected=room;requested=place;
                var entry=rooms.Items.Cast<Entry>().FirstOrDefault(v=>ByArea?v.Room.Zone==room.Zone:v.Room==room && v.Place==place);
                if(ByArea && entry!=null)entry.Room=room;
                if(entry==null && !focus && (search.Text.Length>0 || filter.SelectedIndex>0)){
                    binding=true;search.Clear();filter.SelectedIndex=0;binding=false;
                    FindRooms();entry=rooms.Items.Cast<Entry>().FirstOrDefault(v=>v.Room==room);
                }
                binding=true;rooms.SelectedItem=entry;
                if(entry!=null)rooms.ScrollIntoView(entry);
                binding=false;
                if(focus && room.Anchor!=new Point())island.FocusRoom(room);
                island.InvalidateVisual();Describe();
            }
            void Describe(){
                if(chosen==null)return;
                selection.Text=chosen.Name;selection.ToolTip=chosen.Area.Code;
                var z=chosen.Zone;
                int boxes=z.Rooms.Sum(r=>r.Boxes.Length);
                stats.Text=survey==null?z.Rooms.Count+" 个场景   ·   "+Visit(chosen):"本区已知 "+z.Rooms.Count(survey.Known)+"/"+z.Rooms.Count+
                    (boxes>0?"   ·   宝箱 "+z.Rooms.Sum(r=>r.Boxes.Count(IsOpen))+"/"+boxes:"")+"   ·   "+Visit(chosen);
                if(Rate(z)!="")stats.Text=Rate(z)+"   ·   "+survey.Score.Hits[z.Page]+" / "+z.Grid.Count+" 格   ·   "+Visit(chosen);
                stats.ToolTip="本区已知 "+(survey==null?"—":z.Rooms.Count(survey.Known).ToString())+"/"+z.Rooms.Count+" 个场景。已揭示的区域仍需拥有到访记录才能跨图。";
                if(requested!=null && requested.Id>0){
                    selection.Text=requested.RewardLabel;selection.ToolTip=requested.Name+"  #"+requested.Id;
                    stats.Text=chosen.Name+"   ·   "+(IsOpen(requested)?"已开启":Hidden(requested)?requested.Gate:Visit(chosen));
                    stats.ToolTip=stats.Text;
                }
                open.IsEnabled=true;open.Content=filter.SelectedIndex==8?"查看未探索图层":requested==null?"查看区域地图":"定位到"+(requested.Story!=null?"剧情目标":requested.Id>0?"宝箱":"我的标记");
            }
            void Locate(){
                if(island.Player==null)return;
                Choose(island.Player,null,false);island.FocusRoom(island.Player);
            }
            internal void Enter(){
                if(chosen==null || !open.IsEnabled)return;
                if(filter.SelectedIndex==8 && requested==null){InspectGaps(chosen.Zone);return;}
                Inspect(chosen,requested);
            }
            internal void Back(){
                version++;loading=false;SetDetail(false);ClearGap();ground.UnloadGround();ground.Player=null;ground.Goal=null;
                ground.Marks=ground.Crystals=ground.StoryPins=new Spot[0];
                if(chosen!=null){island.Selected=chosen;island.InvalidateVisual();}
                FindRooms();
            }
            Action afterIndex;
            internal void FieldView(SaveChoice slot,Spot pin,Spot dest,FishingWater water,SurveyLeg region){
                if(index==null){afterIndex=()=>FieldView(slot,pin,dest,water,region);Initialize();return;}
                pinnedSource=slot!=null && !slot.InGame;requestedSlot=slot;
                if(pinnedSource && slot.PathName==null){
                    binding=true;
                    sources.ItemsSource=new[]{slot};sources.SelectedItem=slot;binding=false;
                    ReadSource();
                }else LoadSources(true);
                if(region!=null){InspectGaps(region.Zone);return;}
                IslandRoom room;
                if(pin==null || !index.Rooms.TryGetValue(pin.Map,out room)){host.Say("当前区域没有全岛图定位。");return;}
                Choose(room,null,true);
                Inspect(room,pin.Id>0?pin:dest,null,pin,water);
            }
            internal async void Inspect(IslandRoom room,Spot focus,MapSheet prefer=null,Spot fieldPin=null,FishingWater water=null){
                if(room==null)return;
                int ticket=++version;chosen=island.Selected=room;requested=focus;
                loading=true;SetDetail(true);detailTitle.Text=room.Name;detailTitle.ToolTip=room.Area.Code;
                ClearGap();missing.IsEnabled=false;
                ground.UnloadGround();ground.OfferSheets(root,null);ground.Player=null;
                ground.StoryPins=ground.Marks=ground.Crystals=new Spot[0];
                Clear("正在核对地形…");
                var options=room.Zone.Rooms.Select(r=>new Entry{Room=r,Title=r.Area.Code.Substring(2)+"   ·   "+Visit(r)+(r.Stones.Length>0?"  ·  水晶":"")}).ToArray();
                binding=true;areas.ItemsSource=options;areas.SelectedItem=options.First(x=>x.Room==room);
                sites.ItemsSource=null;binding=false;
                counts.Text="正在读取 "+room.Area.Title;items.Text="";
                try{
                    var mesh=await Task.Run(()=>host.surfaces.Get(room.Area.Code));
                    if(ticket!=version)return;
                    ground.Faces=mesh;
                    if(survey!=null && survey.Live && session==host.live && host.Ready && survey.Here==room.Area.Code){
                        var at=session.PlayerSpot();
                        if(at!=null && at.Map==room.Area.Code)ground.Player=at;
                    }
                    loading=false;BuildPins();
                    ground.Fit();ground.OfferSheets(root,room.Area,focus,prefer);
                    if(focus!=null)SelectPin(focus);
                    else if(fieldPin!=null)Clear("附近地形无法自动确认，请手动选点。");
                    else Clear(mesh.Count==0?"暂时无法核对此处的地形。":"点击地面选点，或选择下方的地点。");
                    if(fieldPin!=null)ground.FrameField(fieldPin,ground.Goal,water);
                }catch(Exception ex){
                    if(ticket==version){loading=false;Clear("地图读取失败。"+ex.Message);counts.Text="地形不可用";host.Say(ex.Message,true);}
                }
            }
            void UpdateGapButtons(){
                var cells=ground.Uncharted;
                bool active=cells!=null && cells.Length>0 && ground.ShowingPaper && detail && !loading;
                int idx=active && ground.SurveyFocus.HasValue?Array.IndexOf(cells,ground.SurveyFocus.Value):-1;
                if(idx<0)ground.SurveyFocus=null;
                prevGap.IsEnabled=active && cells.Length>1;
                nextGap.IsEnabled=active;
                nextGap.Content=idx<0?"找漏格":"下一格";
                missing.Content=idx<0?(active?"未探索 "+cells.Length:"未探索"):(idx+1)+" / "+cells.Length+" 格";
            }
            void ClearGap(){
                ground.SurveyFocus=null;ground.Uncharted=null;UpdateGapButtons();
            }
            internal void FocusGap(int direction){
                var cells=ground.Uncharted;
                if(!detail || loading || !ground.ShowingPaper || cells==null || cells.Length==0)return;
                int n=ground.SurveyFocus.HasValue?Array.IndexOf(cells,ground.SurveyFocus.Value):-1;
                if(n<0){
                    var at=ground.Player==null?ground.World(new Point(ground.ActualWidth/2,ground.ActualHeight/2)):
                        new Point(ground.Player.X,ground.Player.Y);
                    double nearest=double.MaxValue;
                    for(int i=0;i<cells.Length;i++){
                        double delta=(cells[i]+new Vector(12.5,12.5)-at).LengthSquared;
                        if(delta<nearest){nearest=delta;n=i;}
                    }
                }else n=(n+direction+cells.Length)%cells.Length;
                // A survey cell is not a safe destination. Invalidate outstanding
                // terrain work, then pan only. A separate click checks the road.
                version++;binding=true;sites.SelectedIndex=-1;binding=false;
                Clear("方框只标出未探索格。请在道路内选点。");
                detailTitle.Text=chosen.Name;
                missing.IsChecked=ground.Highlight=true;
                ground.SurveyFocus=cells[n];UpdateGapButtons();
                ground.FocusPosition(cells[n].X+12.5,cells[n].Y+12.5);
            }
            void RefreshOverlay(){
                var sheet=ground.Sheet;var region=chosen.Zone.Grid;
                if(!ground.ShowingPaper || survey==null || survey.Score==null || region==null || !region.Located ||
                   sheet.Page!=region.Page || sheet.Layer>=region.Layers){
                    ClearGap();missing.IsEnabled=false;
                    missing.ToolTip="选择有探索计分的区域底图和一份存档后可查看。";return;
                }
                var cells=survey.Score.Missing(region,sheet.Layer)
                    .OrderBy(c=>c.Row).ThenBy(c=>(c.Row%2==0?1:-1)*c.Column)
                    .Select(c=>new Point(region.Left+c.Column*25,region.Bottom+c.Row*25)).ToArray();
                ground.Uncharted=cells;UpdateGapButtons();
                missing.IsEnabled=cells.Length>0;
                missing.ToolTip="本层还差 "+cells.Length+" 格，全区还差 "+(region.Count-survey.Score.Hits[region.Page])+
                    " 格。橙色区域只标出计分范围，选点时请点击道路内部。";
            }
            void DrawPins(){
                RefreshOverlay();
                var all=chosen.Zone.Rooms;
                ground.Boxes=all.SelectMany(r=>r.Boxes).Where(b=>!IsOpen(b) && !Hidden(b) && (b.Map==chosen.Area.Code || ground.InLayer(b))).ToArray();
                ground.Marks=all.SelectMany(r=>Keys(r)).Where(p=>p.Map==chosen.Area.Code || ground.InLayer(p)).ToArray();
                ground.StoryPins=all.SelectMany(r=>Pins(r)).Where(p=>p.Map==chosen.Area.Code || ground.InLayer(p)).ToArray();
                ground.Crystals=all.SelectMany(r=>r.Stones).Where(p=>p.Map==chosen.Area.Code || ground.InLayer(p)).ToArray();
                ground.InvalidateVisual();
            }
            void BuildPins(){
                var r=chosen;
                DrawPins();
                var rows=new List<Entry>();
                foreach(var local in r.Zone.Rooms.OrderByDescending(z=>z==r))
                foreach(var p in Pins(local).Concat(Keys(local)).Concat(local.Stones).Concat(local.Boxes.Where(b=>!IsOpen(b)))){
                    string type=p.Story!=null?"剧情":p.Type=="传送点"?"水晶":p.Id>0?"宝箱":"标记";
                    string shortName=p.Id!=0?p.RewardLabel:p.Story!=null?p.Story.Label:p.Name;
                    string rowNote=Hidden(p)?p.Gate:local==r?"本场景":Visit(local);
                    rows.Add(new Entry{Room=local,Place=p,Title=shortName,Tag=type,
                        Note=local.Area.Code.Substring(2)+"   ·   "+rowNote+(Hidden(p)?"":string.Format("    X {0:0}    Y {1:0}",p.X,p.Y))});
                }
                binding=true;sites.ItemsSource=rows.ToArray();binding=false;
                string state=Visit(r);
                if(survey!=null && survey.Live && r.Area.Code!=survey.Here && survey.Locked)state="追击剧情封锁水晶";
                int boxes=r.Zone.Rooms.Sum(x=>x.Boxes.Length);
                string tally=boxes==0?"":("    宝箱 "+(survey==null?"":r.Zone.Rooms.Sum(x=>x.Boxes.Count(IsOpen))+"/")+boxes);
                counts.Text=state+"    "+(Rate(r.Zone)!=""?"探索 "+Rate(r.Zone):r.Zone.Rooms.Count+" 个场景")+tally;
                items.Text=rows.Count==0?"此处没有已收录地点，可直接选地面":"本区地点     "+rows.Count+" 项";
                ground.InvalidateVisual();
            }
            void SelectPin(Spot p){
                try{
                    if(p==null || loading || chosen==null)return;
                    version++;ground.SurveyFocus=null;UpdateGapButtons();
                    if(Hidden(p))throw new IOException(p.Gate+"。满足条件后刷新地图。");
                    if(p.Map!=chosen.Area.Code){
                        IslandRoom room;
                        if(index.Rooms.TryGetValue(p.Map,out room) && room.Zone==chosen.Zone)Inspect(room,p);
                        return;
                    }
                    if(IsOpen(p))throw new IOException("这个宝箱已打开。");
                    var next=Landing.ForPlace(p,ground.Faces);
                    if(p.Type=="标记")Landing.CheckGround(ground.Faces,next);
                    SetOptions(new[]{next});ground.Reveal(next);
                    binding=true;
                    var item=sites.Items.Cast<Entry>().FirstOrDefault(v=>v.Place==p);
                    sites.SelectedItem=item;
                    if(item!=null)sites.ScrollIntoView(item);
                    binding=false;
                }catch(Exception e){Clear(e.Message);}
            }
            async void SelectGround(double x,double y){
                if(loading || chosen==null || !detail)return;
                var dest=chosen;int id=++version;
                ground.SurveyFocus=null;UpdateGapButtons();
                try{
                    binding=true;sites.SelectedIndex=-1;binding=false;
                    Clear("正在核对落点…");
                    var map=ground.OtherRoom(x,y);
                    var sheet=ground.Sheet;var mesh=ground.Faces;
                    if(map!=null && map!=chosen.Area.Code){
                        if(!index.Rooms.TryGetValue(map,out dest) || !dest.Area.Regular || dest.Zone!=chosen.Zone)
                            throw new IOException("请先在场景列表中选择对应地图。");
                        mesh=await Task.Run(()=>host.surfaces.Get(map));
                        if(id!=version || sheet!=ground.Sheet)return;
                    }
                    double z=ground.Player!=null?ground.Player.Z:0;
                    var options=ground.Options(dest.Area.Code,mesh,x,y,z).Where(p=>Landing.Supported(mesh,p)).ToArray();
                    if(options.Length==0)throw new IOException("未找到稳定平台，请向内侧再点一次。");
                    if(dest!=chosen)detailTitle.Text=chosen.Name+"  →  "+dest.Area.Code.Substring(2);
                    else detailTitle.Text=chosen.Name;
                    SetOptions(options);
                }catch(Exception ex){if(id==version)Clear(ex.Message);}
            }
            void Clear(string text){
                binding=true;level.ItemsSource=null;binding=false;ground.Goal=null;
                hint.Text=text;level.IsEnabled=false;go.IsEnabled=false;go.Content="选择落点";ground.InvalidateVisual();
            }
            void SetOptions(Spot[] options){
                binding=true;level.ItemsSource=options;level.SelectedIndex=0;binding=false;
                level.IsEnabled=options.Length>1;ground.Goal=options[0];UpdateTarget();ground.InvalidateVisual();
            }
            internal void UpdateTarget(){
                var p=ground.Goal;
                if(p==null){go.IsEnabled=false;return;}
                string why=survey==null?"离线预览":survey.Why(p.Map);
                IslandRoom destination;
                if(survey!=null && survey.Live && survey.Here!=p.Map && (!index.Rooms.TryGetValue(p.Map,out destination) || !destination.Area.Regular))why="仅同图可用";
                if(survey!=null && survey.Live && !IsCurrent)why="等待角色定位";
                if(host.pending!=null)why="已有跨图目标";
                bool far=survey!=null && p.Map!=survey.Here;
                if(host.ObserveOnly)why="只读游览";
                go.IsEnabled=why.Length==0;
                go.Content=host.ObserveOnly?"只读":go.IsEnabled?(far && !host.DirectMode?"设为跨图目标":"传送到此"):why=="离线预览"?"仅预览":why.StartsWith("追击")?"剧情限制":why=="缺少到访记录"?"未到访":"暂停传送";
                string state=why.Length>0?why:far?(host.DirectMode?"自动跨图 · 无需手动选水晶":"跨图需蓝色水晶 · "+BindingKeys.Name(14)):"同图可传送";
                string pos=string.Format("{0}   ·   X {1:0.0}    Y {2:0.0}",p.Map,p.X,p.Y);
                hint.Text=pos+"\n"+state+(level.Items.Count>1?"  ·  请确认楼层":"");
                go.ToolTip=why.Length!=0?why:far?host.CrossTip:"移动到所选地面。";
                if(p.Story!=null)hint.Text=state+"\n靠近落点可能触发剧情，请先存档。";
            }
            internal void Travel(){
                if(host.ObserveOnly || !go.IsEnabled || loading || !detail || busy)return;
                busy=true;
                try{
                    var goal=ground.Goal;
                    if(survey==null || !survey.Live || sources.SelectedItem==null || !((SaveChoice)sources.SelectedItem).InGame || goal==null || !host.Ready || session!=host.live || host.Here().Map!=survey.Here)
                        throw new IOException("角色或场景已变化，请重新选择落点。");
                    if(survey.Why(goal.Map)!="")throw new IOException(survey.Why(goal.Map));
                    if(host.TravelTo(goal)){
                        if(host.pending==null){
                            ground.Player=host.live.PlayerSpot();Clear("已到达。可用「上一步」原路返回。");
                        }
                        RefreshTrip();
                    }
                }catch(Exception e){go.IsEnabled=false;hint.Text=e.Message;host.Say(e.Message,true);}
                finally{busy=false;}
            }
        }
    }
}
