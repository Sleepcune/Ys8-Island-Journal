using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Controls;
using System.Windows.Media;
using System.Runtime.InteropServices;

namespace Ys8Gear {
 internal sealed partial class Workshop {
    const string HubTitle="伊苏 VIII 修改器  ·  R56";
    const int Navigate=0x8000+431;
    static readonly string[] names={"实时背包","换装方案","战斗辅助","探索与村落","地点速传","地图传送","人物与技能","装备属性","难度与成就","海岛试炼","冒险总览","快捷键","方案与开关","存档时光机","冒险能力","更新与诊断","收集导航"};
    static readonly string[] routes={"--workshop","--sets","--assist","--island","--places","--map","--character","--equipment","--journey","--trials","--home","--keys","--plans","--vault","--adventure","--support","--fields"};
    static readonly string[] glyphs={"\uE7B8","\uE8B7","\uE945","\uE81D","\uE707","\uE909","\uE77B","\uE90F","\uE8D7","\uE734","\uE80F","\uE765","\uE9E9","\uE81C","\uE81E","\uE895","\uE8B2"};
    readonly Button[] navButtons=new Button[names.Length];
    readonly Grid[] slots=new Grid[names.Length];

    CharacterWindow heroPage;
    Editor gearPage;
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr FindWindow(string cls,string title);
    [DllImport("user32.dll")]static extern bool PostMessage(IntPtr hwnd,int msg,IntPtr w,IntPtr l);
    [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr h,out uint id);
    [DllImport("user32.dll")]static extern bool AllowSetForegroundWindow(uint id);
    internal static int Route(string arg){
        int index=Array.IndexOf(routes,arg);return index<0?0:index;
    }
    internal static void Forward(int route){
        for(int i=0;i<60;i++){
            IntPtr h=FindWindow(null,HubTitle);
            if(h!=IntPtr.Zero){
                uint id;GetWindowThreadProcessId(h,out id);
                if(id!=0)AllowSetForegroundWindow(id);
                if(PostMessage(h,Navigate,(IntPtr)route,IntPtr.Zero))return;
            }
            System.Threading.Thread.Sleep(50);
        }
        MessageBox.Show("修改器正在启动或关闭，请稍后重试。");
    }
    IntPtr Receive(IntPtr h,int msg,IntPtr w,IntPtr l,ref bool handled){
        if(msg==0x8000+580){BindCore(w);handled=true;return IntPtr.Zero;}
        if(msg==Navigate && w.ToInt64()>=0 && w.ToInt64()<names.Length){
            int target=(int)w.ToInt64();handled=true;
            Dispatcher.BeginInvoke(new Action(()=>{
                if(!IsLoaded || !IsEnabled || updating)return;
                transient=false;ShowInTaskbar=true;
                if(quick!=null)quick.Close();
                if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal;
                Activate();SelectPage(target);
                if(target==8 && journey!=null)journey.Go(0);
            }));
        }
        return IntPtr.Zero;
    }
    void AddGroup(StackPanel rail,string category,params int[] ids){
        var label=T(category,12);
        label.Margin=new Thickness(14,6,0,3);label.Foreground=Editor.ColorOf("#527587");
        if(category.Length>0)rail.Children.Add(label);
        foreach(int index in ids){
            int k=index;
            var b=B(names[k],()=>SelectPage(k));
            var row=new StackPanel{Orientation=Orientation.Horizontal,Width=132};
            var symbol=T(glyphs[k],16);
            symbol.FontFamily=new FontFamily("Segoe MDL2 Assets");symbol.Width=29;symbol.ClearValue(TextBlock.ForegroundProperty);
            var caption=T(names[k],15);caption.ClearValue(TextBlock.ForegroundProperty);
            row.Children.Add(symbol);row.Children.Add(caption);b.Content=row;
            System.Windows.Automation.AutomationProperties.SetName(b,names[k]);
            b.Height=28;b.Margin=new Thickness(0,0,0,1);
            navButtons[k]=b;rail.Children.Add(b);
        }
    }
    void BuildHub(int start){
        Title=HubTitle;base.Icon=Scene.Emblem();
        Width=Math.Min(1180,SystemParameters.WorkArea.Width-20);Height=Math.Min(802,SystemParameters.WorkArea.Height-18);
        Background=new LinearGradientBrush(Editor.ColorOf(tintA[0]).Color,Editor.ColorOf(tintB[0]).Color,36);
        var panel=new DockPanel{Margin=new Thickness(14),MinWidth=1080,MinHeight=704};
        var zoom=new ScaleTransform();panel.LayoutTransform=zoom;
        var outer=new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto};
        // Keep the child lists and map bounded even inside the small-screen scroll host.
        Action fit=()=>{
            double w=outer.ActualWidth-28,h=outer.ActualHeight-28;
            if(w<1 || h<1)return;
            double factor=Math.Max(.80,Math.Min(1,Math.Min((w-2)/panel.MinWidth,(h-2)/panel.MinHeight)));
            bool fits=(w-2)>=.8*panel.MinWidth && (h-2)>=.8*panel.MinHeight;
            var mode=fits?ScrollBarVisibility.Disabled:ScrollBarVisibility.Auto;
            if(outer.HorizontalScrollBarVisibility!=mode)outer.HorizontalScrollBarVisibility=outer.VerticalScrollBarVisibility=mode;
            if(Math.Abs(zoom.ScaleX-factor)>.00001)zoom.ScaleX=zoom.ScaleY=factor;
            panel.Width=Math.Max(panel.MinWidth,Math.Floor((w-1)/factor));
            panel.Height=Math.Max(panel.MinHeight,Math.Floor((h-1)/factor));
            double buttonHeight=panel.Height<735?23:26;
            foreach(var b in navButtons)if(b!=null && b.Height!=buttonHeight)b.Height=buttonHeight;
        };
        outer.ScrollChanged+=(s,e)=>{if(e.OriginalSource==outer)fit();};
        outer.SizeChanged+=(s,e)=>fit();
        Content=outer;
        var rail=new StackPanel();
        var brand=T("伊苏 VIII",20);brand.FontWeight=FontWeights.SemiBold;
        var mark=Row("35,*",new Image{Source=Scene.Emblem(),Width=35,Height=35},brand);
        mark.Margin=new Thickness(10,6,0,6);rail.Children.Add(mark);
        state.Margin=new Thickness(14,1,0,9);state.FontSize=13;state.Foreground=Editor.ColorOf("#087870");rail.Children.Add(state);
        AddGroup(rail,"",10,12);
        AddGroup(rail,"队伍",6,7,1,0);
        AddGroup(rail,"行动",14,2,9,5,16,4);
        AddGroup(rail,"旅程",8,3,13,11,15);
        var column=new DockPanel();
        var bottom=Stack(Do("搜索     Ctrl + K",ToggleFinder),Row("*,*",Do("对话回看",OpenJournal),Do("只读游览",SwitchView)));foreach(FrameworkElement child in bottom.Children){child.Height=31;child.Margin=new Thickness(0,4,0,0);}
        foreach(var tail in ((Grid)bottom.Children[1]).Children.OfType<Button>()){tail.FontSize=13;tail.Padding=new Thickness(1);tail.Height=31;}
            bottom.Margin=new Thickness(0,2,0,1);DockPanel.SetDock(bottom,Dock.Bottom);
        column.Children.Add(bottom);column.Children.Add(new ScrollViewer{Content=rail,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled});
        var bar=Editor.Card(column);bar.Width=185;bar.Padding=new Thickness(12);bar.Margin=new Thickness(0,0,14,0);
        DockPanel.SetDock(bar,Dock.Left);panel.Children.Add(bar);
        var main=new DockPanel();
        statusBar=new DockPanel();statusBar.Children.Add(note);var footer=statusBar;note.Margin=new Thickness(6,5,0,0);note.MinHeight=23;
        
        DockPanel.SetDock(footer,Dock.Bottom);main.Children.Add(footer);
        main.Children.Add(pages);panel.Children.Add(main);
        for(int i=0;i<slots.Length;i++){
            slots[i]=new Grid{Visibility=Visibility.Collapsed};
            pages.Children.Add(slots[i]);
        }
        InitCompass();LoadTools();ReadBookmarks();SetupRoute();
        slots[10].Children.Add(DashboardPage());
        if(theme!=0)ApplyTint(theme,false);
        pages.Children.Add(finder);
        SourceInitialized+=(s,e)=>HwndSource.FromHwnd(new WindowInteropHelper(this).Handle).AddHook(Receive);
        Loaded+=(s,e)=>{Observe();SelectPage(start);poll.Start();};
    }
    void Mount(int n){
        if(slots[n].Children.Count>0)return;
        switch(n){
            case 0:slots[n].Children.Add(StockPage());return;
            case 1:slots[n].Children.Add(GearPage());return;
            case 2:slots[n].Children.Add(SupportPage());return;
            case 3:slots[n].Children.Add(SavePage());return;
            case 4:slots[n].Children.Add(GuidePage());return;
            case 5:slots[n].Children.Add(NavigationPage());return;
            case 12:slots[n].Children.Add(PlanPage());return;
            case 15:slots[n].Children.Add(MaintenancePage());return;
            case 16:slots[n].Children.Add(FieldPage());return;
            case 14:slots[n].Children.Add(AdventurePage());return;
            case 13:slots[n].Children.Add(VaultPage());return;
        }
        if(n==11){slots[n].Children.Add(KeyPage());return;}
        FrameworkElement view;
        switch(n){
            case 6:view=heroPage=new CharacterWindow(catalog);break;
            case 7:view=gearPage=new Editor(catalog);break;
            case 8:view=journey=new Journey(this,catalog.Root);break;
            case 9:view=trials=new TrialWindow(this,catalog.Root,()=>live);break;
            default:throw new InvalidOperationException();
        }
        ((UserControl)view).Background=Brushes.Transparent;
        slots[n].Children.Add(view);
    }
    void SelectPage(int n){
            if(ObserveOnly){ViewOnly(n);return;}
        try{
            layoutSheet.Visibility=Visibility.Collapsed;HideOffer();finder.Visibility=Visibility.Collapsed;
            if(n!=16 && fields!=null)fields.Suspend();
                if(n!=5 && n!=16 && (tabIndex==5 || tabIndex==16))releaseMesh=DateTime.UtcNow.AddSeconds(40);
            bool resume=n==8 && journey!=null && tabIndex!=8;
            if(capture>=0)ShowKeys();
            Mount(n);
            tabIndex=n;
            for(int i=0;i<slots.Length;i++){
                bool active=i==n;slots[i].Visibility=active?Visibility.Visible:Visibility.Collapsed;
                var button=navButtons[i];
                button.Background=active?Editor.ColorOf(accents[theme]):Brushes.Transparent;
                button.BorderBrush=Brushes.Transparent;
                button.Foreground=active?Brushes.White:Editor.ColorOf("#294B59");
            }
            Say("");
            if(n==10 || n==12){RefreshConsole();ShowActive();if(n==10)UpdateBanner();}
            if(n==13)RefreshVault();
            if(n==14)PaintTools();
            if(n==15)RefreshTransfer();
                if(n==16)fields.Resume();
            if(resume)journey.Resume();
            if(n==5){if(desk!=null && desk.Visibility==Visibility.Visible)desk.Resume();RefreshTravel();}
            else if(n==4)ReadMarks();
            else if(n==3)RefreshSource();
            else if(n==0)Reload();
            else if(n==1)ShowLook();
        }catch(Exception ex){Say(ex.Message,true);}
    }
    List<string> PendingChanges(){
        var pending=new List<string>();
        if(PlanDirty)pending.Add("方案更改");
        if(PendingKeys)pending.Add("快捷键");
        if(gearPage!=null && gearPage.Pending)pending.Add(names[7]);
        if(heroPage!=null && heroPage.Pending)pending.Add(names[6]);
        if(journey!=null && journey.Pending)pending.Add(names[8]);
        if(trials!=null && trials.Run.Active)pending.Add("进行中的试炼");
        return pending;
    }
    bool ConfirmExit(){
        var pending=PendingChanges();
        return pending.Count==0 || MessageBox.Show(this,"关闭会放弃以下内容，仍要退出吗？\n"+string.Join("、",pending),"伊苏 VIII 修改器",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;
    }
    void FinishHub(){
        if(trials!=null)trials.Finish();
        if(heroPage!=null)heroPage.Finish();
        if(gearPage!=null)gearPage.Finish();
        if(journey!=null)journey.Finish();
    }
 }
}
