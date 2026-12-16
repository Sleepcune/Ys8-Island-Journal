// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Ys8Gear {
 internal sealed class ReleaseOptions {
    internal const string FileName="update-options.txt";
    internal bool Automatic=true,Preview=true,Recycle=true;
    internal string Encode(){return (Automatic?"1":"0")+(Preview?"1":"0")+(Recycle?"1":"0");}
    internal static ReleaseOptions Read(string dir){
        string p=Path.Combine(dir,FileName);
        try{
            if(!File.Exists(p))return new ReleaseOptions();
            if(new FileInfo(p).Length<64){
                string s=File.ReadAllText(p).Trim();
                if(Regex.IsMatch(s,@"\A[01]{3}\z"))
                    return new ReleaseOptions{Automatic=s[0]=='1',Preview=s[1]=='1',Recycle=s[2]=='1'};
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
        return new ReleaseOptions{Automatic=false,Preview=false,Recycle=false};
    }
    internal bool Offer(PublicRelease value){
        return Automatic && value!=null && (!value.Preview || Preview) && PublicRelease.Compare(value.Tag,PublicRelease.Current)>0;
    }
 }
 internal sealed partial class Workshop {
    ReleaseOptions releaseOptions;
    CheckBox checkAtLaunch;
    DockPanel statusBar;
    FrameworkElement updateNotice;
    PublicRelease offered;
    bool scheduled,manualRelease;
    int queryId;
    void HideOffer(){
        if(updateNotice!=null)statusBar.Children.Remove(updateNotice);
        updateNotice=null;offered=null;
    }
    void ManualQuery(){
        manualRelease=true;queryId++;HideOffer();
    }
    void OptionChanged(object sender,RoutedEventArgs e){
        bool changed=sender==allowPreview;
        releaseOptions=new ReleaseOptions{Automatic=checkAtLaunch.IsChecked==true,Preview=allowPreview.IsChecked==true,Recycle=recycleRelease.IsChecked==true};
        if(changed || !releaseOptions.Automatic){
            queryId++;HideOffer();
            if(changed){foundRelease=null;releaseNotes.Text="";releasePage.Content="发布页";versionLine.Text="已切换范围，请重新检查。";}
        }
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
            if(!IsLoaded || manualRelease || updating || id!=queryId || !options.Offer(candidate))return;
            ShowOffer(candidate);
        }catch(Exception){/* Background checks are best effort. Manual checks report network errors. */}
    }
    void ShowOffer(PublicRelease candidate){
        HideOffer();
        offered=candidate;
        var row=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(8,4,0,0)};
        var message=T("发现新版  "+candidate.Tag,14);
        message.FontWeight=FontWeights.SemiBold;
        message.VerticalAlignment=VerticalAlignment.Center;
        message.Margin=new Thickness(6,0,12,0);
        row.Children.Add(message);
        var install=Do("立即更新",()=>{
            if(updating || offered!=candidate)return;
            SelectPage(15);
            if(tabIndex==15 && checkRelease!=null)RunUpdate(candidate);
        },true);
        install.ToolTip="下载并校验新版，迁移键位后自动重启。请先退出游戏。";
        var later=Do("稍后",HideOffer);
        later.ToolTip="下次启动时再提醒";
        install.Height=later.Height=30;
        later.Margin=new Thickness(6,0,0,0);
        row.Children.Add(install);row.Children.Add(later);
        DockPanel.SetDock(row,Dock.Right);
        updateNotice=row;
        statusBar.Children.Insert(0,row);
        DisplayOffer();
    }
    void DisplayOffer(){
        if(offered==null || versionLine==null)return;
        foundRelease=offered;
        versionLine.Text="有新版本  ·  "+offered.Tag;
        releaseNotes.Text=offered.Summary;
    }
 }
}
