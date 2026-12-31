using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
namespace Ys8Gear {
    internal sealed class BeastReading {
        internal Beast Species;
        internal string Source;
        internal double Distance;
        internal int Level;
        internal float Current,Maximum;
        internal static BeastReading Nearby(FieldCatalog book,Spot here){
            List<FieldSource> points;
            if(here==null || !book.Sources.TryGetValue(here.Map,out points))return null;
            var match=points.Where(m=>m.Beast!=null && Math.Abs(m.Center.Z-here.Z)<=7 && m.Center.Distance(here)<=46)
                .OrderBy(m=>m.Center.Distance(here)+Math.Abs(m.Center.Z-here.Z)).FirstOrDefault();
            if(match==null)return null;
            return new BeastReading{Species=match.Beast,Level=match.Beast.Level,Distance=match.Center.Distance(here),
                Current=-1,Maximum=0,Source="地图出没点"};
        }
    }
    internal sealed partial class Workshop {
        BeastWindow watcher;
        bool loadingBeast;
        async void ToggleBeast(){
            if(watcher!=null){EndWatcher();Say("魔物浮窗已关闭。");return;}
            if(loadingBeast)return;
            loadingBeast=true;
            try{
                var game=live;Need();
                var data=await GetFieldCatalog();
                if(!IsLoaded || live!=game || !Ready)return;
                watcher=new BeastWindow(this,data);
                watcher.Start();Say("回到游戏后，在有魔物信息时显示浮窗。");
            }catch(Exception e){EndWatcher();Say(e.Message,true);}
            finally{loadingBeast=false;if(fields!=null)fields.OverlayText();}
        }
        void EndWatcher(){
            if(watcher!=null){watcher.Close();watcher=null;}
            if(fields!=null)fields.OverlayText();
        }
        internal sealed class BeastWindow : Window {
            [DllImport("user32.dll",EntryPoint="GetWindowLongPtrW")]static extern IntPtr ReadStyle(IntPtr h,int index);
            [DllImport("user32.dll",EntryPoint="SetWindowLongPtrW")]static extern IntPtr SetStyle(IntPtr h,int index,IntPtr value);
            readonly Workshop host;
            readonly FieldCatalog book;
            readonly DispatcherTimer timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(260)};
            readonly TextBlock name=T("",18),state=T("",13),guard=T("",13),drops=T("",13),hp=T("",13);
            readonly ProgressBar life=new ProgressBar{Height=5,Minimum=0,Maximum=1,Background=Editor.ColorOf("#DCEAE9"),
                Foreground=Editor.ColorOf("#138976"),BorderThickness=new Thickness(0)};
            internal BeastWindow(Workshop owner,FieldCatalog catalog){
                host=owner;book=catalog;
                Title="伊苏 VIII  ·  魔物观察";WindowStyle=WindowStyle.None;ShowInTaskbar=false;ResizeMode=ResizeMode.NoResize;
                Topmost=true;ShowActivated=false;AllowsTransparency=true;Background=Brushes.Transparent;
                IsHitTestVisible=false;Focusable=false;SizeToContent=SizeToContent.Height;Width=311;
                foreach(var label in new[]{name,hp,state})SingleLine(label);
                state.Foreground=hp.Foreground=Editor.ColorOf("#097375");
                var body=Stack(Row("*,95",name,hp),life,state,guard,drops);
                foreach(FrameworkElement child in body.Children)child.Margin=new Thickness(0,1,0,4);
                var card=Editor.Card(body);card.Padding=new Thickness(15,10,15,10);card.Background=Editor.ColorOf("#ECF4FAFA");
                Content=card;
                SourceInitialized+=(s,e)=>{
                    var h=new WindowInteropHelper(this).Handle;
                    SetStyle(h,-20,new IntPtr(ReadStyle(h,-20).ToInt64()|0x08000000L|0x80L|0x20L));
                };
                timer.Tick+=(s,e)=>Refresh();Closed+=(s,e)=>timer.Stop();
            }
            internal void Start(){timer.Start();Refresh();}
            BeastReading previous;
            internal void Draw(BeastReading info){
                var m=info.Species;
                var old=previous;
                if(old!=null && m==old.Species && old.Level==info.Level && old.Current==info.Current &&
                    old.Maximum==info.Maximum && info.Source==old.Source && Math.Round(info.Distance,1)==Math.Round(old.Distance,1))return;
                previous=info;
                name.Text=m.Name;hp.Text=info.Maximum>0?Math.Ceiling(info.Current)+" / "+Math.Ceiling(info.Maximum):"";
                life.Visibility=info.Maximum>0?Visibility.Visible:Visibility.Collapsed;
                if(info.Maximum>0)life.Value=Math.Min(1,Math.Max(0,info.Current/info.Maximum));
                state.Text=info.Source+"   ·   "+info.Distance.ToString("0.0")+" m"+(info.Level>0?"   ·   Lv. "+info.Level:"");
                guard.Text=m.Combat+"\n"+m.Status+"   ·   眩晕耐性 "+m.Stun;
                drops.Text="掉落   "+book.DropText(m);
            }
            void Refresh(){
                try{
                    if(!host.Ready || host.quick!=null || host.pending!=null){Conceal();return;}
                    var client=host.live.FrontClient();if(client==IntPtr.Zero){Conceal();return;}
                    var rect=LiveGear.Client(client);
                    var source=PresentationSource.FromVisual(host);
                    if(rect.IsEmpty || source==null){Conceal();return;}
                    var at=host.live.PlayerSpot();
                    var info=host.live.WatchEnemy(book,at)??BeastReading.Nearby(book,at);
                    if(info==null){Conceal();return;}
                    Draw(info);
                    var screen=source.CompositionTarget.TransformFromDevice;
                    var corner=screen.Transform(rect.TopRight);
                    Left=corner.X-Width-27;Top=corner.Y+80;
                    if(!IsVisible)Show();
                }catch(Exception){Conceal();}
            }
            void Conceal(){if(IsVisible)Hide();}
        }
    }
}
