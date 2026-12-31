using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Ys8Gear {
 internal sealed partial class Workshop {
    readonly CheckBox quickOn=Check("F2 快捷面板");
    readonly DispatcherTimer quickTimer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(22)};
    Window quick;
    bool quickHeld,transient;
    void InitQuick(){
        LoadPad();
        quickOn.Checked+=(s,e)=>quickTimer.Start();
        quickOn.Unchecked+=(s,e)=>{if(!ExtraBound)quickTimer.Stop();if(quick!=null)quick.Close();};
        Closed+=(s,e)=>{quickTimer.Stop();if(quick!=null)quick.Close();};
        quickTimer.Tick+=(s,e)=>{
            if(quick==null && ExtraBound)CheckExtraKeys();
            if(quickOn.IsChecked!=true && quick==null)return;
            bool down=BindingKeys.Held(8),pressed=down && !quickHeld;quickHeld=down;
            if(quick!=null){
                if(live==null || !live.Alive){quick.Close();return;}
                if(!quick.IsActive && !live.InFront()){quick.Close();return;}
                if(live.InFront() && PollPanel())return;
                if((pressed || Down(27)) && live.FrontClient()!=IntPtr.Zero){quick.Close();return;}
                if(padEnabled && (quick.IsActive || live.InFront()) && quickMove!=null){
                    var cmd=pad.Poll(true);if(cmd!=PadState.Command.None)quickMove(cmd);
                }
                return;
            }
            if(padEnabled && pad.Due && Ready && !pressed){
                if(live.InFront())pressed=pad.Poll(false)==PadState.Command.Open;
                else pad.Reset();
            }
            if(!pressed || quick!=null || !Ready || Down(16) || Down(17) || Down(18) || Down(91) || Down(92))return;
            ShowPanel();
        };
        quickOn.IsChecked=true;
    }
    internal void QuickStart(){
        transient=true;
        if(!Ready || live.FrontClient()==IntPtr.Zero){Close();return;}
        ShowPanel();
        if(quick==null)Close();
    }
    static readonly int[] panelKeys={37,38,39,40,13,27};
    static readonly PadState.Command[] panelActions={PadState.Command.Left,PadState.Command.Up,PadState.Command.Right,PadState.Command.Down,PadState.Command.Accept,PadState.Command.Back};
    int lastPanelMask=0;
    int PanelMask(){
        int mask=0;
        for(int i=0;i<panelKeys.Length;i++)if(Down(panelKeys[i]))mask|=1<<i;
        return mask;
    }
    bool PollPanel(){
        int keys=PanelMask(),edge=keys & ~lastPanelMask;
        lastPanelMask=keys;
        for(int i=0;i<panelKeys.Length;i++)if((edge&(1<<i))!=0){
            if(quickMove!=null)quickMove(panelActions[i]);
            return true;
        }
        return false;
    }
    void ShowPanel(){
            IntPtr h=live.FrontClient();if(h==IntPtr.Zero)return;
            try{
                Rect bounds=LiveGear.Client(h);var vs=PresentationSource.FromVisual(this);if(bounds.IsEmpty || vs==null)return;
                var transform=vs.CompositionTarget.TransformFromDevice;
                var start=transform.Transform(bounds.TopLeft);var end=transform.Transform(bounds.BottomRight);
                var snapshot=live.ReadVoyage(true);

                quick=MakeQuick(snapshot,catalog.Root,h);
                quick.Width=Math.Min(566,end.X-start.X-12);quick.Height=Math.Min(413,end.Y-start.Y-12);
                quick.Left=(start.X+end.X-quick.Width)/2;quick.Top=(start.Y+end.Y-quick.Height)/2;
                quick.Show();quick.Activate();
                lastPanelMask=PanelMask();
            }catch(Exception ex){Say(ex.Message,true);if(quick!=null)quick.Close();quick=null;}
    }
    internal Window MakeQuick(IslandSave snapshot,string home,IntPtr h){
        var w=new Window{WindowStyle=WindowStyle.None,AllowsTransparency=true,Background=Brushes.Transparent,Topmost=h!=IntPtr.Zero,
            Width=566,Height=413,ShowInTaskbar=false,ResizeMode=ResizeMode.NoResize,FontFamily=FontFamily,FontSize=14,Foreground=Foreground,Resources=Resources};
        var tasks=Voyage.Quests(home,snapshot,false).Where(x=>x.Rank<2).ToArray();
        var message=Sub(padEnabled?"方向键选择   Enter / A 确认   Esc / B 返回   ·   游戏仍可能响应按键":"方向键选择   Enter 确认   Esc 返回   ·   游戏仍可能响应按键",13);
        bool back=true;
        Action<Action> jumpTo=act=>{back=false;transient=false;ShowInTaskbar=true;w.Close();if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal;Activate();act();};
        Action<Action> travel=act=>{
            try{
                Need();var now=live.ReadVoyage(true);Voyage.Guard(now);
                if(now.World!=snapshot.World || now.Manager!=snapshot.Manager || now.Actor!=snapshot.Actor)throw new IOException("场景已变化，请重新打开。");
                act();
                if(pending!=null && transient){transient=false;ShowInTaskbar=true;}
                w.Close();
                if(pending!=null)Dispatcher.BeginInvoke(new Action(()=>{
                    if(pending!=null && automatic==null && !closed)Notice("前往"+Destination(pending)+"。请打开区域地图，对准蓝色水晶按 "+BindingKeys.Name(14)+"。");
                }));
            }catch(Exception ex){message.Text=ex.Message;}
        };
        string[] names={"记录位置","返回标记","地图传送","实时背包","地点速传","人物与技能","成就与旅程","海岛试炼","战斗辅助"};
        string[] marks={"\uE718","\uE72B","\uE909","\uE719","\uE707","\uE77B","\uE9D9","\uE7C1","\uE945"};
        Action[] actions={ ()=>travel(CapturePlace),()=>travel(ReturnMark),()=>jumpTo(()=>SelectPage(5)),
            ()=>jumpTo(()=>SelectPage(0)),()=>jumpTo(()=>SelectPage(4)),()=>jumpTo(()=>SelectPage(6)),
            ()=>jumpTo(OpenJourney),()=>jumpTo(OpenTrials),()=>jumpTo(()=>SelectPage(2)) };
        int selected=0;
        var items=new Button[names.Length];
        var icons=new TextBlock[items.Length];
        var labels=new TextBlock[items.Length];
        var tiles=new System.Windows.Controls.Primitives.UniformGrid{Rows=3,Columns=3,Margin=new Thickness(-4,0,-4,0)};
        Action<int> select=id=>{
            selected=id;
            for(int j=0;j<items.Length;j++){
                bool active=j==id;
                items[j].Background=Editor.ColorOf(active?accents[theme]:"#FAFCFF");
                items[j].BorderBrush=Editor.ColorOf(active?accents[theme]:"#D9E7EC");
                icons[j].Foreground=Editor.ColorOf(active?"#FFFFFF":accents[theme]);
                labels[j].Foreground=Editor.ColorOf(active?"#FFFFFF":"#23455C");
            }
            items[id].BringIntoView();
        };
        for(int j=0;j<items.Length;j++){
            int id=j;
            var b=items[j]=B("",actions[id]);
            var icon=icons[id]=UiGlyph(marks[id],18,accents[theme]);
            var label=labels[id]=T(names[id],15);
            label.FontWeight=FontWeights.SemiBold;
            b.Content=Row("22,*",icon,label);b.Height=56;b.Margin=new Thickness(4);
            b.HorizontalContentAlignment=HorizontalAlignment.Center;
            b.ToolTip=new[]{"在当前地图保存一个标记","选择最近的同地图标记","打开可缩放的地图","查看道具和持有量","按地点或宝箱查找","查看队员、属性和技能","查看成就线索与旅程进度","单场练习和连战","配置闪避、格挡和掉落"}[id];
            b.GotKeyboardFocus+=(s,e)=>select(id);
            b.Focusable=false;
            System.Windows.Automation.AutomationProperties.SetName(b,names[id]);
            tiles.Children.Add(b);
        }
        select(0);
        Action<PadState.Command> navigate=cmd=>{
            if(cmd==PadState.Command.Back){w.Close();return;}
            if(cmd==PadState.Command.Accept){actions[selected]();return;}
            int next=PadState.Move(selected,cmd);if(next!=selected)select(next);
        };
        quickMove=navigate;
        var title=T("旅程速览",22);
        var quest=T(tasks.Length==0?"暂无待办村落任务":tasks[0].Name+"  ·  "+tasks[0].State,14);
        quest.ToolTip=tasks.Length==0?"":tasks[0].Detail;
        quest.TextTrimming=TextTrimming.CharacterEllipsis;quest.TextWrapping=TextWrapping.NoWrap;
        var info=Stack(title,quest);info.Margin=new Thickness(18,12,0,0);info.Width=300;info.HorizontalAlignment=HorizontalAlignment.Left;
        var head=new Border{Child=info,CornerRadius=new CornerRadius(13),Height=89,Background=new ImageBrush(Scene.Art(theme)){Stretch=Stretch.Fill}};
        var metrics=Row("*,*,*",T(Voyage.Difficulty(snapshot)+"难度",15),T("名声   "+snapshot.Get(6917),15),T("宝箱   "+snapshot.ChestCount+" / 271",15));
        var line=Row("*,99",message,B("返回  "+BindingKeys.Name(8),w.Close));
        var panel=Stack(head,metrics,tiles,line);
        var card=Editor.Card(new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled});
        card.Background=new LinearGradientBrush(Editor.ColorOf("#FBF3FAFB").Color,Editor.ColorOf(tintB[theme]).Color,48);
        card.Padding=new Thickness(17,16,17,6);w.Content=card;
        w.PreviewKeyDown+=(s,e)=>{
            var cmd=PadState.Command.None;
            if((BindingKeys.Code(8)!=0 && KeyInterop.VirtualKeyFromKey(e.Key)==BindingKeys.Code(8)) || e.Key==Key.Escape)cmd=PadState.Command.Back;
            else if(e.Key==Key.Enter)cmd=PadState.Command.Accept;
            else if(e.Key==Key.Up)cmd=PadState.Command.Up;
            else if(e.Key==Key.Down)cmd=PadState.Command.Down;
            else if(e.Key==Key.Left)cmd=PadState.Command.Left;
            else if(e.Key==Key.Right)cmd=PadState.Command.Right;
            if(cmd==PadState.Command.None)return;
            e.Handled=true;
            if(!e.IsRepeat || (cmd!=PadState.Command.Accept && cmd!=PadState.Command.Back))navigate(cmd);
        };
        bool restore=false;w.Closing+=(s,e)=>{restore=w.IsActive;};
        w.Closed+=(s,e)=>{quick=null;quickMove=null;quickHeld=BindingKeys.Held(8);if(transient && !closed)Dispatcher.BeginInvoke(new Action(Close));if(back && !closed && live!=null && (restore || live.InFront()) && h!=IntPtr.Zero)live.ReturnFocus(h);};
        return w;
    }
 }
}
