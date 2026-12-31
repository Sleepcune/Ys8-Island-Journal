using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Ys8Gear {
    public sealed partial class LiveGear {
        internal Spot Jump(Spot to){
            RequireWrite();
            long owner=TravelRoot();
            var at=PlayerSpot();
            if(at==null || to==null || FieldLanding.Raw(to) || to.Map!=at.Map || !to.Valid)
                throw new IOException("仅能传送到当前地图内的点位。");
            if(at.Distance(to)<0.12 && Math.Abs(to.Z-at.Z)<.15)throw new IOException("已经在目标位置。");
            long entity=leader;
            var next=new[]{(float)to.X,(float)to.Y,(float)to.Z+.08f}.SelectMany(v=>BitConverter.GetBytes(v)).ToArray();
            var now=PlayerSpot();
            if(now==null || now.Map!=at.Map || now.Distance(at)>1 || Math.Abs(now.Z-at.Z)>1 || TravelRoot()!=owner || entity!=leader)
                throw new IOException("场景正在切换，请稍后再试。");
            IntPtr count;
            if(!StoreMemory(new IntPtr(entity+0x400),next,new IntPtr(12),out count) || count.ToInt64()!=12)
                throw new IOException("传送未完成。");
            return at;
        }
    }
    internal sealed partial class Workshop {
        readonly MapPanel terrain=new MapPanel();
        readonly ComboBox layers=new ComboBox(),marks=new ComboBox();
        readonly TextBlock mapHead=T("地图传送",19),target=T("在地图上选点",14),readout=T("",13),landingTitle=T("选择落点",18);
        readonly TextBox tagName=new TextBox{MaxLength=24};
        readonly List<Spot> bookmarks=new List<Spot>(),history=new List<Spot>();
        readonly CheckBox travelKeys=Check("F9 记录   ·   F10 返回标记");
        Grid mapTools;
        Button captureMarkButton,nextBox,goPoint,goBack,returnButton,previewButton,renameButton,deleteButton,guideCancel;
        Border routeBanner;
        readonly Button[] nearButtons=new Button[3];
        DateTime nextBoxes;
        string region="";
        Spot selectedMark;
        bool bindingMarks;
        string MarkFile{get{return Path.Combine(Preferences,"locations.txt");}}
        static void MapDock(DockPanel dock,FrameworkElement child,Dock edge,int gap){
            DockPanel.SetDock(child,edge);
            child.Margin=edge==Dock.Top?new Thickness(0,0,0,gap):new Thickness(0,gap,0,0);
            dock.Children.Add(child);
        }
        static Grid MapBar(MapPanel map,string name,Action focus){
            var minus=B("−",()=>map.Enlarge(.8));var plus=B("＋",()=>map.Enlarge(1.25));
            minus.ToolTip="缩小，或向下滚动";plus.ToolTip="放大，或向上滚动";
            var fit=B("本图",map.Fit);fit.ToolTip="回到当前场景全貌";
            var center=B(name,focus);center.ToolTip="以目标为中心并放大";
            var header=Row("*,36,56,36,60,60,60",map.SheetPicker,minus,map.ScaleText,plus,fit,map.Wide,center);
            foreach(FrameworkElement f in header.Children)if(f is Button){f.Height=32;((Button)f).Padding=new Thickness(4,0,4,0);}
            return header;
        }
        static void SingleLine(TextBlock label){
            label.TextWrapping=TextWrapping.NoWrap;label.TextTrimming=TextTrimming.CharacterEllipsis;
            label.VerticalAlignment=VerticalAlignment.Center;
        }
        static Border Section(FrameworkElement body){
            var card=Editor.Card(body);card.Padding=new Thickness(16,14,16,14);return card;
        }
        static TextBlock MapLabel(string text,string color){
            var label=T(text,13);label.Foreground=Editor.ColorOf(color);label.VerticalAlignment=VerticalAlignment.Center;
            return label;
        }
        FrameworkElement TravelPage(){
            var left=new DockPanel();
            SingleLine(mapHead);SingleLine(readout);SingleLine(landingTitle);
            mapHead.FontWeight=landingTitle.FontWeight=FontWeights.SemiBold;
            var heading=Row("74,*,186",B("‹  全岛",()=>ShowIsland(true)),mapHead,readout);readout.TextAlignment=TextAlignment.Right;
            readout.Foreground=Editor.ColorOf("#416A79");
            MapDock(left,heading,Dock.Top,10);
            mapTools=MapBar(terrain,"定位",terrain.Center);
            mapTools.Visibility=Visibility.Collapsed;
            MapDock(left,mapTools,Dock.Top,9);
            routeText.Foreground=Editor.ColorOf("#084F63");
            routeBanner=new Border{Background=Editor.ColorOf("#D7F1EE"),CornerRadius=new CornerRadius(10),
                Padding=new Thickness(11,7,9,7),Child=Row("*,86",routeText,Do("取消跨图",StopRoute)),Visibility=routeText.Visibility};
            MapDock(left,routeBanner,Dock.Top,8);
            mapRestriction.Foreground=Editor.ColorOf("#914519");mapRestriction.Visibility=Visibility.Collapsed;
            MapDock(left,mapRestriction,Dock.Top,8);
            const string tip="滚轮缩放  ·  右键拖动";
            var hint=T(tip,13);SingleLine(hint);hint.TextAlignment=TextAlignment.Right;
            var legend=Row("37,45,45,45,45,45,*",MapLabel("● 你","#125981"),MapLabel("▣ 宝箱","#86511C"),MapLabel("◆ 水晶","#165880"),MapLabel("● 标记","#09776E"),MapLabel("◎ 落点","#B13D24"),MapLabel("！剧情","#9E530E"),hint);
            var keys=Row("*,*,103",travelKeys,nativeKey,TravelSwitch());
            travelKeys.FontSize=nativeKey.FontSize=13;
            travelKeys.ToolTip="仅在游戏窗口处于前台时生效。返回最近记录或你选定的标记。";
            nativeKey.ToolTip="游戏区域地图里按此键选择地面或宝箱。指定跨图目标后该键临时生效。";
            MapDock(left,keys,Dock.Bottom,4);
            MapDock(left,legend,Dock.Bottom,7);
            var mapFrame=new Grid();
            mapFrame.Children.Add(terrain);
            emptyMap=Stack(T("等待读取游戏位置",19),T("进入游戏后，这里会显示当前地图。",14),
                B("浏览地点与地图",()=>SelectPage(4)));
            emptyMap.HorizontalAlignment=HorizontalAlignment.Center;emptyMap.VerticalAlignment=VerticalAlignment.Center;
            emptyMap.Visibility=Visibility.Visible;mapFrame.Children.Add(emptyMap);left.Children.Add(mapFrame);
            terrain.Pick=ChooseGround;terrain.BoxPick=ChooseBox;terrain.StoryPick=PickStory;
            terrain.CrystalPick=point=>{
                try{SelectTravel(Landing.ForPlace(point,terrain.Faces));Say(point.Title+" · 已选水晶附近的落点。");}
                catch(Exception ex){ClearGoal();Say(ex.Message,true);}
            };
            terrain.MarkPick=mark=>{marks.SelectedItem=mark;SelectTravel(mark);};
            terrain.Hover=text=>hint.Text=text.Length>0?text:tip;
            terrain.ChangedSheet=ClearGoal;
            layers.SelectionChanged+=(o,e)=>{
                terrain.Goal=layers.SelectedItem as Spot;TargetText();terrain.InvalidateVisual();
            };
            layers.DisplayMemberPath="Elevation";
            marks.DisplayMemberPath="BookmarkTitle";marks.MaxDropDownHeight=265;
            marks.SelectionChanged+=(o,e)=>{
                var p=marks.SelectedItem as Spot;
                if(bindingMarks || p==null)return;
                selectedMark=p;BookmarkActions();if(desk!=null)desk.RefreshTrip();
                if(p.Map==region && tabIndex==5){SelectTravel(p);terrain.Reveal(p);}
            };
            goPoint=Do("传送到此",()=>TravelTo(terrain.Goal),true);
            goBack=Do("回到上一步",GoBack);
            returnButton=Do("返回标记",ReturnMark,true);
            previewButton=Do("预览",PreviewMark);
            renameButton=Do("改名",RenamePlace);
            deleteButton=Do("删除",DeletePlace);
            renameButton.ToolTip="先输入新名称，再点改名。不会改变坐标。";
            captureMarkButton=Do("记录当前",CapturePlace);
            var markerActions=Row("*,58,58,58",returnButton,previewButton,renameButton,deleteButton);
            foreach(Button button in markerActions.Children){button.FontSize=14;button.Padding=new Thickness(3,0,3,0);}
            var markGroup=Stack(T("我的标记",18),marks,markerActions,Row("*,98",WithHint(tagName,"名称（可留空）"),captureMarkButton));
            foreach(FrameworkElement f in markGroup.Children)f.Margin=new Thickness(0,0,0,7);
            radar.LineHeight=20;radar.FontSize=16;radar.FontWeight=FontWeights.SemiBold;
            radar.Foreground=Editor.ColorOf("#126979");
            var nearList=new StackPanel();
            for(int i=0;i<nearButtons.Length;i++){
                var button=Editor.ActionButton("",false);
                button.Height=31;button.FontSize=13;button.Margin=new Thickness(0,0,0,5);
                button.Padding=new Thickness(4,0,4,0);
                button.Click+=(o,e)=>{var box=button.Tag as Spot;if(box!=null){ChooseBox(box);if(terrain.Goal!=null)terrain.Reveal(box);}};
                nearList.Children.Add(button);nearButtons[i]=button;
            }
            chainMode.Checked+=(o,e)=>BeginChain();chainMode.Unchecked+=(o,e)=>{waitingBox=0;passedBoxes.Clear();huntSession++;routedChest=null;DisplayRadar();};
            chainMode.ToolTip="本图优先，再去已到访的同区或其他场景。每次开箱后按下一箱，也可跳过。";
            nextBox=Do("下一箱",()=>HuntNext(false));
            skipBox=Do("跳过",SkipTreasure);
            var boxTools=Row("*,66,86",chainMode,skipBox,nextBox);
            var boxHeader=Row("*,62",radar,Do("刷新",UpdateBoxes));
            var landing=Row("*,142",landingTitle,layers);
            var backRow=Row("*,*",goPoint,goBack);
            var side=Stack(landing,target,backRow,Divider(),markGroup,Divider(),StoryTools(),Divider(),boxHeader,nearList,boxTools);
            foreach(FrameworkElement f in side.Children)f.Margin=new Thickness(0,0,0,f==markGroup || f==nearList?2:9);
            RefreshMarks();DisplayRadar();TargetText();ShowHistory();
            return Row("*,353",Section(left),Section(new ScrollViewer{Content=side,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}));
        }
        StackPanel emptyMap;
        static Border Divider(){return new Border{Height=1,Background=Editor.ColorOf("#D3E6EC")};}
        readonly List<string> unreadMarks=new List<string>();
        string[] lastRows;
        Spot Bookmark(Spot p,string name){
            return new Spot(0,name,p.Map,catalog.Maps.Get(p.Map).Title,p.X,p.Y,p.Z){Type="标记"};
        }
        void ReadBookmarks(){
            try{
                var rows=File.Exists(MarkFile)?File.ReadAllLines(MarkFile):new string[0];
                lastRows=rows;
                foreach(var row in rows){
                    var f=row.Split('\t');double x,y,z;
                    if(f.Length==5 && MapIndex.IsCode(f[0]) && !string.IsNullOrWhiteSpace(f[1]) && !f[1].Any(char.IsControl) &&
                       double.TryParse(f[2],NumberStyles.Float,CultureInfo.InvariantCulture,out x) &&
                       double.TryParse(f[3],NumberStyles.Float,CultureInfo.InvariantCulture,out y) &&
                       double.TryParse(f[4],NumberStyles.Float,CultureInfo.InvariantCulture,out z)){
                        var p=new Spot(0,f[1],f[0],"",x,y,z);
                        if(p.Valid){bookmarks.Add(Bookmark(p,p.Title));continue;}
                    }
                    unreadMarks.Add(row);
                }
                selectedMark=bookmarks.LastOrDefault();LoadNotes();
            }catch(IOException){lastRows=null;}catch(UnauthorizedAccessException){lastRows=null;}
        }
        void RequireMarkFile(){
            if(lastRows==null || !lastRows.SequenceEqual(File.Exists(MarkFile)?File.ReadAllLines(MarkFile):new string[0]))
                throw new IOException("标记文件不可读或已在别处更改。请重开修改器后再操作。");
            }
        void SaveMarks(List<Spot> next,Spot preferred,Spot changed=null){
            RequireMarkFile();
            var lines=next.Select(p=>string.Format(CultureInfo.InvariantCulture,"{0}\t{1}\t{2:R}\t{3:R}\t{4:R}",p.Map,p.Title,p.X,p.Y,p.Z))
                .Concat(unreadMarks).ToArray();
            var notes=changed==null?null:MovedNotes(changed,preferred);
            if(notes!=null)StoreText(NotesFile,notes);
            try{StoreText("locations.txt",lines);}
            catch{
                if(notes!=null && notes.SequenceEqual(ReadNotes()))StoreText(NotesFile,noteRows);
                throw;
            }
            if(notes!=null)noteRows=notes;
            lastRows=lines;
            bookmarks.Clear();bookmarks.AddRange(next);
            selectedMark=preferred??bookmarks.LastOrDefault();RefreshMarks();
            if(desk!=null)desk.RefreshBookmarks();
            if(places!=null)FindPlaces();
        }
        void RefreshMarks(){
            if(marks.DisplayMemberPath.Length==0)return;
            bindingMarks=true;
            try{
                terrain.Marks=bookmarks.Where(p=>p.Map==region).Reverse().ToArray();
                marks.ItemsSource=bookmarks.AsEnumerable().Reverse().ToArray();
                if(selectedMark==null)selectedMark=bookmarks.LastOrDefault();
                marks.SelectedItem=selectedMark;
            }finally{bindingMarks=false;}
            BookmarkActions();terrain.InvalidateVisual();
        }
        void BookmarkActions(){
            if(returnButton==null)return;
            captureMarkButton.IsEnabled=Ready && pending==null;
            bool any=selectedMark!=null;
            marks.IsEnabled=renameButton.IsEnabled=deleteButton.IsEnabled=previewButton.IsEnabled=any;
            bool far=any && region.Length!=0 && selectedMark.Map!=region;
            returnButton.IsEnabled=any && Ready && pending==null && !(far && pursuit);
            returnButton.Content=far?(pursuit?"剧情限制":"跨图返回"):"返回标记";
            marks.ToolTip=any?selectedMark.BookmarkTitle+"  ·  "+selectedMark.Map:"先点「记录当前」保存位置。";
            returnButton.ToolTip=far && pursuit?"先完成漂流村的追击剧情，标记会保留。":far?CrossTip:"回到所选标记。";
        }
        Spot Here(){
            Need();var p=live.PlayerSpot();
            if(p==null || !p.Valid)throw new IOException("暂时无法定位主控角色。");
            return p;
        }
        string LabelFor(Spot p,Spot except,bool custom=true){
            string label=custom?tagName.Text.Trim():"";
            if(label.Length==0){
                if(except!=null)throw new IOException("请在下方输入新的标记名称。");
                label=catalog.Maps.Get(p.Map).Title+" · "+DateTime.Now.ToString("HH:mm:ss");
            }
            if(label.Any(char.IsControl))throw new IOException("请重新输入标记名。");
            if(bookmarks.Any(z=>z!=except && z.Map==p.Map && z.Title==label))throw new IOException("本场景已有同名标记。");
            return label;
        }
        void CapturePlace(){RecordPosition(desk==null || desk.Visibility!=Visibility.Visible);}
        void RecordPosition(bool custom){
            var p=Here();
            if(pending!=null)throw new IOException("跨图进行中，落地后再记录。");
            var mark=Bookmark(p,LabelFor(p,null,custom));
            var next=bookmarks.ToList();next.Add(mark);SaveMarks(next,mark);
            if(custom)tagName.Clear();
            Notice("已记录 "+mark.BookmarkTitle);
        }
        void RenamePlace(){
            var p=selectedMark;if(p==null)return;
            var mark=Bookmark(p,LabelFor(p,p));mark.CopyNote(p);
            var next=bookmarks.ToList();next[next.IndexOf(p)]=mark;
            SaveMarks(next,mark,p);tagName.Clear();
            if(terrain.Goal==p)SelectTravel(mark);
            Say("已改名为 "+mark.Title);
        }
        void DeletePlace(){
            var p=selectedMark;
            if(p!=null && Confirm("删除标记「"+p.Title+"」？")){
                SaveMarks(bookmarks.Where(m=>m!=p).ToList(),null,p);
                if(terrain.Goal==p)ClearGoal();
            }
        }
        void ReturnMark(){
            var p=selectedMark??bookmarks.LastOrDefault();
            if(p==null)throw new IOException("没有标记，请先记录位置。");
            TravelTo(p);
        }
        void PreviewMark(){
            if(selectedMark==null)return;
            if(selectedMark.Map==region && terrain.Player!=null){SelectTravel(selectedMark);terrain.Reveal(selectedMark);return;}
            Atlas(selectedMark).ShowDialog();
        }
        void ShowHistory(){
            if(goBack==null)return;
            goBack.IsEnabled=history.Count>0 && Ready && pending==null && !(pursuit && history.Last().Map!=region);
            goBack.Content=history.Count==0?"回到上一步":"上一步  ·  "+history.Count;
            goBack.ToolTip=history.Count==0?"本次游戏中，可原路退回最近 8 次传送。":
                "返回"+catalog.Maps.Get(history.Last().Map).Title+"  ·  "+(DirectMode?"自动跨图":"手动水晶");
        }
        void ClearTrip(){
            history.Clear();ShowHistory();if(desk!=null)desk.RefreshTrip();
        }
        void RememberTrip(Spot from,bool back){
            if(back){
                if(history.Count>0)history.RemoveAt(history.Count-1);
                // An explicit return abandons the box, but not the current hunt.
                waitingBox=0;RefreshSkip();
            }
            else if(from!=null){
                history.Add(from);
                if(history.Count>8)history.RemoveAt(0);
            }
            ShowHistory();if(desk!=null)desk.RefreshTrip();
        }
        void GoBack(){
            if(history.Count==0)throw new IOException("暂无返程记录。");
            TravelChecked(history.Last(),false,true);
        }
        void RefreshTravel(){
            if(desk!=null && desk.Visibility==Visibility.Visible){
                desk.Observe();
                if(chainMode.IsChecked!=true)return;
            }
            var p=Ready?live.PlayerSpot():null;
            if(p==null){
                if(region.Length==0)return;
                region="";terrain.Player=null;terrain.UnloadGround();
                terrain.OfferSheets(catalog.Root,null);
                mapHead.Text="地图传送";mapHead.ToolTip=null;readout.Text="";
                emptyMap.Visibility=Visibility.Visible;mapTools.Visibility=Visibility.Collapsed;
                ClearGoal();RefreshMarks();DisplayRadar();ShowHistory();RefreshStory(false);return;
            }
            var prev=terrain.Player;terrain.Player=p;
            bool entered=p.Map!=region;
            if(entered || meshEvicted){
                meshEvicted=false;region=p.Map;
                var area=catalog.Maps.Get(region);
                mapHead.Text=area.Title;mapHead.ToolTip=region;
                emptyMap.Visibility=Visibility.Collapsed;mapTools.Visibility=Visibility.Visible;
                if(entered)ClearGoal();
                terrain.UnloadGround();RefreshMarks();ShowHistory();
                try{terrain.Faces=surfaces.Get(region);}
                catch(IOException e){Say("地形不可用。"+e.Message,true);}
                terrain.Fit();terrain.OfferSheets(catalog.Root,area);
                nextBoxes=nextStory=DateTime.MinValue;
            }
            if(DateTime.UtcNow>=nextStory)RefreshStory(false);
            if(DateTime.UtcNow>=nextBoxes){
                nextBoxes=DateTime.UtcNow.AddSeconds(2);UpdateBoxes();
            }
            if(prev==null || entered || p.Distance(prev)>.03 || Math.Abs(p.Z-prev.Z)>.03){
                readout.Text=string.Format("X {0:0.0}   Y {1:0.0}   H {2:0.0}",p.X,p.Y,p.Z);
                DisplayRadar();TargetText();terrain.InvalidateVisual();
            }
        }
        void TargetText(){
            if(goPoint==null)return;
            var to=terrain.Goal;var at=terrain.Player;
            bool ready=to!=null && at!=null;
            bool remote=ready && to.Map!=at.Map;
            landingTitle.Text=!ready?"选择落点":remote?catalog.Maps.Get(to.Map).Title:to.Trail!=null?"路口附近":to.Story!=null?"剧情点附近":to.Id>0?"箱旁落点":to.Type=="标记"?"标记位置":"选中位置";
            landingTitle.ToolTip=ready?Destination(to):null;
            target.Text=!ready?"点地图、宝箱或标记，确认高度后传送。":
                remote?"跨图  ·  "+catalog.Maps.Get(to.Map).Title:
                (to.Id>0?Stock.ById[Spot.Rewards[to.Id][1]].Name+"  ·  ":"")+to.Delta(at);
            layers.Visibility=ready?Visibility.Visible:Visibility.Hidden;
            layers.IsEnabled=ready && layers.Items.Count>1;
            goPoint.IsEnabled=ready && pending==null && !(remote && pursuit);goPoint.Content=remote && !DirectMode?"设为跨图目标":"传送到此";
        }
        void ClearGoal(){
            terrain.Goal=null;layers.ItemsSource=null;TargetText();terrain.InvalidateVisual();
        }
        void ChooseGround(double x,double y){
            var p=terrain.Player;if(p==null)return;
            ClearGoal();
            try{
                string code=terrain.OtherRoom(x,y)??region;
                if(code!=region){
                    var area=catalog.Maps.Get(code);
                    if(!area.Regular || area.Page!=catalog.Maps.Get(region).Page)
                        throw new IOException("无法核对相邻场景，请在本图选择。");
                }
                var mesh=ChartFor(code);
                var options=terrain.Options(code,mesh,x,y,p.Z);
                layers.ItemsSource=options;layers.SelectedIndex=0;
                Say(code!=region?"已选相邻场景。"+CrossTip:options.Length>1?"这里有多层地面，可在右侧切换高度。":"落点已选。");
            }catch(Exception e){ClearGoal();Say(e.Message,true);}
        }
        void SelectTravel(Spot p){layers.ItemsSource=new[]{p};layers.SelectedIndex=0;}
        bool TravelTo(Spot p){return TravelChecked(p,false);}
        bool TravelChecked(Spot p,bool sameOnly,bool back=false){
            if(ObserveOnly || FileOnly)throw new IOException("浏览模式不允许传送。");
            if(p==null || FieldLanding.Raw(p))throw new IOException("请先选择可用地面。");
            if(pending!=null)throw new IOException("请先取消已有跨图目标。");
            var at=Here();
            if(sameOnly && at.Map!=p.Map)throw new IOException("场景变化，已取消本次传送。");
            if(p.Id==3759 && !Confirm("这个宝箱在可破坏的机关石柱上。请先确认石柱完整。继续传送？"))return false;
            live.RequireBox(p);
            if(p.Id>0 && live.ChestOpened(p))throw new IOException("这个宝箱已打开，请重新选点。");
            if(p.Story!=null && at.Map==p.Map)live.VerifyObjective(p);
            if(p.Type=="落点" || p.Story!=null)Landing.CheckGround(ChartFor(p.Map),p);
            if(Here().Map!=at.Map)throw new IOException("场景已变化，请重新选点。");
            if(at.Map!=p.Map){QueueRoute(p,back);return true;}
            var from=live.Jump(p);
            RememberTrip(from,back);
            if(tabIndex==5){
                if(desk!=null && desk.Visibility==Visibility.Visible)desk.Observe(true);
                else{RefreshTravel();SelectTravel(p);}
            }
            if(p.Trail!=null)Notice("已到路口附近。请自行过门，进入新场景后再查看剧情目标。");
            else if(p.Story!=null)Notice("已到剧情目标附近。请自行接近或对话。");
            else if(!sameOnly || p.Id==0)Notice(p.Id>0?"已到宝箱附近，请自行开箱。":back?"已返回上一步。":"已传送到"+(p.Title=="队长"?"上个位置":p.Title)+"。");
            return true;
        }
    }
}
