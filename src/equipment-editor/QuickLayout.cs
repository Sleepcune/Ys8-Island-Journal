using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
namespace Ys8Gear {
    internal static class QuickGrid {
        // File positions and action IDs are version independent. Keep the
        // first nine IDs in their original order for existing players.
        internal static readonly string[] Labels={
            "记录位置","返回标记","地图传送","实时背包","地点速传","人物与技能","成就与旅程","海岛试炼","战斗辅助",
            "上一步","下一箱","钓点查缺","素材来源","探索路线","我的标记","魔物观察","魔物浮窗","冒险能力",
            "装备属性","换装方案","冒险总览","方案与开关","快捷键","存档时光机","探索与村落","取消跨图"};
        internal static readonly string[] Icons={
            "\uE718","\uE72B","\uE909","\uE719","\uE707","\uE77B","\uE9D9","\uE7C1","\uE945",
            "\uE7A7","\uE7B8","\uE7B5","\uE721","\uE81E","\uE734","\uE890","\uE7F4","\uE81E",
            "\uE90F","\uE8B7","\uE80F","\uE9E9","\uE765","\uE81C","\uE81D","\uE711"};
        internal static string Tip(int n){
            switch(n){
                case 0:return "记录脚下位置";
                case 1:return "返回当前选中的标记";
                case 9:return "回到上一次传送前的位置";
                case 10:return "开启连续寻宝并前往下一箱。先本图，再去已到访区域";
                case 16:return "打开或关闭魔物信息浮窗";
                case 25:return "取消尚未提交的跨图请求";
                default:return "打开"+Labels[n];
            }
        }
        internal static int[] Default(){return Enumerable.Range(0,9).ToArray();}
        internal static int[] Parse(string[] lines){
            if(lines==null || lines.Length!=9)return Default();
            var a=new int[9];
            for(int i=0;i<a.Length;i++)
                if(!int.TryParse(lines[i],out a[i]) || a[i]<0 || a[i]>=Labels.Length || Array.IndexOf(a,a[i],0,i)>=0)return Default();
            return a;
        }
        internal static void Swap(int[] a,int pos,int action){
            if(action<0 || action>=Labels.Length || a==null || a.Length!=9 || pos<0 || pos>8)return;
            int other=Array.IndexOf(a,action);
            if(other>=0)a[other]=a[pos];
            a[pos]=action;
        }
    }
    internal sealed partial class Workshop {
        const string QuickPrefs="quick56.txt";
        int[] quickOrder=QuickGrid.Default(),quickDraft;
        readonly ComboBox[] quickBoxes=new ComboBox[9];
        Grid keyArea;
        FrameworkElement quickEditor;
        bool settingQuick;
        void ReadQuick(){
            string config=Path.Combine(Preferences,QuickPrefs);
            try{if(File.Exists(config))quickOrder=QuickGrid.Parse(File.ReadAllLines(config));}
            catch(IOException){Say("快捷面板暂用默认布局。",true);}
            catch(UnauthorizedAccessException){Say("快捷面板暂用默认布局。",true);}
        }
        void PaintTiles(){
            settingQuick=true;
            try{
                for(int i=0;i<9;i++){quickBoxes[i].SelectedIndex=quickDraft[i];quickBoxes[i].ToolTip=QuickGrid.Tip(quickDraft[i]);}
            }finally{settingQuick=false;}
        }
        void EditQuick(){
            if(capture>=0)ShowKeys();
            quickDraft=(int[])quickOrder.Clone();
            if(quickEditor==null){
                var content=new DockPanel();
                var close=B("取消",()=>quickEditor.Visibility=Visibility.Collapsed);
                var reset=B("恢复默认",()=>{quickDraft=QuickGrid.Default();PaintTiles();});
                var save=Do("保存布局",()=>{
                    StoreText(QuickPrefs,quickDraft.Select(n=>n.ToString()).ToArray());
                    quickOrder=(int[])quickDraft.Clone();quickEditor.Visibility=Visibility.Collapsed;
                    Say("已保存。下次打开快捷面板时生效。");
                },true);
                MapDock(content,Row("*,100,82,111",T("快捷面板布局",21),reset,close,save),Dock.Top,15);
                MapDock(content,Sub("按面板位置选择功能。选中已有功能会交换两格。"),Dock.Top,18);
                var tile=new UniformGrid{Columns=3,Rows=3};
                for(int i=0;i<9;i++){
                    int slot=i;
                    var box=quickBoxes[i]=Pick(QuickGrid.Labels);box.MaxDropDownHeight=325;
                    var label=T("0"+(i+1),15);label.Foreground=Editor.ColorOf("#0C7773");
                    var body=Stack(label,box);body.VerticalAlignment=VerticalAlignment.Center;
                    var card=Editor.Card(body);card.Margin=new Thickness(5);card.Background=Editor.ColorOf("#F0F6F7");
                    tile.Children.Add(card);
                    box.SelectionChanged+=(s,e)=>{
                        if(settingQuick || box.SelectedIndex<0)return;
                        QuickGrid.Swap(quickDraft,slot,box.SelectedIndex);PaintTiles();
                    };
                }
                content.Children.Add(tile);
                var surface=Editor.Card(content);surface.Background=Editor.ColorOf("#FCFDFD");
                quickEditor=surface;keyArea.Children.Add(quickEditor);
            }
            PaintTiles();quickEditor.Visibility=Visibility.Visible;
        }
        void QuickAction(int id,Action<Action> travel,Action<Action> open){
            switch(id){
                case 0:travel(CapturePlace);return;
                case 1:travel(ReturnMark);return;
                case 2:open(()=>SelectPage(5));return;
                case 3:open(()=>SelectPage(0));return;
                case 4:open(()=>SelectPage(4));return;
                case 5:open(()=>SelectPage(6));return;
                case 6:open(OpenJourney);return;
                case 7:open(OpenTrials);return;
                case 8:open(()=>SelectPage(2));return;
                case 9:travel(()=>{Mount(5);GoBack();});return;
                case 10:travel(()=>{
                    Mount(5);
                    if(chainMode.IsChecked!=true)chainMode.IsChecked=true;
                    HuntNext(true);
                });return;
                case 11:case 12:case 13:case 14:case 15:open(()=>OpenFields(id-11));return;
                case 16:travel(ToggleBeast);return;
                case 17:open(()=>SelectPage(14));return;
                case 18:open(()=>SelectPage(7));return;
                case 19:open(()=>SelectPage(1));return;
                case 20:open(()=>SelectPage(10));return;
                case 21:open(()=>SelectPage(12));return;
                case 22:open(()=>SelectPage(11));return;
                case 23:open(()=>SelectPage(13));return;
                case 24:open(()=>SelectPage(3));return;
                case 25:travel(StopRoute);return;
                default:throw new IOException("请重新设置快捷面板布局。");
            }
        }
    }
}
