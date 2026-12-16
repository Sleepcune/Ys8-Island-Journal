using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Ys8Gear {
    internal static class Landing {
        internal static Spot Near(Spot box,List<FloorFace> faces){
            var local=faces.Where(f=>Math.Min(f.A.X,Math.Min(f.B.X,f.C.X))<box.X+4 &&
                Math.Max(f.A.X,Math.Max(f.B.X,f.C.X))>box.X-4 &&
                Math.Min(f.A.Y,Math.Min(f.B.Y,f.C.Y))<box.Y+4 &&
                Math.Max(f.A.Y,Math.Max(f.B.Y,f.C.Y))>box.Y-4).ToArray();
            double best=double.MaxValue;
            Spot found=null;
            foreach(double clearance in new[]{.69,.52,.42}){
            foreach(double radius in clearance>.6?new[]{1.85,2.45,1.42,3.1}:new[]{1.55,1.35,1.20,1.08,1.75,2.12,2.45,2.82}){
                int rays=clearance>.6?16:64;
                for(int i=0;i<rays;i++){
                    double angle=Math.PI*2*i/rays,x=box.X+Math.Cos(angle)*radius,y=box.Y+Math.Sin(angle)*radius;
                    foreach(double z in Terrain.Levels(local,x,y)){
                        double cost=Math.Abs(z-box.Z)+Math.Abs(radius-1.85)*.35;
                        if(Math.Abs(z-box.Z)>1.45 || cost>=best)continue;
                        bool ok=true;
                        for(int j=0;j<9;j++){
                            double tx=j==8?(x+box.X)/2:x+clearance*Math.Cos(j*Math.PI/4);
                            double ty=j==8?(y+box.Y)/2:y+clearance*Math.Sin(j*Math.PI/4);
                            double dz=Terrain.Levels(local,tx,ty).Select(v=>Math.Abs(v-z)).DefaultIfEmpty(50).Min();
                            if(dz>.62){ok=false;break;}
                            cost+=dz*.26;
                        }
                        if(ok && cost<best){
                            best=cost;found=new Spot(box.Id,box.Title,box.Map,box.Page,x,y,z);
                        }
                    }
                }
            }
            if(found!=null)break;
            }
            if(found==null)throw new IOException("箱子附近没有足够宽的同层地面，请手动选点。");
            return found;
        }
    }
    internal sealed class Aim {
        internal long Menu;
        internal double X,Y;
        internal int Page,Scene,Crystal=-1;
        internal Spot Box;
    }
    public sealed partial class LiveGear {
        internal bool ChestOpened(Spot box){
            if(!IslandData.Chests.Any(r=>r[0]==box.Id))throw new IOException("未知宝箱。");
            IslandRoot();
            return (Num(engine+0x2c6a10+box.Id*4)&0x200000)!=0;
        }
        internal Aim Crosshair(){
            long m=IslandRoot(),u=Pointer(m+0x1e10);
            if(u==0)throw new IOException("先按 M 打开区域地图。");
            byte[] b=Read(u,0x260);
            Func<int,int> n=i=>BitConverter.ToInt32(b,i);
            Func<int,double> f=i=>BitConverter.ToSingle(b,i);
            int page=n(0x9c);
            if(page<=0 || page!=n(0x238) || page!=n(0x23c) || !(f(0xf4)>0 && f(0xf8)>0) ||
                !(Math.Abs(f(0xe4)-f(0xec))<.03 && Math.Abs(f(0xe8)-f(0xf0))<.03))
                throw new IOException("请在区域地图上停稳准星。");
            var aim=new Aim{Menu=u,Page=page,Scene=-1,X=f(0xe4)/f(0xf4)-f(0xfc),Y=f(0x100)-f(0xe8)/f(0xf8)};
            if(!(Math.Abs(aim.X)<10000 && Math.Abs(aim.Y)<10000))throw new IOException("无法定位准星。");
            long q=BitConverter.ToInt64(b,0x250);
            if(q>=m+0x22f84 && q<m+0x31084 && (q-m-0x22f84)%36==0 && Num(q+12)==page &&
                Math.Abs(Num(q+4)-aim.X)<1.1 && Math.Abs(Num(q+8)-aim.Y)<1.1){
                aim.Scene=Num(q+28);
                int type=Num(q)&65535;
                if(type==13 && n(0x248)==2)aim.Crystal=Num(q+32);
                if(type==1 || type==27){
                    var row=IslandData.ChestMarks.FirstOrDefault(r=>r[3]==page && r[4]==aim.Scene &&
                        Math.Abs(r[1]-aim.X)<=1.25 && Math.Abs(r[2]-aim.Y)<=1.25);
                    if(row!=null)aim.Box=Spot.Boxes.FirstOrDefault(p=>p.Id==row[0]);
                    if(aim.Box==null && aim.Scene==Num(m+0x20c) && page==Num(m+0x210)){
                        var current=PlayerSpot();
                        var nearby=Spot.Boxes.Where(p=>current!=null && p.Map==current.Map &&
                            Math.Abs(p.X-aim.X)<1 && Math.Abs(p.Y-aim.Y)<1).ToArray();
                        if(nearby.Length==1)aim.Box=nearby[0];
                    }
                    if(aim.Box==null)throw new IOException("无法匹配此宝箱，请在工坊选择。");
                }
            }
            if(Pointer(m+0x1e10)!=u || IslandRoot()!=m)throw new IOException("地图已切换。");
            return aim;
        }
        internal bool LocalAim(Aim a){
            long m=IslandRoot();
            return a.Page==Num(m+0x210) && (a.Scene<0 || a.Scene==Num(m+0x20c));
        }
        internal void ValidateRoute(Spot to){
            if(to==null || !Regex.IsMatch(to.Map,@"^mp\d{4}$") || !new[]{to.X,to.Y,to.Z}.All(v=>Math.Abs(v)<10000) ||
                !File.Exists(Path.Combine(catalog.Root,"map",to.Map,to.Map+".arg")))
                throw new IOException("仅支持已到访的常规场景。");
            var mark=IslandData.ChestMarks.FirstOrDefault(r=>r[4]>0 && Spot.Boxes.Any(p=>p.Map==to.Map && p.Id==r[0]));
            if(mark==null)throw new IOException("缺少该场景编号，暂不支持跨图。");
            var data=Read(IslandRoot()+0x22f84,1600*36);
            for(int i=0;i<data.Length;i+=36){
                int kind=BitConverter.ToInt16(data,i);
                if(kind>0 && kind!=27 && BitConverter.ToInt32(data,i+28)==mark[4] && BitConverter.ToInt32(data,i+12)==mark[3])return;
            }
            throw new IOException("未找到该场景的到访记录，请先正常进入一次。");
        }
        const int WarpData=0x4f9ba0;
        long warpTable,warpStrings,warpOwner,warpMenu;
        readonly List<Change> route=new List<Change>();
        internal bool Armed{get{return route.Count>0;}}
        internal bool MenuOpen{get{return Alive && Pointer(module+0x4f90d0)==warpOwner && Pointer(warpOwner+0x1e10)==warpMenu;}}
        bool TableValid(){return Alive && Pointer(module+WarpData)==warpTable && Pointer(module+WarpData+8)==warpStrings;}
        internal void ResetRoute(){
            while(Armed){
                var c=route[route.Count-1];
                if(TableValid() && Read(c.At,c.After.Length).SequenceEqual(c.After))Write(c,c.Before);
                route.RemoveAt(route.Count-1);
            }
        }
        internal void ArmRoute(Spot to,Aim aim){
            if(Armed || aim.Crystal<0)throw new IOException("请对准已解锁的蓝色水晶石。");
            ValidateRoute(to);
            warpOwner=IslandRoot();warpMenu=aim.Menu;
            warpTable=Pointer(module+WarpData);warpStrings=Pointer(module+WarpData+8);
            if(warpStrings-warpTable!=90*80)throw new IOException("水晶石表不匹配。");
            var rows=Read(warpTable,90*80);
            int pos=Enumerable.Range(0,90).Select(i=>i*80).Single(i=>BitConverter.ToInt32(rows,i)==aim.Crystal);
            int offset=BitConverter.ToInt32(rows,pos+44);
            if(offset<1 || offset>0x1450 || BitConverter.ToInt32(rows,pos+12)!=aim.Page)throw new IOException("水晶石数据不匹配。");
            var path=Part(warpStrings+offset,Encoding.ASCII.GetBytes("map/"+to.Map+"/"+to.Map+".arg\0"));
            var start=Encoding.ASCII.GetString(path.Before);
            if(!Regex.IsMatch(start,@"^map/(mp\d{4})/\1\.arg\0$"))throw new IOException("请换一颗普通水晶石。");
            var xyz=Part(warpTable+pos+20,new[]{(float)to.X,(float)to.Y,(float)to.Z+.08f}.SelectMany(v=>BitConverter.GetBytes(v)).ToArray());
            if(!Spot.Points(catalog.Root).Any(t=>t.Type=="传送点" && t.Map==start.Substring(4,6) &&
                Math.Abs(t.X-BitConverter.ToSingle(xyz.Before,0))<.01 && Math.Abs(t.Y-BitConverter.ToSingle(xyz.Before,4))<.01 &&
                Math.Abs(t.Z-BitConverter.ToSingle(xyz.Before,8))<.01))throw new IOException("水晶石已变化，请重新开地图。");
            if(Crosshair().Crystal!=aim.Crystal || !MenuOpen)throw new IOException("选择已变化。");
            try{
                foreach(var c in new[]{xyz,path}){
                    if(!TableValid() || !MenuOpen || !Read(c.At,c.Before.Length).SequenceEqual(c.Before))throw new IOException("已停止跨图。");
                    route.Add(c);Write(c,c.After);
                }
            }catch{ResetRoute();throw;}
        }
    }
}
