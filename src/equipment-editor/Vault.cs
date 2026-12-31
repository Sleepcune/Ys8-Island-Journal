using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
namespace Ys8Gear {
 internal static class Archive45 {
    internal static readonly string[] Parts={"savedata.dat","info.txt","icon0.jpg"};
    internal static string Slots(string root){return Path.Combine(root,@"savedata\steamsave");}
    internal static string Library(string root){return Path.Combine(root,@"Ys8-ModProject\equipment\vault45");}
    static string Hash(string f){using(var h=SHA256.Create())using(var input=File.OpenRead(f))return BitConverter.ToString(h.ComputeHash(input)).Replace("-","");}
    static string[] Fingerprint(string dir){
        return Parts.Select(n=>{
            string f=Path.Combine(dir,n);
            if((File.GetAttributes(f)&FileAttributes.ReparsePoint)!=0 || new FileInfo(f).Length>8388608)throw new IOException("存档附件异常。");
            return Hash(f);
        }).ToArray();
    }
    internal static string[] List(string root,bool history){
        string folder=history?Library(root):Slots(root);
        if(!Directory.Exists(folder))return new string[0];
        return Directory.EnumerateDirectories(folder).Where(d=>Regex.IsMatch(Path.GetFileName(d),history?@"^[AM]_\d{17}_data\d{4}_[A-F0-9]{12}$":@"^data\d{4}$")
            && (File.GetAttributes(d)&FileAttributes.ReparsePoint)==0 && Parts.All(f=>File.Exists(Path.Combine(d,f))))
            .OrderByDescending(d=>File.GetLastWriteTimeUtc(Path.Combine(d,history?"sha256.txt":"savedata.dat"))).ToArray();
    }
    internal static IslandSave Check(string dir){
        var sum=File.ReadAllLines(Path.Combine(dir,"sha256.txt"));
        if(!sum.SequenceEqual(Fingerprint(dir)))throw new IOException("备份校验失败，已阻止恢复。");
        return new IslandSave(dir);
    }
    internal const int Limit=30;
        internal static bool AtLimit(IEnumerable<string> folders){
            return folders.Count(p=>Path.GetFileName(p).StartsWith("A_",StringComparison.Ordinal))>=Limit;
        }
        internal static string Copy(string root,string dir,bool automatic){
        if(!List(root,false).Contains(dir))throw new IOException("请选择正式存档槽。");
        var save=new IslandSave(dir);
        string[] hash=Fingerprint(dir);
        string parent=Library(root),tail="_"+Path.GetFileName(dir)+"_"+hash[0].Substring(0,12);
        var all=List(root,true);
        if(automatic){
            if(all.Any(p=>p.EndsWith(tail) && File.ReadAllLines(Path.Combine(p,"sha256.txt")).SequenceEqual(hash) && Fingerprint(p).SequenceEqual(hash)))return null;
            if(AtLimit(all))throw new IOException("自动备份已达 30 份，请移走旧备份。");
        }
        string dest=Path.Combine(parent,(automatic?"A_":"M_")+DateTime.Now.ToString("yyyyMMddHHmmssfff")+tail);
        string temp=Path.Combine(parent,"pending_"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        try{
            foreach(string n in Parts)File.Copy(Path.Combine(dir,n),Path.Combine(temp,n));
            File.WriteAllLines(Path.Combine(temp,"sha256.txt"),hash);
            if(!save.Raw.SequenceEqual(Check(temp).Raw)|| !Fingerprint(dir).SequenceEqual(hash))throw new IOException("游戏正在保存，稍后重试。");
            Directory.Move(temp,dest);return dest;
        }finally{
            if(Directory.Exists(temp)){
                foreach(string n in Parts.Concat(new[]{"sha256.txt"}))File.Delete(Path.Combine(temp,n));
                Directory.Delete(temp);
            }
        }
    }
    internal static string Restore(string root,string dir){
        if(!List(root,true).Contains(dir))throw new IOException("请选择完整备份。");
        var s=Check(dir);
        return s.PublishTo(s.Raw,Slots(root),true);
    }
    internal static string Label(string dir,bool history){
        string name=Path.GetFileName(dir);
        string slot=history?name.Split('_')[2]:name;
        return (slot=="data0255"?"自动档":"槽 "+slot.Substring(4))+"   ·   "+
            File.GetLastWriteTime(Path.Combine(dir,history?"sha256.txt":"savedata.dat")).ToString("MM/dd HH:mm:ss")+
            (history?(name.StartsWith("A_")?"   自动":"   手动"):"");
    }
    internal static string Stats(IslandSave s){
        return Voyage.Difficulty(s)+"     名声 "+s.Get(6917)+"     区域 "+s.Regions+"\n主区宝箱 "+s.ChestCount+" / 271     鱼类 "+s.FishCount+" / 28";
    }
 }
 internal sealed partial class Workshop {
    readonly ComboBox vaultSlot=new ComboBox();
    readonly ListBox copies=new ListBox();
    readonly TextBlock beforeCopy=T("选择存档"),afterCopy=T("尚无备份"),vaultMessage=Sub(""),deltaCopy=T("",14);
    readonly CheckBox autoBackup=Check("自动备份新保存的进度");
    string[] savePaths=new string[0],copyPaths=new string[0];
    bool vaultBusy,updatingVault,autoOn;
    DateTime vaultNext;
    readonly Dictionary<string,long> saveStamps=new Dictionary<string,long>();
    static long Stamp(string dir){return File.GetLastWriteTimeUtc(Path.Combine(dir,"savedata.dat")).Ticks;}
    void SetBaseline(){
        saveStamps.Clear();foreach(string p in Archive45.List(catalog.Root,false))saveStamps[p]=Stamp(p);
    }
    void InitVault(){
        try{
            autoOn=File.Exists(Path.Combine(Preferences,"autocopy45.txt")) && File.ReadAllText(Path.Combine(Preferences,"autocopy45.txt")).Trim()=="1";
            if(autoOn)SetBaseline();
        }catch(IOException){autoOn=false;}
    }
    bool vaultFull;
    readonly TextBlock vaultCapacity=Sub("");
    void VaultStatus(bool full){
        bool notify=full && !vaultFull;
        vaultFull=full;
        string message=!autoOn?"":full?"自动备份已暂停  ·  30 / 30，请移走旧备份。释放空位后自动继续。":"每 10 秒检查一次，最多保留 30 份自动备份。";
        if(vaultCapacity.Text!=message)vaultCapacity.Text=message;
        if(notify)Say(message,true);
    }
    void CheckVaultClock(){
        if(!autoOn || vaultBusy || DateTime.UtcNow<vaultNext)return;
        vaultNext=DateTime.UtcNow.AddSeconds(10);
        try{
            VaultStatus(Archive45.AtLimit(Archive45.List(catalog.Root,true)));
            if(vaultFull){vaultNext=DateTime.UtcNow.AddMinutes(1);return;}
            foreach(string p in Archive45.List(catalog.Root,false)){
                long old,now=Stamp(p);
                if((!saveStamps.TryGetValue(p,out old)||old!=now) && DateTime.UtcNow.Ticks-now>=TimeSpan.FromSeconds(4).Ticks){
                    Backup(p,true);return;
                }
            }
        }catch(Exception e){vaultMessage.Text=e.Message;vaultNext=DateTime.UtcNow.AddMinutes(1);}
    }
    async void Backup(string dir,bool automatic){
        if(vaultBusy || dir==null){if(!automatic)Say("请选择存档或等待备份完成。");return;}
        vaultBusy=true;string root=catalog.Root;
        try{
            long stamp=Stamp(dir);
            string item=await Task.Run(()=>Archive45.Copy(root,dir,automatic));
            saveStamps[dir]=stamp;
            vaultMessage.Text=item==null?"已有相同备份":"校验通过  ·  "+Archive45.Label(item,true);
            if(tabIndex==13)RefreshVault();
        }catch(Exception e){vaultMessage.Text=e.Message;if(automatic)vaultNext=DateTime.UtcNow.AddMinutes(1);if(!automatic || tabIndex==13)Say(e.Message,true);}
        finally{vaultBusy=false;}
    }
    string ChosenSave{get{return vaultSlot.SelectedIndex>=0 && vaultSlot.SelectedIndex<savePaths.Length?savePaths[vaultSlot.SelectedIndex]:null;}}
    string ChosenCopy{get{return copies.SelectedIndex>=0 && copies.SelectedIndex<copyPaths.Length?copyPaths[copies.SelectedIndex]:null;}}
    void RefreshVault(){
        string old=ChosenSave;updatingVault=true;
        try{
            savePaths=Archive45.List(catalog.Root,false);copyPaths=Archive45.List(catalog.Root,true);
            VaultStatus(autoOn && Archive45.AtLimit(copyPaths));
            vaultSlot.ItemsSource=savePaths.Select(p=>Archive45.Label(p,false)).ToArray();
            vaultSlot.SelectedIndex=savePaths.Length>0?Math.Max(0,Array.IndexOf(savePaths,old)):-1;
            copies.ItemsSource=copyPaths.Select(p=>Archive45.Label(p,true)).ToArray();
            copies.SelectedIndex=copyPaths.Length>0?0:-1;
        }finally{updatingVault=false;}
        CompareCopy();
    }
    void CompareCopy(){
        if(updatingVault)return;
        beforeCopy.Text="暂无存档";afterCopy.Text="先为左侧存档建立备份";deltaCopy.Text="";
        try{
            var a=ChosenSave==null?null:new IslandSave(ChosenSave);
            if(a!=null)beforeCopy.Text=Archive45.Stats(a);
            if(ChosenCopy==null)return;
            var b=Archive45.Check(ChosenCopy);afterCopy.Text=Archive45.Stats(b);
            if(a!=null)deltaCopy.Text="当前档相对备份\n"+String.Format("名声 {0:+0;-0;0}     区域 {1:+0;-0;0}     宝箱 {2:+0;-0;0}     鱼类 {3:+0;-0;0}",a.Get(6917)-b.Get(6917),a.Regions-b.Regions,a.ChestCount-b.ChestCount,a.FishCount-b.FishCount);
        }catch(Exception e){afterCopy.Text=e.Message;}
    }
    void RecoverCopy(){
        string src=ChosenCopy;if(src==null || vaultBusy)throw new IOException("请先选择备份并等待写入完成。");
        if(!Confirm("将 "+Archive45.Label(src,true)+" 恢复到首个空槽？新档会参与「继续游戏」排序。"))return;
        string slot=Archive45.Restore(catalog.Root,src);
        RefreshVault();vaultMessage.Text="已恢复至 "+slot+"，原档保留。";
    }
    FrameworkElement VaultPage(){
        var panel=new DockPanel();
        var head=Stack(Row("*,76",T("存档时光机",22),Do("刷新",RefreshVault)),T("游戏存档",14),vaultSlot,
            Do("备份当前槽",()=>Backup(ChosenSave,false),true),T("历史版本",17));
        DockPanel.SetDock(head,Dock.Top);panel.Children.Add(head);panel.Children.Add(ListStyle(copies));
        autoBackup.IsChecked=autoOn;autoBackup.Click+=(s,e)=>{
            try{bool on=autoBackup.IsChecked==true;if(on)SetBaseline();StoreText("autocopy45.txt",new[]{on?"1":"0"});autoOn=on;vaultNext=DateTime.MinValue;VaultStatus(on && Archive45.AtLimit(copyPaths));}
            catch(Exception ex){autoBackup.IsChecked=autoOn;Say(ex.Message,true);}
        };
        vaultSlot.SelectionChanged+=(s,e)=>CompareCopy();copies.SelectionChanged+=(s,e)=>CompareCopy();
        var detailCard=PanelCard(T("版本对比",21),Sub("当前游戏存档"),beforeCopy,Sub("所选备份"),afterCopy,deltaCopy,
            Do("恢复到新槽位",RecoverCopy,true),autoBackup,vaultCapacity,
            Do("打开备份文件夹",()=>{string p=Archive45.Library(catalog.Root);Directory.CreateDirectory(p);System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(p){UseShellExecute=true});}),vaultMessage);
        return Row("365,*",Editor.Card(panel),WrapCard(detailCard));
    }
 }
}
