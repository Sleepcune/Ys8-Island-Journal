using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
namespace Ys8Gear {
    internal sealed partial class Spot {
        internal string Group="",Memo="";
        internal bool Star;
        internal int Tint;
        internal string NoteKey{get{
            return string.Format(CultureInfo.InvariantCulture,"{0}|{1:R}|{2:R}|{3:R}|{4}",Map,X,Y,Z,Title);
        }}
        internal string SearchMark{get{return Title+" "+Map+" "+Page+" "+Group+" "+Memo;}}
        internal string Prefix{get{return (Star?"★  ":"")+(Group.Length>0?"["+Group+"]  ":"");}}
        internal void CopyNote(Spot p){
            Group=p.Group;Memo=p.Memo;Star=p.Star;Tint=p.Tint;
        }
    }
    internal sealed partial class Workshop {
        const string NotesFile="marker-notes56.tsv";
        string[] noteRows;
        static readonly string[] colors56={"海松","湖蓝","琥珀","朱红","紫藤","墨灰"};
        string[] ReadNotes(){
            string path=Path.Combine(Preferences,NotesFile);
            return File.Exists(path)?File.ReadAllLines(path):new string[0];
        }
        void LoadNotes(){
            try{
                noteRows=ReadNotes();
                var index=bookmarks.ToLookup(p=>p.NoteKey);
                foreach(var line in noteRows){
                    var f=line.Split('\t');int i;
                    if(f.Length!=5 || !int.TryParse(f[1],out i) || i<0 || i>=colors56.Length || f[3].Length>18 || f[4].Length>100)continue;
                    foreach(var p in index[f[0]]){p.Tint=i;p.Star=f[2]=="1";p.Group=f[3];p.Memo=f[4];}
                }
            }catch(IOException){noteRows=null;}catch(UnauthorizedAccessException){noteRows=null;}
        }
        string[] MovedNotes(Spot old,Spot replacement){
            if(noteRows==null || !noteRows.SequenceEqual(ReadNotes()))throw new IOException("备注已更改，请重开修改器再编辑标记。");
            if(!noteRows.Any(l=>l.StartsWith(old.NoteKey+"\t",StringComparison.Ordinal)))return null;
            var lines=noteRows.Where(l=>!l.StartsWith(old.NoteKey+"\t",StringComparison.Ordinal)).ToList();
            if(replacement!=null){
                lines.RemoveAll(l=>l.StartsWith(replacement.NoteKey+"\t",StringComparison.Ordinal));
                lines.Add(string.Join("\t",replacement.NoteKey,old.Tint.ToString(),old.Star?"1":"0",old.Group,old.Memo));
            }
            return lines.ToArray();
        }
        void UpdateNote(Spot p,string group,string memo,int tint,bool star){
            RequireMarkFile();
            if(!bookmarks.Contains(p))throw new IOException("请重新选择标记。");
            if(tint<0 || tint>=colors56.Length || group.Length>18 || memo.Length>100 || group.Any(char.IsControl) || memo.Any(char.IsControl))
                throw new IOException("请检查颜色、分组和备注。");
            if(noteRows==null || !noteRows.SequenceEqual(ReadNotes()))throw new IOException("标记备注文件已更改，请重启修改器。");
            var rows=noteRows.Where(l=>!l.StartsWith(p.NoteKey+"\t",StringComparison.Ordinal)).ToList();
            if(tint!=0 || star || group.Trim()!="" || memo.Trim()!="")
                rows.Add(string.Join("\t",p.NoteKey,tint.ToString(),star?"1":"0",group.Trim(),memo.Trim()));
            var next=rows.ToArray();
            StoreText(NotesFile,next);noteRows=next;
            p.Group=group.Trim();p.Memo=memo.Trim();p.Tint=tint;p.Star=star;
            selectedMark=p;RefreshMarks();
            if(desk!=null)desk.RefreshBookmarks();
            if(places!=null)FindPlaces();
        }
    }
    internal sealed partial class MapPanel {
        internal static readonly Brush[] FlagColors={Paint("#087976"),Paint("#1384C9"),Paint("#CA8511"),Paint("#D54B35"),Paint("#8B57C1"),Paint("#415866")};
        static readonly Brush WaterInk=Paint("#2772B9"),WaterWash=Paint("#323698EB");
        static readonly Pen StreamLine=Stroke(WaterInk,1.7,true);
        internal Spot Feature;
        internal FishingWater Pool;
        bool followFeature;
        internal void FrameField(Spot p,Spot at,FishingWater water){
            Feature=p;Pool=water;Goal=at;
            followFeature=p!=null;
            FitFeature();
        }
        static double FrameAxis(double aim,double lo,double hi,double half,double a,double b){
            double clamped=hi-lo<half*2?(lo+hi)*.5:Math.Max(lo+half,Math.Min(hi-half,aim));
            // Keep both the shore and the water inside a comfortable margin.
            return Math.Max(Math.Max(a,b)-half*.79,Math.Min(Math.Min(a,b)+half*.79,clamped));
        }
        internal void FitFeature(){
            if(!followFeature || Feature==null || ActualWidth<=55 || ActualHeight<=55)return;
            var p=Feature;var at=Goal??p;
            double x=(p.X+at.X)*.5,y=(p.Y+at.Y)*.5,r=Math.Max(43,at.Distance(p)*.78+7);
            Rect limits=ShowingPaper?new Rect(Sheet.X,Sheet.Y-Sheet.H,Sheet.W,Sheet.H):bounds;
            if(limits.IsEmpty)limits=new Rect(x-100,y-100,200,200);
            userFramed=true;
            w=Math.Max(2*r,limits.Width);h=Math.Max(2*r,limits.Height);
            zoom=1;
            zoom=Math.Max(1,Math.Min(64,(Math.Min(ActualWidth,ActualHeight)-38)/(2*r*Scale)));
            cx=FrameAxis(x,limits.Left,limits.Right,ActualWidth/(2*Scale),p.X,at.X);
            cy=FrameAxis(y,limits.Top,limits.Bottom,ActualHeight/(2*Scale),p.Y,at.Y);
            UpdateScale();InvalidateVisual();
        }
        void DrawFeature(DrawingContext dc){
            if(Feature==null)return;
            var pt=ToPoint(Feature.X,Feature.Y);
            if(Goal!=null && Goal.Map==Feature.Map)dc.DrawLine(StreamLine,pt,ToPoint(Goal.X,Goal.Y));
            if(Pool!=null){
                if(Pool.Rect){
                    double w=Pool.HalfWidth*Scale,h=Pool.HalfDepth*Scale;
                    dc.PushTransform(new RotateTransform(-Pool.Turn*180/Math.PI,pt.X,pt.Y));
                    dc.DrawRectangle(WaterWash,StreamLine,new Rect(pt.X-w,pt.Y-h,w*2,h*2));dc.Pop();
                }else dc.DrawEllipse(WaterWash,StreamLine,pt,Pool.Radius*Scale,Pool.Radius*Scale);
            }
            if(Feature!=Goal){
                dc.DrawEllipse(Pool!=null?WaterInk:Ink,White,pt,6.5,6.5);
                dc.DrawEllipse(Paper,null,pt,2.2,2.2);
            }
        }
    }
}
