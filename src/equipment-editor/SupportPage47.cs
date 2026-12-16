// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Threading.Tasks;

namespace Ys8Gear {
 internal sealed partial class Workshop {
    readonly KeyTransfer transfer=new KeyTransfer(KeyTransfer.AppDir);
    TextBlock transferInfo,versionLine,releaseNotes,reportStatus;
    TextBox reportPreview;
    Button checkRelease,releasePage,importKeys,undoKeys,generate,copyReport,saveReport;
    CheckBox allowPreview;
    ComboBox sourceVersions;
    PublicRelease foundRelease;
    static void OpenProject(string suffix){
        Process.Start(new ProcessStartInfo(PublicRelease.Project+suffix){UseShellExecute=true});
    }
    async void CheckRelease(){
        if(!checkRelease.IsEnabled)return;
        ManualQuery();
        checkRelease.IsEnabled=allowPreview.IsEnabled=installRelease.IsEnabled=false;
        versionLine.Text="正在查询 GitHub…";
        foundRelease=null;releaseNotes.Text="";UpdateSkipBar();
        bool test=allowPreview.IsChecked==true;
        try{
            var r=await Task.Run(()=>PublicRelease.Fetch(test));
            RecordCheck(r);
            if(r!=null && tabIndex==15 && finder.Visibility!=Visibility.Visible)OpenChangeCard(r);
        }catch(WebException ex){
            using(var response=ex.Response as HttpWebResponse){
                versionLine.Text=response!=null && ((int)response.StatusCode==403 || (int)response.StatusCode==429)?"请求受限，请稍后再试":"暂时无法连接 GitHub";
            }
            releaseNotes.Text="可以直接打开发布页查看。";
        }catch(Exception){versionLine.Text="无法读取发布列表，请查看发布页。";}
        finally{checkRelease.IsEnabled=allowPreview.IsEnabled=installRelease.IsEnabled=true;}
    }
    void RefreshTransfer(){
        var options=transfer.Available();
        sourceVersions.ItemsSource=options.Select(x=>"R"+x).ToArray();
        sourceVersions.SelectedIndex=options.Length==0?-1:0;
        sourceVersions.IsEnabled=importKeys.IsEnabled=options.Length>0;
        undoKeys.IsEnabled=transfer.CanRestore;
        transferInfo.Text=KeyTransfer.StartupWarning.Length>0?KeyTransfer.StartupWarning:
            transfer.Status()+(options.Length==0?"  ·  未发现可导入的旧版":"  ·  可选 "+options.Length+" 个版本");
    }
    void MigrateNow(bool undo){
        if(PendingKeys){Say("请先保存或放弃快捷键页的更改。",true);return;}
        int source=0;
        if(!undo && (sourceVersions.SelectedItem==null || !int.TryParse(sourceVersions.SelectedItem.ToString().Substring(1),out source)))return;
        if(!Confirm(undo?"恢复上次导入前的快捷键？当前键位将被替换。":"导入 R"+source+" 快捷键？将备份当前键位，保留原有方案与偏好。"))return;
        transfer.Import(source,undo,false);
        KeyTransfer.StartupWarning="";
        BindingKeys.Reload(true);UpdateBindings();
        if(draftKeys!=null){draftKeys=Enumerable.Range(0,25).Select(BindingKeys.Code).ToArray();ShowKeys();}
        if(planIndex>=0)FillPlan(planIndex,ReadPlan());
        SendAction(139);RefreshTransfer();Say(undo?"已撤销上次导入。":"已导入快捷键，旧版文件不变。");
    }
    static string BuildNumber(){
        try{
            int build;
            if(int.TryParse(Convert.ToString(Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion","CurrentBuildNumber",null)),out build) && build>0)
                return "Build "+build;
        }catch(System.Security.SecurityException){}catch(UnauthorizedAccessException){}catch(IOException){}
        return "版本未知";
    }
    internal static string Diagnostic(string game,string folder,bool ready,bool attached,bool core,out string summary){
        string files;
        summary=LocalCheck(game,out files);
        var keys=KeyTransfer.TryRead(Path.Combine(folder,"hotkeys.txt"));
        string keyState=keys==null?"缺失或格式异常":keys.Count(k=>k!=0)+" / 25 已绑定";
        return "海岛手记  ·  "+PublicRelease.Current+Environment.NewLine+
            "目标版本  Steam 9885278"+Environment.NewLine+
            "系统  Windows "+BuildNumber()+"   /   "+(Environment.Is64BitProcess?"x64":"x86")+Environment.NewLine+
            "读档  "+(ready?"就绪":attached?"等待场景":"未连接")+"   ·   控制库  "+(core?"运行中":"未启动")+Environment.NewLine+
            "快捷键  "+keyState+Environment.NewLine+
            "副本编辑器  "+(File.Exists(Path.Combine(folder,"Ys8MaterialCopyEditor.exe"))?"存在":"缺失")+Environment.NewLine+
            Environment.NewLine+string.Join(Environment.NewLine,files.Split('\n').Skip(1))+Environment.NewLine+
            "Ys8Core.dll  "+Fingerprint(Path.Combine(folder,"Ys8Core.dll"))+Environment.NewLine+
            "修改器  "+Fingerprint(Path.Combine(folder,"伊苏8修改器.exe"));
    }
    async void CreateDiagnostic(){
        generate.IsEnabled=false;copyReport.IsEnabled=false;saveReport.IsEnabled=false;
        reportStatus.Text="正在校验本地文件…";reportPreview.Text="";
        string dir=catalog.Root,summary="";
        bool ready=Ready,attached=live!=null,running=controller!=IntPtr.Zero;
        try{
            reportPreview.Text=await Task.Run(()=>Diagnostic(dir,KeyTransfer.AppDir,ready,attached,running,out summary));
            reportStatus.Text=summary;copyReport.IsEnabled=saveReport.IsEnabled=true;generate.Content="重新生成";
        }catch(Exception){reportStatus.Text="生成失败，请检查文件是否可读。";}
        finally{generate.IsEnabled=true;}
    }
    void StoreReport(){
        var dialog=new Microsoft.Win32.SaveFileDialog{Title="保存诊断报告",DefaultExt=".txt",Filter="文本文件|*.txt",FileName="Ys8-R50-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".txt"};
        if(dialog.ShowDialog(this)!=true)return;
        if(!string.Equals(Path.GetExtension(dialog.FileName),".txt",StringComparison.OrdinalIgnoreCase) || File.Exists(dialog.FileName))
            throw new IOException("请指定一个新的 .txt 文件。");
        using(var stream=new FileStream(dialog.FileName,FileMode.CreateNew,FileAccess.Write))
        using(var writer=new StreamWriter(stream,new System.Text.UTF8Encoding(true)))writer.Write(reportPreview.Text);
        Say("诊断报告已保存。");
    }
    FrameworkElement MaintenancePage(){
        var label=Stack(T("海岛手记",22),Sub("R50   ·   "+PublicRelease.Current));
        label.VerticalAlignment=VerticalAlignment.Center;label.Margin=new Thickness(20,10,0,0);
        var head=new Border{CornerRadius=new CornerRadius(16),Height=92,Child=label,
            Background=new ImageBrush(Scene.Art(theme)){Stretch=Stretch.Fill}};
        versionLine=T("当前版本  "+PublicRelease.Current,14);
        releaseNotes=Sub("");releaseNotes.MaxHeight=52;releaseNotes.TextTrimming=TextTrimming.CharacterEllipsis;
        if(releaseOptions==null)releaseOptions=ReleaseOptions.Read(Preferences);
        allowPreview=Check("包括测试版");allowPreview.IsChecked=releaseOptions.Preview;
        checkAtLaunch=Check("启动后自动检查，有新版时提醒");checkAtLaunch.IsChecked=releaseOptions.Automatic;
        recycleRelease=Check("新版启动成功后，将当前版本移入回收站");recycleRelease.IsChecked=releaseOptions.Recycle;
        foreach(var toggle in new[]{checkAtLaunch,allowPreview,recycleRelease}){toggle.Checked+=OptionChanged;toggle.Unchecked+=OptionChanged;}
        readChanges=Do("查看改动",()=>{if(foundRelease!=null)OpenChangeCard(foundRelease);});
        readChanges.Height=30;
        skipStatus=Sub("");
        skipChoice=Do("跳过此版本",()=>{
            if(releaseOptions.Skipped!="")SkipTag("");
            else if(foundRelease!=null)SkipTag(foundRelease.Tag);
        });
        skipChoice.Height=31;
        skipBar=Row("*,115",skipStatus,skipChoice);
        transferProgress=new ProgressBar{Minimum=0,Maximum=100,Height=5,Visibility=Visibility.Collapsed,Foreground=Editor.ColorOf("#087D81"),Background=Editor.ColorOf("#D8EBEF"),BorderThickness=new Thickness(0)};
        changesBody=new StackPanel{Visibility=Visibility.Collapsed};
        if(lastCheck!="")DisplayCheck();else UpdateSkipBar();
        var update=PanelCard(BlockTitle("\uE895","版本更新",allowPreview),Row("*,106",versionLine,readChanges),transferProgress,
            Row("*,*,86",installRelease=Do("一键更新",OneClick,true),checkRelease=Do("检查更新",CheckRelease),releasePage=Do("发布页 ↗",()=>OpenProject(foundRelease==null?"/releases":"/releases/tag/"+foundRelease.Tag))),
            changesBody,skipBar,checkAtLaunch,recycleRelease,releaseNotes);
        releaseNotes.Margin=new Thickness(0);
        foreach(FrameworkElement element in ((StackPanel)update.Child).Children){
            if(element.Margin.Top>0)element.Margin=new Thickness(0,8,0,0);
        }
        transferInfo=Sub("",14);sourceVersions=Pick();
        var settings=PanelCard(BlockTitle("\uE8B5","配置迁移",B("快捷键",()=>SelectPage(11))),transferInfo,
            Row("*,112,100",sourceVersions,importKeys=Do("导入键位",()=>MigrateNow(false),true),undoKeys=Do("撤销导入",()=>MigrateNow(true))),
            Sub("首次启动自动导入旧版键位，方案和偏好沿用原设置。"));
        reportStatus=Sub("等待生成",14);
        reportPreview=new TextBox{IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            Text="在这里预览报告。复制或另存后，你可以自行决定是否分享。",Height=326,Padding=new Thickness(10),FontSize=13,VerticalContentAlignment=VerticalAlignment.Top};
        var diag=PanelCard(BlockTitle("\uE9D9","问题诊断",generate=Do("生成报告",CreateDiagnostic,true)),
            Sub("只在本机检查程序、物品表和运行状态。报告不包含账号、个人路径、按键内容、存档或对话。"),reportStatus,reportPreview,
            Row("*,*",copyReport=Do("复制报告",()=>{Clipboard.SetText(reportPreview.Text);Say("已复制，未上传。");}),saveReport=Do("另存为…",StoreReport)),
            Row("*,*",Do("反馈问题",()=>OpenProject("/issues/new")),Do("项目主页",()=>OpenProject(""))),
            Sub("GPL-3.0-only   ·   通过 GitHub 查询版本，点击更新后下载。"));
        copyReport.IsEnabled=saveReport.IsEnabled=false;
        return Row("*,*",new ScrollViewer{Content=Stack(head,update,settings),VerticalScrollBarVisibility=ScrollBarVisibility.Auto},WrapCard(diag));
    }
 }
}
