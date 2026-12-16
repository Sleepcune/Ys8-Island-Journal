using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
namespace Ys8Gear {
    internal sealed class TalkLine {
        internal string Text,Speaker;
        internal DateTime At;
    }
    internal sealed class TalkLog {
        internal readonly List<TalkLine> Rows=new List<TalkLine>();
        string last;
        internal void Reset(){last=null;}
        internal void Clear(){Rows.Clear();Reset();}
        internal void Push(string token,string speaker,string text,DateTime time){
            if(String.IsNullOrWhiteSpace(text) || last==token)return;
            last=token;
            Rows.Insert(0,new TalkLine{Text=text,Speaker=speaker,At=time});
            if(Rows.Count>120)Rows.RemoveAt(120);
        }
    }
    internal sealed class PageReader {
        static readonly UTF8Encoding Utf=new UTF8Encoding(false,true);
        static readonly Regex Formats=new Regex(@"#-?\d+(?:\.\d+)?[a-zA-Z]|\\[rw]|[\uFEFF\x01-\x09\x0b-\x1f]");
        internal static string Clean(string s){return Formats.Replace(s,"").Replace(@"\n","\n").Trim();}
        internal static string Decode(byte[] b,int i,int n){int j=Array.IndexOf(b,(byte)0,i,n);return j<0?"":Clean(Utf.GetString(b,i,j-i));}
        internal static string Page(byte[] data,int start,int total){
            if(total!=data.Length || start<0 || start>=total)return "";
            int end=Array.IndexOf(data,(byte)0x5c,start);
            while(end>=0 && end+1<total && data[end+1]!=112)end=Array.IndexOf(data,(byte)0x5c,end+1);
            if(end<0)end=total;
            string content=Utf.GetString(data,start,end-start).Trim('\0');
            return Clean(content.Replace('\0','\n'));
        }
    }
    public sealed partial class LiveGear {
        [DllImport("user32.dll")]static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")]static extern bool GetClientRect(IntPtr h,out Bounds rect);
        [DllImport("user32.dll")]static extern bool ClientToScreen(IntPtr h,ref Origin offset);
        [StructLayout(LayoutKind.Sequential)]struct Bounds{internal int L,T,R,B;}
        [StructLayout(LayoutKind.Sequential)]struct Origin{internal int X,Y;}
        internal static Rect Client(IntPtr h){
            Bounds r;Origin pt=new Origin();
            if(h==IntPtr.Zero || !GetClientRect(h,out r) || !ClientToScreen(h,ref pt) || r.R<480 || r.B<300)return Rect.Empty;
            return new Rect(pt.X,pt.Y,r.R,r.B);
        }
        internal void ReturnFocus(IntPtr h){
            int pid;GetWindowThreadProcessId(h,out pid);
            if(pid!=0 && Alive && pid==GetProcessId(handle))SetForegroundWindow(h);
        }
        internal IntPtr FrontClient(){
            var h=GetForegroundWindow();int pid;
            GetWindowThreadProcessId(h,out pid);
            return pid!=0 && pid==GetProcessId(handle) && Alive?h:IntPtr.Zero;
        }
        long talkData;
        int talkStart=-1,talkCursor;
        internal void Listen(TalkLog log){
            long m=Pointer(module+0x4f90d0);
            if(m==0){talkData=0;return;}
            var state=Read(m+0x7714,76);
            int cursor=BitConverter.ToInt32(state,0),start=BitConverter.ToInt32(state,4);
            long data=BitConverter.ToInt64(state,52),offsets=BitConverter.ToInt64(state,60);
            int count=BitConverter.ToInt32(state,68),size=BitConverter.ToInt32(state,72);
            if(data==0 || offsets==0){talkData=0;log.Reset();return;}
            if(count<1 || count>128 || data-offsets!=count*4 || size<2 || size>32768 || start<0 || start>=size || cursor<start || cursor>size)return;
            if(talkData==data && talkStart==start && cursor>=talkCursor){talkCursor=cursor;return;}
            byte[] bytes=Read(data,size),name=Read(m+0x7a68,96);
            if(Pointer(m+0x7748)!=data || Num(m+0x7718)!=start || Pointer(module+0x4f90d0)!=m)return;
            string page=PageReader.Page(bytes,start,size),speaker=PageReader.Decode(name,0,name.Length);
            if(String.IsNullOrWhiteSpace(page) || page.Length>1500)return;
            if(talkData!=data || cursor<talkCursor)log.Reset();
            log.Push(data+"."+start+"."+page,speaker,page,DateTime.Now);
            talkData=data;talkStart=start;talkCursor=cursor;
        }
    }
    internal sealed class JournalWindow:Window {
        readonly TalkLog log;
        readonly StackPanel rows=new StackPanel();
        readonly TextBox filter=new TextBox{Width=190,FontSize=15,Foreground=Editor.ColorOf("#103650")};
        readonly ScrollViewer scroll=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        readonly TextBlock note=Label("",14,"#BBD2D7");
        static TextBlock Label(string s,int n,string color){
            var t=Editor.Text(s,n);t.Foreground=Editor.ColorOf(color);return t;
        }
        static Button Chip(string s){
            var b=Editor.ActionButton(s,false);b.Foreground=Editor.ColorOf("#FFE4A2");b.BorderBrush=Editor.ColorOf("#688997");b.Background=Editor.ColorOf("#283E51");b.Margin=new Thickness(14,0,0,0);return b;
        }
        internal JournalWindow(Window host,TalkLog data){
            log=data;Owner=host;Title="伊苏 VIII  ·  对话回看";FontFamily=host.FontFamily;FontSize=14;Resources=host.Resources;
            WindowStyle=WindowStyle.None;AllowsTransparency=true;Background=Brushes.Transparent;ResizeMode=ResizeMode.NoResize;
            Topmost=true;ShowInTaskbar=false;WindowStartupLocation=WindowStartupLocation.CenterScreen;
            Width=Math.Min(980,SystemParameters.WorkArea.Width-12);Height=Math.Min(670,SystemParameters.WorkArea.Height-12);
            var page=new DockPanel{Margin=new Thickness(34,24,34,21)};
            var top=new DockPanel{Margin=new Thickness(0,0,0,16)};
            var clear=Chip("清空");var back=Chip("返回   "+BindingKeys.Name(9));
            foreach(var c in new FrameworkElement[]{back,clear,filter}){
                DockPanel.SetDock(c,Dock.Right);top.Children.Add(c);
            }
            var search=Label("查找   ",14,"#A4C9D5");DockPanel.SetDock(search,Dock.Right);top.Children.Add(search);
            top.Children.Add(Label("◇   对 话 回 顾",26,"#FFE2A0"));DockPanel.SetDock(top,Dock.Top);page.Children.Add(top);
            note.Margin=new Thickness(0,16,0,0);DockPanel.SetDock(note,Dock.Bottom);page.Children.Add(note);
            scroll.Content=rows;page.Children.Add(new Border{Child=scroll,BorderBrush=Editor.ColorOf("#8CA5A4"),BorderThickness=new Thickness(0,1,0,1)});
            var panel=new Border{Background=new LinearGradientBrush(Color.FromArgb(238,11,29,45),Color.FromArgb(224,24,58,75),38),
                CornerRadius=new CornerRadius(12),BorderThickness=new Thickness(1),BorderBrush=Editor.ColorOf("#E0C68C"),Child=page};
            Content=new Border{Background=Editor.ColorOf("#4304101D"),Child=panel,Padding=new Thickness(12)};
            clear.Click+=(s,e)=>{log.Clear();Refresh();};back.Click+=(s,e)=>Close();
            filter.TextChanged+=(s,e)=>Refresh();
            PreviewKeyDown+=(s,e)=>{
                switch(e.Key){
                case System.Windows.Input.Key.Escape:e.Handled=true;Close();break;
                case System.Windows.Input.Key.Up:if(!filter.IsKeyboardFocused){scroll.LineUp();e.Handled=true;}break;
                case System.Windows.Input.Key.Down:if(!filter.IsKeyboardFocused){scroll.LineDown();e.Handled=true;}break;
                case System.Windows.Input.Key.PageUp:scroll.PageUp();e.Handled=true;break;
                case System.Windows.Input.Key.PageDown:scroll.PageDown();e.Handled=true;break;
                }
            };
            Refresh();
        }
        internal void Overlay(Window host,IntPtr game){
            Rect r=LiveGear.Client(game);if(r.IsEmpty)return;
            var source=PresentationSource.FromVisual(host);
            if(source==null)return;
            var transform=source.CompositionTarget.TransformFromDevice;
            Point at=transform.Transform(r.TopLeft),end=transform.Transform(r.BottomRight);
            WindowStartupLocation=WindowStartupLocation.Manual;
            Left=at.X;Top=at.Y;Width=end.X-at.X;Height=end.Y-at.Y;
            double dx=Math.Max(8,(Width-Math.Min(1110,Width*.84))/2),dy=Math.Max(8,Height*.095);((Border)Content).Padding=new Thickness(dx,dy,dx,dy);
            Owner=null;
        }
        void Refresh(){
            rows.Children.Clear();string q=filter.Text.Trim();
            foreach(var line in log.Rows.Where(x=>x.Text.Contains(q) || x.Speaker.Contains(q)).Reverse()){
                var area=new StackPanel{Margin=new Thickness(20,15,20,15)};
                var head=new DockPanel();var time=Label(line.At.ToString("HH:mm:ss"),13,"#A4C5D0");DockPanel.SetDock(time,Dock.Right);head.Children.Add(time);
                head.Children.Add(Label("◆   "+(line.Speaker.Length==0?"旁白":line.Speaker),16,"#FFDE90"));area.Children.Add(head);
                var text=Label(line.Text,19,"#F0FAFD");text.Margin=new Thickness(23,7,0,0);text.LineHeight=30;area.Children.Add(text);
                rows.Children.Add(new Border{Child=area,BorderThickness=new Thickness(0,0,0,1),BorderBrush=Editor.ColorOf("#385C7985"),Background=Editor.ColorOf(rows.Children.Count%2==0?"#13327583":"#00000000")});
            }
            if(rows.Children.Count==0)rows.Children.Add(Label(q!=""?"没有匹配的对话。":"\n   等待新的对话   ·   请先在工坊开启记录",18,"#CDE8ED"));
            note.Text="共 "+log.Rows.Count+" 段     ·     滚轮或 ↑ ↓ 翻阅                                    Esc   返回游戏";
            scroll.ScrollToEnd();
        }
    }
    internal sealed partial class Workshop {
        readonly CheckBox journalOn=Check("记录游戏文本   ·   F3 回看");
        readonly DispatcherTimer journalTimer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(48)};
        readonly TalkLog talk=new TalkLog();
        JournalWindow journal;
        IntPtr returnTo;
        bool wasDown,closed;
        LiveGear bound;
        void InitJournal(){
            journalOn.ToolTip="在游戏前台直接记录对白，不截图。取消勾选会清空。";
            journalOn.Checked+=(s,e)=>{journalTimer.Start();Say("已开启游戏文本记录。"+BindingKeys.Name(9)+" 查看，关闭记录即清空。");};
            journalOn.Unchecked+=(s,e)=>{talk.Clear();if(journal!=null)journal.Close();journalTimer.Stop();Say("已清空对话。");};
            journalTimer.Tick+=(s,e)=>JournalTick();
            Closed+=(s,e)=>{closed=true;journalTimer.Stop();if(journal!=null)journal.Close();talk.Clear();};
        }
        void OpenJournal(){
            if(journal!=null){journal.Activate();return;}
            journal=new JournalWindow(this,talk);
            if(returnTo!=IntPtr.Zero)journal.Overlay(this,returnTo);
            bool restore=false;
            journal.Closing+=(s,e)=>restore=journal.IsActive && !closed;
            journal.Closed+=(s,e)=>{
                journal=null;wasDown=true;var target=returnTo;returnTo=IntPtr.Zero;
                if(journalOn.IsChecked!=true)journalTimer.Stop();
                if(restore && target!=IntPtr.Zero && live!=null)live.ReturnFocus(target);
            };
            journalTimer.Start();journal.Show();journal.Activate();
        }
        void JournalTick(){
            bool down=BindingKeys.Held(9);
            bool edge=down && !wasDown && !Down(16) && !Down(17) && !Down(18) && !Down(91) && !Down(92);wasDown=down;
            if(journal!=null){if(edge && journal.IsActive)journal.Close();return;}
            if(journalOn.IsChecked!=true)return;
            if(live!=bound){talk.Clear();bound=live;}
            if(live==null || !live.Alive)return;
            var h=live.FrontClient();if(h==IntPtr.Zero)return;
            try{live.Listen(talk);}catch(IOException){}catch(DecoderFallbackException){}
            if(edge){returnTo=h;OpenJournal();}
        }
    }
}
