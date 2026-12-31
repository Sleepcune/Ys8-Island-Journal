using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Ys8Gear {
    internal sealed partial class Workshop {
        internal sealed partial class ProgressDesk {
            internal sealed class ChoiceLine : INotifyPropertyChanged {
                internal int Group;
                internal RecordChange Record;
                public string Title{get;set;}
                public string Tag{get;set;}
                public string Note{get;set;}
                public bool Active{get;set;}
                public event PropertyChangedEventHandler PropertyChanged;
                internal void Mark(bool value){
                    if(Active==value)return;
                    Active=value;Tag=value?"已选":"选择";
                    if(PropertyChanged!=null)PropertyChanged(this,new PropertyChangedEventArgs(""));
                }
                public override string ToString(){return Title;}
            }
            readonly DockPanel browser=new DockPanel();
            readonly ListBox list=ListStyle(new ListBox());
            readonly ComboBox kind=Pick("可调整","全部","已选","只读");
            readonly TextBox search=new TextBox{MaxLength=48};
            readonly TextBlock groupTitle=T("",16),position=T("",13),guide=T("",13);
            Grid crumb,groupTools;
            Button bulk,shortOf,clearSet;
            int group;
            string savedSearch="";
            double savedOffset;
            RecordChange[] rows=new RecordChange[0];
            bool listing;
            LogItem[] clues;
            static bool Checklist(int n){return n==11 || n==13 || n==35;}
            FrameworkElement RecordPanel(){
                var back=B("‹  成就",()=>Browse(0));back.Padding=new Thickness(4,0,4,0);
                groupTitle.FontWeight=FontWeights.SemiBold;SingleLine(groupTitle);SingleLine(position);
                crumb=Row("72,*,96",back,groupTitle,position);
                position.TextAlignment=TextAlignment.Right;
                MapDock(browser,crumb,Dock.Top,9);
                bulk=B("选中结果",()=>ChooseVisible(true,false));
                shortOf=B("留一项",()=>ChooseVisible(true,true));
                clearSet=B("取消选择",()=>ChooseVisible(false,false));
                shortOf.ToolTip="保留筛选结果中的最后一项。相关进度仍可能与其他成就重叠。";
                bulk.ToolTip="选中当前搜索结果。";
                foreach(var b in new[]{bulk,shortOf,clearSet}){
                    b.Height=30;b.FontSize=13;b.Padding=new Thickness(3,0,3,0);
                }
                groupTools=Row("*,*,*",bulk,shortOf,clearSet);
                var finder=new DockPanel();
                kind.Width=112;kind.Margin=new Thickness(9,0,0,0);DockPanel.SetDock(kind,Dock.Right);
                finder.Children.Add(kind);finder.Children.Add(WithHint(search,"搜索名称或编号"));
                MapDock(browser,finder,Dock.Top,8);
                guide.Foreground=Editor.ColorOf("#4F6C7B");guide.LineHeight=20;guide.TextWrapping=TextWrapping.Wrap;
                MapDock(browser,guide,Dock.Top,7);MapDock(browser,groupTools,Dock.Top,6);
                list.ItemContainerStyle=(Style)host.Resources["GoodsRow"];
                list.ItemTemplate=(DataTemplate)host.Resources["ProgressLine"];
                VirtualizingStackPanel.SetVirtualizationMode(list,VirtualizationMode.Recycling);
                VirtualizingPanel.SetScrollUnit(list,ScrollUnit.Pixel);
                list.Focusable=true;list.Cursor=Cursors.Hand;
                list.PreviewMouseLeftButtonUp+=(o,e)=>{
                    var origin=e.OriginalSource as DependencyObject;if(origin==null)return;
                    var container=ItemsControl.ContainerFromElement(list,origin) as ListBoxItem;
                    if(container==null)return;
                    Activate(container.Content as ChoiceLine);e.Handled=true;
                };
                list.PreviewKeyDown+=(o,e)=>{
                    if(e.Key==Key.Enter || e.Key==Key.Space){Activate(list.SelectedItem as ChoiceLine);e.Handled=true;}
                    else if(e.Key==Key.Escape && group!=0){Browse(0);e.Handled=true;}
                };
                search.TextChanged+=(o,e)=>{if(!listing)ListRecords();};
                kind.SelectionChanged+=(o,e)=>{if(!listing)ListRecords();};
                browser.Children.Add(list);return browser;
            }
            void ResetRecordPage(){
                listing=true;group=0;savedOffset=0;savedSearch="";search.Clear();kind.SelectedIndex=0;
                clues=null;rows=new RecordChange[0];list.ItemsSource=null;listing=false;
            }
            bool HasEdit(int id){
                if(id==1)return draft.Mapping || draft.Reveal.Count!=0;
                int field=ProgressCopy.FieldId(id);
                if(field!=0)return draft.Changes.ContainsKey(field);
                return draft.RecordGroups.Any(x=>x.Key==id);
            }
            internal void Browse(int number){
                if(draft==null || number<0 || number>54)return;
                if(number==1){Tab(2);return;}
                int field=ProgressCopy.FieldId(number);
                if(field!=0){
                    Tab(ProgressField.All.First(x=>x.Id==field).Time?0:1);
                    var box=inputs[field];
                    box.Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(()=>{
                        if(!box.IsVisible)return;
                        box.BringIntoView();box.Focus();box.SelectAll();
                    }));
                    return;
                }
                if(number!=0 && !ProgressCopy.Supports(number) && !Checklist(number)){
                    message.Foreground=Editor.ColorOf("#47687A");
                    message.Text="该成就依赖连续剧情或任务事件，只显示已有记录。";return;
                }
                try{
                    var file=verified??draft.Source;
                    clues=!Checklist(number)?null:number==11?Voyage.People(home,file,true).ToArray():
                        Voyage.Quests(home,file,number==35,number==35).ToArray();
                    var choices=number==0 || clues!=null?new RecordChange[0]:draft.Choices(number);
                    var scroll=FindScroll(list);
                    if(group==0){savedSearch=search.Text;savedOffset=scroll==null?0:scroll.VerticalOffset;}
                    listing=true;group=number;rows=choices;search.Text=group==0?savedSearch:"";
                    listing=false;
                    if(section!=3)Tab(3);else ListRecords();
                    if(scroll!=null)scroll.ScrollToVerticalOffset(group==0?savedOffset:0);
                }catch(Exception e){listing=false;message.Foreground=Editor.ColorOf("#A94225");message.Text=e.Message;}
            }
            void Activate(ChoiceLine item){
                if(item==null || draft==null)return;
                if(item.Record==null){if(group==0)Browse(item.Group);return;}
                draft.Choose(item.Record,!draft.Selected(item.Record));
                Refresh();UpdateMarks();
            }
            internal void ChooseVisible(bool select,bool leave){
                if(group==0 || draft==null || clues!=null || ProgressCopy.Single(group))return;
                var visible=list.Items.Cast<ChoiceLine>().Select(x=>x.Record).ToArray();
                if(visible.Length==0)return;
                draft.SelectRows(group,visible,select);
                if(leave)draft.Choose(visible.Last(),false);
                Refresh();UpdateMarks();
            }
            // Change just the rows that actually changed. Replacing ItemsSource
            // on each click discards the keyboard focus and viewport in a long list.
            void UpdateMarks(){
                var visible=list.Items.Cast<ChoiceLine>().ToList();
                foreach(var item in visible)item.Mark(draft.Selected(item.Record));
                Buttons(visible);
            }
            void Buttons(List<ChoiceLine> visible){
                position.Text="已选 "+rows.Count(draft.Selected)+" / "+rows.Length;
                bulk.IsEnabled=visible.Any(r=>!r.Active);
                shortOf.IsEnabled=visible.Count>=2;
                clearSet.IsEnabled=visible.Any(r=>r.Active);
            }
            string Detail(){
                var source=draft.Source;
                if(group==3){
                    int gated=271-source.ChestCount-rows.Length;
                    if(gated>0)return "仅登记，不发奖励。"+gated+" 个受剧情或原记录限制，已排除。";
                }
                if(group==40 && rows.Length==0)return Voyage.Level(source)<3?"仅适用于噩梦或地狱存档。":"本档没有可清除的难度变化记录。";
                if(group==12 && rows.Length==0 && source.Get(6923)==0)return "尚未开放防卫建设，请先推进剧情。";
                if(group==10 && rows.Length==0)return "本档没有可登记的景点。请先到访当地并发现线索。";
                if(group>=25 && group<=27 && rows.Length==0)return "没有可调整的战绩。未参加的战斗不会补写。";
                if(group==14 && rows.Length==0)return "已加入伙伴的可调整好感都已满。";
                return rows.Length==0?"没有待补的记录。":ProgressCopy.RecordNote(group);
            }
            void ListRecords(){
                if(listing || section!=3)return;
                bool overview=group==0;
                crumb.Visibility=overview?Visibility.Collapsed:Visibility.Visible;
                kind.Visibility=overview?Visibility.Visible:Visibility.Collapsed;
                groupTools.Visibility=overview || ProgressCopy.Single(group) || rows.Length==0?Visibility.Collapsed:Visibility.Visible;
                string query=search.Text.Trim();
                var visible=new List<ChoiceLine>();
                if(draft==null){list.ItemsSource=null;guide.Text="请选择原始存档。";return;}
                var file=verified??draft.Source;
                if(overview){
                    for(int i=1;i<=Voyage.Titles.Length;i++){
                        bool supported=ProgressCopy.Supports(i),changed=HasEdit(i);
                        if((kind.SelectedIndex==0 && !supported) || (kind.SelectedIndex==2 && !changed) || (kind.SelectedIndex==3 && supported))continue;
                        string name=i.ToString("D2")+"    "+Voyage.Titles[i-1];
                        if(query.Length!=0 && name.IndexOf(query,StringComparison.OrdinalIgnoreCase)<0)continue;
                        string state=Voyage.Hint(file,i);
                        if(i==1 && draft.Chart!=null)
                            state="主岛探索 "+SurveyGrid.Percent((trialScore??draft.Score).Total)+"    ·    "+state;
                        visible.Add(new ChoiceLine{Group=i,Title=name,Note=state,Tag=!supported?(Checklist(i)?"清单":"只读"):changed?"已选":i==1?"地图":ProgressCopy.FieldId(i)!=0?"数值":"选择",Active=changed});
                    }
                    guide.Text=visible.Count==0?"没有匹配的成就。":visible.Count+" 项    "+(verified!=null?"试算结果":"原档进度");
                }else{
                    groupTitle.Text=Voyage.Titles[group-1];groupTitle.ToolTip=groupTitle.Text;
                    if(clues!=null){
                        position.Text="已记录 "+clues.Count(r=>r.Done)+" / "+clues.Length;
                        foreach(var item in clues){
                            if(query.Length>0 && (item.Name+" "+item.Detail+" "+item.State).IndexOf(query,StringComparison.OrdinalIgnoreCase)<0)continue;
                            visible.Add(new ChoiceLine{Group=group,Title=item.Name,Note=item.Detail,Tag=item.State});
                        }
                        guide.Text=visible.Count==0?"没有匹配的记录。":"只读清单。任务和救援会改变剧情，不写入副本。";
                    }else{
                        guide.Text=Detail();
                        foreach(var r in rows){
                            if(query.Length!=0 && (r.Name+" "+r.Note+" "+r.Id).IndexOf(query,StringComparison.OrdinalIgnoreCase)<0)continue;
                            bool active=draft.Selected(r);
                            visible.Add(new ChoiceLine{Group=group,Title=r.Name,Note=r.Note,Tag=active?"已选":"选择",Active=active,Record=r});
                        }
                        if(rows.Length>0 && visible.Count==0)guide.Text="没有匹配的记录。";
                        Buttons(visible);
                    }
                }
                list.Cursor=clues==null?Cursors.Hand:Cursors.Arrow;
                var old=list.SelectedItem as ChoiceLine;
                var scroll=FindScroll(list);
                double offset=scroll==null?0:scroll.VerticalOffset;
                list.ItemsSource=visible;
                if(old!=null)list.SelectedItem=visible.FirstOrDefault(r=>r.Group==old.Group && r.Record==old.Record);
                if(scroll!=null && list.SelectedItem!=null)scroll.ScrollToVerticalOffset(offset);
            }
        }
    }
}
