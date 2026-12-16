using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;

namespace Ys8Gear
{
    public sealed partial class LiveGear
    {
        sealed class IslandRange {
            internal int Offset,Length,Step;
            internal long Address;
            internal IslandRange(int at,long address,int size,int step){
                Offset=at;Address=address;Length=size;Step=step;
            }
        }
        // Keep the same field layout as the save editor, never copy a whole save into the game.
        IEnumerable<IslandRange> Ranges(long m){
            yield return new IslandRange(IslandSave.Flag(1205),engine+0x2c6a10+1205*4,20*4,4);
            yield return new IslandRange(IslandSave.Flag(3017),engine+0x2c6a10+3017*4,271*4,4);
            yield return new IslandRange(IslandSave.Flag(3701),engine+0x2c6a10+3701*4,59*4,4);
            yield return new IslandRange(0xb4ec,m+0x20f34,972*2,2);
            yield return new IslandRange(0xc0b4,m+0x22c92,243,1);
            yield return new IslandRange(0xc1b0,m+0x22f84,1600*36,36);
            yield return new IslandRange(0x1a2b4,m+0x310c0,0x20f80,0x20f80);
            yield return new IslandRange(0x3fb7c,m+0x5302c,39,39);
            foreach(var row in IslandData.Fish){
                int n=row[0];
                long at=engine+0x2ec588+0x54+n*24;
                yield return new IslandRange(0x40138+n*2,at,2,2);
                yield return new IslandRange(0x402f8+n*8,at+12,2,2);
                yield return new IslandRange(0x409f8+n*2,at+4,2,2);
            }
        }
        long IslandRoot(){
            long m=Bag();
            if(Num(engine+0x2c6a10+493*4)!=0 || LeaderIndex<0 || LeaderIndex>=6 ||
               equipment!=m+0x1e6e4+LeaderIndex*0x1dc || ActorAt(LeaderIndex)!=leader)
                throw new IOException("请等自动存档结束，并在常规队伍场景操作。");
            return m;
        }
        internal IslandSave Snapshot(){
            long m=IslandRoot();
            var data=new IslandSave(m,engine,leader);
            foreach(var r in Ranges(m))Read(r.Address,r.Length).CopyTo(data.Raw,r.Offset);
            if(IslandRoot()!=m || leader!=data.Actor || engine!=data.World)throw new IOException("场景已变化，请刷新。");
            return data;
        }
        List<Change> islandUndo;
        long islandOwner,islandWorld,islandActor;
        internal void DiscardIsland(){islandUndo=null;}
        void IslandWrite(long m,List<Change> changes,bool undo){
            var previous=backPlan;
            long owner=bagOwner,world=bagWorld,actor=bagLeader;
            try{
                if(IslandRoot()!=m || changes.Any(c=>!Read(c.At,c.Before.Length).SequenceEqual(c.Before)))
                    throw new IOException("游戏数据已变化，请刷新。");
                Transaction(m,changes,false,true);
                islandUndo=undo?null:backPlan;
                islandOwner=m;islandWorld=engine;islandActor=leader;
            }finally{
                backPlan=previous;bagOwner=owner;bagWorld=world;bagLeader=actor;
            }
        }
        internal void ApplyIsland(IslandSave data,bool map,bool boxes,bool extra,bool fish,bool supplies,Dictionary<int,int> camp){
            long m=IslandRoot();
            if(data.Manager!=m || data.World!=engine || data.Actor!=leader)throw new IOException("请刷新后重新选择。");
            var after=data.Build(map,boxes,extra,fish,supplies,camp);
            var changes=new List<Change>();
            foreach(var r in Ranges(m))for(int rel=0;rel<r.Length;rel+=r.Step){
                int i=r.Offset+rel;
                bool diff=false;
                for(int j=0;j<r.Step;j++)if(data.Raw[i+j]!=after[i+j]){diff=true;break;}
                if(!diff)continue;
                var change=new Change{At=r.Address+rel,Before=new byte[r.Step],After=new byte[r.Step]};
                Buffer.BlockCopy(data.Raw,i,change.Before,0,r.Step);
                Buffer.BlockCopy(after,i,change.After,0,r.Step);
                changes.Add(change);
            }
            if(changes.Count==0)throw new IOException("没有可写入的变化。");
            var grouped=new List<Change>();
            foreach(var c in changes){
                var last=grouped.LastOrDefault();
                if(last!=null && last.At+last.After.Length==c.At && last.After.Length<2048){
                    last.Before=last.Before.Concat(c.Before).ToArray();
                    last.After=last.After.Concat(c.After).ToArray();
                }else grouped.Add(c);
            }
            IslandWrite(m,grouped,false);
        }
        internal void UndoIsland(){
            if(islandUndo==null || islandOwner!=IslandRoot() || islandWorld!=engine || islandActor!=leader)
                throw new IOException("没有可以撤销的实时探索修改。");
            IslandWrite(islandOwner,islandUndo,true);
        }
    }
}
