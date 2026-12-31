using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Ys8Gear {
    internal sealed partial class Workshop {
        // --offline enters here before the normal session, key bindings, Steam
        // cache, update check and live polling are initialized.
        Grid fileViews;
        ProgressDesk offlineDraft;
        bool FileOnly{get{return fileViews!=null;}}
        void BuildOffline(){
            Title="伊苏 VIII   ·   离线试算   R56";base.Icon=Scene.Emblem();
            Width=Math.Min(1016,SystemParameters.WorkArea.Width-24);
            Height=Math.Min(780,SystemParameters.WorkArea.Height-24);
            Background=new LinearGradientBrush(Editor.ColorOf(tintA[0]).Color,Editor.ColorOf(tintB[0]).Color,35);
            var box=new DockPanel{MinWidth=875,MinHeight=552,Margin=new Thickness(14)};
            Content=new ScrollViewer{Content=box,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            var outer=(ScrollViewer)Content;
            Action fit=()=>{
                box.Width=Math.Max(box.MinWidth,Math.Floor(outer.ViewportWidth)-28);
                box.Height=Math.Max(box.MinHeight,Math.Floor(outer.ViewportHeight)-28);
            };
            outer.ScrollChanged+=(s,e)=>{if(e.OriginalSource==outer)fit();};
            outer.SizeChanged+=(s,e)=>fit();
            fileViews=new Grid();
            note.Text="离线模式     未连接游戏";note.FontSize=13;
            note.Margin=new Thickness(5,8,0,0);DockPanel.SetDock(note,Dock.Bottom);box.Children.Add(note);
            box.Children.Add(fileViews);
            ReadBookmarks();
            offlineDraft=new ProgressDesk(this,catalog.Root,()=>ShowFiles(true));
            fileViews.Children.Add(offlineDraft);
            Loaded+=(s,e)=>{fit();offlineDraft.Reload(null);};
            Closing+=(s,e)=>{if(!offlineDraft.MayDiscard())e.Cancel=true;};
            Closed+=(s,e)=>{if(desk!=null)desk.Release();};
        }
        void ShowFiles(bool map){
            if(map && desk==null){desk=new IslandDesk(this);fileViews.Children.Add(desk);}
            offlineDraft.Visibility=map?Visibility.Collapsed:Visibility.Visible;
            if(desk!=null)desk.Visibility=map?Visibility.Visible:Visibility.Collapsed;
            if(map)desk.Resume();
            Say("离线模式     未连接游戏");
        }

        // The draft owns only copied save bytes. Switching tabs neither installs
        // nor resets it, and "export" never offers a savedata destination.
        internal sealed partial class ProgressDesk : DockPanel {
            readonly Workshop host;
            readonly string home;
            internal ProgressCopy draft;
            internal readonly ComboBox sourceBox=new ComboBox{MaxDropDownHeight=280};
            internal readonly Dictionary<int,TextBox> inputs=new Dictionary<int,TextBox>();
            readonly Dictionary<int,string> errors=new Dictionary<int,string>();
            readonly StackPanel[] bodies={new StackPanel(),new StackPanel(),new StackPanel()};
            readonly StackPanel diff=new StackPanel(),zoneList=new StackPanel();
            readonly ScrollViewer editor=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            readonly TextBlock tag=T("",14),title=T("还没有改动",19),unit=T("",13),message=T("",13),notice=T("",13),gauge=T("",14);
            readonly TextBox find=new TextBox{MaxLength=35};
            readonly Button[] tabs=new Button[4];
            readonly Button export,reset,folder,simulate,preview;
            IslandSave verified;
            SurveyScore trialScore;
            readonly TextBox target=new TextBox{MaxLength=7,TextAlignment=TextAlignment.Center,ToolTip="输入目标百分比。以完整计分格为单位取最近值，只增加探索。"};
            readonly Grid findArea;
            readonly CheckBox fill=Check("揭示全岛");
            SaveChoice selected;
            internal MapIndex atlas;
            int section;
            bool binding,reading;
            string lastFolder;
            internal bool Pending{get{return errors.Count!=0 || draft!=null && draft.Total!=0;}}
            internal ProgressDesk(Workshop parent,string root,Action close){
                host=parent;home=root;
                findArea=WithHint(find,"查找地区或场景编号，如修朗、2303");
                var back=B(host.FileOnly?"全岛图":"‹  返回",()=>{
                    close();
                    if(host.FileOnly)host.desk.ShowOriginal(selected);
                });
                var heading=T("进度副本",21);heading.FontWeight=title.FontWeight=FontWeights.SemiBold;
                SingleLine(tag);SingleLine(title);
                var head=Row("76,104,*,217,64",back,heading,tag,sourceBox,B("刷新",()=>Reload(null)));
                sourceBox.ToolTip="只读取已保存的进度。导出位置在游戏存档目录之外。";
                sourceBox.SelectionChanged+=(o,e)=>{
                    if(binding || sourceBox.SelectedItem==null)return;
                    if(!MayDiscard()){binding=true;sourceBox.SelectedItem=selected;binding=false;return;}
                    selected=(SaveChoice)sourceBox.SelectedItem;ReadCopy();
                };
                MapDock(this,Section(head),Dock.Top,10);
                var main=new DockPanel();
                var captions=new[]{"游玩时间","战斗与移动","地图探索","成就进度"};
                for(int i=0;i<tabs.Length;i++){int j=i;tabs[i]=B(captions[i],()=>Tab(j));}
                MapDock(main,Row("*,*,*,*",tabs),Dock.Top,12);
                unit.TextWrapping=TextWrapping.Wrap;unit.LineHeight=20;unit.Foreground=Editor.ColorOf("#416979");
                MapDock(main,unit,Dock.Top,10);
                var body=new Grid();body.Children.Add(editor);body.Children.Add(RecordPanel());
                main.Children.Add(body);
                var side=new DockPanel();
                MapDock(side,title,Dock.Top,9);
                MapDock(side,Divider(),Dock.Top,9);
                reset=B("重置",Reset);
                simulate=B("离线试算",Simulate,true);
                simulate.ToolTip="在内存中重读修改后的数据。不创建文件，不启动游戏。";
                preview=B("在地图中查看",PreviewMap);
                preview.ToolTip="在全岛地图里查看试算结果。可切换回原始存档对比。";
                preview.Visibility=Visibility.Collapsed;
                export=B("导出副本",Export);export.ToolTip="另存到 Ys8-ModProject 的独立目录，不创建正式槽位。";
                folder=B("打开上次导出目录",()=>{
                    if(lastFolder!=null && Directory.Exists(lastFolder))System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo{
                        FileName=lastFolder,UseShellExecute=true});
                });
                folder.Visibility=Visibility.Collapsed;
                notice.Text="试算不写盘。载入导出的副本可能触发成就。";
                notice.Foreground=Editor.ColorOf("#85511B");notice.TextWrapping=TextWrapping.Wrap;notice.LineHeight=20;
                message.TextWrapping=TextWrapping.Wrap;message.LineHeight=20;message.Foreground=Editor.ColorOf("#167775");
                var caution=new Border{Background=Editor.ColorOf("#FFF3DD"),CornerRadius=new CornerRadius(9),Padding=new Thickness(12,9,12,9),Child=notice};
                var footer=Stack(message,caution,preview,folder,Row("58,*,*",reset,simulate,export));
                foreach(var b in new[]{reset,simulate,export}){b.Padding=new Thickness(3,0,3,0);b.FontSize=14;}
                foreach(FrameworkElement part in footer.Children)part.Margin=new Thickness(0,9,0,0);
                MapDock(side,footer,Dock.Bottom,7);
                side.Children.Add(new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Content=diff});
                Children.Add(Row("*,317",Section(main),Section(side)));
                fill.Click+=(o,e)=>{
                    if(binding || draft==null)return;
                    draft.Reveal.Clear();
                    if(fill.IsChecked==true)for(int j=0;j<Exploration.Count;j++)if(!draft.OriginalSeal(j))draft.Reveal.Add(j);
                    DrawZones();Refresh();
                };
                find.TextChanged+=(o,e)=>{if(!binding)DrawZones();};
                target.TextChanged+=(o,e)=>{if(!binding)ChangeTarget();};
                var panel=bodies[2];gauge.Foreground=Editor.ColorOf("#10696B");
                gauge.Margin=new Thickness(0,0,0,6);panel.Children.Add(gauge);
                var almost=B("差一格",()=>{if(draft.Score!=null && draft.Score.Total<SurveyGrid.Total)target.Text=SurveyGrid.Percent(SurveyGrid.Total-1).TrimEnd('%');});
                var full=B("100%",()=>{if(draft.Score!=null)target.Text="100";});
                var undo=B("清空",()=>{target.Clear();draft.Regions.Clear();DrawZones();Refresh();});
                undo.ToolTip="清空目标值和分区探索选择";
                foreach(var b in new[]{almost,full,undo}){b.Padding=new Thickness(5,0,5,0);b.Height=32;b.FontSize=13;}
                var goal=Row("*,79,67,62,56",MapLabel("目标探索率 %","#335865"),target,almost,full,undo);
                goal.Margin=new Thickness(0,3,8,3);panel.Children.Add(goal);
                fill.ToolTip="只增加地图揭示标记，不授予到访记录。";fill.FontSize=13;
                findArea.Margin=new Thickness(0,8,8,10);
                panel.Children.Add(Row("*,104",findArea,fill));find.ToolTip="查找区域或场景编号，如修朗、2303";
                panel.Children.Add(zoneList);
                Tab(0);
            }
            internal bool MayDiscard(){
                return !Pending || MessageBox.Show(host,"放弃这份尚未导出的副本设置？","进度副本",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;
            }
            internal void Reload(string prefer){
                if(!MayDiscard())return;
                if(string.IsNullOrEmpty(prefer) && selected!=null)prefer=selected.PathName;
                binding=true;
                try{
                    var all=SaveChoice.List(home);sourceBox.ItemsSource=all;
                    selected=all.FirstOrDefault(s=>s.PathName==prefer)??all.FirstOrDefault();
                    sourceBox.SelectedItem=selected;
                }finally{binding=false;}
                ReadCopy();
            }
            void ReadCopy(){
                draft=null;message.Text="";tag.Text="";ResetRecordPage();
                try{
                    if(selected==null)throw new IOException("尚未找到本机存档。");
                    draft=new ProgressCopy(home,selected.PathName);
                    if(atlas!=null)draft.Attach(atlas.Chart);
                    string code=SaveChoice.Scene(draft.Source);
                    tag.Text=(code==""?"原始存档":host.catalog.Maps.Get(code).Title)+"   ·   只读来源";
                }catch(Exception ex){draft=null;message.Text=ex.Message;}
                Reset();
            }
            internal void Reset(){
                binding=true;verified=null;trialScore=null;errors.Clear();inputs.Clear();fill.IsChecked=false;find.Clear();target.Clear();
                foreach(var s in bodies.Take(2))s.Children.Clear();
                zoneList.Children.Clear();bodies[2].Visibility=draft!=null?Visibility.Visible:Visibility.Collapsed;
                if(draft!=null){
                    draft.Reset();message.Text="";ResetRecordPage();
                    var labels=new[]{"原档","副本"};
                    for(int i=0;i<2;i++){
                        var head=Row("*,98,110,78",MapLabel("项目","#527585"),MapLabel(labels[0],"#527585"),MapLabel(labels[1],"#527585"),MapLabel("快捷填入","#527585"));
                        head.Margin=new Thickness(5,3,20,7);bodies[i].Children.Add(head);
                    }
                    foreach(var f in ProgressField.All)AddField(f);

                }
                binding=false;Tab(section);Refresh();
            }
            void AddField(ProgressField field){
                int current=field.Read(draft.Source.Raw);
                string value=field.Format(current);
                var title=T(field.Label,15);SingleLine(title);title.FontWeight=FontWeights.SemiBold;
                var desc=MapLabel(field.Goal==0?"只影响本存档":"目标  "+field.Format(field.Goal),"#577785");
                SingleLine(desc);
                var name=Stack(title,desc);title.Margin=new Thickness(0);desc.Margin=new Thickness(0,2,0,0);
                var before=T(value,14);SingleLine(before);before.ToolTip=field.Time?"原始计数 "+current:value;
                var input=new TextBox{Text=value,TextAlignment=TextAlignment.Center,MaxLength=16,VerticalAlignment=VerticalAlignment.Center};
                input.ToolTip=field.Time?"小时:分钟:秒。保留原值会保留不足一秒的计数。":field.Id==6976?"允许最多五位小数。":"范围 0 至 "+field.Max.ToString("N0");
                inputs.Add(field.Id,input);
                input.GotKeyboardFocus+=(s,e)=>input.SelectAll();
                var near=B(field.Goal==0?"还原":"差一步",()=>{
                    input.Text=field.Goal>0 && current<field.Near?field.Format(field.Near):value;
                });
                near.FontSize=13;near.Height=32;near.Padding=new Thickness(4,0,4,0);
                bool lower=field.Goal>0 && current<field.Near;
                if(!lower)near.Content="还原";
                near.ToolTip=lower?"填入 "+field.Format(field.Near)+"，仍可能因其他条件在载入时触发成就。":"恢复这项原值";
                var line=Row("*,98,110,78",name,before,input,near);
                line.Margin=new Thickness(5,7,20,7);
                var panel=bodies[field.Time?0:1];panel.Children.Add(Divider());panel.Children.Add(line);
                input.TextChanged+=(o,e)=>{
                    if(binding || draft==null)return;
                    errors.Remove(field.Id);
                    try{
                        draft.Stage(field,input.Text);
                        input.Foreground=Editor.ColorOf(draft.Changes.ContainsKey(field.Id)?"#00736B":"#1C4458");
                    }catch(IOException ex){errors[field.Id]=ex.Message;input.Foreground=Editor.ColorOf("#AC3A25");}
                    Refresh();
                };
            }
            internal void Tab(int next){
                section=next;
                for(int i=0;i<tabs.Length;i++){
                    tabs[i].Background=Editor.ColorOf(i==section?"#087677":"#F1F8FA");
                    tabs[i].Foreground=i==section?Brushes.White:Editor.ColorOf("#20546B");
                }
                bool records=section==3;
                editor.Visibility=records?Visibility.Collapsed:Visibility.Visible;
                browser.Visibility=records?Visibility.Visible:Visibility.Collapsed;
                unit.Visibility=records?Visibility.Collapsed:Visibility.Visible;
                if(records){ListRecords();if(draft!=null && atlas==null)LoadZones();return;}
                unit.Text=section==0?"时:分:秒。仅调整存档计时，Steam 游玩时长不变。":
                    section==1?"「差一步」填入目标前的数值。":
                    "优先补选中的地区，再按目标补足。揭示只影响地图显示。";
                editor.Content=bodies[section];editor.ScrollToTop();
                if(section==2 && draft!=null)LoadZones();
            }
            async void LoadZones(){
                if(reading)return;
                reading=true;
                try{
                    if(atlas==null){
                        target.IsEnabled=false;
                        gauge.Text="正在核对地图分区…";
                        atlas=await host.LoadSurveyIndex();
                    }
                    if(draft!=null && draft.Chart!=atlas.Chart){
                        draft.Attach(atlas.Chart);
                        trialScore=verified==null || draft.Chart==null?null:new SurveyScore(draft.Chart,verified.Raw);
                    }
                    if(section==2)DrawZones();
                    else if(section==3 && group==0)ListRecords();
                    if(draft!=null && !Pending && verified==null)Refresh();
                }catch(Exception ex){gauge.Text=ex.Message;}
                finally{reading=false;}
            }
            const int TargetField=-100;
            void ChangeTarget(){
                if(draft==null || draft.Score==null)return;
                decimal percent;string s=target.Text.Trim();
                errors.Remove(TargetField);
                int n=0;
                if(s!=""){
                    if(!decimal.TryParse(s,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out percent) ||
                        percent<0 || percent>100)errors[TargetField]="探索率范围为 0 至 100。";
                    else{
                        n=(int)Math.Round(percent*SurveyGrid.Total/100,MidpointRounding.AwayFromZero);
                        if(n<draft.Score.Total)errors[TargetField]="目标低于原档探索率。这里只补全未探索的格子。";
                    }
                }
                draft.Target=n>draft.Score.Total?n:0;
                target.Foreground=Editor.ColorOf(errors.ContainsKey(TargetField)?"#A94225":"#06716D");
                Refresh();
            }
            void UpdateGauge(){
                if(draft==null || atlas==null)return;
                bool ok=draft.Score!=null;
                target.IsEnabled=ok;
                gauge.Text=(ok?"当前 "+SurveyGrid.Percent(draft.Score.Total)+"    "+draft.Score.Total.ToString("N0")+" / 5,495 格":"本机计分表不可用")+
                    "      揭示 "+draft.Source.Regions+" / 308";
                gauge.ToolTip="每格约 0.0182%。补探索不改开箱记录、剧情任务或水晶权限。";
            }
            internal void ViewRegion(string page){
                if(draft==null || selected==null || atlas==null)return;
                if(host.FileOnly)host.ShowFiles(true);else{host.SelectPage(5);host.ShowIsland(true);}
                host.desk.BrowseRegion(page,selected,verified);
                host.Say(verified==null?"查看原档中的未探索区域。":"查看试算后的未探索区域。");
            }
            void DrawZones(){
                zoneList.Children.Clear();
                if(draft==null || atlas==null)return;
                UpdateGauge();
                bool active=fill.IsChecked!=true;
                fill.IsEnabled=draft.Source.Regions<Exploration.Count;
                bool compare=trialScore!=null && trialScore.Total!=draft.Score.Total;
                string columns=compare?"*,135,58,48":"*,82,58,48";
                var head=Row(columns,MapLabel("地区  ·  点击看图","#557483"),MapLabel(compare?"原档 → 试算":"探索率","#557483"),MapLabel("补全","#557483"),MapLabel("揭示","#557483"));
                head.Margin=new Thickness(1,4,4,4);zoneList.Children.Add(head);
                foreach(var z in atlas.Zones.OrderBy(z=>z.Grid==null).ThenBy(z=>z.Rooms.First().Area.PageId)){
                    if(!z.Rooms.Any(r=>r.Matches(find.Text.Trim())))continue;
                    var ids=z.Rooms.Where(r=>r.Seal>=0).Select(r=>r.Seal).Distinct().ToArray();
                    if(ids.Length==0 && z.Grid==null)continue;
                    var unseen=ids.Where(i=>!draft.OriginalSeal(i)).ToArray();
                    var reveal=Check("");reveal.IsEnabled=active && unseen.Length>0;
                    reveal.IsChecked=ids.Length>0 && unseen.All(x=>draft.Reveal.Contains(x));
                    reveal.ToolTip=ids.Length==0?"没有对应标记":"已揭示 "+(ids.Length-unseen.Length)+" / "+ids.Length;
                    var chart=z.Grid;
                    bool changed=compare && chart!=null && draft.Score.Hits[z.Page]!=trialScore.Hits[z.Page];
                    var current=T(chart==null?"—":draft.Score.Rate(chart)+(changed?" → "+trialScore.Rate(chart):""),14);
                    if(changed){current.Foreground=Editor.ColorOf("#06716D");current.FontWeight=FontWeights.SemiBold;}
                    var complete=Check("");
                    complete.IsEnabled=chart!=null && draft.Score.Hits[z.Page]<chart.Count;
                    complete.IsChecked=chart!=null && (!complete.IsEnabled || draft.Regions.Contains(z.Page));
                    foreach(var check in new[]{reveal,complete})check.HorizontalAlignment=HorizontalAlignment.Center;
                    current.VerticalAlignment=VerticalAlignment.Center;
                    if(chart!=null)complete.ToolTip=current.ToolTip="已探索 "+draft.Score.Hits[z.Page]+" / "+chart.Count+" 个计分格";
                    complete.Click+=(s,e)=>{
                        if(complete.IsChecked==true)draft.Regions.Add(z.Page);else draft.Regions.Remove(z.Page);
                        Refresh();
                    };
                    reveal.Click+=(s,e)=>{
                        foreach(int i in unseen){if(reveal.IsChecked==true)draft.Reveal.Add(i);else draft.Reveal.Remove(i);}
                        Refresh();
                    };
                    var label=T(z.Name+"  ›",14);
                    SingleLine(label);label.Foreground=Editor.ColorOf("#0A6E73");
                    label.ToolTip="在地图中查看  ·  "+z.Name+"    "+string.Join("  ",z.Rooms.Select(r=>r.Area.Code));
                    label.Focusable=true;label.Cursor=Cursors.Hand;
                    label.MouseLeftButtonUp+=(s,e)=>{e.Handled=true;ViewRegion(z.Page);};
                    label.KeyDown+=(s,e)=>{if(e.Key==Key.Enter || e.Key==Key.Space){e.Handled=true;ViewRegion(z.Page);}};
                    var line=Row(columns,label,current,complete,reveal);line.Margin=new Thickness(1,3,4,3);
                    zoneList.Children.Add(Divider());zoneList.Children.Add(line);
                }
                if(zoneList.Children.Count==1)zoneList.Children.Add(T("未找到对应地区。",14));
            }
            void Summary(string label,string text){
                var top=MapLabel(label,"#567687");var item=T(text,14);item.TextWrapping=TextWrapping.Wrap;
                item.FontWeight=FontWeights.SemiBold;item.Foreground=Editor.ColorOf("#08726F");
                var piece=Stack(top,item,Divider());top.Margin=new Thickness(0,0,0,3);item.Margin=new Thickness(0,0,0,8);
                diff.Children.Add(piece);
            }
            void Refresh(IslandSave proof=null){
                bool redraw=trialScore!=null;
                trialScore=proof==null || draft==null || draft.Chart==null?null:new SurveyScore(draft.Chart,proof.Raw);
                if(section==2 && (redraw || trialScore!=null))DrawZones();
                diff.Children.Clear();verified=proof;preview.Visibility=verified!=null && (draft.Mapping || draft.Reveal.Count!=0 || draft.RecordGroups.Any(g=>g.Key==3 || g.Key==10))?Visibility.Visible:Visibility.Collapsed;
                reset.IsEnabled=Pending;simulate.IsEnabled=export.IsEnabled=draft!=null && draft.Total>0 && errors.Count==0;
                title.Text="变更预览";
                if(draft==null)return;
                if(errors.Count>0){title.Text="请检查输入";message.Text=errors.Values.First();message.Foreground=Editor.ColorOf("#A94225");return;}
                message.Foreground=Editor.ColorOf("#146D71");message.Text="";
                foreach(var p in ProgressField.All){
                    int value;if(!draft.Changes.TryGetValue(p.Id,out value))continue;
                    Summary(p.Label,p.Format(p.Read(draft.Source.Raw))+"  →  "+p.Format(value));
                }
                if(draft.Mapping && draft.Score!=null){
                    Summary("主岛探索率",SurveyGrid.Percent(draft.Score.Total)+"  →  "+SurveyGrid.Percent(draft.Projected));
                    if(draft.Regions.Count>0)Summary("补全地区",string.Join("、",draft.Regions.Select(x=>draft.Chart.Names[x].Title)));
                }
                if(draft.Reveal.Count!=0)Summary("地图揭示",draft.Source.Regions+"  →  "+(draft.Source.Regions+draft.Reveal.Count)+" / 308");
                foreach(var changes in draft.RecordGroups){
                    string desc=proof==null?string.Join("、",changes.Take(2).Select(x=>x.Name))+
                        (changes.Count()>2?" 等 "+changes.Count()+" 项":""):Voyage.Hint(proof,changes.Key);
                    Summary(Voyage.Titles[changes.Key-1],desc);
                }
                if(diff.Children.Count==0){
                    Summary("来源",tag.Text.Split('·')[0].Trim()+"   /   "+ProgressField.FormatTime(ProgressField.ClockField.Read(draft.Source.Raw)));
                    Summary("地图与宝箱",(draft.Score==null?draft.Source.Regions+" 个标记":SurveyGrid.Percent(draft.Score.Total))+"   ·   "+draft.Source.ChestCount+" 个主区宝箱");
                    message.Text="";
                }else{
                    title.Text="待修改   "+diff.Children.Count;
                    Func<ProgressField,int> after=f=>draft.Changes.ContainsKey(f.Id)?draft.Changes[f.Id]:f.Read(draft.Source.Raw);
                    if(ProgressField.All.Where(f=>f.Id>=6982 && f.Id<=6987).Sum(f=>(long)after(f))>after(ProgressField.ClockField))
                        message.Text="角色操控总和已超过存档游玩时间。两项独立保存，请检查是否符合预期。";
                    else if(draft.Mapping && draft.Projected==SurveyGrid.Total || ProgressField.All.Any(f=>f.Goal>0 && draft.Changes.ContainsKey(f.Id) && after(f)>=f.Goal))
                        message.Text="有项目已达到参考目标，载入副本时尤其需要注意成就。";
                }
            }
            internal void Simulate(){
                if(draft==null || !simulate.IsEnabled)return;
                try{
                    string[] diffText;
                    verified=draft.Simulate(out diffText);
                    Refresh(verified);
                    title.Text="试算通过";
                    if(section==3)ListRecords();
                    message.Foreground=Editor.ColorOf("#08706B");
                    message.Text="校验正常，未写入文件。";
                }catch(Exception e){verified=null;preview.Visibility=Visibility.Collapsed;message.Foreground=Editor.ColorOf("#A94225");message.Text=e.Message;}
            }
            internal void PreviewMap(){
                if(verified==null)return;
                if(host.FileOnly)host.ShowFiles(true);else{host.SelectPage(5);host.ShowIsland(true);}
                host.desk.Preview(verified,"试算  ·  "+selected.Label);
                host.Say("试算地图仅供预览。右上角可切换原档对比。");
            }
            void Export(){
                try{
                    if(draft==null || !export.IsEnabled)return;
                    byte[] info;string[] changes;
                    draft.Build(out info,out changes);
                    var note=string.Join("\n",changes.Take(8).Select(x=>x.Length<70?x:x.Substring(0,65)+"…"));
                    if(changes.Length>8)note+="\n另有 "+(changes.Length-8)+" 项，详见变更预览。";
                    if(MessageBox.Show(host,"从 "+selected.Label+" 导出独立副本？\n\n"+note+
                        "\n\n保留所有存档槽位。手动载入副本仍可能触发成就。\n输出到 Ys8-ModProject\\equipment\\progress-copies。",
                        "核对后导出",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                    lastFolder=draft.Export();Reset();folder.Visibility=Visibility.Visible;
                    var output=new IslandSave(Path.Combine(lastFolder,"存档副本"));
                    verified=output;trialScore=draft.Chart==null?null:new SurveyScore(draft.Chart,output.Raw);
                    if(section==2)DrawZones();
                    preview.Visibility=Visibility.Visible;
                    if(section==3)ListRecords();
                    message.Text="副本已导出并通过校验。正式存档没有变化。";folder.ToolTip=lastFolder;
                    host.Say("已导出 "+Path.GetFileName(lastFolder)+"，未添加任何游戏槽位。");
                }catch(Exception e){message.Foreground=Editor.ColorOf("#A94225");message.Text=e.Message;}
            }
        }
    }
}
