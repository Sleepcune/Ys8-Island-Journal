using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;

namespace Ys8Gear
{
    internal sealed class CharacterWindow : UserControl
    {
        static readonly string[] Names={"亚特鲁","兰可莎","萨哈德","胡麦尔","莉歌塔","丹娜","丹娜 · 备用","丹娜 · 过去","丹娜 · 地","丹娜 · 火"};
        readonly Catalog source;
        readonly DispatcherTimer timer=new DispatcherTimer();
        LiveGear live;
        Hero shown,undo;
        bool loading,dirty;
        int selected=-1;
        int[] party=new int[0];
        readonly ComboBox choose=new ComboBox{Width=154};
        readonly TextBlock title=Editor.Text("人物属性",24), hp=Editor.Text("",15), hint=Editor.Text("",13);
        readonly TextBlock next=Editor.Text("",13);
        readonly Button submit=Editor.ActionButton("应用修改",true), revert=Editor.ActionButton("撤销上次",false);
        readonly Button all=Small("全部满级"),learnAll=Small("全部学会");
        readonly Button[] learn=new Button[12];
        readonly TextBox level=Box(), xp=Box();
        readonly TextBox[] stats={Box(),Box(),Box()}, skills=new TextBox[12];
        readonly TextBlock[] labels={Editor.Text("",14),Editor.Text("",14),Editor.Text("",14)};
        readonly TextBlock[] ranks=new TextBlock[12];
        readonly StackPanel skillPanel=new StackPanel(), left=new StackPanel();
        static TextBox Box(){return new TextBox{MaxLength=12,VerticalContentAlignment=VerticalAlignment.Center};}
        static string F(float x){return ((double)x).ToString("0.###",CultureInfo.InvariantCulture);}
        static FrameworkElement Space(FrameworkElement item,int gap){item.Margin=new Thickness(0,0,0,gap);return item;}
        static Grid Row(string sizes,params FrameworkElement[] elements){
            var grid=new Grid();
            var cols=sizes.Split(',');
            for(int i=0;i<elements.Length;i++){
                if(i!=0)grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(8)});
                grid.ColumnDefinitions.Add(new ColumnDefinition{Width=cols[i]=="*"?new GridLength(1,GridUnitType.Star):new GridLength(int.Parse(cols[i]))});
                Grid.SetColumn(elements[i],i*2);
                grid.Children.Add(elements[i]);
            }
            return grid;
        }
        static Button Small(string caption){
            var b=Editor.ActionButton(caption,false);
            b.Padding=new Thickness(4,0,4,0);
            b.Height=35;
            b.FontSize=14;
            return b;
        }
        internal CharacterWindow(Catalog catalog)
        {
            source=catalog;
            FontFamily=new FontFamily("Microsoft YaHei UI, Microsoft YaHei");
            FontSize=15;
            UseLayoutRounding=true;
            TextOptions.SetTextFormattingMode(this,TextFormattingMode.Display);
            TextOptions.SetTextRenderingMode(this,TextRenderingMode.ClearType);
            Background=new LinearGradientBrush(Color.FromRgb(162,225,243),Color.FromRgb(213,217,250),35);
            using(var stream=typeof(Editor).Assembly.GetManifestResourceStream("Fields.xaml"))
                Resources=(ResourceDictionary)System.Windows.Markup.XamlReader.Load(stream);
            var root=new DockPanel{Margin=new Thickness(0),MinWidth=834,MinHeight=554};
            var viewport=new ScrollViewer{Content=root,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto};
            viewport.ScrollChanged+=(o,e)=>{
                if(viewport.ViewportHeight>0)root.Height=Math.Max(554,Math.Floor(viewport.ViewportHeight));
            };
            Content=viewport;
            var head=Editor.Card(Row("*,150,154",title,hp,choose));
            head.Padding=new Thickness(20,13,20,13);
            DockPanel.SetDock(head,Dock.Top);
            root.Children.Add(Space(head,12));
            var reset=Editor.ActionButton("重新读取",false);
            var footer=Row("*,104,104,122",hint,reset,revert,submit);
            footer.Margin=new Thickness(3,13,0,0);
            DockPanel.SetDock(footer,Dock.Bottom);
            root.Children.Add(footer);
            Button up=Small("+1 级"),cap=Small("升至 99");
            left.Children.Add(Space(Editor.Text("等级与经验",19),14));
            left.Children.Add(Space(Row("78,*,64,76",Editor.Text("等级",15),level,up,cap),10));
            left.Children.Add(Space(Row("78,*",Editor.Text("累计经验",15),xp),8));
            left.Children.Add(Space(next,20));
            left.Children.Add(Space(Editor.Text("基础属性",19),14));
            string[] names={"生命上限","攻击力","防御力"};
            for(int i=0;i<3;i++){
                int n=i,step=i==0?100:10;
                var plus=Small("+"+step);
                plus.Click+=(o,e)=>{float v;if(TryNumber(stats[n].Text,out v))stats[n].Text=F(Math.Min(9999,v+step));};
                left.Children.Add(Space(Row("72,66,*,64",Editor.Text(names[i],15),labels[i],stats[i],plus),10));
                stats[i].TextChanged+=(o,e)=>Mark();
            }
            left.Children.Add(Editor.Text("装备与药剂加成另计。",13));
            var right=new DockPanel();
            var top=Row("*,87,87",Editor.Text("技能熟练度",19),learnAll,all);
            DockPanel.SetDock(top,Dock.Top);
            right.Children.Add(Space(top,13));
            right.Children.Add(new ScrollViewer{Content=skillPanel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
            root.Children.Add(Row("390,*",Editor.Card(left),Editor.Card(right)));
            choose.SelectionChanged+=(o,e)=>{
                if(loading || choose.SelectedIndex<0)return;
                int index=choose.SelectedIndex-1;
                selected=index<0?-1:party[index];
                undo=null;
                Refresh(true);
            };
            up.Click+=(o,e)=>{int lv;if(int.TryParse(level.Text,out lv)&&lv>=1 && lv<99)level.Text=(lv+1).ToString();};
            cap.Click+=(o,e)=>level.Text="99";
            level.TextChanged+=(o,e)=>Progress(true);
            xp.TextChanged+=(o,e)=>Progress(false);
            learnAll.Click+=(o,e)=>{
                for(int i=0;i<12;i++)if(learn[i]!=null && !skills[i].IsEnabled)Learn(i);
            };
            all.Click+=(o,e)=>{for(int i=0;i<12;i++)if(skills[i]!=null && skills[i].IsEnabled)MaxSkill(i);};
            reset.Click+=(o,e)=>Refresh(true);
            submit.Click+=(o,e)=>Commit(false);
            revert.Click+=(o,e)=>Commit(true);
            timer.Interval=TimeSpan.FromMilliseconds(480);
            timer.Tick+=(o,e)=>Refresh(false);
            IsVisibleChanged+=(o,e)=>{if(IsVisible){Refresh(shown==null);timer.Start();}else timer.Stop();};
        }
        internal bool Pending{get{return dirty && shown!=null;}}
        internal void Finish(){timer.Stop();if(live!=null)live.Dispose();}
        static bool TryNumber(string s,out float value){
            return float.TryParse(s.Trim(),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out value);
        }
        void Mark(){
            if(loading || shown==null)return;
            dirty=true;
            hint.Text="尚未应用  ·  "+Names[shown.Index];
        }
        void Preview(int lv,float exp){
            next.Text=lv>=99?"已达等级上限":("升至 "+(lv+1)+" 级还需 "+Math.Ceiling(shown.Curve.Floor(lv+1)-exp).ToString("N0")+" 经验");
        }
        void Progress(bool byLevel){
            if(loading || shown==null)return;
            Mark();
            loading=true;
            try{
                int lv;float exp;
                var curve=shown.Curve;
                if(byLevel){
                    if(!int.TryParse(level.Text,out lv) || lv<1 || lv>99){next.Text="等级范围为 1 至 99。";return;}
                    exp=lv==shown.Level?shown.Exp:curve.Floor(lv);
                    xp.Text=F(exp);
                }else{
                    if(!TryNumber(xp.Text,out exp) || !(exp>=0 && exp<=curve.Max)){
                        next.Text="经验范围为 0 至 "+curve.Max+"。";return;
                    }
                    lv=curve.Level(exp);
                    level.Text=lv.ToString();
                }
                for(int i=0;i<3;i++)stats[i].Text=F(lv==shown.Level?shown.Values[i]:curve.Stat(lv,i));
                Preview(lv,exp);
                hint.Text=lv==shown.Level?"已更新经验预览。":"将按目标等级重算基础属性，可继续调整。";
            }finally{loading=false;}
        }
        void Learn(int n){
            bool enable=!skills[n].IsEnabled;
            skills[n].IsEnabled=enable;
            skills[n].Text=enable?"1":"";
            learn[n].Content=enable?"取消":"学会";
            ranks[n].Text=enable?"Lv. 1":"未学";
            all.IsEnabled=skills.Any(box=>box!=null && box.IsEnabled);
            Mark();
        }
        void MaxSkill(int n){
            skills[n].Text=Math.Max(shown.Skill[n],SkillTable.Max(n)).ToString();
        }
        void LoadSkills(){
            skillPanel.Children.Clear();
            Array.Clear(skills,0,12);
            Array.Clear(learn,0,12);
            all.IsEnabled=learnAll.IsEnabled=false;
            if(shown==null)return;
            for(int i=0;i<12;i++){
                if(shown.Skill[i]<-1)continue;
                int n=i;
                var field=skills[i]=Box();
                bool known=shown.Skill[i]>=0;
                field.Text=known?shown.Skill[i].ToString():"";
                field.IsEnabled=known;
                var max=Small(known?"满级":"学会");
                if(known)max.Click+=(o,e)=>MaxSkill(n);
                else{
                    learn[i]=max;
                    learnAll.IsEnabled=true;
                    max.Click+=(o,e)=>Learn(n);
                }
                var rank=ranks[i]=Editor.Text(known?"Lv. "+shown.Rank[i]:"未学",13);
                var name=Editor.Text(SkillTable.Names[Math.Min(5,shown.Index)][i],15);
                int end=SkillTable.Max(n);
                var limit=Editor.Text(shown.Rank[i]>=3?"已满":"/ "+end,13);
                if(shown.Rank[i]>=3)limit.Foreground=Editor.ColorOf("#087362");
                var row=Row("*,42,75,44,54",name,rank,field,limit,max);
                row.ToolTip="二级 "+SkillTable.Second(n)+"   ·   三级 "+end+(known?"   ·   当前 "+shown.Skill[i]:"");
                skillPanel.Children.Add(Space(row,12));
                field.TextChanged+=(o,e)=>{
                    if(loading || shown==null)return;
                    int p;
                    rank.Text=int.TryParse(field.Text,out p) && p>=0 && (p<=end || p==shown.Skill[n])?
                        "Lv. "+(p==shown.Skill[n]?shown.Rank[n]:SkillTable.Rank(n,p)):"—";
                    limit.Text=rank.Text=="Lv. 3"?"已满":"/ "+end;
                    limit.Foreground=Editor.ColorOf(rank.Text=="Lv. 3"?"#087362":"#365B76");
                    Mark();
                };
                if(known)all.IsEnabled=true;
            }
            if(!all.IsEnabled && !learnAll.IsEnabled)skillPanel.Children.Add(Editor.Text("尚未学会普通技能。",15));
        }
        void Display(Hero h,string message){
            loading=true;
            try{
                shown=h;dirty=false;
                left.IsEnabled=submit.IsEnabled=h!=null;
                revert.IsEnabled=h!=null && undo!=null;
                title.Text=h==null?"人物属性":Names[h.Index]+"    Lv. "+h.Level;
                level.Text=h==null?"":h.Level.ToString();
                xp.Text=h==null?"":F(h.Exp);
                if(h!=null)Preview(h.Level,h.Exp);
                else next.Text=hp.Text="";
                for(int i=0;i<3;i++){
                    labels[i].Text=h==null?"—":F(h.Values[i]);
                    stats[i].Text=h==null?"":F(h.Values[i]);
                }
                foreach(var box in stats.Concat(new[]{level,xp})){box.IsUndoEnabled=false;box.IsUndoEnabled=true;}
                LoadSkills();
                hint.Text=message;
            }finally{loading=false;}
        }
        void Refresh(bool force){
            try{
                if(live!=null && !live.Alive){live.Dispose();live=null;selected=-1;party=new int[0];shown=undo=null;}
                if(live==null){
                    var games=Process.GetProcessesByName("ys8");
                    try{
                        if(games.Length!=1)throw new IOException(games.Length>1?"请只保留一份游戏。":"等待游戏启动。");
                        live=new LiveGear(games[0],source);
                    }finally{foreach(var p in games)p.Dispose();}
                }
                live.Poll();
                var list=live.Party();
                if(list.Length==0)throw new IOException("请进入可操作的游戏场景。");
                if(!list.SequenceEqual(party)){
                    loading=true;
                    party=list;
                    if(!list.Contains(selected))selected=-1;
                    choose.Items.Clear();
                    choose.Items.Add("跟随当前角色");
                    foreach(int i in party)choose.Items.Add(Names[i]);
                    choose.SelectedIndex=Array.IndexOf(party,selected)+1;
                    loading=false;
                    force=true;
                }
                var h=live.Inspect(selected<0?live.LeaderIndex:selected);
                if(!h.Matches(shown)){
                    undo=null;
                    if(!force && h.Same(shown) && dirty){
                        hint.Text="游戏数据已变化，请点「重新读取」。";
                        revert.IsEnabled=submit.IsEnabled=false;
                        return;
                    }
                    force=true;
                }
                if(force)Display(h,"仅修改所选角色。切换队友会清除草稿。");
                hp.Text="HP   "+(int)h.Hp+" / "+(int)h.Maximum(h.Values[0]);
            }catch(Exception ex){
                loading=false;
                undo=null;
                if(shown!=null || force || hint.Text!=ex.Message)Display(null,ex.Message);
            }
        }
        Hero Draft(){
            var h=shown.Copy();
            float exp;int lv;
            if(!TryNumber(xp.Text,out exp) || !int.TryParse(level.Text,out lv) || lv<1 || lv>99)
                throw new IOException("请核对等级和累计经验。");
            if(xp.Text!=F(shown.Exp) || lv!=shown.Level){
                if(h.Curve.Level(exp)!=lv)throw new IOException("请核对等级和累计经验。");
                h.SetProgress(exp);
            }
            for(int i=0;i<3;i++){
                if(stats[i].Text==F(h.Values[i]))continue;
                float v;
                if(!TryNumber(stats[i].Text,out v) || !(v>=1 && v<=9999))throw new IOException("基础属性请输入 1 至 9999。");
                h.Values[i]=v;
            }
            for(int i=0;i<12;i++)if(skills[i]!=null && skills[i].IsEnabled){
                if(h.Skill[i]==-1)h.Learn(i);
                int value;
                if(!int.TryParse(skills[i].Text,out value))throw new IOException("技能熟练度请输入整数。");
                if(shown.Skill[i]<0 && value<1)throw new IOException("新学的技能至少需要 1 点熟练度。");
                if(value!=shown.Skill[i])h.SetSkill(i,value);
            }
            return h;
        }
        void Commit(bool restoring){
            if(shown==null || (restoring && undo==null))return;
            timer.Stop();
            try{
                Hero target=restoring?undo:Draft();
                if(target.Matches(shown)){hint.Text="数值没有变化。";return;}
                var current=live.Inspect(shown.Index);
                if(!shown.Matches(current) || (selected<0 && shown.Index!=live.LeaderIndex))
                    throw new IOException("队伍或属性已变化，请重新读取。");
                bool clamp=target.Values[0]!=current.Values[0] && current.Maximum(target.Values[0])<current.Hp;
                if(clamp && MessageBox.Show(Window.GetWindow(this),"当前生命将同步降至新上限，继续吗？","人物技能",
                    MessageBoxButton.OKCancel,MessageBoxImage.Question)!=MessageBoxResult.OK)return;
                if(selected<0 && shown.Index!=live.LeaderIndex)throw new IOException("操控角色已切换。");
                var result=live.CommitHero(shown,target,clamp,restoring?undo:null);
                undo=restoring?null:shown;
                Display(result,restoring?"已撤销上次修改。":"已应用并核对 "+Names[result.Index]+" 的数值。");
                Refresh(false);
            }catch(Exception ex){hint.Text=ex.Message;}
            finally{timer.Start();}
        }
    }
}
