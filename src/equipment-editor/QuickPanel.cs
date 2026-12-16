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
        quickOn.Checked+=(s,e)=>quickTimer.Start();
        quickOn.Unchecked+=(s,e)=>{if(!ExtraBound)quickTimer.Stop();if(quick!=null)quick.Close();};
        Closed+=(s,e)=>{quickTimer.Stop();if(quick!=null)quick.Close();};
        quickTimer.Tick+=(s,e)=>{
            if(quick==null && ExtraBound)CheckExtraKeys();
            if(quickOn.IsChecked!=true && quick==null)return;
            bool down=BindingKeys.Held(8),pressed=down && !quickHeld;quickHeld=down;
            if(quick!=null){
                if(live==null || !live.Alive){quick.Close();return;}
                if((pressed || Down(27)) && live.FrontClient()!=IntPtr.Zero)quick.Close();
                return;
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
    void ShowPanel(){
            IntPtr h=live.FrontClient();if(h==IntPtr.Zero)return;
            try{
                Rect bounds=LiveGear.Client(h);var vs=PresentationSource.FromVisual(this);if(bounds.IsEmpty || vs==null)return;
                var transform=vs.CompositionTarget.TransformFromDevice;
                var start=transform.Transform(bounds.TopLeft);var end=transform.Transform(bounds.BottomRight);
                var snapshot=live.ReadVoyage(true);

                quick=MakeQuick(snapshot,catalog.Root,h);
                quick.Width=Math.Min(475,end.X-start.X-12);quick.Height=Math.Min(392,end.Y-start.Y-12);
                quick.Left=(start.X+end.X-quick.Width)/2;quick.Top=(start.Y+end.Y-quick.Height)/2;
                quick.Show();quick.Activate();
            }catch(Exception ex){Say(ex.Message,true);if(quick!=null)quick.Close();quick=null;}
    }
    internal Window MakeQuick(IslandSave snapshot,string home,IntPtr h){
        var w=new Window{WindowStyle=WindowStyle.None,AllowsTransparency=true,Background=Brushes.Transparent,Topmost=h!=IntPtr.Zero,
            Width=475,Height=392,ShowInTaskbar=false,ResizeMode=ResizeMode.NoResize,FontFamily=FontFamily,FontSize=14,Foreground=Foreground,Resources=Resources};
        var tasks=Voyage.Quests(home,snapshot,false).Where(x=>x.Rank<2).ToArray();
        var message=T(BindingKeys.Name(8)+" 或 Esc 返回游戏    ·    打开面板不会强制暂停",13);
        bool back=true;
        Action<Action> jumpTo=act=>{back=false;transient=false;ShowInTaskbar=true;w.Close();if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal;Activate();act();};
        Action<Action> travel=act=>{
            try{
                Need();var now=live.ReadVoyage(true);Voyage.Guard(now);
                if(now.World!=snapshot.World || now.Manager!=snapshot.Manager || now.Actor!=snapshot.Actor)throw new IOException("场景已变化，请重新打开。");
                act();w.Close();
            }catch(Exception ex){message.Text=ex.Message;}
        };
        var task=T(tasks.Length==0?"暂无待办村落任务":tasks[0].Name+"    ·    "+tasks[0].State+"    ·    "+tasks[0].Detail,14);
        var panel=Stack(Row("*,95",T("旅程速览",22),B("返回   "+BindingKeys.Name(8),w.Close)),
            Row("*,*,*",T(Voyage.Difficulty(snapshot)+"难度",16),T("名声   "+snapshot.Get(6917),16),T("宝箱   "+snapshot.ChestCount+"/271",15)),
            Editor.Card(task),
            Row("*,*",B("记录位置",()=>travel(CapturePlace),true),B("返回标记",()=>travel(ReturnMark),true)),
            Row("*,*",B("地图传送",()=>jumpTo(()=>SelectPage(5))),B("地点速传",()=>jumpTo(()=>SelectPage(4)))),
            Row("*,*",B("成就与旅程",()=>jumpTo(OpenJourney)),B("海岛试炼",()=>jumpTo(OpenTrials))),message);
        var card=Editor.Card(new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        card.Background=new LinearGradientBrush(Color.FromArgb(249,223,249,251),Color.FromArgb(248,229,234,255),30);
        card.Padding=new Thickness(19,15,19,10);w.Content=card;
        w.PreviewKeyDown+=(s,e)=>{if(((BindingKeys.Code(8)!=0 && KeyInterop.VirtualKeyFromKey(e.Key)==BindingKeys.Code(8)) || e.Key==Key.Escape) && !e.IsRepeat){e.Handled=true;w.Close();}};
        bool restore=false;w.Closing+=(s,e)=>restore=w.IsActive;
        w.Closed+=(s,e)=>{quick=null;quickHeld=BindingKeys.Held(8);if(transient && !closed)Dispatcher.BeginInvoke(new Action(Close));if(back && !closed && live!=null && (restore || live.InFront()) && h!=IntPtr.Zero)live.ReturnFocus(h);};
        return w;
    }
 }
}
