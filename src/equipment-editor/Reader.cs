using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace Ys8Gear {
    public sealed partial class LiveGear {
        internal readonly bool ViewMode;
        // SYNCHRONIZE lets us notice shutdown. In this mode the OS handle
        // deliberately lacks both VM_WRITE and VM_OPERATION.
        internal static int Rights(bool readOnly){return 0x100000|0x10|(readOnly?0:0x28);}
        void RequireWrite(){
            if(ViewMode)throw new IOException("只读游览不允许修改游戏。");
        }
        bool StoreMemory(IntPtr at,byte[] data,IntPtr count,out IntPtr written){
            RequireWrite();
            return WriteProcessMemory(handle,at,data,count,out written);
        }
    }
    internal sealed partial class Workshop {
        internal readonly bool ObserveOnly;
        internal bool RestartOther;
        readonly Dictionary<int,Button> browseTabs=new Dictionary<int,Button>();
        Grid readPages;
        byte[] lastStock;
        ListBox readBag;
        TextBox readQuery;
        void SwitchView(){
            if(!ObserveOnly && (pending!=null || updating || Confirming))throw new IOException("请等待当前操作完成。");
            if(!ObserveOnly && !Confirm("切换到只读游览将重新打开修改器，并停用自动辅助。已生效的游戏进度与属性不会因此撤销。继续？"))return;
            RestartOther=true;
            Close();
            if(IsVisible)RestartOther=false;
        }
        void BuildReader(int route){
            Title="伊苏 VIII   ·   只读游览   R56";base.Icon=Scene.Emblem();
            Width=Math.Min(1160,SystemParameters.WorkArea.Width-20);Height=Math.Min(798,SystemParameters.WorkArea.Height-20);
            Background=new LinearGradientBrush(Editor.ColorOf("#CEE9E9").Color,Editor.ColorOf("#E6ECF6").Color,35);
            var panel=new DockPanel{MinWidth=885,MinHeight=626,Margin=new Thickness(14)};
            var outer=new ScrollViewer{HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Content=panel};
            Content=outer;
            Action size=()=>{
                panel.Width=Math.Max(panel.MinWidth,Math.Floor(outer.ViewportWidth)-28);
                panel.Height=Math.Max(panel.MinHeight,Math.Floor(outer.ViewportHeight)-28);
            };
            outer.ScrollChanged+=(s,e)=>{if(e.OriginalSource==outer)size();};outer.SizeChanged+=(s,e)=>size();
            var tabs=new System.Windows.Controls.Primitives.UniformGrid{Rows=1};
            foreach(int id in new[]{16,5,0}){
                int value=id;
                var b=browseTabs[id]=B(names[value],()=>ViewOnly(value));
                b.Margin=new Thickness(0,0,6,0);tabs.Children.Add(b);
            }
            var label=T("只读游览",20);label.ToolTip="不申请游戏写入权限。游戏自身仍会正常存档和判断成就。";
            MapDock(panel,Row("111,*,193,118",label,tabs,state,Do("切回完整版",SwitchView)),Dock.Top,11);
            MapDock(panel,note,Dock.Bottom,4);
            readPages=new Grid();panel.Children.Add(readPages);ReadBookmarks();
            poll.Interval=TimeSpan.FromMilliseconds(920);poll.Tick+=(s,e)=>ReadOnlyTick();
            Loaded+=(s,e)=>{size();ReadOnlyTick();ViewOnly(browseTabs.ContainsKey(route)?route:16);poll.Start();};
            Closed+=(s,e)=>{
                poll.Stop();EndWatcher();
                if(fields!=null){fields.Suspend();fields.Release();}
                if(desk!=null)desk.Release();
                if(live!=null)live.Dispose();
            };
        }
        void ReadOnlyTick(){
            try{
                if(live!=null && !live.Alive){live.Dispose();live=null;EndWatcher();}
                if(live==null){
                    var games=Process.GetProcessesByName("ys8");
                    try{
                        if(games.Length==1)live=new LiveGear(games[0],catalog,true);
                        if(games.Length>1)throw new IOException("请只运行一份游戏。");
                    }finally{foreach(var p in games)p.Dispose();}
                }
                if(live!=null)live.Poll();
                state.Text=Ready?"●   已读档   ·   只读":live==null?"游戏未启动":"等待读档";
                if(WindowState==WindowState.Minimized)return;
                if(tabIndex==16 && fields!=null)fields.Poll();
                if(tabIndex==5 && desk!=null)desk.Observe();
                if(tabIndex==0 && readBag!=null)ReadBag(false);
            }catch(Exception e){Say(e.Message,true);}
        }
        void ViewOnly(int page){
            if(!ObserveOnly || !browseTabs.ContainsKey(page))return;
            try{
                if(page==16 && fields==null)readPages.Children.Add(FieldPage());
                if(page==5 && desk==null){desk=new IslandDesk(this);readPages.Children.Add(desk);}
                if(page==0 && readBag==null){
                    readBag=ListStyle(new ListBox());readQuery=new TextBox();
                    var panel=new DockPanel();
                    MapDock(panel,Row("*,260",T("已持有物品",18),WithHint(readQuery,"物品、类别或编号")),Dock.Top,11);
                    panel.Children.Add(readBag);readPages.Children.Add(Section(panel));
                    readQuery.TextChanged+=(o,e)=>ReadBag(true);
                }
                foreach(FrameworkElement item in readPages.Children){
                    int id=item==fields?16:item==desk?5:0;
                    item.Visibility=page==id?Visibility.Visible:Visibility.Collapsed;
                }
                foreach(var pair in browseTabs){
                    pair.Value.Background=Editor.ColorOf(page==pair.Key?"#096D6B":"#F6FBFB");
                    pair.Value.Foreground=page==pair.Key?Brushes.White:Editor.ColorOf("#174858");
                }
                tabIndex=page;
                if(page==16)fields.Resume();else if(fields!=null){fields.Suspend();fields.Release();}
                if(page==5)desk.Resume();
                if(page==0)ReadBag(true);
                Say("只读游览   ·   游戏仍会正常保存和判断成就。");
            }catch(Exception e){Say(e.Message,true);}
        }
        void ReadBag(bool force){
            var next=Ready?live.StockFrame():null;
            if(!force && LiveGear.SameStock(lastStock,next))return;
            lastStock=next;
            if(next==null){readBag.ItemsSource=new[]{"等待读档"};return;}
            HashSet<int> ignored;
            var stock=LiveGear.StockView(next,out ignored);
            string q=readQuery.Text.Trim();
            readBag.ItemsSource=IslandData.Goods.Where(s=>stock.ContainsKey(s.Id) && stock[s.Id]>0 && FieldCatalog.Fits(s.Group+s.Label,q))
                .Select(s=>s.Label+"       ·       "+s.Group+"        "+stock[s.Id]+" / "+s.Limit).ToArray();
        }
    }
}
