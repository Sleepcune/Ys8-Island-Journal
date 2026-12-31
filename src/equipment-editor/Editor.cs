using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Diagnostics;
using System.Windows.Threading;
using System.Windows.Controls.Primitives;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Ys8Gear
{
    public partial class Editor : UserControl
    {
        readonly Catalog catalog;
        readonly TextBox search=new TextBox(), str=new TextBox(), def=new TextBox();
        readonly ComboBox filter=new ComboBox();
        readonly ListBox list=new ListBox();
        readonly TextBlock title=Text("",24), info=Text("",13), status=Text("",13), count=Text("",13);
        readonly ComboBox[] types=new ComboBox[6], values=new ComboBox[6];
        readonly Button save=ActionButton("应用更改",true), reset=ActionButton("还原此件",false);
        readonly StackPanel form=new StackPanel();
        readonly Dictionary<int,string> diskDrafts=new Dictionary<int,string>();
        readonly Dictionary<int,string> sessionDrafts=new Dictionary<int,string>();
        readonly DispatcherTimer timer=new DispatcherTimer();
        readonly Button restore=ActionButton("全部还原",false);
        readonly Button[] slots=new Button[5];
        readonly TextBlock player=Text("",20);
        readonly TextBlock mode=Text("",13);
        readonly UniformGrid loadout=new UniformGrid{Rows=1,Columns=5};
        readonly Border banner=Card(new DockPanel());
        LiveGear live;
        bool gameRunning;
        bool connected {get{return live!=null && live.Active;}}
        Dictionary<int,string> drafts {get{return gameRunning?sessionDrafts:diskDrafts;}}
        List<Gear> Items {get{return connected?live.Items:catalog.Items;}}
        int focusedSlot=-1;
        readonly string[] slotNames={"武器","防具","腕具","饰品 Ⅰ","饰品 Ⅱ"};
        Gear selected;
        bool loading;

        static readonly Dictionary<string,SolidColorBrush> palette=new Dictionary<string,SolidColorBrush>();
        static readonly FontFamily headingFace=new FontFamily("Segoe UI Semibold, Microsoft YaHei UI, Microsoft YaHei"),bodyFace=new FontFamily("Segoe UI, Microsoft YaHei UI, Microsoft YaHei");
        [ThreadStatic] static ControlTemplate sharedTemplate;
        internal static SolidColorBrush ColorOf(string hex)
        {
            lock(palette){
                SolidColorBrush brush;
                if(!palette.TryGetValue(hex,out brush)){
                    brush=(SolidColorBrush)new BrushConverter().ConvertFromString(hex);
                    brush.Freeze();palette[hex]=brush;
                }
                return brush;
            }
        }
        internal static TextBlock Text(string text,int size)
        {
            return new TextBlock {Text=text,FontSize=size,TextWrapping=TextWrapping.Wrap,
                FontFamily=size>=20?headingFace:bodyFace,
                FontWeight=size>=17?FontWeights.Bold:FontWeights.Normal,
                Foreground=ColorOf(size>=17?"#173941":"#334F5C"),VerticalAlignment=VerticalAlignment.Center};
        }
        internal static Button ActionButton(string label,bool primary)
        {
            var b=new Button {Content=label,Height=37,Padding=new Thickness(15,0,15,0),
                Background=ColorOf(primary?"#086A68":"#F4F8F8"),Foreground=ColorOf(primary?"#FFFFFF":"#224D57"),
                BorderBrush=ColorOf(primary?"#086A68":"#D7E3E4"),Cursor=System.Windows.Input.Cursors.Hand};
            if(sharedTemplate==null){
            var chrome=new FrameworkElementFactory(typeof(Border));
            chrome.Name="Chrome";
            chrome.SetValue(Border.CornerRadiusProperty,new CornerRadius(7));
            chrome.SetValue(Border.BorderThicknessProperty,new Thickness(1));
            chrome.SetValue(Border.BackgroundProperty,new TemplateBindingExtension(Button.BackgroundProperty));
            chrome.SetValue(Border.BorderBrushProperty,new TemplateBindingExtension(Button.BorderBrushProperty));
            var content=new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(ContentPresenter.HorizontalAlignmentProperty,HorizontalAlignment.Center);
            content.SetValue(ContentPresenter.VerticalAlignmentProperty,VerticalAlignment.Center);
            content.SetValue(ContentPresenter.MarginProperty,new TemplateBindingExtension(Button.PaddingProperty));
            chrome.AppendChild(content);
            sharedTemplate=new ControlTemplate(typeof(Button)){VisualTree=chrome};
            // All buttons share these visual states. Do not add six mouse and
            // enabled-state handlers to each instance, including off-screen rows.
            var hover=new Trigger{Property=UIElement.IsMouseOverProperty,Value=true};
            hover.Setters.Add(new Setter(Border.BorderBrushProperty,ColorOf("#77A9A8"),"Chrome"));
            sharedTemplate.Triggers.Add(hover);
            var focus=new Trigger{Property=UIElement.IsKeyboardFocusWithinProperty,Value=true};
            focus.Setters.Add(new Setter(Border.BorderBrushProperty,ColorOf("#218A9A"),"Chrome"));
            sharedTemplate.Triggers.Add(focus);
            var down=new Trigger{Property=System.Windows.Controls.Primitives.ButtonBase.IsPressedProperty,Value=true};
            down.Setters.Add(new Setter(UIElement.OpacityProperty,.73,"Chrome"));
            sharedTemplate.Triggers.Add(down);
            var disabled=new Trigger{Property=UIElement.IsEnabledProperty,Value=false};
            disabled.Setters.Add(new Setter(UIElement.OpacityProperty,.63,"Chrome"));
            sharedTemplate.Triggers.Add(disabled);
            }
            b.Template=sharedTemplate;
            b.FontFamily=bodyFace;b.FontWeight=primary?FontWeights.SemiBold:FontWeights.Normal;
            ToolTipService.SetInitialShowDelay(b,380);
            return b;
        }
        internal static Border Card(UIElement content)
        {
            return new Border {Child=content,Background=ColorOf("#E9FFFFFF"),BorderBrush=Brushes.White,
                BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(13),Padding=new Thickness(20)};
        }
        static void DockChild(DockPanel panel,FrameworkElement child,Dock side,int bottom)
        {
            DockPanel.SetDock(child,side);
            child.Margin=new Thickness(0,0,0,bottom);
            panel.Children.Add(child);
        }
        internal static Grid Pair(FrameworkElement a,FrameworkElement b,int portion)
        {
            var grid=new Grid {Margin=new Thickness(0,0,0,9)};
            grid.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(portion,GridUnitType.Star)});
            grid.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(12)});
            grid.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(100-portion,GridUnitType.Star)});
            Grid.SetColumn(b,2);
            grid.Children.Add(a);
            grid.Children.Add(b);
            return grid;
        }
        public Editor(Catalog source)
        {
            catalog=source;
            MinWidth=864;MinHeight=565;
            FontFamily=new FontFamily("Microsoft YaHei UI, Microsoft YaHei");
            TextOptions.SetTextFormattingMode(this,TextFormattingMode.Display);
            TextOptions.SetTextRenderingMode(this,TextRenderingMode.ClearType);
            FontSize=15;
            Foreground=ColorOf("#153E60");
            Background=new LinearGradientBrush(Color.FromRgb(162,225,243),Color.FromRgb(213,217,250),35);
            UseLayoutRounding=true;
            using(var style=typeof(Editor).Assembly.GetManifestResourceStream("Fields.xaml"))
                Resources=(ResourceDictionary)System.Windows.Markup.XamlReader.Load(style);
            var root=new DockPanel();
            Content=root;
            var row=(DockPanel)banner.Child;
            var headingBar=new DockPanel();
            DockChild(headingBar,mode,Dock.Right,0);
            headingBar.Children.Add(player);
            DockChild(row,headingBar,Dock.Top,0);
            loadout.Margin=new Thickness(0,10,0,0);
            row.Children.Add(loadout);
            banner.Padding=new Thickness(19,12,19,14);
            DockChild(root,banner,Dock.Top,12);
            for(int i=0;i<5;i++)
            {
                int slot=i;
                var b=ActionButton("",false);
                b.Height=60;
                b.Padding=new Thickness(4,0,4,0);
                b.Margin=new Thickness(i==0?0:4,0,i==4?0:4,0);
                b.Click+=(s,e)=>ChooseWorn(slot);
                slots[i]=b;
                loadout.Children.Add(b);
            }
            var left=new DockPanel{Width=245};
            var heading=new DockPanel();
            DockChild(heading,count,Dock.Right,0);
            heading.Children.Add(Text("装备",23));
            DockChild(left,heading,Dock.Top,15);
            filter.ItemsSource=new[]{"全部分类","武器","防具","腕具","饰品","已修改","待应用","亚特鲁 · 武器","兰可莎 · 武器","萨哈德 · 武器","胡麦尔 · 武器","莉歌塔 · 武器","丹娜 · 武器"};
            filter.SelectedIndex=0;
            DockChild(left,filter,Dock.Top,9);
            var searchBox=new Grid();
            searchBox.Children.Add(search);
            var hint=Text("搜索名称或编号",13);
            hint.IsHitTestVisible=false;
            hint.Margin=new Thickness(11,0,0,0);
            searchBox.Children.Add(hint);
            DockChild(left,searchBox,Dock.Top,12);
            list.BorderThickness=new Thickness(0);
            list.Background=Brushes.Transparent;
            ScrollViewer.SetHorizontalScrollBarVisibility(list,ScrollBarVisibility.Disabled);
            var itemStyle=new Style(typeof(ListBoxItem));
            itemStyle.Setters.Add(new Setter(Control.PaddingProperty,new Thickness(7,8,0,8)));
            list.ItemContainerStyle=itemStyle;
            left.Children.Add(list);
            var sidebar=Card(left);
            sidebar.Margin=new Thickness(0,0,14,0);
            DockPanel.SetDock(sidebar,Dock.Left);
            root.Children.Add(sidebar);
            var right=new DockPanel();
            var buttons=new DockPanel();
            DockPanel.SetDock(restore,Dock.Left);
            buttons.Children.Add(restore);
            var actions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
            reset.Margin=new Thickness(0,0,10,0);
            actions.Children.Add(reset);
            actions.Children.Add(save);
            buttons.Children.Add(actions);
            DockChild(right,buttons,Dock.Bottom,0);
            DockChild(right,status,Dock.Bottom,12);
            var scroll=new ScrollViewer{Content=form,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            right.Children.Add(scroll);
            root.Children.Add(Card(right));
            var header=new DockPanel();
            DockPanel.SetDock(pasteBuild,Dock.Right);
            DockPanel.SetDock(copyBuild,Dock.Right);
            copyBuild.Margin=new Thickness(0,0,8,0);
            header.Children.Add(pasteBuild);
            header.Children.Add(copyBuild);
            header.Children.Add(title);
            form.Children.Add(header);
            copyBuild.Click+=(o,e)=>Transfer(false);
            pasteBuild.Click+=(o,e)=>Transfer(true);
            info.Margin=new Thickness(0,4,0,10);
            form.Children.Add(info);
            BuildWeapons();
            form.Children.Add(Pair(Text("攻击  STR",14),Text("防御  DEF",14),50));
            form.Children.Add(Pair(str,def,50));
            var effectTitle=Text("特殊效果",18);
            effectTitle.Margin=new Thickness(0,11,0,12);
            form.Children.Add(effectTitle);
            for(int i=0;i<6;i++)
            {
                int slot=i;
                types[i]=new ComboBox {DisplayMemberPath="Value",SelectedValuePath="Key",MaxDropDownHeight=320};
                values[i]=new ComboBox {DisplayMemberPath="Value",SelectedValuePath="Key"};
                types[i].SelectionChanged+=(s,e)=>SetLevels(slot);
                values[i].SelectionChanged+=(s,e)=>Changed();
                form.Children.Add(Pair(types[i],values[i],60));
            }
            str.TextChanged+=(s,e)=>Changed();
            def.TextChanged+=(s,e)=>Changed();
            search.TextChanged+=(s,e)=>{
                hint.Visibility=search.Text.Length==0?Visibility.Visible:Visibility.Hidden;
                Filter();
            };
            filter.SelectionChanged+=(s,e)=>Filter();
            list.SelectionChanged+=(s,e)=>{
                if(loading)return;
                focusedSlot=-1;
                SelectItem(list.SelectedItem as Gear);
            };
            save.Click+=(s,e)=>Apply(false,false);
            reset.Click+=(s,e)=>Apply(true,false);
            restore.Click+=(s,e)=>Apply(true,true);
            timer.Interval=TimeSpan.FromMilliseconds(450);
            timer.Tick+=(s,e)=>RefreshGame(false);
            IsVisibleChanged+=(s,e)=>{
                if(IsVisible){RefreshGame(!initialized);initialized=true;timer.Start();}
                else timer.Stop();
            };
            RefreshGame(true);
        }
        bool initialized;
        const string Caption="装备属性";
        internal bool Pending{get{return diskDrafts.Count+sessionDrafts.Count>0;}}
        internal void Finish(){timer.Stop();if(live!=null)live.Dispose();}
        internal static string Character(Gear weapon)
        {
            switch(weapon.Data[5])
            {
                case "EQ_WP_SWORD":return "亚特鲁";
                case "EQ_WP_RAPIER":return "兰可莎";
                case "EQ_WP_ANCHOR":return "萨哈德";
                case "EQ_WP_SPEAR":return "胡麦尔";
                case "EQ_WP_MACE":return "莉歌塔";
                case "EQ_WP_HALBERT":return "丹娜";
                default:return "当前角色";
            }
        }
        void Highlight()
        {
            if(!connected)return;
            for(int i=0;i<5;i++)
            {
                bool chosen=selected!=null && live.Worn[i]==selected.Id;
                slots[i].Background=ColorOf(chosen?"#D4F4F4":"#F7FCFF");
                slots[i].BorderBrush=ColorOf(chosen?"#239B9F":"#B1D6E6");
            }
        }
        void ChooseWorn(int slot)
        {
            if(!connected)return;
            int id=live.Worn[slot];
            var item=Items.Find(g=>g.Id==id);
            if(item==null)return;
            focusedSlot=slot;
            loading=true;
            search.Clear();
            filter.SelectedIndex=0;
            loading=false;
            selected=item;
            Filter();
        }
        void RefreshGame(bool force)
        {
            bool wasConnected=connected;
            bool runningBefore=gameRunning;
            int chosen=selected==null?0:selected.Id;
            string error=null;
            bool changed=force;
            try
            {
                if(live!=null && !live.Alive)
                {
                    live.Dispose();
                    live=null;
                    changed=true;
                }
                if(live==null)
                {
                    var games=Process.GetProcessesByName("ys8");
                    gameRunning=games.Length>0;
                    try
                    {
                        if(games.Length>1)throw new IOException("检测到多份游戏，请只保留一份。");
                        if(gameRunning)live=new LiveGear(games[0],catalog);
                    }
                    finally{foreach(var game in games)game.Dispose();}
                }
                if(live!=null)changed=live.Poll() || changed;
            }
            catch(Exception ex)
            {
                gameRunning=true;
                error=ex.Message;
                changed=changed || wasConnected || mode.Text!=error;
            }
            if(!changed && runningBefore==gameRunning && wasConnected==connected){
                if(connected && selected!=null && selected.Weapon && (candidate==null || live.WeaponChanged(candidate)))WeaponStatus();
                return;
            }
            UpdateLoadout(wasConnected,chosen,error);
        }
        void UpdateLoadout(bool wasConnected,int chosen,string error)
        {
            if(!connected)lastSwap=null;
            loadout.Visibility=connected?Visibility.Visible:Visibility.Collapsed;
            restore.IsEnabled=!gameRunning || connected;
            form.IsEnabled=restore.IsEnabled;
            mode.Foreground=ColorOf(connected?"#00746F":"#34546A");
            save.Content=gameRunning?"实时应用":"保存到游戏";
            restore.Content=gameRunning?"还原属性":"全部还原";
            if(!connected)
            {
                player.Text=gameRunning?"等待读档":"离线编辑";
                mode.Text=error??(gameRunning?"进入可操作场景后自动连接":"修改会保存在游戏目录");
                focusedSlot=-1;
            }
            else
            {
                player.Text=Character(Items.First(g=>g.Id==live.Worn[0]))+"  ·  当前装备";
                mode.Text="●  实时连接    /    属性仅本次有效";
                for(int i=0;i<5;i++)
                {
                    var item=Items.Find(g=>g.Id==live.Worn[i]);
                    var stack=new StackPanel();
                    stack.Children.Add(Text(slotNames[i],12));
                    string name=item==null?"未装备":item.Name+(item.Weapon && item.Data[4]!="0"?"  +"+item.Data[4]:"");
                    var line=Text(name,15);
                    line.FontWeight=FontWeights.Medium;
                    line.TextWrapping=TextWrapping.NoWrap;
                    line.TextTrimming=TextTrimming.CharacterEllipsis;
                    line.Foreground=ColorOf("#183D51");
                    stack.Children.Add(line);
                    slots[i].Content=stack;
                    slots[i].ToolTip=item==null?null:item.Label;
                    slots[i].IsEnabled=item!=null;
                }
                if(!wasConnected || focusedSlot>=0)
                {
                    if(focusedSlot<0 || live.Worn[focusedSlot]<=0)focusedSlot=0;
                    ChooseWorn(focusedSlot);
                    return;
                }
            }
            selected=Items.Find(g=>g.Id==chosen);
            Filter();
        }
        void Filter()
        {
            if(loading)return;
            string query=search.Text.Trim();
            var items=Items.Where(g=>(filter.SelectedIndex==0 || g.Category==(string)filter.SelectedItem ||
                    (filter.SelectedIndex>=7 && WeaponSwap.Owner(g)==filter.SelectedIndex-7) || (filter.SelectedIndex==5 && g.Modified) || (filter.SelectedIndex==6 && drafts.ContainsKey(g.Id))) && g.Label.Contains(query)).ToList();
            loading=true;
            list.ItemsSource=items;
            list.SelectedItem=items.Contains(selected)?selected:items.FirstOrDefault();
            count.Text=items.Count+" 件";
            loading=false;
            SelectItem(list.SelectedItem as Gear);
            if(selected!=null)list.ScrollIntoView(selected);
        }
        void SetLevels(int i)
        {
            if(types[i].SelectedItem==null)return;
            string key=((KeyValuePair<string,string>)types[i].SelectedItem).Key;
            int[] levels=Effects.Levels[key];
            var options=levels.Where(n=>n>=0 || Enumerable.Range(0,6).Any(j=>selected.Original[17+j*2]=="-1" && selected.Original[16+j*2]==key))
                .Select(n=>new KeyValuePair<int,string>(n,Effects.Level(key,n))).ToArray();
            values[i].ItemsSource=options;
            values[i].SelectedIndex=0;
            values[i].IsEnabled=options.Length>1;
            Changed();
        }
        void SelectItem(Gear g)
        {
            selected=g;
            copyBuild.Visibility=pasteBuild.Visibility=g!=null && g.Weapon?Visibility.Visible:Visibility.Collapsed;
            pasteBuild.IsEnabled=copied!=null;
            WeaponStatus();
            Highlight();
            form.Visibility=g==null?Visibility.Collapsed:Visibility.Visible;
            save.IsEnabled=reset.IsEnabled=false;
            if(g==null){status.Text="没有匹配的装备";return;}
            loading=true;
            string draft;
            var data=drafts.TryGetValue(g.Id,out draft)?draft.Split('\t'):g.Data;
            title.Text=g.Name+(g.Weapon && g.Data[4]!="0"?"  +"+g.Data[4]:"");
            info.Text=g.Category+"   /   "+g.Id+"      原始属性   "+g.Original[2];
            str.MaxLength=5;
            def.MaxLength=5;
            str.Text=data[g.StrIndex];
            def.Text=data[g.StrIndex+1];
            for(int i=0;i<6;i++)
            {
                bool reserved=g.Original[16+2*i]=="ZOKU_SCRAPENABLE";
                types[i].IsEnabled=!reserved;
                types[i].ItemsSource=Effects.Labels.Where(p=>(p.Key=="ZOKU_SCRAPENABLE")==reserved).ToArray();
                types[i].SelectedValue=data[16+2*i];
                SetLevels(i);
                int raw=int.Parse(data[17+2*i]);
                values[i].SelectedValue=data[16+2*i]=="ZOKU_ABILITY_DROPUP" && raw>100?100:raw;
            }
            loading=false;
            Changed();
        }
        void Changed()
        {
            if(loading || selected==null)return;
            var g=selected;
            var copy=(string[])g.Data.Clone();
            copy[g.StrIndex]=str.Text;
            copy[g.StrIndex+1]=def.Text;
            for(int i=0;i<6;i++)
            {
                if(types[i].SelectedItem==null || values[i].SelectedItem==null)return;
                copy[16+2*i]=((KeyValuePair<string,string>)types[i].SelectedItem).Key;
                copy[17+2*i]=((KeyValuePair<int,string>)values[i].SelectedItem).Key.ToString();
            }
            if(copy.SequenceEqual(g.Data))drafts.Remove(g.Id);
            else drafts[g.Id]=String.Join("\t",copy);
            save.IsEnabled=drafts.ContainsKey(g.Id);
            reset.IsEnabled=g.Modified || save.IsEnabled;
            if(gameRunning && !connected)
            {
                save.IsEnabled=reset.IsEnabled=false;
                status.Text="读档后可编辑当前装备。";
                return;
            }
            status.Text=(drafts.Count>0?drafts.Count+" 件待应用   ·   ":"")+
                (connected?"同编号装备共享改动，重启游戏后失效。":"同编号装备共享改动，下次启动生效。");
        }
        void Apply(bool restore,bool all)
        {
            try
            {
                bool realtime=connected;
                var currentGame=live;
                if(gameRunning && !realtime)return;
                if(all)
                {
                    string prompt=realtime?"还原本次的装备属性并清空实时草稿？换装需另点「撤销换装」。":"还原所有装备，并放弃未应用的修改？";
                    if(MessageBox.Show(Window.GetWindow(this),prompt,Caption,
                        MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
                    if(realtime!=connected || (realtime && live!=currentGame))return;
                    if(realtime)live.Apply(null,null);
                    else catalog.Restore();
                    drafts.Clear();
                    Filter();
                    status.Text="全部装备已还原。";
                    return;
                }
                var g=selected;
                if(g==null)return;
                if(restore)
                {
                    if(g.Modified)
                    {
                        if(realtime)live.Apply(g,g.Original);
                        else catalog.Save(g,g.Original);
                    }
                }
                else
                {
                    int attack,defense;
                    if(!int.TryParse(str.Text,out attack)||!int.TryParse(def.Text,out defense))
                        throw new InvalidDataException("攻击和防御请填写整数。");
                    var keys=types.Select(c=>(string)c.SelectedValue).ToArray();
                    var levels=values.Select(c=>(int)c.SelectedValue).ToArray();
                    var updated=g.Edit(attack,defense,keys,levels);
                    if(realtime)live.Apply(g,updated);
                    else catalog.Save(g,updated);
                }
                drafts.Remove(g.Id);
                Filter();
                status.Text=g.Name+(restore?" 已还原。":realtime?" 已实时应用。":" 已保存，下次启动游戏生效。")+
                    (drafts.Count>0?"  另有 "+drafts.Count+" 件待应用。":"");
            }
            catch(Exception ex)
            {
                if(ex is IOException)RefreshGame(true);
                MessageBox.Show(Window.GetWindow(this),ex.Message,Caption,MessageBoxButton.OK,MessageBoxImage.Warning);
            }
        }
        [STAThread]
        public static void Main(string[] args)
        {
            bool observe=args.Length==1 && args[0]=="--observe";
            string restart=null;
            bool offline=args.Length==1 && args[0]=="--offline";
            bool quick=args.Length==1 && args[0]=="--quick";
            int route=Workshop.Route(args.Length==1?args[0]:"--home");
            const string title="伊苏 VIII 修改器";
            bool first;
            using(var single=new Mutex(true,offline?null:@"Local\Ys8WorkshopR56",out first))
            {
                if(!first){if(observe)MessageBox.Show("请在已打开的修改器中切换到只读游览。",title);else if(!quick)Workshop.Forward(route);return;}
                try
                {
                    var root=Directory.GetParent(AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\')).FullName;
                    if(!File.Exists(Path.Combine(root,"ys8.exe")))throw new IOException("请将整个修改器文件夹放进含有 ys8.exe 的游戏目录，然后重新打开。");
                    // Avoid a separate graphics context for this mostly static utility.
                    if(Environment.GetEnvironmentVariable("YS8_WORKSHOP_GPU")!="1")
                        System.Windows.Media.RenderOptions.ProcessRenderMode=System.Windows.Interop.RenderMode.SoftwareOnly;
                    var app=new Application();
                    if(!offline && !observe)KeyTransfer.Start();
                    var source=new Catalog(root);
                    if(offline){
                        app.Run(new Workshop(source,8,false,true));
                    }else if(quick){
                        var w=new Workshop(source){ShowActivated=false,ShowInTaskbar=false,WindowState=WindowState.Minimized};
                        w.Loaded+=(o,e)=>w.Dispatcher.BeginInvoke(new Action(w.QuickStart));
                        app.Run(w);
                    }else {
                        var window=new Workshop(source,observe?16:route,!observe,false,observe);
                        if(!observe)window.ContentRendered+=(s,e)=>window.WindowReady();
                        app.Run(window);
                    if(window.RestartOther)restart=observe?"--home":"--observe";
                    }
                }
                catch(Exception e){MessageBox.Show(e.Message,title);}
            }
            if(restart!=null)try{
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo{
                    FileName=System.Reflection.Assembly.GetExecutingAssembly().Location,Arguments=restart,
                    UseShellExecute=false,WorkingDirectory=AppDomain.CurrentDomain.BaseDirectory});
            }catch(Exception e){MessageBox.Show(e.Message,title);}
        }
    }
}
