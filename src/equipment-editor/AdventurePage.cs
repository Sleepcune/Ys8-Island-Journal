using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Ys8Gear {
 internal sealed partial class Workshop {
    static readonly string[] toolLabels={"原版槽位","仅已获得","全部 11 项"};
    static readonly string[] toolUse={"加速与冲撞","站立回血","攀爬藤蔓","水下呼吸","照亮暗处","穿越泥沼","二段跳","净化不死者","自动补 EX","吸引道具","扩大测绘范围"};
    static readonly int[] toolOrder={737,739,741,738,740,742,735,736,743,744,745};
    const string ToolFile="adventure46.txt";
    int desiredTools,toolTicks;
    bool rememberTools,toolsPaused;
    TextBlock toolSummary,modeLine,toolCopy;
    CheckBox toolKeep;
    Button[] toolButtons;
    readonly TextBlock[] toolTags=new TextBlock[11];
    readonly Border[] toolRows=new Border[11];
    void LoadTools(){
        try{
            string path=Path.Combine(Preferences,ToolFile);
            if(!File.Exists(path))return;
            var parts=File.ReadAllLines(path);
            if(parts.Length!=2 || parts[0]!="Ys8.Adventure.1" || (parts[1]!="0" && parts[1]!="1" && parts[1]!="2"))throw new IOException();
            desiredTools=int.Parse(parts[1]);rememberTools=desiredTools!=0;
        }catch{Say("未读取冒险能力偏好，暂用原版。",true);}
    }
    void SaveTools(int mode,bool keep){
        if(mode<0 || mode>2)throw new IOException("未知的冒险能力模式。");
        StoreText(ToolFile,new[]{"Ys8.Adventure.1",(keep?mode:0).ToString()});
    }
    void SetTools(int mode){
        if(mode<0 || mode>2)throw new IOException("请重新选择冒险能力。");
        bool keep=rememberTools && mode!=0;
        if(mode==0 && live!=null && live.Alive)live.ToggleTools(0);
        if(rememberTools)SaveTools(mode,keep);
        rememberTools=keep;desiredTools=mode;toolsPaused=false;
        if(mode==0)toolTicks=0;
        TickTools();ShowActive();
        if(toolsPaused)throw new IOException("冒险能力未能切换，请检查游戏版本和冲突模组。");
    }
    void TickTools(){
        try{
            if(!toolsPaused && (desiredTools!=0 || (live!=null && live.ToolMode!=0))){
                bool scene=Ready && live.ToolScene();
                toolTicks=scene?Math.Min(2,toolTicks+1):0;
                if(live!=null && live.Alive){
                    if(!scene || desiredTools==0)live.ToggleTools(0);
                    else if(toolTicks>=2 && live.ToolMode!=desiredTools && live.ToolsWritable())live.ToggleTools(desiredTools);
                }
            }
        }catch(Exception ex){toolsPaused=true;Say(ex.Message,true);}
        if(tabIndex==14 && toolButtons!=null && WindowState!=WindowState.Minimized)PaintTools();
    }
    void EndTools(){
        if(live!=null && live.Alive && live.ToolMode!=0)live.ToggleTools(0);
    }
    void GameEndedTools(){
        if(!rememberTools)desiredTools=0;
        toolsPaused=false;toolTicks=0;
    }
    void PaintTools(){
        int[] info=null;
        if(Ready)try{info=live.ToolInfo();}catch(IOException){}
        int usingMode=Ready?live.ToolMode:0;
        int owned=info==null?0:info.Skip(1).Take(11).Count(x=>x>0);
        toolSummary.Text=info==null?"等待读档":"已获得 "+owned+" / 11   ·   原版 "+info[0]+" 槽";
        modeLine.Text=toolsPaused?"请检查冲突":desiredTools==0?"原版":usingMode==desiredTools?"已启用":!Ready?"等待读档":"等待常规场景";
        modeLine.Foreground=Editor.ColorOf(toolsPaused?"#A3462E":"#087573");
        for(int i=0;i<3;i++){
            var b=toolButtons[i];
            if((bool?)b.Tag==(i==desiredTools))continue;
            b.Tag=i==desiredTools;
            b.Background=Editor.ColorOf(i==desiredTools?accents[theme]:"#EFF5F8");
            b.Foreground=Editor.ColorOf(i==desiredTools?"#FFFFFF":"#23485E");
        }
        toolKeep.IsEnabled=desiredTools>0;
        toolKeep.IsChecked=rememberTools;
        toolCopy.Text=desiredTools==0?"按游戏原有槽位生效。选择模式后可开启自动恢复。":
            desiredTools==1?"已获得的冒险具同时生效，保留原有装备栏。":"包括未获得的冒险具。提前越过地形可能影响剧情。";
        for(int j=0;j<11;j++){
            int state=info==null?-1:info[1+toolOrder[j]-735];
            bool on=info!=null && (usingMode==2 || (usingMode==1 && state>0) || state==2);
            string text=state<0?"—":state==2?"已装备":state==1?(on?"已启用":"已获得"):on?"临时启用":"未获得";
            if(toolTags[j].Text==text)continue;
            toolTags[j].Text=text;
            toolRows[j].Background=Editor.ColorOf(on?"#DCF4ED":j%2==0?"#EDF5F9":"#F7FAFC");
            toolTags[j].Foreground=Editor.ColorOf(on?"#07695F":"#547184");
        }
        toolNext.Text=rememberTools?"读档自动恢复":desiredTools==0?"沿用游戏设置":"仅本次运行";
        toolModeTitle.Text=toolLabels[desiredTools];
    }
    System.Windows.Media.ImageBrush toolBackdrop;
    TextBlock toolNext,toolModeTitle;
    TextBlock compatibility;
    static string Fingerprint(string file){
        if(!File.Exists(file))return "缺失";
        try{
            using(var sha=System.Security.Cryptography.SHA256.Create())
            using(var stream=File.OpenRead(file))
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","");
        }catch(IOException){return "无法读取";}catch(UnauthorizedAccessException){return "无读取权限";}
    }
    internal static string LocalCheck(string dir,out string details){
        string exe=Fingerprint(Path.Combine(dir,"ys8.exe"));
        string items=Fingerprint(Path.Combine(dir,@"text\ja\item.csv"));
        string original=Fingerprint(Path.Combine(dir,@"Ys8-ModProject\equipment\item.original.csv"));
        bool clean=items==Catalog.OriginalHash;
        bool hasBase=original==Catalog.OriginalHash;
        bool core=File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Ys8Core.dll"));
        string label=(exe==LiveGear.GameHash?"程序匹配":"程序不符")+"  ·  "+
            (original!="缺失" && !hasBase?"备份不符":clean?"物品表匹配":items.Length==64 && hasBase?"物品表有改动":"物品表不符")+
            (core?"":"  ·  缺少控制库");
        details="伊苏 VIII  R49 / Windows x64\n"+label+"\nys8.exe  "+exe+"\nitem.csv  "+items+"\nitem.original.csv  "+original;
        return label;
    }
    void RunCheck(bool copy){
        string report;
        compatibility.Text=LocalCheck(catalog.Root,out report);
        compatibility.ToolTip=report;
        if(copy){Clipboard.SetText(report);Say("已复制文件校验结果，不含个人路径、账号和存档。");}
    }
    FrameworkElement AdventurePage(){
        toolSummary=Sub("",14);toolSummary.HorizontalAlignment=HorizontalAlignment.Right;
        var list=new StackPanel();
        for(int j=0;j<11;j++){
            int id=toolOrder[j];
            var tag=toolTags[j]=Sub("",14);tag.HorizontalAlignment=HorizontalAlignment.Right;
            var index=Sub((j+1).ToString("00"));
            var row=Row("19,*,100,70",index,T(Stock.ById[id].Name,15),Sub(toolUse[id-735],14),tag);
            var band=toolRows[j]=new Border{Child=row,CornerRadius=new CornerRadius(9),Height=40,Padding=new Thickness(12,0,12,0),Margin=new Thickness(0,0,0,5)};
            list.Children.Add(band);
        }
        var inventory=PanelCard(Row("*,185",T("冒险具",22),toolSummary),list,Sub("原版装备栏保持不变。试炼及禁用冒险具的场景自动暂停。"));
        modeLine=Sub("",14);modeLine.HorizontalAlignment=HorizontalAlignment.Right;
        toolButtons=Enumerable.Range(0,3).Select(i=>Do(toolLabels[i],()=>SetTools(i))).ToArray();
        toolKeep=Check("记住此模式，读档后自动恢复");
        toolKeep.Click+=(s,e)=>{
            bool wanted=toolKeep.IsChecked==true;
            try{SaveTools(desiredTools,wanted);rememberTools=wanted;Say(wanted?"已记住冒险能力，适用于这份游戏的所有存档。":"已取消自动恢复，本次设置保留。");}
            catch(Exception err){toolKeep.IsChecked=rememberTools;Say(err.Message,true);}
        };
        toolCopy=T("",15);toolCopy.MinHeight=43;
        var top=PanelCard(BlockTitle("\uE81E","能力模式",modeLine),Row("*,*,*",toolButtons),toolCopy,
            toolKeep,Sub("只恢复冒险能力，适用于所有存档。需同时运行修改器。"),
            Row("*,*",B("编辑方案",()=>SelectPage(12)),B("备份存档",()=>SelectPage(13))));
        var crop=new Border{CornerRadius=new CornerRadius(16),ClipToBounds=true,Height=132,Background=Editor.ColorOf("#EDFAFF")};
        var backdrop=new System.Windows.Media.ImageBrush(Scene.Art(theme)){Stretch=System.Windows.Media.Stretch.UniformToFill,AlignmentX=System.Windows.Media.AlignmentX.Right};
        crop.Background=backdrop;
        var overlay=new System.Windows.Media.LinearGradientBrush(System.Windows.Media.Color.FromArgb(255,243,252,255),System.Windows.Media.Color.FromArgb(0,243,252,255),0);
        overlay.GradientStops.Add(new System.Windows.Media.GradientStop(System.Windows.Media.Color.FromArgb(239,243,252,255),0.34));
        var label=Stack(toolModeTitle=T("",23),toolNext=Sub("",14));label.Margin=new Thickness(22,11,0,0);label.VerticalAlignment=VerticalAlignment.Center;
        crop.Child=new Border{CornerRadius=new CornerRadius(16),Background=overlay,Child=label};
        toolBackdrop=backdrop;
        compatibility=Sub("目标版本   Steam  ·  9885278",14);
        var verify=PanelCard(BlockTitle("\uE9D9","版本自检",Do("复制结果",()=>RunCheck(true))),
            Row("*,100",compatibility,Do("检查",()=>RunCheck(false))));
        return Row("*,*",WrapCard(inventory),new ScrollViewer{Content=Stack(crop,top,verify),VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
    }
 }
}
