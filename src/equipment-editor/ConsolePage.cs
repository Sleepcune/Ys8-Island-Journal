using System;
using System.Linq;
using System.IO;
using System.Threading;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using System.Windows.Input;
namespace Ys8Gear {
 internal sealed partial class Workshop {
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct Dashboard {
        [MarshalAs(UnmanagedType.ByValArray,SizeConst=146)]public int[] enabled;
        [MarshalAs(UnmanagedType.ByValArray,SizeConst=4)]public int[] choice;
        [MarshalAs(UnmanagedType.ByValArray,SizeConst=6)]public int[] status;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=64)]public string hp;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=64)]public string sp;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=64)]public string speed;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=64)]public string xp;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=1024)]public string notice;
    }
    [DllImport("Ys8Core.dll",CallingConvention=CallingConvention.Cdecl)]static extern int YsView(out Dashboard data,int size);
    [DllImport("Ys8Core.dll",CallingConvention=CallingConvention.Cdecl)]static extern int YsRun(IntPtr owner);
    [DllImport("user32.dll")]static extern IntPtr SendMessage(IntPtr h,int msg,IntPtr w,IntPtr l);
    IntPtr controller;
    Thread worker;
    bool starting,stopping,publishing;
    readonly Dictionary<int,Button> commands=new Dictionary<int,Button>();
    readonly Dictionary<int,ComboBox> choices=new Dictionary<int,ComboBox>();
    readonly DispatcherTimer sampler=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(310)};
    readonly TextBlock linkState=T("正在准备",13),hpNumber=T("—",24),spNumber=T("—",24),
        speedInfo=T("原速",13),xpInfo=T("1 倍",13),notice=T("",13);
    readonly int[] choiceIds={105,110,125,126};
    string previous;
    bool passiveVitals;
    bool standby;
    int firstCommand;
    void InitStandby(){
        standby=true;
        linkState.Text="○   未连接";
        notice.Text="在游戏标题画面可继续最近的存档。";
        commands[101].IsEnabled=commands[136].IsEnabled=commands[135].IsEnabled=true;
        ToggleLabel(123,"锁血",false);ToggleLabel(124,"锁 SP",false);
        ToggleLabel(135,"恢复提示",false);ToggleLabel(134,"轻松收线",false);
        publishing=true;choices[105].SelectedIndex=2;publishing=false;
    }
    void StartCore(){
        if(worker!=null)return;
        var owner=new System.Windows.Interop.WindowInteropHelper(this).Handle;
        starting=true;standby=false;
        worker=new Thread(()=>{
            string error=null;
            try{int result=YsRun(owner);if(result!=0)error="控制模块启动失败  ·  "+result;}
            catch(Exception ex){error=ex.Message;}
            if(!Dispatcher.HasShutdownStarted)Dispatcher.BeginInvoke(new Action(()=>{
                controller=IntPtr.Zero;starting=false;sampler.Stop();
                if(!stopping){linkState.Text="控制模块离线";Say(error??"控制模块已退出，请重启修改器。",true);}
            }));
        }){IsBackground=true,Name="Ys8 controller"};
        worker.Start();
    }
    bool EndCore(){
        if(starting){Say("正在初始化，请稍后重试。");return false;}
        if(controller==IntPtr.Zero)return true;
        stopping=true;
        if(SendMessage(controller,0x8000+82,IntPtr.Zero,IntPtr.Zero)==IntPtr.Zero){
            stopping=false;SelectPage(10);RefreshConsole();Say("还原未完成，请重试断开，或退出游戏后关闭。",true);return false;
        }
        sampler.Stop();controller=IntPtr.Zero;worker.Join(2500);return true;
    }
    void BindCore(IntPtr window){
        uint id;
        GetWindowThreadProcessId(window,out id);
        if(!starting || id!=System.Diagnostics.Process.GetCurrentProcess().Id)return;
        controller=window;starting=false;sampler.Tick+=(s,e)=>RefreshConsole();sampler.Start();RefreshConsole();
        if(firstCommand!=0){int cmd=firstCommand;firstCommand=0;SendAction(cmd);}
    }
    void SendAction(int id,int index=0){
        if(controller==IntPtr.Zero){
            if(standby || starting){
                if(id==139)return;
                if(firstCommand!=0){Say("正在处理上一项操作。");return;}
                firstCommand=id;StartCore();return;
            }
            Say("控制模块尚未就绪。",true);return;
        }
        previous=null;
        PostMessage(controller,0x8000+81,(IntPtr)id,(IntPtr)index);
    }
    Button ActionKey(int id,string text,bool accent=false){
        var b=B(text,()=>SendAction(id),accent);commands.Add(id,b);b.IsEnabled=false;
        string tip;
        switch(id){
            case 101:tip="连接已运行的游戏，启用战斗与速度控制";break;
            case 102:tip="还原本次连接修改的战斗开关，随后断开连接";break;
            case 136:tip="游戏标题界面可直接加载最新的有效存档";break;
            case 120:tip="立即重新读取生命值与 SP";break;
            case 135:tip="切换恢复生命和 SP 时的提示";break;
            case 134:tip="鱼上钩后将进度推到接近满格，最后一步由你完成";break;
            case 127:tip="快速应用轻松战斗方案";break;
            case 130:tip="同时锁定生命和 SP";break;
            case 128:tip="还原战斗设置，已产生的存档变化不会撤销";break;
            default:tip=text;break;
        }
        b.ToolTip=tip;ToolTipService.SetShowOnDisabled(b,true);
        System.Windows.Automation.AutomationProperties.SetAutomationId(b,"ys"+id);return b;
    }
    ComboBox Choice(int id,params string[] entries){
        var c=Pick(entries);choices.Add(id,c);c.IsEnabled=false;
        c.SelectionChanged+=(s,e)=>{if(!publishing && c.SelectedIndex>=0)SendAction(id,c.SelectedIndex);};
        return c;
    }
    void ToggleLabel(int id,string name,bool on){
        var b=commands[id];
        string caption=name+(on?"   已开":"   关");
        if((string)b.Content==caption)return;
        b.Content=caption;b.Foreground=Editor.ColorOf(on?"#006355":"#25485B");
        b.Background=Editor.ColorOf(on?"#C5F3E5":"#EFF6FA");
        b.BorderBrush=Editor.ColorOf(on?"#79C6AF":"#D3E4ED");
    }
    void RefreshConsole(){
        if(controller==IntPtr.Zero || stopping)return;
        if(previous!=null && (WindowState==WindowState.Minimized || (tabIndex!=10 && tabIndex!=12)))return;
        Dashboard v;
        if(YsView(out v,Marshal.SizeOf(typeof(Dashboard)))==0)return;
        publishing=true;
        try{
            lastDash=v;
            foreach(var item in commands)item.Value.IsEnabled=v.enabled[item.Key]!=0;
            for(int i=0;i<choiceIds.Length;i++){
                var c=choices[choiceIds[i]];c.IsEnabled=v.enabled[choiceIds[i]]!=0;
                if(!c.IsDropDownOpen && c.SelectedIndex!=v.choice[i])c.SelectedIndex=v.choice[i];
            }
            bool pendingRestore=v.status[1]!=0,online=v.status[0]!=0;
            linkState.Text=pendingRestore?"●   等待还原":online?"●   已连接":"○   未连接";
            linkState.Foreground=Editor.ColorOf(pendingRestore?"#AC542A":online?"#007565":"#456576");
            commands[102].Content=pendingRestore?"重试恢复":"断开还原";
            ToggleLabel(123,"锁血",v.status[2]!=0);ToggleLabel(124,"锁 SP",v.status[3]!=0);
            ToggleLabel(135,"恢复提示",v.status[4]!=0);ToggleLabel(134,"轻松收线",v.status[5]!=0);
            if(!passiveVitals && hpNumber.Text!=v.hp)hpNumber.Text=v.hp;
            if(!passiveVitals && spNumber.Text!=v.sp)spNumber.Text=v.sp;
            if(speedInfo.Text!=v.speed)speedInfo.Text=v.speed;
            if(xpInfo.Text!=v.xp)xpInfo.Text=v.xp;
            if(v.notice!=previous){
                previous=v.notice;
                notice.Text=String.IsNullOrWhiteSpace(previous)?"从 Steam 启动游戏后，在标题画面点「继续游戏」。":previous.Replace("\r\n","  ·  ");
                notice.ToolTip=notice.Text;
                if(tabIndex!=10 && previous.Length>0)Say(previous.Split('\n')[0]);
            }
        }finally{publishing=false;}
    }
    static TextBlock UiGlyph(string code,int size,string tint){
        var t=T(code,size);t.FontFamily=new FontFamily("Segoe MDL2 Assets");t.FontWeight=FontWeights.Normal;
        t.Foreground=Editor.ColorOf(tint);return t;
    }
    static TextBlock Sub(string text,int size=13){
        var t=T(text,size);t.Foreground=Editor.ColorOf("#506D7D");return t;
    }
    static Grid BlockTitle(string glyph,string title,FrameworkElement extra=null){
        var mark=UiGlyph(glyph,17,"#087E81");
        var head=T(title,18);head.FontWeight=FontWeights.SemiBold;
        if(extra==null)extra=new Border();
        return Row("20,*,122",mark,head,extra);
    }
    static Border PanelCard(params FrameworkElement[] rows){
        var s=new StackPanel();
        for(int i=0;i<rows.Length;i++){rows[i].Margin=new Thickness(0,i==0?0:12,0,0);s.Children.Add(rows[i]);}
        var b=Editor.Card(s);b.Padding=new Thickness(21,17,21,17);return b;
    }
    static FrameworkElement MeasureStat(string label,TextBlock number,string tint){
        var g=new StackPanel();
        var marker=new Border{Width=4,Height=14,CornerRadius=new CornerRadius(2),Background=Editor.ColorOf(tint)};
        g.Children.Add(Row("4,*",marker,Sub(label)));
        number.FontFamily=new FontFamily("Segoe UI, Microsoft YaHei UI");number.FontSize=22;
        number.FontWeight=FontWeights.SemiBold;number.Margin=new Thickness(0,3,0,0);number.TextWrapping=TextWrapping.NoWrap;
        number.TextTrimming=TextTrimming.CharacterEllipsis;g.Children.Add(number);return g;
    }
    FrameworkElement DashboardPage(){
        var stack=new DockPanel();
        var top=panorama=Scene.Header();
        var intro=new StackPanel{Margin=new Thickness(25,0,0,0),VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Left};
        var h=T("冒险总览",26);h.FontWeight=FontWeights.SemiBold;intro.Children.Add(h);intro.Children.Add(heroLine);
        var bar=Row("88,112,84,98",linkState,ActionKey(136,"继续游戏",true),ActionKey(101,"连接"),ActionKey(102,"断开还原"));
        bar.Margin=new Thickness(0,8,0,0);intro.Children.Add(bar);top.Children.Add(intro);
        var cover=homeCover=new Border{Height=130,Child=top,Margin=new Thickness(0,0,0,10)};
        DockPanel.SetDock(cover,Dock.Top);stack.Children.Add(cover);
        var pins=PinStrip();DockPanel.SetDock(pins,Dock.Top);stack.Children.Add(pins);
        DockPanel.SetDock(bulletin,Dock.Top);stack.Children.Add(bulletin);
        var tail=new DockPanel{Margin=new Thickness(2,11,1,1)};
        var copy=Do("素材副本",()=>SendAction(129));copy.ToolTip="用单独的副本编辑存档素材，保留原文件";copy.Width=105;DockPanel.SetDock(copy,Dock.Right);tail.Children.Add(copy);
        var progress=Do("进度副本",()=>{SelectPage(8);journey.ShowCopies();});
        progress.ToolTip="离线试算时间、地图及成就进度。";progress.Width=105;progress.Margin=new Thickness(7,0,8,0);
        DockPanel.SetDock(progress,Dock.Right);tail.Children.Add(progress);
        var swatches=Palette();DockPanel.SetDock(swatches,Dock.Right);tail.Children.Add(swatches);
        notice.MaxHeight=43;notice.VerticalAlignment=VerticalAlignment.Center;notice.Margin=new Thickness(6,0,10,0);
        notice.TextTrimming=TextTrimming.CharacterEllipsis;tail.Children.Add(notice);DockPanel.SetDock(tail,Dock.Bottom);stack.Children.Add(tail);
        var refresh=ActionKey(120,"刷新");refresh.Height=29;refresh.Width=76;refresh.HorizontalAlignment=HorizontalAlignment.Right;
        var left=PanelCard(BlockTitle("\uE95E","状态恢复",refresh),
            Row("*,*",MeasureStat("生命值",hpNumber,"#E58277"),MeasureStat("技能值",spNumber,"#539CDC")),
            Row("*,*",ActionKey(121,"回血",true),ActionKey(122,"回复 SP",true)),
            Row("*,*",ActionKey(131,"补满 EX"),ActionKey(132,"解除异常")),
            Row("*,*",ActionKey(135,"恢复提示"),ActionKey(134,"轻松收线")));
        var assist=Do("战斗辅助",()=>SelectPage(2));assist.Height=29;assist.Width=102;assist.HorizontalAlignment=HorizontalAlignment.Right;
        var fight=PanelCard(BlockTitle("\uE945","战斗设置",assist),
            Row("*,*",ActionKey(123,"锁血"),ActionKey(124,"锁 SP")),
            Row("*,*",Sub("承伤比例"),Sub("输出倍率")),
            Row("*,*",Choice(125,"100%","75%","50%","25%"),Choice(126,"1 倍","2 倍","3 倍","5 倍","10 倍","一击秒杀")),
            Row("*,*,*",ActionKey(127,"轻松战斗"),ActionKey(130,"双锁"),ActionKey(128,"还原战斗")),
            oneHitHint);
        speedInfo.TextAlignment=xpInfo.TextAlignment=TextAlignment.Right;
        var speed=PanelCard(BlockTitle("\uEC4A","游戏速度",speedInfo),
            Row("*,90,91",Choice(105,"1.25 倍","1.5 倍","2 倍","3 倍","4 倍","5 倍"),ActionKey(103,"加速"),ActionKey(104,"原速")));
        var xp=PanelCard(BlockTitle("\uE9D9","经验倍率",xpInfo),
            Row("*,109",Choice(110,"1 倍","2 倍","3 倍","5 倍","10 倍"),ActionKey(112,"还原")));
        homeCards=new[]{left,fight,speed,xp};
        stack.Children.Add(homeGrid);
        homeScroll=new ScrollViewer{Content=stack,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
        LoadLayout();ArrangeHome(false);
        return homeScroll;
    }
    readonly TextBlock oneHitHint=Sub("");
    void HomeKeys(){
        if(!commands.ContainsKey(121))return;
        int[] ids={0,121,122,131,132};string[] labels={"","回血","回复 SP","补满 EX","解除异常"};
        for(int i=1;i<=4;i++)commands[ids[i]].Content=labels[i]+(BindingKeys.Code(i)==0?"":"   "+BindingKeys.Name(i));
        commands[103].Content="加速"+(BindingKeys.Code(0)==0?"":"  "+BindingKeys.Name(0));
        oneHitHint.Text=BindingKeys.Code(18)==0?"输出倍率可选一击秒杀":"一击秒杀    "+BindingKeys.Name(18)+"    再按还原";
    }
 }
}
