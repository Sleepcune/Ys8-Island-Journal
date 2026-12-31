using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Ys8Gear {
 internal static class BindingKeys {
    static readonly int[] Default={17,117,118,0,0,0,0,0,113,114,116,119,120,121,122,32,0,0,115,0,0,0,0,0,0,0};
    internal static int Count{get{return Default.Length;}}
    static int[] keys=Default;
    internal static int[] Factory(){return (int[])Default.Clone();}
    internal static int[] Snapshot(){return (int[])keys.Clone();}
    internal static bool Current(int[] value){return value!=null && keys.SequenceEqual(value);}
    internal static bool Allowed(int i,int k){
        return k==0 || k==32 || (k==17 && i==0) || (k>=48 && k<=57) || (k>=65 && k<=90) || (k>=96 && k<=105) || (k>=112 && k<=123);
    }
    static long stamp=-1;
    internal static int Code(int n){return keys[n];}
    internal static bool Assigned(int key){return key!=0 && keys.Contains(key);}
    internal static string Name(int n){return Label(Code(n));}
    internal static string Label(int k){
        return k==0?"未绑定":k==32?"空格":k==17?"Ctrl":k>=112?"F"+(k-111):k>=96?"Num "+(k-96):((char)k).ToString();
    }
    internal static bool Held(int n){return Code(n)!=0 && Workshop.Down(Code(n));}
    internal static int[] Parse(string text){return Validated(text)??Default;}
    internal static int[] Validated(string text){
        var a=text.Split((char[])null,StringSplitOptions.RemoveEmptyEntries);
        if(a.Length!=8 && a.Length!=18 && a.Length!=19 && a.Length!=25 && a.Length!=Default.Length)return null;
        var b=new int[Default.Length];
        for(int i=0;i<a.Length;i++){
            int k;if(!int.TryParse(a[i],out k) || !Allowed(i,k) || (k!=0 && b.Contains(k)))return null;
            b[i]=k;
        }
        for(int i=a.Length;i<b.Length;i++)if(!b.Contains(Default[i]))b[i]=Default[i];
        return b;
    }
    internal static bool Reload(bool force=false){
        try{
            string p=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"hotkeys.txt");
            long t=File.Exists(p)?File.GetLastWriteTimeUtc(p).Ticks:0;
            if(!force && t==stamp)return false;
            keys=t==0?Default:Parse(File.ReadAllText(p));stamp=t;return true;
        }catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
    }
 }
 internal sealed partial class Workshop {
    void UpdateBindings(){
        HomeKeys();
        quickOn.Content=BindingKeys.Name(8)+" 快捷面板";
        journalOn.Content="记录游戏文本   ·   "+BindingKeys.Name(9)+" 回看";
        trigger.Text="按住 "+BindingKeys.Name(11);
        travelKeys.Content=BindingKeys.Name(12)+" 记录   ·   "+BindingKeys.Name(13)+" 返回标记";
        nativeKey.Content=BindingKeys.Name(14)+(pending==null || automatic!=null?"  游戏地图选点":"  跨图临时启用");
        air.Content="空中再跳   "+BindingKeys.Name(15);
        evade.Content="自动完美闪避"+(BindingKeys.Code(16)==0?"":"  "+BindingKeys.Name(16));
        parry.Content="自动格挡"+(BindingKeys.Code(17)==0?"":"  "+BindingKeys.Name(17));
        if(trials!=null)trials.UpdateBinding();
        ResetExtraKeys();quickHeld=BindingKeys.Held(8);wasDown=BindingKeys.Held(9);SyncAssist();
    }
 }
 internal sealed partial class TrialWindow {
    internal void UpdateBinding(){string k=BindingKeys.Name(10);keys.Content=k+" 记胜   /   Shift + "+k+" 失败";}
 }
}
