using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
namespace Ys8Gear {
 internal sealed partial class TrialWindow:UserControl {
    readonly string root;
    readonly Func<LiveGear> game;
    readonly DispatcherTimer timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(65)};
    readonly Button[] tabs=new Button[6];
    readonly string[] labels={"一门   08","二门   09","三门   16","四门   07","五门   40","单 Boss 练习"};
    readonly TrialRun all;
    internal TrialRun Run;
    readonly TextBlock title=Editor.Text("",23),count=Editor.Text("",14),clock=Editor.Text("",39),hint=Editor.Text("",13),status=Editor.Text("",13),
        best=Editor.Text("",19),score=Editor.Text("",24),total=Editor.Text("",19),caption=Editor.Text("",16),miniTitle=Editor.Text("",14),miniClock=Editor.Text("",20);
    readonly CheckBox damage=Option("无伤"),drug=Option("禁药食"),solo=Option("单人"),keys=Option("F5 记胜   /   Shift + F5 失败"),auto=Option("跟随计时战");
    readonly CheckBox preview=Option("临时练习未开放首领");
    readonly CheckBox pauseFive=Option("每五胜休整"),loop=Option("手动记败后立即重新计时");
    readonly Button main=Editor.ActionButton("开始挑战",true),fail=Editor.ActionButton("失败",false),compact=Editor.ActionButton("迷你计时",false),
        history=Editor.ActionButton("战绩",false),relay=Editor.ActionButton("接续资源",false),rest=Editor.ActionButton("休整接续",false);
    readonly ListBox battles=new ListBox{Background=Brushes.Transparent,BorderThickness=new Thickness(0),HorizontalContentAlignment=HorizontalAlignment.Stretch};
    readonly ComboBox boss=new ComboBox{MaxDropDownHeight=330};
    readonly ProgressBar bar=new ProgressBar{Height=5,Minimum=0,Foreground=Editor.ColorOf("#008F8A"),Background=Editor.ColorOf("#D5E9F0"),BorderThickness=new Thickness(0)};
    Window mini;
    readonly List<TrialRecord> records=new List<TrialRecord>();
    int practice=-1,rank=-1,mode=-1,stable,previous,automatic,zeroes;
    bool saved,showRecords,keyDown,waiting,manual,readError;
    DateTime next;
    string reason="",notice="";
    TrialFrame last,carry;
    LiveGear connection;
    int[] custom;
    readonly Button design=Editor.ActionButton("编排连战",false),medals=Editor.ActionButton("勋章",false);
    string Route{get{return custom!=null?"C"+String.Join("-",Run.Ids):practice<0?"G"+Run.Gate:"P"+practice;}}
    int Rules{get{return (damage.IsChecked==true?1:0)+(drug.IsChecked==true?2:0)+(solo.IsChecked==true?4:0);}}
    string Records{get{return Path.Combine(root,@"Ys8-ModProject\equipment\trials-r37.tsv");}}
    static CheckBox Option(string text){return new CheckBox{Content=text,VerticalContentAlignment=VerticalAlignment.Center,MinHeight=25};}
    static string Time(TimeSpan value){return ((int)value.TotalMinutes).ToString("00")+value.ToString(@"\:ss\.ff");}
    static string T(long n){return Time(TimeSpan.FromTicks(n));}
    static void Add(DockPanel p,FrameworkElement c,Dock side,int gap=0){
        DockPanel.SetDock(c,side);c.Margin=new Thickness(0,0,0,gap);p.Children.Add(c);
    }
    static UniformGrid Line(params FrameworkElement[] elements){
        var g=new UniformGrid{Rows=1,Columns=elements.Length};
        foreach(var x in elements){x.Margin=new Thickness(3,0,3,0);g.Children.Add(x);}return g;
    }
    static Border Stat(string name,TextBlock val,string color){
        val.Foreground=Editor.ColorOf(color);
        var s=new StackPanel();s.Children.Add(Editor.Text(name,12));s.Children.Add(val);
        var c=Editor.Card(s);c.Padding=new Thickness(16,8,12,8);return c;
    }
    internal TrialWindow(Window owner,string folder,Func<LiveGear> source){
        root=folder;game=source;
        FontFamily=owner.FontFamily;FontSize=14;Foreground=owner.Foreground;Resources=owner.Resources;
        Background=Brushes.Transparent;
        UseLayoutRounding=true;
        all=new TrialRun(root,4);
        try{
            records.AddRange(TrialRecord.Read(Records.Replace("r37.tsv","r36.tsv")));
            records.AddRange(TrialRecord.Read(Records));
        }catch(IOException){readError=true;}catch(UnauthorizedAccessException){readError=true;}
        var page=new DockPanel{Margin=new Thickness(0),MinWidth=798,MinHeight=530};
        var view=new ScrollViewer{Content=page,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        view.SizeChanged+=(s,e)=>{page.Width=Math.Max(798,view.ActualWidth-2);page.Height=Math.Max(530,view.ActualHeight-2);};Content=view;
        var head=new DockPanel();
        Add(head,compact,Dock.Right);Add(head,medals,Dock.Right);Add(head,design,Dock.Right);
        design.Margin=medals.Margin=new Thickness(0,0,8,0);
        design.Click+=(s,e)=>BuildRoute();medals.Click+=(s,e)=>ShowMedals();Add(head,Editor.Text("海岛试炼",26),Dock.Left);
        var sub=Editor.Text("     /     塞连岛    ·    首领挑战",14);sub.Foreground=Editor.ColorOf("#417692");head.Children.Add(sub);
        Add(page,head,Dock.Top,14);
        for(int i=0;i<6;i++){
            int k=i;tabs[k]=Editor.ActionButton(labels[k],false);tabs[k].Padding=new Thickness(5,0,5,0);
            tabs[k].Click+=(s,e)=>{if(!Run.Active)Choose(k);};
        }
        Add(page,Line(tabs),Dock.Top,12);
        Add(page,Line(Stat("个人最佳",best,"#006D84"),Stat("通关  /  尝试",total,"#264C79"),Stat("最近评价",score,"#A3641A")),Dock.Top,14);
        score.ToolTip="首胜 A，追平或刷新最佳 S，慢 10% 以内 A，慢 25% 以内 B，其余 C。";
        var side=new StackPanel();
        clock.FontFamily=new FontFamily("Cascadia Mono, Consolas");clock.Foreground=Editor.ColorOf("#007B85");
        boss.ItemsSource=all.Names.Select((x,i)=>(i+1).ToString("00")+"    "+x).ToArray();boss.SelectedIndex=0;
        boss.SelectionChanged+=(s,e)=>{if(Run!=null && !Run.Active && practice>=0)Choose(5);};
        var buttons=new DockPanel();fail.Width=80;Add(buttons,fail,Dock.Right);main.Margin=new Thickness(0,0,8,0);buttons.Children.Add(main);
        var supplies=Line(relay,rest);
        relay.ToolTip="进入下一场计时战后，沿用上场操控角色的 HP、SP 和药食。";
        rest.ToolTip="每五胜可在下一场恢复 HP、SP，沿用上一场药食。";
        foreach(var el in new FrameworkElement[]{count,boss,title,bar,clock,preview,launch,buttons,Line(damage,drug,solo),Line(auto,pauseFive),keys,loop,supplies,status,hint}){
            el.Margin=new Thickness(0,0,0,6);side.Children.Add(el);
        }
        var right=Editor.Card(new ScrollViewer{Content=side,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        right.Width=335;right.Margin=new Thickness(14,0,0,0);DockPanel.SetDock(right,Dock.Right);page.Children.Add(right);
        var left=new DockPanel();var top=new DockPanel();Add(top,history,Dock.Right);top.Children.Add(caption);
        Add(left,top,Dock.Top,9);
        ScrollViewer.SetHorizontalScrollBarVisibility(battles,ScrollBarVisibility.Disabled);
        left.Children.Add(battles);page.Children.Add(Editor.Card(left));
        history.Click+=(s,e)=>{showRecords=!showRecords;Refresh();};
        foreach(var cb in new[]{damage,drug,solo})cb.Click+=(s,e)=>Refresh();
        auto.Click+=(s,e)=>{last=null;Run.Forget();stable=0;Refresh();};
        launch.Click+=(s,e)=>Launch();
        main.Click+=(s,e)=>Advance();fail.Click+=(s,e)=>Lose("手动结束");
        compact.Click+=(s,e)=>ToggleMini();relay.Click+=(s,e)=>Transfer(false);rest.Click+=(s,e)=>Transfer(true);
        UpdateBinding();Choose(4);timer.Tick+=(s,e)=>Tick();Loaded+=(s,e)=>CheckTimer();
        IsVisibleChanged+=(s,e)=>CheckTimer();
        keys.Checked+=(s,e)=>CheckTimer();keys.Unchecked+=(s,e)=>CheckTimer();
    }
    internal void Finish(){StopDrive();timer.Stop();if(mini!=null)mini.Close();}
    string CustomPath{get{return Path.Combine(root,@"Ys8-ModProject\equipment\trial-order.txt");}}
    internal void UseCustom(int[] order){
        var run=new TrialRun(all,order);
        Choose(4);custom=order.ToArray();Run=run;
        foreach(var b in tabs){b.Background=Editor.ColorOf("#EDFAFF");b.Foreground=Editor.ColorOf("#174869");}
        Refresh();
    }
    Window Extra(string name,int width,int height){
        return new Window{Title=name,Owner=Window.GetWindow(this),WindowStartupLocation=WindowStartupLocation.CenterOwner,Resources=Resources,
            Background=Editor.ColorOf("#E2F5FA"),FontFamily=FontFamily,FontSize=14,Foreground=Foreground,Width=Math.Min(width,SystemParameters.WorkArea.Width),
            Height=Math.Min(height,SystemParameters.WorkArea.Height),MinWidth=500,MinHeight=350};
    }
    void BuildRoute(){
        if(Run.Active)return;
        var w=Extra("编排连战",748,590);
        var pane=new DockPanel{Margin=new Thickness(18)};w.Content=pane;
        var pool=new ListBox();
        var chosen=new ListBox();
        var order=new List<int>();
        if(custom!=null)order.AddRange(custom);
        else if(File.Exists(CustomPath))try{
            var savedOrder=File.ReadAllText(CustomPath).Split(',').Select(int.Parse).ToArray();
            if(savedOrder.Length>=2 && savedOrder.Length<=40 && savedOrder.Distinct().Count()==savedOrder.Length && savedOrder.All(i=>i>=0 && i<40))order.AddRange(savedOrder);
        }catch(Exception){}
        string[] names=all.Names.Select((n,i)=>(i+1).ToString("00")+"    "+n).ToArray();
        pool.ItemsSource=names;
        var text=Editor.Text("",14);
        Action<int> render=n=>{
            chosen.ItemsSource=order.Select((i,j)=>(j+1).ToString("00")+"    "+all.Names[i]).ToArray();
            chosen.SelectedIndex=Math.Min(n,order.Count-1);text.Text="已选  "+order.Count+" / 40     ·     双击添加或移除，未开放场次需勾选临时练习";
            if(chosen.SelectedIndex>=0)chosen.ScrollIntoView(chosen.SelectedItem);
        };
        Func<string,Action,Button> btn=(label,action)=>{var b=Editor.ActionButton(label,false);b.Padding=new Thickness(5,0,5,0);b.Click+=(s,e)=>action();return b;};
        Action add=()=>{int i=pool.SelectedIndex;if(i>=0 && !order.Contains(i)){order.Add(i);render(order.Count-1);}};
        Action remove=()=>{int i=chosen.SelectedIndex;if(i>=0){order.RemoveAt(i);render(i);}};
        Action<int> move=step=>{int i=chosen.SelectedIndex;if(i<0 || i+step<0 || i+step>=order.Count)return;
            int k=order[i];order.RemoveAt(i);order.Insert(i+step,k);render(i+step);};
        var rng=new Random();
        Action<int> shuffle=n=>{
            if(n!=0){order.Clear();order.AddRange(Enumerable.Range(0,40).OrderBy(i=>rng.Next()).Take(n));}
            else if(order.Count>1)for(int k=order.Count-1;k>0;k--){int j=rng.Next(k+1),t=order[k];order[k]=order[j];order[j]=t;}
            render(0);
        };
        pool.MouseDoubleClick+=(s,e)=>add();chosen.MouseDoubleClick+=(s,e)=>remove();
        Add(pane,Editor.Text("自选连战",23),Dock.Top,12);
        Add(pane,text,Dock.Top,12);
        var apply=Editor.ActionButton("保存并使用",true);
        apply.Click+=(s,e)=>{
            try{
                if(order.Count<2)throw new IOException("至少选择两个首领。");
                Directory.CreateDirectory(Path.GetDirectoryName(CustomPath));File.WriteAllText(CustomPath,String.Join(",",order));
                UseCustom(order.ToArray());w.Close();
            }catch(Exception ex){text.Text=ex.Message;}
        };
        Add(pane,Line(btn("随机 5 场",()=>shuffle(5)),btn("随机 10 场",()=>shuffle(10)),btn("打乱已选",()=>shuffle(0)),
            btn("清空",()=>{order.Clear();render(-1);}),apply),Dock.Bottom);
        Add(pane,Line(btn("添加",add),btn("移除",remove),btn("上移",()=>move(-1)),btn("下移",()=>move(1))),Dock.Bottom,9);
        var lists=Line(pool,chosen);lists.Margin=new Thickness(0,0,0,12);pane.Children.Add(lists);
        render(0);w.ShowDialog();
    }
    internal FrameworkElement MedalPage(){
        var stack=new StackPanel{Margin=new Thickness(18)};
        stack.Children.Add(Editor.Text("海岛勋章",24));
        var note=Editor.Text("按本机战绩统计，包含手动记胜。自动栏仅计全程自动记录。",13);note.Margin=new Thickness(0,8,0,14);stack.Children.Add(note);
        Action<string,string,Func<TrialRecord,bool>> medal=(title,detail,test)=>{
            var wins=records.Where(x=>x.Won && test(x)).ToList();
            int verified=wins.Count(x=>x.Source=="自动 "+x.Wins+" 战");
            var body=new StackPanel();body.Children.Add(Editor.Text(title,17));body.Children.Add(Editor.Text(detail,13));
            var state=Editor.Text(wins.Count==0?"未获得":"通关 "+wins.Count+"   ·   自动 "+verified,14);
            state.Foreground=Editor.ColorOf(wins.Count==0?"#607B8D":"#007874");state.HorizontalAlignment=HorizontalAlignment.Right;
            var row=Editor.Card(Line(body,state));row.Padding=new Thickness(14,10,14,10);row.Margin=new Thickness(0,0,0,8);stack.Children.Add(row);
        };
        for(int i=0;i<5;i++){int k=i;medal(new[]{"潮声","林间","远峰","星灯","海岛之冠"}[k],"通过"+labels[k].Split(' ')[0],x=>x.Route=="G"+k && x.Wins==TrialRun.Lengths[k]);}
        medal("独行","单人通过连战",x=>x.Wins>1 && (x.Rules&4)!=0);
        medal("无瑕","无伤通过连战",x=>x.Wins>1 && (x.Rules&1)!=0);
        medal("坚守","禁药食通过连战",x=>x.Wins>1 && (x.Rules&2)!=0);
        medal("领航","完成一条自选路线",x=>x.Route.StartsWith("C"));
        return new ScrollViewer{Content=stack,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
    }
    void ShowMedals(){var w=Extra("海岛勋章",565,660);w.Content=MedalPage();w.ShowDialog();}
    void Choose(int i){
        custom=null;linked=inBattle=endEvent=false;StopDrive();practice=i==5?boss.SelectedIndex:-1;
        Run=new TrialRun(root,i==5?4:i,practice);
        for(int j=0;j<tabs.Length;j++){
            tabs[j].Background=Editor.ColorOf(i==j?"#076D87":"#EDFAFF");
            tabs[j].Foreground=i==j?Brushes.White:Editor.ColorOf("#174869");
        }
        pauseFive.Visibility=i==5?Visibility.Collapsed:Visibility.Visible;
        loop.Visibility=boss.Visibility=i==5?Visibility.Visible:Visibility.Collapsed;
        rank=mode=-1;carry=last=null;notice=reason="";showRecords=i==5;waiting=saved=false;Refresh();
    }
    void Begin(){
        StopDrive();linked=inBattle=endEvent=false;
        Run.Begin();manual=saved=false;automatic=stable=previous=zeroes=0;last=carry=null;
        rank=mode=-1;notice=reason="";waiting=auto.IsChecked==true;
        if(waiting)Run.Watch.Reset();
        showRecords=practice>=0;Refresh();
    }
    void Advance(){
        if(DateTime.UtcNow<next)return;
        next=DateTime.UtcNow.AddMilliseconds(470);
        if(!Run.Active){Begin();return;}
        if(step!=0)return;
        if(waiting){waiting=false;Run.Watch.Restart();manual=true;Refresh();return;}
        StopDrive();inBattle=false;carry=last;last=null;manual=true;Run.Pass();
        if(linked && Run.Active && (Run.Index%5!=0 || pauseFive.IsChecked!=true))QueueRace();Changed();
    }
    void Lose(string why){
        if(!Run.Active)return;
        if(waiting && Run.Index==0){if(custom!=null)UseCustom(custom);else Choose(practice<0?Run.Gate:5);return;}
        StopDrive();inBattle=false;reason=why;Run.Fail();Changed();
        if(practice>=0 && loop.IsChecked==true && why=="手动结束"){
            Begin();waiting=false;Run.Watch.Restart();manual=true;notice="已记失败并重新计时，请在游戏重试。";Refresh();
        }
    }
    void Transfer(bool heal){
        if(!Run.Active || carry==null || (heal && Run.Index%5!=0))return;
        try{
            var live=game();if(live==null || live!=connection)throw new IOException("请先连接游戏。");
            live.Relay(carry,Run.Ids[Run.Index],heal);carry=null;last=null;notice=heal?"已休整并接续":"已沿用上一战资源";
        }catch(Exception e){notice=e.Message;}
        Refresh();
    }
    void CheckTimer(){
        if(Run.Active || keys.IsChecked==true || heldKey || step!=0)timer.Start();else timer.Stop();
    }
    void Tick(){
        CheckTimer();
        clock.Text=Time(Run.Watch.Elapsed);
        if(mini!=null)MiniText();
        bool down=keys.IsChecked==true && BindingKeys.Held(10);
        var live=game();
        if(down && !keyDown && live!=null && live.InFront() && !Workshop.Down(17) && !Workshop.Down(18) && !Workshop.Down(91) && !Workshop.Down(92)){
            if(Workshop.Down(16))Lose("手动结束");else Advance();
        }
        keyDown=down;
        if(heldKey || step!=0){
            try{Drive(live);}catch(Exception ex){StopDrive();notice=ex.Message;Refresh();}
        }
        if(!Run.Active || auto.IsChecked!=true)return;
        if(connection!=live){
            if(connection!=null){StopDrive();inBattle=false;linked=false;last=carry=null;stable=zeroes=0;notice="连接已变化，请手动核对。";Refresh();}
            connection=live;
        }
        try{
            if(live!=null && live.Alive)FollowResult(live);
            if(!Run.Active)return;
            var f=live==null?null:live.TrialRead();
            if(f==null){stable=zeroes=0;status.Text="等候目标计时战  ·  可手动确认";return;}
            stable=previous==f.Stage?Math.Min(3,stable+1):1;previous=f.Stage;
            if(stable>=2)Observe(f);
        }catch(Exception){stable=0;status.Text="识别暂停  ·  请核对场次";}
    }
    internal void Observe(TrialFrame f){
        if(!Run.Active)return;
        int target=Run.Ids[Run.Index];
        if(f.Stage!=target){
            if(last!=null && last.Rush && f.Rush && last.World==f.World && f.Retry>last.Retry){Lose("车轮战重试");return;}
            if(last==null || !f.Rush || !last.Rush || last.Stage!=target || last.World!=f.World || f.Retry!=last.Retry ||
                f.Rank!=last.Rank || f.Mode!=last.Mode || Run.Index+1>=Run.Ids.Length || f.Stage!=Run.Ids[Run.Index+1]){
                zeroes=0;last=null;status.Text="场次不符  ·  请在游戏选择目标首领";return;
            }
            automatic++;carry=last;last=null;Run.Pass();next=DateTime.UtcNow.AddSeconds(1);Changed();
        }
        if(linked && !inBattle && driver==game()){inBattle=true;notice="";Refresh();}
        if(waiting){waiting=false;Run.Watch.Restart();}
        if(rank==-1){rank=f.Rank;mode=f.Mode;Refresh();}
        else if(rank!=f.Rank || mode!=f.Mode){rank=mode=-2;manual=true;}
        string issue=f.RuleBreak(last,Rules);
        if(issue!=null){Lose(issue);return;}
        zeroes=f.Wiped?zeroes+1:0;
        if(zeroes>=5){Lose(f.Mode==2?"单人倒下":"全员倒下");return;}
        last=f;status.Text=(f.Rush?"车轮战":"计时战")+"   ·   "+Mode(f.Rank,f.Mode)+"   ·   HP "+((int)f.Hp);
    }
    static string Mode(int r,int m){
        if(r<0 || r>4 || m<0 || m>3)return r==-2?"混合":"自报";
        return new[]{"简单","普通","困难","噩梦","地狱"}[r]+" / "+new[]{"三人","双人","单人","丹娜"}[m];
    }
    IEnumerable<TrialRecord> Group(){return records.Where(x=>x.Route==Route && x.Rules==Rules && x.Rank==rank && x.Mode==mode);}
    long Best(){return Group().Where(r=>r.Won).Select(r=>r.Ticks).DefaultIfEmpty(0).Min();}
    void Changed(){
        if(!Run.Active && !saved && (Run.Complete || Run.Failed)){
            saved=true;long t=Run.Watch.Elapsed.Ticks;
            var r=new TrialRecord{Route=Route,Rules=Rules,Rank=rank,Mode=mode,Wins=Run.Index,Ticks=t,Grade=TrialRecord.GradeFor(Run.Complete,t,Best()),
                Date=DateTime.Now.ToString("s"),Source=automatic>0?"自动 "+automatic+" 战"+(manual?" + 手动":""):rank>=0 && !manual?"辅助检测":"手动",
                Reason=Run.Complete?"通关":reason,Splits=Run.Times.Select(x=>x.Ticks).ToArray()};
            try{Directory.CreateDirectory(Path.GetDirectoryName(Records));File.AppendAllText(Records,r.Line()+Environment.NewLine);}
            catch(Exception){notice="未能保存战绩，仅本次可见。";}
            records.Add(r);showRecords=true;carry=null;
        }
        Refresh();
    }
    void ToggleMini(){
        if(mini!=null){mini.Close();return;}
        var body=new StackPanel();body.Children.Add(miniTitle);body.Children.Add(miniClock);
        var m=new Window{Title="海岛试炼",WindowStyle=WindowStyle.None,ShowActivated=false,ShowInTaskbar=false,
            SizeToContent=SizeToContent.WidthAndHeight,ResizeMode=ResizeMode.NoResize,Topmost=true,Background=Editor.ColorOf("#E1F5FF"),
            Left=SystemParameters.WorkArea.Left+24,Top=SystemParameters.WorkArea.Top+60,FontFamily=FontFamily,
            Content=new Border{Padding=new Thickness(15,9,15,9),MinWidth=234,Child=body},ToolTip="左键拖动，右键关闭"};
        mini=m;m.MouseLeftButtonDown+=(s,e)=>m.DragMove();m.MouseRightButtonUp+=(s,e)=>m.Close();
        m.Closed+=(s,e)=>{body.Children.Clear();mini=null;compact.Content="迷你计时";};
        compact.Content="收起计时";MiniText();m.Show();
    }
    void MiniText(){
        miniTitle.Text=Run.Complete?"通关   ·   "+score.Text:Run.Failed?"失败   ·   "+reason:(Run.Index+1)+" / "+Run.Names.Length+"   "+Run.Names[Run.Index];
        miniClock.Text=clock.Text+(waiting?"  等待":Run.Active && Run.Index>0 && Run.Index%5==0 && (!linked || pauseFive.IsChecked==true)?"  休息点":"");
    }
    void Row(string text,string value,string color,string sub,bool selected,TrialRecord detail=null){
        var dock=new DockPanel{Margin=new Thickness(8,5,8,5)};
        var t=Editor.Text(value,15);t.Foreground=Editor.ColorOf(color);Add(dock,t,Dock.Right);
        var panel=new StackPanel();panel.Children.Add(Editor.Text(text,15));if(sub!="")panel.Children.Add(Editor.Text(sub,12));
        dock.Children.Add(panel);
        var full=new StackPanel();full.Children.Add(dock);
        if(detail!=null && detail.Wins>0){
            var splits=new StackPanel{Visibility=Visibility.Collapsed,Margin=new Thickness(10,4,10,6)};
            full.Children.Add(splits);full.Cursor=System.Windows.Input.Cursors.Hand;full.ToolTip="点击查看每战用时";
            full.MouseLeftButtonUp+=(s,e)=>{
                if(splits.Children.Count==0){
                    for(int i=0;i<Math.Min(detail.Splits.Length,Run.Names.Length);i++){
                        long delta=detail.Splits[i]-(i==0?0:detail.Splits[i-1]);
                        var line=new DockPanel{Margin=new Thickness(0,2,0,2)};
                        Add(line,Editor.Text(T(delta),13),Dock.Right);line.Children.Add(Editor.Text((i+1).ToString("00")+"   "+Run.Names[i],13));splits.Children.Add(line);
                    }
                }
                splits.Visibility=splits.IsVisible?Visibility.Collapsed:Visibility.Visible;
            };
        }
        battles.Items.Add(new ListBoxItem{IsHitTestVisible=detail!=null,Content=full,
            HorizontalContentAlignment=HorizontalAlignment.Stretch,Background=Editor.ColorOf(selected?"#D3EFF4":"#00FFFFFF")});
    }
    internal void Refresh(){
        CheckTimer();
        int k=Run.Index,n=Run.Names.Length;
        foreach(var b in tabs){b.IsEnabled=!Run.Active;b.Opacity=Run.Active?0.72:1;}
        foreach(var b in new[]{damage,drug,solo,auto,pauseFive})b.IsEnabled=!Run.Active;
        preview.IsEnabled=design.IsEnabled=boss.IsEnabled=!Run.Active;
        launch.Visibility=Run.Active && (!linked || inBattle)?Visibility.Collapsed:Visibility.Visible;
        launch.Content=Run.Active?"继续进入下一场":practice>=0?"进入游戏练习":"进入游戏连战";
        launch.IsEnabled=!Run.Active || (linked && !inBattle && step==0);
        main.IsEnabled=step==0;
        main.Content=Run.Active?(waiting?"改用手动计时":k==n-1?"确认击破":"记胜，下一战"):Run.Failed?"从头再战":Run.Complete?"手动再战":practice>=0?"手动练习":"手动挑战";
        fail.Content=waiting?"取消":"失败";fail.IsEnabled=Run.Active;clock.Text=Time(Run.Watch.Elapsed);
        relay.IsEnabled=Run.Active && carry!=null;rest.IsEnabled=relay.IsEnabled && k>0 && k%5==0;
        ((FrameworkElement)relay.Parent).Visibility=practice>=0?Visibility.Collapsed:Visibility.Visible;
        bar.Maximum=n;bar.Value=k;count.Text=(practice<0?(custom!=null?"自选连战":labels[Run.Gate].Split(' ')[0])+"    ·    "+k+" / "+n+" 胜":"单 Boss 练习")+"     "+Mode(rank,mode);
        title.Text=Run.Complete?"挑战完成":Run.Failed?"本轮结束":Run.Names[k];
        status.Text=Run.Failed?reason:waiting?"等候目标计时战":Run.Complete?"已完成   ·   "+Mode(rank,mode):auto.IsChecked==true?"跟随游戏  ·  检测结算":"手动记分  ·  规则自行核对";
        hint.Text=notice!=""?notice:readError?"历史战绩读取不完整":Run.Active && k>0 && k%5==0 && (!linked || pauseFive.IsChecked==true)?(carry!=null?"休息点  ·  下一场可休整接续，计时继续。":"休息点  ·  请自行补给，计时继续。"):
            practice>=0?"从标题或时间竞速列表进入。未开放场次需勾选临时练习。":"从标题或时间竞速列表进入，击破后自动接战。";
        long pb=Best();best.Text=pb>0?T(pb):"—";
        total.Text=Group().Count(r=>r.Won)+"   /   "+Group().Count();
        var recent=Group().LastOrDefault();score.Text=recent==null?"—":recent.Won?recent.Grade:"未通关";
        history.Content=showRecords?"分段":"战绩";caption.Text=showRecords?"挑战记录   ·   点击展开":"首领顺序   ·   单场用时";
        battles.Items.Clear();
        if(showRecords){
            foreach(var r in records.Where(r=>r.Route==Route && r.Rules==Rules).Reverse().Take(80)){
                Row(r.Date.Substring(5,11).Replace('T',' ')+"    "+Mode(r.Rank,r.Mode),r.Grade+"   "+T(r.Ticks),r.Won?"#087D79":"#994737",
                    r.Source+"   ·   "+r.Wins+" 胜   ·   "+r.Reason,battles.Items.Count==0,r);
            }
            if(battles.Items.Count==0)Row("还没有挑战记录","","#186280","完成首场挑战后，这里会显示用时与评价。",false);
        }else{
            for(int j=0;j<n;j++){
                string v=j<k?Time(Run.Times[j]-(j==0?TimeSpan.Zero:Run.Times[j-1])):j==k && !Run.Failed?"当前":"";
                Row((j<k?"✓":(j+1).ToString("00"))+"     "+Run.Names[j],v,"#077773","",j==k && !Run.Failed);
            }
            battles.ScrollIntoView(battles.Items[Math.Min(n-1,k)]);
        }
    }
 }
}
