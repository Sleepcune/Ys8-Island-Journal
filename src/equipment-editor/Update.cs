// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.VisualBasic.FileIO;

namespace Ys8Gear {
 internal static class Upgrade {
    internal const string Exe="伊苏8修改器.exe",Prefix="伊苏8修改器-R",Env="YS8_UPGRADE_R48";
    internal static readonly string[] Files={Exe,"Ys8Core.dll","Ys8MaterialCopyEditor.exe","hotkeys.txt","LICENSE","README.md","道具清单.txt","使用说明.txt"};
    const int Max=32*1024*1024;
    static readonly Regex Line=new Regex(@"\A([a-fA-F0-9]{64})  (Ys8-Island-Journal-R([1-9][0-9]{0,5})\.zip)\z");
    static bool ClearPath(string p){return (File.GetAttributes(p)&FileAttributes.ReparsePoint)==0;}
    internal static bool InUse(){
        foreach(string name in new[]{"ys8","Ys8MaterialCopyEditor"})
            foreach(var p in Process.GetProcessesByName(name))using(p){if(!p.HasExited)return true;}
        return false;
    }
    internal static bool Trusted(Uri url){
        return url.IsAbsoluteUri && url.Scheme=="https" && url.IsDefaultPort && url.UserInfo=="" &&
            (url.Host=="github.com" || url.Host=="release-assets.githubusercontent.com" || url.Host=="objects.githubusercontent.com");
    }
    static byte[] Retrieve(string address,int limit,Action<string> progress){
        var url=new Uri(address);
        var clock=Stopwatch.StartNew();
        for(int hop=0;hop<4 && Trusted(url);hop++){
            if((int)ServicePointManager.SecurityProtocol!=0)ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
            var req=(HttpWebRequest)WebRequest.Create(url);
            req.UserAgent="Ys8-Island-Journal/"+PublicRelease.Revision;
            req.AllowAutoRedirect=false;req.Timeout=15000;req.ReadWriteTimeout=15000;
            using(var res=(HttpWebResponse)req.GetResponse()){
                int code=(int)res.StatusCode;
                if(code==301 || code==302 || code==303 || code==307 || code==308){
                    url=new Uri(url,res.Headers["Location"]);continue;
                }
                if(code!=200 || res.ContentLength>limit)throw new InvalidDataException("下载大小或状态异常。");
                using(var stream=res.GetResponseStream())
                using(var buffer=new MemoryStream()){
                    byte[] b=new byte[65536];int n,last=-1;
                    while((n=stream.Read(b,0,b.Length))>0){
                        if(buffer.Length+n>limit || clock.Elapsed.TotalSeconds>120)throw new InvalidDataException("下载超时或文件过大。");
                        buffer.Write(b,0,n);
                        if(progress!=null && res.ContentLength>0){
                            int percent=(int)(buffer.Length*100/res.ContentLength);
                            if(percent>=last+3){last=percent;progress("正在下载  ·  "+percent+"%");}
                        }
                    }
                    return buffer.ToArray();
                }
            }
        }
        throw new InvalidDataException("下载地址不在 GitHub 发布源内。");
    }
    internal static int Manifest(string text,int from,out string name,out string hash){
        var rows=text.TrimStart('\uFEFF').Split('\n').Select(x=>Line.Match(x.TrimEnd('\r'))).Where(m=>m.Success).ToArray();
        if(rows.Length!=1)throw new InvalidDataException("缺少唯一的程序包校验信息。");
        var row=rows[0];int n=int.Parse(row.Groups[3].Value);
        if(n<=from)throw new InvalidDataException("已阻止重复安装或降级。");
        name=row.Groups[2].Value;hash=row.Groups[1].Value;
        return n;
    }
    internal static string Digest(byte[] data){
        using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(data)).Replace("-","");
    }
    internal static int Install(PublicRelease release,Action<string> progress){
        if(PublicRelease.Compare(release.Tag,PublicRelease.Current)<=0)throw new InvalidDataException("已是最新版本。");
        string baseUrl=PublicRelease.Project+"/releases/download/"+release.Tag+"/";
        progress("正在读取校验清单…");
        string name,hash;
        int next=Manifest(Encoding.ASCII.GetString(Retrieve(baseUrl+"SHA256SUMS.txt",16384,null)),PublicRelease.Revision,out name,out hash);
        progress("正在下载 R"+next+"…");
        byte[] archive=Retrieve(baseUrl+name,Max,progress);
        progress("正在校验程序包并迁移键位…");
        Prepare(KeyTransfer.AppDir,PublicRelease.Revision,next,archive,hash);
        return next;
    }
    internal static string Sibling(string dir,int n){return Path.Combine(Directory.GetParent(dir).FullName,Prefix+n);}
    internal static int[] ReadKeys(string dir){
        var keys=KeyTransfer.TryRead(Path.Combine(dir,"hotkeys.txt"));
        if(keys==null)throw new InvalidDataException("键位文件异常，请先保存快捷键。");
        return keys;
    }
    internal static void Prepare(string dir,int from,int next,byte[] bytes,string hash){
        if(next<=from || from<1 || bytes.Length>Max || !string.Equals(Digest(bytes),hash,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("版本或 SHA-256 校验失败。");
        if(Path.GetFileName(dir)!=Prefix+from || !ClearPath(dir))throw new InvalidDataException("请保留官方版本文件夹名。");
        string target=Sibling(dir,next),work=target+"."+Guid.NewGuid().ToString("N")+".tmp";
        if(Directory.Exists(target) || File.Exists(target))throw new InvalidDataException("新版目录已存在，未覆盖。请检查该目录。");
        var keys=ReadKeys(dir);
        using(var zip=new ZipArchive(new MemoryStream(bytes,false),ZipArchiveMode.Read)){
            if(zip.Entries.Count>Files.Length+1)throw new InvalidDataException("程序包文件数量异常。");
            var required=new HashSet<string>(Files,StringComparer.Ordinal);
            long total=0;
            string folder=Prefix+next+"/";
            foreach(var e in zip.Entries){
                string full=e.FullName.Replace('\\','/');
                if(full==folder && e.Length==0)continue;
                if(!full.StartsWith(folder,StringComparison.Ordinal) || !required.Remove(full.Substring(folder.Length)) ||
                    e.Length<1 || e.Length>Max || (total+=e.Length)>Max || ((e.ExternalAttributes>>16)&0xf000)==0xa000)
                    throw new InvalidDataException("程序包结构不匹配，已停止。");
            }
            if(required.Count!=0)throw new InvalidDataException("新版文件不完整。");
            Directory.CreateDirectory(work);
            try{
                if(!ClearPath(work))throw new InvalidDataException("临时目录异常。");
                foreach(var e in zip.Entries){
                    if(e.Length==0)continue;
                    string leaf=e.FullName.Substring(folder.Length);
                    using(var input=e.Open())
                    using(var output=new FileStream(Path.Combine(work,leaf),FileMode.CreateNew,FileAccess.Write)){
                        byte[] b=new byte[65536];int n;
                        while((n=input.Read(b,0,b.Length))>0){
                            if(output.Length+n>e.Length)throw new InvalidDataException("解压大小异常。");
                            output.Write(b,0,n);
                        }
                        if(output.Length!=e.Length)throw new InvalidDataException("文件解压不完整。");
                    }
                }
                ReadKeys(work);
                string file=Path.Combine(work,"hotkeys.txt");
                File.Copy(file,Path.Combine(work,"hotkeys.previous.txt"));
                File.WriteAllLines(file,keys.Select(x=>x.ToString()),Encoding.ASCII);
                File.WriteAllText(Path.Combine(work,"migration-r"+next+".txt"),"R"+from,Encoding.ASCII);
                // Indexers and scanners can briefly keep a handle to a just-extracted file.
                for(int attempt=0;;attempt++){
                    if(!ClearPath(work) || !ReadKeys(work).SequenceEqual(ReadKeys(dir)))
                        throw new InvalidDataException("目录或键位有变化，已停止。");
                    try{Directory.Move(work,target);break;}
                    catch(IOException e){
                        int code=e.HResult&65535;
                        if(attempt>=12 || Directory.Exists(target) || File.Exists(target) || (code!=5 && code!=32 && code!=33))throw;
                    }
                    Thread.Sleep(Math.Min(650,100+attempt*100));
                }
            }finally{
                if(Directory.Exists(work) && ClearPath(work)){
                    foreach(string f in Files.Concat(new[]{"hotkeys.previous.txt","migration-r"+next+".txt"})){
                        string path=Path.Combine(work,f);
                        if(File.Exists(path) && ClearPath(path))File.Delete(path);
                    }
                    Directory.Delete(work,false);
                }
            }
        }
    }
    internal static bool Standard(string dir,int id){
        if(id<=0 || Path.GetFileName(dir)!=Prefix+id || !Directory.Exists(dir) || !ClearPath(dir))return false;
        var allowed=new HashSet<string>(Files.Concat(new[]{"hotkeys.previous.txt","migration-r"+id+".txt"}),StringComparer.Ordinal);
        return Files.All(x=>File.Exists(Path.Combine(dir,x))) &&
            Directory.EnumerateFileSystemEntries(dir).All(p=>File.Exists(p) && ClearPath(p) && allowed.Contains(Path.GetFileName(p)));
    }
    internal static bool Recycle(string dir,int from,string current,int revision){
        if(from>=revision || !Standard(dir,from) || Sibling(current,from)!=dir || !ClearPath(current) ||
            Path.GetFileName(current)!=Prefix+revision || !ReadKeys(current).SequenceEqual(ReadKeys(dir)))return false;
        FileSystem.DeleteDirectory(dir,UIOption.OnlyErrorDialogs,RecycleOption.SendToRecycleBin,UICancelOption.ThrowException);
        return !Directory.Exists(dir);
    }
 }

 internal sealed partial class Workshop {
    bool updating,upgradeSeen;
    Button installRelease;
    CheckBox recycleRelease;
    void ProgressUpdate(string line){Dispatcher.BeginInvoke(new Action(()=>{
        if(!updating)return;
        versionLine.Text=line;
        var match=Regex.Match(line,@"([0-9]{1,3})%$");
        if(match.Success){transferProgress.IsIndeterminate=false;transferProgress.Value=int.Parse(match.Groups[1].Value);}
    }));}
    void OneClick(){RunUpdate(offered);}
    async void RunUpdate(PublicRelease selected){
        if(updating || !checkRelease.IsEnabled)return;
        if(PendingChanges().Count>0){versionLine.Text="请先处理未保存的更改或结束试炼。";return;}
        bool preview=allowPreview.IsChecked==true,remove=recycleRelease.IsChecked==true;
        ManualQuery();
        updating=true;
        IsEnabled=false;
        transferProgress.IsIndeterminate=true;transferProgress.Visibility=Visibility.Visible;
        releaseNotes.Text="更新时请保持游戏和存档副本工具关闭。";
        versionLine.Text="正在查询 GitHub…";
        int installed=0;
        try{
            var r=selected??await Task.Run(()=>PublicRelease.Fetch(preview));
            RecordCheck(r);
            if(r==null || PublicRelease.Compare(r.Tag,PublicRelease.Current)<=0){
                versionLine.Text=r==null?"近期发布中未发现正式版":"已是最新版本";
                releaseNotes.Text="无需更新。";return;
            }
            if(Upgrade.InUse()){versionLine.Text="请退出游戏和副本工具后再更新。";return;}
            installed=await Task.Run(()=>Upgrade.Install(r,ProgressUpdate));
            if(Upgrade.InUse())throw new IOException();
            versionLine.Text="正在等待 R"+installed+" 启动…";
            await OpenUpgrade(installed,remove);
        }catch(WebException){versionLine.Text="下载失败，请检查网络或打开发布页。";}
        catch(InvalidDataException e){versionLine.Text=e.Message;}
        catch(IOException e){versionLine.Text=installed>0?"新版未完成交接，旧版已保留。":"目录写入失败，请检查文件占用或权限。错误码 "+(e.HResult&65535);}
        catch(Exception){versionLine.Text=installed>0?"新版未完成交接，请检查 R"+installed+" 文件夹。":"更新未完成，请检查目录权限与磁盘空间。";}
        finally{
            if(updating){
                transferProgress.Visibility=Visibility.Collapsed;transferProgress.IsIndeterminate=false;
                updating=false;IsEnabled=true;
                if(releaseNotes.Text.StartsWith("更新时"))releaseNotes.Text="当前版本已保留。";
            }
        }
    }
    async Task OpenUpgrade(int next,bool remove){
        string folder=Upgrade.Sibling(KeyTransfer.AppDir,next),token=Guid.NewGuid().ToString("N");
        string key=@"Local\Ys8Upgrade"+token;
        using(var ready=new EventWaitHandle(false,EventResetMode.ManualReset,key))
        using(var accept=new EventWaitHandle(false,EventResetMode.ManualReset,key+"OK")){
            var info=new ProcessStartInfo(Path.Combine(folder,Upgrade.Exe),"--support"){UseShellExecute=false,WorkingDirectory=folder};
            info.EnvironmentVariables[Upgrade.Env]=token+" "+Process.GetCurrentProcess().Id+" "+PublicRelease.Revision+" "+(remove?"1":"0");
            using(var child=Process.Start(info)){
                bool ok=await Task.Run(()=>ready.WaitOne(25000));
                if(!ok || child.HasExited || Upgrade.InUse())throw new IOException();
                updating=false;IsEnabled=true;
                EventHandler done=(s,e)=>accept.Set();
                Closed+=done;
                try{Close();}finally{Closed-=done;}
                if(IsVisible){transferProgress.Visibility=Visibility.Collapsed;versionLine.Text="已取消关闭，旧版将保留。";}
            }
        }
    }
    internal async void CompleteUpgrade(){
        if(upgradeSeen)return;
        upgradeSeen=true;
        string message=Environment.GetEnvironmentVariable(Upgrade.Env);
        if(string.IsNullOrEmpty(message) || versionLine==null)return;
        Environment.SetEnvironmentVariable(Upgrade.Env,null);
        string[] a=message.Split(' ');
        int pid,from;Guid token;
        if(a.Length!=4 || !Guid.TryParseExact(a[0],"N",out token) || !int.TryParse(a[1],out pid) ||
            !int.TryParse(a[2],out from) || from<1 || from>=PublicRelease.Revision)return;
        string folder=KeyTransfer.AppDir,old=Upgrade.Sibling(folder,from);
        string key=@"Local\Ys8Upgrade"+a[0];
        updating=true;IsEnabled=false;
        try{
            using(var parent=Process.GetProcessById(pid))
            using(var ready=EventWaitHandle.OpenExisting(key))
            using(var accept=EventWaitHandle.OpenExisting(key+"OK")){
                if(!string.Equals(parent.MainModule.FileName,Path.Combine(old,Upgrade.Exe),StringComparison.OrdinalIgnoreCase) ||
                    !Upgrade.ReadKeys(old).SequenceEqual(Upgrade.ReadKeys(folder)) ||
                    !Upgrade.ReadKeys(folder).SequenceEqual(Enumerable.Range(0,25).Select(BindingKeys.Code)))throw new IOException();
                versionLine.Text="配置已迁移，正在完成更新…";
                ready.Set();
                if(!await Task.Run(()=>accept.WaitOne(10000) && parent.WaitForExit(10000)))throw new IOException();
            }
            versionLine.Text="已更新到 R"+PublicRelease.Revision+"  ·  键位已迁移";
            releaseNotes.Text="R"+from+" 已保留。";
            if(a[3]=="1" && !Upgrade.InUse()){
                try{
                    bool done=Upgrade.Recycle(old,from,folder,PublicRelease.Revision);
                    releaseNotes.Text=done?"R"+from+" 已移入回收站。":"旧版有额外文件或配置变化，已保留。";
                }catch(Exception){releaseNotes.Text="旧版清理未完成，请检查 R"+from+" 目录。";}
            }
            RefreshTransfer();
        }catch(Exception){versionLine.Text="未完成更新确认，已保留旧版。";}
        finally{IsEnabled=true;updating=false;}
    }
 }
}
