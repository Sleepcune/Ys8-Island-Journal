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
        internal static Spot ForPlace(Spot t,List<FloorFace> faces){
            if(FieldLanding.Raw(t))throw new IOException("这是位置提示，请选择核对过的岸边或附近地面。");
            if(t.Trail!=null)return t.Trail.Approach(faces);
            if(t.Story!=null)return t.Story.Approach(faces);
            if(t.Type=="标记")return t;
            if(t.Id!=0)return Near(t,faces);
            var levels=Terrain.Levels(faces,t.X,t.Y).Where(z=>Math.Abs(z-t.Z)<2).OrderBy(z=>Math.Abs(z-t.Z)).ToArray();
            if(levels.Length==0)throw new IOException("目的地附近没有可用地面，请在地图上改选。");
            return new Spot(0,t.Title,t.Map,t.Page,t.X,t.Y,levels[0]){Type="落点"};
        }
        internal static bool Walkable(List<FloorFace> faces,double x,double y,double z,double cx,double cy,double height,double length){
            int steps=(int)Math.Ceiling(length);
            for(int i=1;i<steps;i++){
                double f=i/(double)steps;
                var levels=Terrain.Levels(faces,x+(cx-x)*f,y+(cy-y)*f);
                if(levels.Count==0)return false;
                double nearest=levels.OrderBy(v=>Math.Abs(v-z)).First();
                if(Math.Abs(nearest-z)>1.15)return false;
                z=nearest;
            }
            return Math.Abs(z-height)<2;
        }
        static double Gap(IEnumerable<FloorFace> part,double x,double y,double z){
            double gap=double.PositiveInfinity;
            foreach(var f in part){
                double? height=f.At(x,y);
                if(height.HasValue)gap=Math.Min(gap,Math.Abs(height.Value-z));
                if(gap<.0001)break;
            }
            return gap;
        }
        internal static void CheckGround(List<FloorFace> faces,Spot to){
            if(to==null || !to.Valid || Gap(faces,to.X,to.Y,to.Z)>.35)
                throw new IOException("无法核对落点高度，请重新选点。");
            if(!Supported(faces,to))throw new IOException("落点太靠近边缘，请往平台内侧挪一点。");
        }
        internal static bool Supported(List<FloorFace> faces,Spot to){
            int supported=0;
            for(int j=0;j<8;j++){
                double x=to.X+.52*Math.Cos(j*Math.PI/4),y=to.Y+.52*Math.Sin(j*Math.PI/4);
                if(Gap(faces,x,y,to.Z)<.65)supported++;
            }
            return supported>=7;
        }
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
                            double dz=Gap(local,tx,ty,z);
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
        internal bool Overview;
        internal Spot Box;
    }
    public sealed partial class LiveGear {
        internal HashSet<int> OpenChests(){
            // One span for the main and optional chest flags. No exploration bitmap or inventory here.
            long owner=IslandRoot();
            const int first=3017,last=3759;
            var raw=Read(engine+0x2c6a10+first*4,(last-first+1)*4);
            if(owner!=IslandRoot())throw new IOException("场景已变化，请稍后再试。");
            var opened=new HashSet<int>();
            foreach(var box in Spot.Boxes)
                if((BitConverter.ToInt32(raw,4*(box.Id-first))&0x200000)!=0)opened.Add(box.Id);
            return opened;
        }
        internal bool BoxVisible(Spot box){return box.Available(TrialFlag);}
        internal void RequireBox(Spot box){
            if(box.Id<=0)return;
            var original=box.Requirement!=0?box:Spot.Box(box.Id);
            if(original!=null && !BoxVisible(original))throw new IOException("宝箱尚未出现。"+original.Gate+"。");
        }
        internal bool ChestOpened(Spot box){
            if(!Spot.Rewards.ContainsKey(box.Id))throw new IOException("未知宝箱。");
            IslandRoot();
            return (Num(engine+0x2c6a10+box.Id*4)&0x200000)!=0;
        }
        internal Aim Crosshair(){
            long m=IslandRoot(),u=Pointer(m+0x1e10);
            if(u==0)throw new IOException("请先按 M 打开地图。");
            byte[] b=Read(u,0x260);
            Func<int,int> n=i=>BitConverter.ToInt32(b,i);
            Func<int,double> f=i=>BitConverter.ToSingle(b,i);
            int page=n(0x9c);
            long q=BitConverter.ToInt64(b,0x250);
            bool marker=q>=m+0x22f84 && q<m+0x31084 && (q-m-0x22f84)%36==0;
            if(page==0){
                if(!marker || n(0x248)!=2 || n(0x238)<=0 || n(0x238)!=n(0x23c) || n(0x238)!=Num(q+12) ||
                    (Num(q)&65535)!=13 || Num(q+32)<0 || Num(q+32)>=90 || Num(q+28)<=0)
                    throw new IOException("世界地图只能选择已解锁的蓝色水晶。选地面请切换到区域地图。");
                var token=new Aim{Menu=u,Page=n(0x238),Scene=Num(q+28),Crystal=Num(q+32),Overview=true};
                if(Pointer(m+0x1e10)!=u || IslandRoot()!=m || Pointer(u+0x250)!=q)throw new IOException("地图已切换。");
                return token;
            }
            if(page<=0 || page!=n(0x238) || page!=n(0x23c) || !(f(0xf4)>0 && f(0xf8)>0) ||
                !(Math.Abs(f(0xe4)-f(0xec))<.03 && Math.Abs(f(0xe8)-f(0xf0))<.03))
                throw new IOException("请在区域地图上停稳准星。");
            var aim=new Aim{Menu=u,Page=page,Scene=-1,X=f(0xe4)/f(0xf4)-f(0xfc),Y=f(0x100)-f(0xe8)/f(0xf8)};
            if(!(Math.Abs(aim.X)<10000 && Math.Abs(aim.Y)<10000))throw new IOException("无法定位准星。");
            if(marker && Num(q+12)==page &&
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
            return !a.Overview && a.Page==Num(m+0x210) && (a.Scene<0 || a.Scene==Num(m+0x20c));
        }
        internal bool TravelerAlive(){
            return Active && BitConverter.ToSingle(Read(leader+0x1088,4),0)>0;
        }
        long TravelRoot(){
            long m=IslandRoot();
            if(!TravelerAlive())throw new IOException("主控角色已倒下，请先恢复生命或重新读档。");
            var flags=Read(engine+0x2c6a10+443*4,(554-443+1)*4);
            if(Voyage.BusyFlags.Any(i=>BitConverter.ToInt32(flags,(i-443)*4)!=0) || BitConverter.ToInt32(flags,(479-443)*4)!=0)
                throw new IOException("请等切图结束，在能打开地图的普通探索场景操作。");
            return m;
        }
        internal void ValidateRoute(Spot to){
            RequireWrite();
            if(to==null || FieldLanding.Raw(to) || !to.Valid)throw new IOException("目标坐标异常，请重新记录。");
            RequireBox(to);
            var area=catalog.Maps.Get(to.Map);
            if(!area.Regular)throw new IOException("该场景无法核对跨图编号，仍可在同图返回。");
            long owner=TravelRoot();
            if(Num(engine+0x2c6a10+537*4)!=0)throw new IOException("游戏当前禁止水晶移动，请等剧情限制解除。");
            int mission;
            var data=TravelMarkers(out mission);
            if(owner!=TravelRoot())throw new IOException("角色正在切图，请稍候。");
            if(StoryGoal.VillageLock(data,mission) && Num(owner+0x20c)==12)
                throw new IOException("漂流村追击剧情期间水晶移动不可用。先完成当前剧情，标记会保留。");
            if(!area.Visited(data))throw new IOException("未找到到访记录。目标图标不代表已经去过，请先正常抵达该场景。");
            if(to.Story!=null && (to.RawPin || !to.Story.StillActive(data,mission)))
                throw new IOException("剧情目标已更新，请重新选点。");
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
                if(TableValid() && Read(c.At,c.After.Length).SequenceEqual(c.After)){
                    Write(c,c.Before);
                }
                route.RemoveAt(route.Count-1);
            }
        }
        int WarpRow(Aim aim,out long table,out long names,out byte[] rows){
            table=Pointer(module+WarpData);names=Pointer(module+WarpData+8);
            if(names-table!=90*80)throw new IOException("水晶石表不匹配。");
            rows=Read(table,90*80);
            int pos=-1;
            for(int i=0;i<rows.Length;i+=80){
                if(BitConverter.ToInt32(rows,i)!=aim.Crystal)continue;
                if(pos!=-1)throw new IOException("水晶编号重复，已停止跨图。");
                pos=i;
            }
            if(pos<0)throw new IOException("这里没有可借用的水晶，请换一颗蓝色水晶。");
            if(BitConverter.ToInt32(rows,pos+12)!=aim.Page)throw new IOException("据点所在区域已变化。");
            return pos;
        }
        internal void ArmRoute(Spot to,Aim aim){
            PrepareTravel(to,aim,delegate{
                var current=Crosshair();
                return current.Crystal==aim.Crystal && current.Page==aim.Page && current.Overview==aim.Overview && current.Scene==aim.Scene;
            });
        }
        // Both paths use the same validated data changes and the same conditional restore.
        void PrepareTravel(Spot to,Aim aim,Func<bool> stillSelected){
            if(Armed || aim==null || aim.Crystal<0)throw new IOException("请对准已解锁的蓝色水晶石。");
            ValidateRoute(to);
            warpOwner=IslandRoot();warpMenu=aim.Menu;
            byte[] rows;
            int pos=WarpRow(aim,out warpTable,out warpStrings,out rows);
            int offset=BitConverter.ToInt32(rows,pos+44);
            if(offset<1 || offset>0x1450)throw new IOException("水晶石数据不匹配。");
            var path=Part(warpStrings+offset,Encoding.ASCII.GetBytes("map/"+to.Map+"/"+to.Map+".arg\0"));
            var start=Encoding.ASCII.GetString(path.Before);
            if(!Regex.IsMatch(start,@"^map/(mp\d{4})/\1\.arg\0$"))throw new IOException("请换一颗普通水晶石。");
            var xyz=Part(warpTable+pos+20,new[]{(float)to.X,(float)to.Y,(float)to.Z+.08f}.SelectMany(v=>BitConverter.GetBytes(v)).ToArray());
            if(!catalog.Maps.Places.Any(t=>t.Type=="传送点" && t.Map==start.Substring(4,6) &&
                Math.Abs(t.X-BitConverter.ToSingle(xyz.Before,0))<.01 && Math.Abs(t.Y-BitConverter.ToSingle(xyz.Before,4))<.01 &&
                Math.Abs(t.Z-BitConverter.ToSingle(xyz.Before,8))<.01))throw new IOException("水晶石已变化，请重新开地图。");
            if(!MenuOpen || TravelRoot()!=warpOwner || !stillSelected())
                throw new IOException("地图或传送选择已变化，请重新选点。");
            if(xyz.Before.SequenceEqual(xyz.After) && path.Before.SequenceEqual(path.After))
                throw new IOException("水晶本就通往这里，可直接使用游戏内移动。");
            try{
                foreach(var c in new[]{xyz,path}){
                    if(!TableValid() || !MenuOpen || !Read(c.At,c.Before.Length).SequenceEqual(c.Before))throw new IOException("已停止跨图。");
                    if(c.Before.SequenceEqual(c.After))continue;
                    route.Add(c);Write(c,c.After);
                }
            }catch{ResetRoute();throw;}
        }
    }
}
