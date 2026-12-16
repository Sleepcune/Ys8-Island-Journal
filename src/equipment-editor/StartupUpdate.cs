// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Ys8Gear {
 internal sealed class ReleaseOptions {
    internal const string FileName="update-options.txt";
    internal const string SkipFile="skipped-release.txt";
    internal string Skipped="";
    internal static string ReadSkip(string dir){
        try{
            var p=Path.Combine(dir,SkipFile);
            if(File.Exists(p) && new FileInfo(p).Length<=128){
                string value=File.ReadAllText(p).Trim();
                if(PublicRelease.ValidTag(value) && PublicRelease.Compare(value,PublicRelease.Current)>0)return value;
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
        return "";
    }
    internal bool Automatic=true,Preview=true,Recycle=true;
    internal string Encode(){return (Automatic?"1":"0")+(Preview?"1":"0")+(Recycle?"1":"0");}
    internal static ReleaseOptions Read(string dir){
        string p=Path.Combine(dir,FileName),skip=ReadSkip(dir);
        try{
            if(!File.Exists(p))return new ReleaseOptions{Skipped=skip};
            if(new FileInfo(p).Length<64){
                string s=File.ReadAllText(p).Trim();
                if(Regex.IsMatch(s,@"\A[01]{3}\z"))
                    return new ReleaseOptions{Skipped=skip,Automatic=s[0]=='1',Preview=s[1]=='1',Recycle=s[2]=='1'};
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
        return new ReleaseOptions{Automatic=false,Preview=false,Recycle=false};
    }
    internal bool Offer(PublicRelease value){
        return Automatic && value!=null && value.Tag!=Skipped && (!value.Preview || Preview) && PublicRelease.Compare(value.Tag,PublicRelease.Current)>0;
    }
 }
 internal sealed partial class Workshop {
    ReleaseOptions releaseOptions;
    CheckBox checkAtLaunch;
    DockPanel statusBar;
    StackPanel changesBody;
    PublicRelease offered;
    bool scheduled,manualRelease;
    int queryId;
    Button skipChoice,readChanges;
    TextBlock skipStatus;
    FrameworkElement skipBar;
    ProgressBar transferProgress;
    string lastCheck="";
    Border homeCover;
    RowDefinition mainRow,speedRow;
    ScrollViewer homeScroll;
    Border[] homeCards;
    readonly Grid bulletin=new Grid();
    void HomeNotice(bool visible){
        bulletin.Children.Clear();
        if(homeCover==null)return;
        homeCover.Height=visible?106:130;
        homeCover.Margin=new Thickness(0,0,0,visible?6:10);
        mainRow.MinHeight=visible?235:276;speedRow.MinHeight=visible?100:115;
        foreach(Border card in homeCards){
            card.Padding=visible?new Thickness(18,9,18,9):new Thickness(21,17,21,17);
            var lines=((StackPanel)card.Child).Children;
            for(int i=1;i<lines.Count;i++)((FrameworkElement)lines[i]).Margin=new Thickness(0,visible?7:12,0,0);
        }
        homeScroll.VerticalScrollBarVisibility=visible?ScrollBarVisibility.Auto:ScrollBarVisibility.Disabled;
    }
    void ShowBulletin(PublicRelease candidate){
        HideOffer();offered=candidate;
        var badge=T("发现新版  "+(candidate.Heading??candidate.Tag),17);
        badge.FontWeight=FontWeights.Bold;
        var code=Sub((candidate.Preview?"测试版":"正式版")+"  "+candidate.Tag);
        code.Margin=new Thickness(0,2,0,4);
        var detail=Do("完整说明  ↗",()=>OpenProject("/releases/tag/"+candidate.Tag));
        detail.Height=25;detail.HorizontalAlignment=HorizontalAlignment.Left;detail.FontSize=12;
        var left=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
        left.Children.Add(badge);left.Children.Add(code);left.Children.Add(detail);
        var list=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
        int i=0;
        foreach(var line in candidate.Summary.Split('\n')){
            var number=T((++i).ToString("00"),12);
            number.FontWeight=FontWeights.Bold;number.Foreground=Editor.ColorOf(accents[theme]);
            number.Margin=new Thickness(0,3,0,0);number.VerticalAlignment=VerticalAlignment.Top;
            var label=T(line,14);label.LineHeight=22;
            var row=Row("18,*",number,label);
            row.Margin=new Thickness(0,1,4,1);
            list.Children.Add(row);
        }
        var changes=new ScrollViewer{Content=list,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
        var install=Do("立即更新",()=>{
            if(updating || offered!=candidate)return;
            SelectPage(15);
            if(tabIndex==15 && checkRelease!=null)RunUpdate(candidate);
        },true);
        install.ToolTip="请先退出游戏。校验新版并迁移键位后重启。";
        var later=Do("稍后",HideOffer);
        later.ToolTip="只收起本次提醒，下次启动再提示。";
        var skip=Do("跳过此版本",()=>SkipTag(candidate.Tag));
        skip.ToolTip="仅跳过 "+candidate.Tag+"，可在更新与诊断中恢复。";
        later.Height=skip.Height=30;later.FontSize=skip.FontSize=13;
        var actions=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
        install.Margin=new Thickness(0,0,0,6);
        actions.Children.Add(install);actions.Children.Add(Row("*,57",skip,later));
        var divider=new Border{Background=Editor.ColorOf("#C8E3E6"),Margin=new Thickness(0,4,0,4)};
        var bar=new Border{CornerRadius=new CornerRadius(16),Background=new LinearGradientBrush(
            Editor.ColorOf(tintA[theme]).Color,Editor.ColorOf("#FFFFFF").Color,0),
            BorderBrush=Editor.ColorOf("#FFFFFF"),BorderThickness=new Thickness(1),
            Height=100,Margin=new Thickness(0,0,0,10),Padding=new Thickness(17,9,14,9),
            Child=Row("148,1,*,174",left,divider,changes,actions)};
        HomeNotice(true);
        bulletin.Children.Add(bar);
    }
    void HideOffer(){
        if(bulletin.Children.Count>0)HomeNotice(false);
        if(changesBody!=null){changesBody.Visibility=Visibility.Collapsed;readChanges.Content="查看改动";}
        offered=null;
    }
    void UpdateSkipBar(){
        if(skipBar==null || releaseOptions==null)return;
        bool active=releaseOptions.Skipped!="";
        bool eligible=foundRelease!=null && PublicRelease.Compare(foundRelease.Tag,PublicRelease.Current)>0;
        readChanges.Visibility=foundRelease==null?Visibility.Collapsed:Visibility.Visible;
        skipBar.Visibility=active || eligible?Visibility.Visible:Visibility.Collapsed;
        skipStatus.Text=active?"已跳过  "+releaseOptions.Skipped:releaseOptions.Automatic?"下次启动仍会提醒":"启动检查已关闭";
        skipChoice.Content=active?"恢复提醒":"跳过此版本";
    }
    void SkipTag(string tag){
        if(tag!="" && !PublicRelease.ValidTag(tag))return;
        try{StoreText(ReleaseOptions.SkipFile,new[]{tag});}
        catch(Exception){Say("未能保存，请检查配置目录的写入权限。",true);return;}
        releaseOptions.Skipped=tag;queryId++;
        if(tag!="" && offered!=null && offered.Tag==tag)HideOffer();
        UpdateSkipBar();
        Say(tag==""?"已恢复新版提醒。":"已跳过 "+tag+"。手动检查仍可安装，可在「更新与诊断」恢复。");
    }
    void RecordCheck(PublicRelease value){
        foundRelease=value;
        lastCheck=DateTime.Now.ToString("HH:mm")+" 已检查";
        DisplayCheck();
    }
    void DisplayCheck(){
        var value=foundRelease;
        if(versionLine!=null){
            if(value==null)versionLine.Text=lastCheck+"  ·  暂无匹配版本";
            else{
                int diff=PublicRelease.Compare(value.Tag,PublicRelease.Current);
                versionLine.Text=(diff>0?"发现新版  "+value.Tag:diff==0?"已是最新版本":"当前版本较新")+"  ·  "+lastCheck;
            }
        }
        UpdateSkipBar();
    }
    void OpenChangeCard(PublicRelease candidate){
        if(candidate==null || updating || changesBody==null)return;
        if(changesBody.Visibility==Visibility.Visible){HideOffer();return;}
        changesBody.Children.Clear();
        int i=0;
        foreach(var line in candidate.Summary.Split('\n')){
            var num=T((++i).ToString("00"),12);
            num.Margin=new Thickness(0,3,0,0);num.VerticalAlignment=VerticalAlignment.Top;
            num.Foreground=Editor.ColorOf(accents[theme]);num.FontWeight=FontWeights.Bold;
            var label=T(line,14);label.LineHeight=21;
            var row=Row("18,*",num,label);row.Margin=new Thickness(0,3,0,3);
            changesBody.Children.Add(row);
        }
        changesBody.Visibility=Visibility.Visible;readChanges.Content="收起改动";
        if(PublicRelease.Compare(candidate.Tag,PublicRelease.Current)>0)offered=candidate;
    }
    void ManualQuery(){
        manualRelease=true;queryId++;HideOffer();
    }
    void OptionChanged(object sender,RoutedEventArgs e){
        bool changed=sender==allowPreview;
        releaseOptions=new ReleaseOptions{Skipped=releaseOptions.Skipped,Automatic=checkAtLaunch.IsChecked==true,Preview=allowPreview.IsChecked==true,Recycle=recycleRelease.IsChecked==true};
        if(changed || !releaseOptions.Automatic){
            queryId++;HideOffer();
            if(changed){foundRelease=null;releaseNotes.Text="";lastCheck="";versionLine.Text="已切换范围，请重新检查。";}
        }
        UpdateSkipBar();
        try{StoreText(ReleaseOptions.FileName,new[]{releaseOptions.Encode()});}
        catch(Exception){Say("偏好未能写入，本次设置仅在当前窗口有效。",true);}
    }
    internal void WindowReady(){
        if(scheduled)return;
        scheduled=true;
        if(!string.IsNullOrEmpty(Environment.GetEnvironmentVariable(Upgrade.Env))){CompleteUpgrade();return;}
        ScheduleCheck();
    }
    async void ScheduleCheck(){
        // Do not mount the support page, load the network stack or touch disk on first paint.
        int id=queryId;
        try{
            await Task.Delay(1800);
            if(!IsLoaded || manualRelease || updating || id!=queryId)return;
            string dir=Preferences;
            var options=releaseOptions??await Task.Run(()=>ReleaseOptions.Read(dir));
            if(!IsLoaded || manualRelease || updating || id!=queryId || !options.Automatic)return;
            if(releaseOptions==null)releaseOptions=options;
            var candidate=await Task.Run(()=>PublicRelease.Fetch(options.Preview,true));
            if(!IsLoaded || manualRelease || updating || id!=queryId)return;
            RecordCheck(candidate);
            if(options.Offer(candidate) && tabIndex==10 && finder.Visibility!=Visibility.Visible)ShowBulletin(candidate);
            else if(options.Offer(candidate) && tabIndex==15)OpenChangeCard(candidate);
            else if(options.Offer(candidate))Say("发现新版 "+candidate.Tag+"，可在「更新与诊断」查看改动。");
        }catch(Exception){/* Background checks are best effort. Manual checks report network errors. */}
    }
 }
}
