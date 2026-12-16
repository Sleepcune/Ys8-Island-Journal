using System;
using System.Linq;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Ys8Gear {
 internal sealed partial class Workshop {
    static readonly string[] actions={"加速 / 原速","回血","回复 SP","补满 EX","解除异常","锁血","锁 SP","轻松收线","快捷面板","对话回看","试炼记胜 / Shift 记败","连续闪避","记录位置","返回标记","地图选点 / 跨图","空中再跳","自动完美闪避","自动格挡","一击秒杀","传送下一宝箱","停用战斗辅助","方案 1","方案 2","方案 3","方案 4"};
    int capture=-1;
    int[] draftKeys;
    readonly Button[] keyButtons=new Button[25];
    bool PendingKeys{get{return draftKeys!=null && !draftKeys.SequenceEqual(Enumerable.Range(0,25).Select(BindingKeys.Code));}}
    static string KeyLabel(int k){
        return k==0?"未绑定":k==32?"空格":k==17?"Ctrl":k>=112?"F"+(k-111):k>=96?"Num "+(k-96):((char)k).ToString();
    }
    void ShowKeys(int index=-1){
        capture=index;
        for(int i=0;i<keyButtons.Length;i++){
            var b=keyButtons[i];
            if(i>=21)b.ToolTip=plans[i-21].Name;
            b.Content=i==index?"按下新键":KeyLabel(draftKeys[i]);
            b.Background=Editor.ColorOf(i==index?"#D1F3EA":"#F3F8FB");b.BorderBrush=Editor.ColorOf(i==index?"#188F89":"#D4E3EB");
        }
    }
    void ListenKey(object sender,KeyEventArgs e){
        if(capture<0 || tabIndex!=11)return;
        e.Handled=true;if(e.IsRepeat)return;
        Key key=e.Key==Key.System?e.SystemKey:e.Key;
        if(key==Key.Escape){ShowKeys();return;}
        int k=KeyInterop.VirtualKeyFromKey(key);
        if(k==162 || k==163)k=17;
        if(k==8 || k==46)k=0;
        if(!(k==0 || k==32 || (k==17 && capture==0) || (k>=48 && k<=57) || (k>=65 && k<=90) || (k>=96 && k<=105) || (k>=112 && k<=123))){
            Say("可用字母、数字、小键盘、空格和 F1–F12。Ctrl 仅用于加速。",true);return;
        }
        int conflict=Array.IndexOf(draftKeys,k);
        if(k!=0 && conflict>=0 && conflict!=capture){Say("已用于「"+actions[conflict]+"」，请先解除绑定。",true);return;}
        draftKeys[capture]=k;ShowKeys();Say("点击保存后生效。");
    }
    void SaveKeys(){
        string file=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"hotkeys.txt");
        string tmp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            File.WriteAllLines(tmp,draftKeys.Select(x=>x.ToString()),System.Text.Encoding.ASCII);
            if(File.Exists(file))File.Replace(tmp,file,null);else File.Move(tmp,file);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
        BindingKeys.Reload(true);UpdateBindings();ShowKeys();if(planIndex>=0)FillPlan(planIndex,ReadPlan());SendAction(139);Say("快捷键已保存。");
    }
    FrameworkElement KeyPage(){
        draftKeys=Enumerable.Range(0,25).Select(BindingKeys.Code).ToArray();
        var dock=new DockPanel();
        var bar=Row("*,119,105,109",T("快捷键",23),B("恢复默认",()=>{draftKeys=BindingKeys.Factory();ShowKeys();}),
            B("放弃更改",()=>{draftKeys=Enumerable.Range(0,25).Select(BindingKeys.Code).ToArray();ShowKeys();Say("");}),Do("保存",SaveKeys,true));
        var top=PanelCard(bar,Row("*,120,179",Sub("选择后按键   ·   Delete 清除   ·   Esc 取消"),ControllerOption(),Sub("按住 L3 + R3 打开面板")));
        top.Margin=new Thickness(0,0,0,14);DockPanel.SetDock(top,Dock.Top);dock.Children.Add(top);
        Func<string,int[],Border> section=(name,ids)=>{
            var list=new StackPanel();var head=T(name,18);head.Margin=new Thickness(0,0,0,8);list.Children.Add(head);
            foreach(int id in ids){
                int k=id;var b=keyButtons[k]=B("",()=>{ShowKeys(k);Say("");});b.Height=30;
                var r=Row("*,118",T(actions[k]),b);r.Margin=new Thickness(0,3,0,3);list.Children.Add(r);
            }
            return Editor.Card(list);
        };
        dock.Children.Add(Row("*,*",section("战斗与恢复",new[]{1,2,3,4,5,6,18,11,16,17,20,21,22}),section("探索与面板",new[]{0,7,15,12,13,14,8,9,10,19,23,24})));
        ShowKeys();PreviewKeyDown+=ListenKey;Deactivated+=(s,e)=>{if(capture>=0)ShowKeys();};return dock;
    }
 }
}
