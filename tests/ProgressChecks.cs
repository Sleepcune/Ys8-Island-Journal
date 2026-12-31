using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
namespace Ys8Gear {
    // All mutations use a temporary home with its own savedata tree.
    internal static class ProgressChecks {
        static void Check(bool ok,string message){if(!ok)throw new Exception(message);Console.WriteLine("PASS "+message);}
        static bool Refuse(Action run){try{run();return false;}catch(IOException){return true;}}
        static int GetTime(byte[] info){
            var m=Regex.Match(Encoding.ASCII.GetString(info),@"Play Time +(\d+):(\d+):(\d+)");
            if(!m.Success)return -1;
            return 3600*int.Parse(m.Groups[1].Value)+60*int.Parse(m.Groups[2].Value)+int.Parse(m.Groups[3].Value);
        }
        static void CheckBytes(byte[] initial,byte[] next,bool[] mask){
            for(int j=0;j<initial.Length-8;j++)
                if(initial[j]!=next[j] && (j>=409600 || !mask[j]))throw new Exception("Unexpected difference @ "+j);
            IslandSave.Verify(next,false);
        }
        static void Assets(string home,string dir){
            var files=new List<string>{@"inc\flag.h",@"inc\scr_inc.h",@"map\mp1112\mp1112.arg",@"map\mp3102\mp3102.arg"};
            files.AddRange(new[]{"item","fish","monslib","drchara","maplctbl","intstage","mapname","quest"}.Select(x=>@"text\ja\"+x+".csv"));
            foreach(string path in files){
                string dest=Path.Combine(dir,path);
                Directory.CreateDirectory(Path.GetDirectoryName(dest));
                File.Copy(Path.Combine(home,path),dest);
            }
        }
        static void Set(byte[] bytes,int id,int value){BitConverter.GetBytes(value).CopyTo(bytes,IslandSave.Flag(id));}
        static void Marker(byte[] b,int slot,int kind,int number,AreaInfo area){
            int at=0xc1b0+slot*36;
            BitConverter.GetBytes((ushort)kind).CopyTo(b,at);
            BitConverter.GetBytes((ushort)number).CopyTo(b,at+2);
            BitConverter.GetBytes(area.PageId).CopyTo(b,at+12);
            BitConverter.GetBytes(area.Scene).CopyTo(b,at+28);
            BitConverter.GetBytes(number).CopyTo(b,at+32);
        }
        static void TestRecords(string game,string dir,string original){
            Assets(game,dir);
            var baseFile=Path.Combine(original,"savedata.dat");
            var labelFile=Path.Combine(original,"info.txt");
            var src=File.ReadAllBytes(baseFile);var label=File.ReadAllBytes(labelFile);
            var names=Enumerable.Range(1,54).ToArray();
            var readOnly=new[]{11,13,35,38,39,41,42,43,44,45,46,47,48,49,50,51,52,54};
            Check(names.Where(n=>!ProgressCopy.Supports(n)).SequenceEqual(readOnly) && Voyage.Titles.Length==54,
                  "54 achievement hints, 36 allowed, 18 event-only entries");
            Check(names.Count(n=>ProgressCopy.FieldId(n)!=0)==15 &&
                  names.All(n=>ProgressCopy.FieldId(n)==0 || ProgressField.All.Any(f=>f.Id==ProgressCopy.FieldId(n))),
                  "all 15 counter links resolve to bounded fields");
            var bytes=(byte[])src.Clone();
            Array.Clear(bytes,0xc0b4,252);Array.Clear(bytes,0xc1b0,1600*36);
            Array.Clear(bytes,0xbfb4,256);Array.Clear(bytes,0x40138,64);
            Array.Clear(bytes,0x41c0c,512);
            for(int id=6855;id<6872;id++)Set(bytes,id,0);
            for(int id=1850;id<1863;id++)Set(bytes,id,0);
            foreach(var c in IslandData.Chests)Set(bytes,c[0],0);
            for(int j=0;j<6;j++)for(int k=0;k<SkillTable.Names[j].Length;k++){
                int pos=0x684+0x19c*j+12*k;
                Array.Clear(bytes,pos,12);BitConverter.GetBytes((short)(62*j+k+1)).CopyTo(bytes,pos);
            }
            for(int i=7402;i<=7419;i++)Set(bytes,i,0);
            Set(bytes,1301,0);Set(bytes,1316,0);
            Set(bytes,404,2);Set(bytes,488,0);Set(bytes,559,1);
            Set(bytes,6923,0x11);Set(bytes,6924,unchecked((int)0xa0000000));
            Set(bytes,414,1);Set(bytes,415,0);Set(bytes,6894,0);Set(bytes,6895,0);
            for(int j=0;j<4;j++){
                int at=0x41c0c+16*j;
                bytes[at]=new byte[]{1,2,19,20}[j];
                bytes[at+1]=new byte[]{0xa1,0xb4,0xc1,0xd5}[j];
            }
            var map=new MapIndex(dir);
            var first=map.Get("mp1112");var later=map.Get("mp3102");
            Check(first.Regular && later.Regular,"known location marker fixtures");
            Marker(bytes,0,32,1051,first);Marker(bytes,1,32,1066,later);
            Marker(bytes,2,1,0,first);
            var title=(byte[])label.Clone();
            Array.Clear(title,0,18);Encoding.ASCII.GetBytes("<NIGHTMARE>").CopyTo(title,0);
            File.WriteAllBytes(labelFile,title);
            Func<ProgressCopy> prepare=()=>{
                IslandSave.Verify(bytes,true);File.WriteAllBytes(baseFile,bytes);
                return new ProgressCopy(dir,original);
            };
            var plan=prepare();
            Check(plan.Choices(10).Length==1 && plan.Choices(10)[0].Id==1,"pending location clue alone never grants a visit");
            Marker(bytes,3,1,0,later);Marker(bytes,4,32,1051,first);
            plan=prepare();
            Check(plan.Choices(10).Length==1 && plan.Choices(10)[0].Id==16,"conflicting clues blocked, cancelled location index skipped");
            Array.Clear(bytes,0xc1b0+4*36,36);plan=prepare();
            string[] desc;byte[] info;
            var restricted=readOnly.SelectMany(n=>plan.Choices(n));
            Check(!restricted.Any() && readOnly.All(n=>!string.IsNullOrWhiteSpace(Voyage.Hint(plan.Source,n))),
                  "read-only conditions have evidence but no write candidates");
            var good=plan.Choices(2).First();
            var bogus=new RecordChange(2,good.Id,good.Name,good.Note,b=>b[99]=1);
            Check(Refuse(()=>plan.Choose(bogus,true)) && Refuse(()=>plan.SelectRows(3,new[]{good},true)) &&
                  Refuse(()=>plan.Choose(prepare().Choices(2)[0],true)) && plan.RecordCount==0,"reject foreign rows, injected actions and wrong groups");
            Action<int> fill=n=>plan.SelectRows(n,plan.Choices(n),true);
            fill(2);int total=plan.RecordCount;fill(8);
            Check(total==461 && plan.RecordCount==total,"item and material journal changes merge once");
            var test=plan.Simulate(out desc);
            var mask=new bool[409600];
            for(int i=0;i<252;i++)mask[0xc0b4+i]=true;
            CheckBytes(bytes,test.Raw,mask);
            Check(Voyage.Hint(test,2).Contains("461 / 461") && Voyage.Hint(test,8).Contains("66 / 66"),"catalog edits never change inventory");
            plan.Reset();fill(15);
            Check(plan.RecordCount==1,"top weapon shortcut selects just one record");
            fill(16);test=plan.Simulate(out desc);
            CheckBytes(bytes,test.Raw,mask);
            Check(Voyage.Hint(test,16).Contains("41 / 41"),"weapon history does not generate weapons");
            plan.Reset();var firstBox=plan.Choices(3).First(r=>IslandData.ChestMarks.Any(x=>x[0]==r.Id && x[3]>=0 && x[4]>=0));
            plan.Choose(firstBox,true);test=plan.Simulate(out desc);
            mask=new bool[409600];
            for(int j=0;j<4;j++)mask[IslandSave.Flag(firstBox.Id)+j]=true;
            for(int j=0;j<36;j++)mask[0xc1b0+4*36+j]=true;
            CheckBytes(bytes,test.Raw,mask);
            Check(test.ChestCount==1 && test.Raw[0xc1b0+4*36]==27 && (test.Get(firstBox.Id)&0x200000)!=0,
                  "one chest changes only its opening flag and one matching icon, no reward");
            plan.Reset();fill(4);fill(5);fill(6);fill(7);test=plan.Simulate(out desc);
            Check(Voyage.Hint(test,4).Contains("140 / 140") && Voyage.Hint(test,5).Contains("13 / 13"),"journal variants counted once, all recipes learned");
            Check(test.FishCount==28 && Voyage.Hint(test,7).Contains("220 / 220") && test.Get(538)==plan.Source.Get(538) &&
                bytes.Skip(0xb4ec).Take(2016).SequenceEqual(test.Raw.Skip(0xb4ec).Take(2016)),"bestiary and fish journal leave kills and quantities intact");
            plan.Reset();fill(10);test=plan.Simulate(out desc);
            Check(test.Get(1301)==1 && test.Get(1316)==1 && test.Raw[0xc1b0]==14 && test.Raw[0xc1b0+36]==14 &&
                  BitConverter.ToInt32(test.Raw,0xc1b0+32)==0 && BitConverter.ToInt32(test.Raw,0xc1b0+68)==14 &&
                  Voyage.Hint(test,10).Contains("2 / 24"),"two existing markers converted to correct journal indexes");
            plan.Reset();fill(12);test=plan.Simulate(out desc);
            Check(plan.RecordCount==5 && Voyage.Hint(test,12).Contains("36 / 36") && (uint)test.Get(6924)>>28==10,
                "defenses cross the word boundary, score 36, reserved bits preserved");
            plan.Reset();fill(14);test=plan.Simulate(out desc);
            Check(test.Get(6894)==Voyage.Bound(6894) && test.Get(6895)==0 && test.Get(6873)==plan.Source.Get(6873),
                "affinity skips absent and excluded characters");
            plan.Reset();fill(17);test=plan.Simulate(out desc);
            var material=plan.RecordGroups.Single().Single();
            Check(BitConverter.ToInt16(test.Raw,0xb4ec+2*material.Id)==888 && !Stock.ById[material.Id].Special,
                "888 target is single and non-special");
            plan.Reset();fill(25);Check(plan.RecordCount==1 && plan.RecordGroups.Single().Single().Id==2,"S rank shortcut requires an existing victory");
            fill(26);fill(27);test=plan.Simulate(out desc);
            mask=new bool[409600];for(int j=0;j<3;j++)mask[0x41c0d+16*j]=true;CheckBytes(bytes,test.Raw,mask);
            Check(plan.RecordCount==3 && test.Raw[0x41c0d]==0xa2 && test.Raw[0x41c1d]==0xb5 &&
                  test.Raw[0x41c2d]==0xc2 && test.Raw[0x41c3d]==0xd5,"battle results preserve high bits, S rank and empty slots");
            plan.Reset();fill(28);test=plan.Simulate(out desc);
            Check(plan.RecordCount==72 && Voyage.Hint(test,28).Contains("72 / 72"),"all 72 valid skill records");
            plan.Reset();fill(36);fill(53);test=plan.Simulate(out desc);
            mask=new bool[409600];
            foreach(int i in Enumerable.Range(7402,5).Concat(Enumerable.Range(7410,10).Where(k=>k!=7412)))mask[IslandSave.Flag(i)]=true;
            CheckBytes(bytes,test.Raw,mask);
            Check(plan.RecordCount==14 && Voyage.Hint(test,36).Contains("9 / 10") && Voyage.Hint(test,53).Contains("5 / 6") &&
                test.Get(7412)==0 && test.Get(7407)==0,"temporary progress only, skip linked spirit and final scene");
            Check(Voyage.Quests(dir,test,true,true).Count==11 && Voyage.Quests(dir,test,false).Count==38 &&
                Voyage.People(dir,test,true).Count==10,"quest and rescue read-only checklist cardinalities");
            plan.Reset();fill(40);
            var target=plan.Build(out info,out desc);
            mask=new bool[409600];mask[IslandSave.Flag(559)]=true;CheckBytes(bytes,target,mask);
            Check(BitConverter.ToInt32(target,IslandSave.Flag(559))==0 && Encoding.ASCII.GetString(info).StartsWith("[NIGHTMARE]") &&
                info.Skip(11).SequenceEqual(title.Skip(11)),"synchronize difficulty tag, no chapter or ending changes");
            plan.Reset();
            foreach(int i in names.Where(n=>ProgressCopy.RecordNote(n)!=null))fill(i);
            var preview=plan.Simulate(out desc);
            var exported=plan.Export();
            string copy=Path.Combine(exported,"存档副本");
            Check(new IslandSave(copy).Raw.SequenceEqual(preview.Raw) && File.ReadAllBytes(baseFile).SequenceEqual(bytes) &&
                File.ReadAllBytes(labelFile).SequenceEqual(title),"all record groups together match disk export, source unchanged");
            Set(bytes,404,4);Set(bytes,6923,0);plan=prepare();
            Check(plan.Choices(40).Length==0 && plan.Choices(12).Length==0,"lower difficulty and locked defenses refuse shortcuts");
            File.WriteAllBytes(baseFile,src);File.WriteAllBytes(labelFile,label);
        }
        static int Main(string[] args){
            try{Run(args[0],args[1],args[2]);return 0;}
            catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
        }
        static void Run(string game,string isolated,string evidence){
            var timer=Stopwatch.StartNew();
            var map=new MapIndex(game);map.BuildAtlas();
            Check(map.Zones.Count(z=>z.Shape!=null)==52 && map.Rooms.Values.Count(r=>r.Area.Regular)==221,"52 island shapes and 221 ordinary scenes");
            Check(map.Rooms.Values.Sum(r=>r.Boxes.Length)==329 && map.Rooms.Values.SelectMany(r=>r.Boxes).Select(b=>b.Id).Distinct().Count()==329,
                "all 329 box records assigned once");
            foreach(string code in new[]{"mp1201","mp2303","mp4308"}){
                var r=map.Rooms[code];
                Check(r.Zone.Contains(r.Anchor) && r.Seal>=0,code+" crystal lies inside the matching island outline");
            }
            var jungle=map.Rooms["mp2303"].Zone;
            Check(jungle.Rooms.Count==8 && jungle.Rooms.Sum(r=>r.Boxes.Length)==10,"forest page includes the event chest");
            Check(map.Chart!=null && map.Chart.Areas.Length==51 && map.Zones.Count(z=>z.Grid!=null)==51 &&
                map.Chart.Areas.Sum(x=>x.Count)==5495 && jungle.Grid.Count==164,"51 scoring regions / 5495 map cells / 164 forest");
            Check(SurveyGrid.Percent(1272)=="23.148%" && SurveyGrid.Percent(1563)=="28.444%" && jungle.Grid.Percent(58)=="35.3%",
                "world and regional display precision from prior in-game evidence");
            Check(map.Chart.Areas.All(r=>r.Located) && map.Chart.Areas.Sum(r=>r.Layers)==100,
                "51 world-aligned regions, 100 scoring layers");
            var names=new[]{"savedata.dat","info.txt","icon0.jpg"};
            string dir=Directory.CreateDirectory(Path.Combine(evidence,"copies-"+Guid.NewGuid().ToString("N"))).FullName;
            string original=Directory.CreateDirectory(Path.Combine(dir,@"savedata\steamsave\data0001")).FullName;
            var files=SaveChoice.List(isolated);
            Check(files.Length>0 && ProgressField.All.Length==16,"sandbox ready, 16 numeric fields");
            int count=0,conditional=0;
            var watch=Stopwatch.StartNew();
            foreach(var slot in files){
                foreach(var name in names)File.Copy(Path.Combine(slot.PathName,name),Path.Combine(original,name),true);
                var test=new ProgressCopy(dir,original);
                var before=test.Source.Raw;
                if(GetTime(test.Info)!=ProgressField.ClockField.Read(before)/30)throw new Exception("slot time mismatch");
                var state=new IslandSurvey(map,test.Source,SaveChoice.Scene(test.Source),"test",false);
                if(state.Why("mp2303")!="离线预览" || state.MainCount!=test.Source.ChestCount ||
                    state.Revealed.Count!=test.Source.Regions || state.Walked<0 || state.Score==null || state.Score.Total<0 || state.Score.Total>SurveyGrid.Total)throw new Exception("invalid map summary");
                var marks=before.Skip(0xc1b0).Take(36*1600).ToArray();
                foreach(var room in map.Rooms.Values)
                    if(room.Area.Visited(marks)!=state.Visited.Contains(room.Area.Code))throw new Exception("visit mismatch");
                foreach(var box in Spot.Boxes.Where(b=>b.Requirement>0)){
                    if(state.Hidden.Contains(box.Id)==box.Available(test.Source.Get))throw new Exception("condition mismatch");
                    if(box.Available(test.Source.Get))conditional++;
                }
                var mask=new bool[409600];var edits=new Dictionary<int,int>();
                foreach(var f in ProgressField.All){
                    int from=f.Read(before);
                    if(f.Parse(f.Format(from),from)!=from)throw new Exception("unmodified value lost precision");
                    int to=f.Id==ProgressField.Clock?(3600*(10+count)+61)*30:f.Near;
                    if(f.Format(to)==f.Format(from))to-=f.Time?30:1;
                    test.Stage(f,f.Format(to));edits.Add(f.Id,to);
                    for(int k=0;k<4;k++)mask[f.Offset+k]=true;
                }
                int reveal=Enumerable.Range(0,Exploration.Count).FirstOrDefault(i=>!test.OriginalSeal(i));
                if(!test.OriginalSeal(reveal)){test.Reveal.Add(reveal);mask[Exploration.Seals+reveal/8]=true;}
                string dest=test.Export();
                if(!dest.StartsWith(Path.Combine(dir,@"Ys8-ModProject\equipment\progress-copies") + Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
                    throw new Exception("wrong destination");
                string output=Path.Combine(dest,"存档副本");
                var next=new IslandSave(output);var info=File.ReadAllBytes(Path.Combine(output,"info.txt"));
                CheckBytes(before,next.Raw,mask);
                if(!File.ReadAllBytes(Path.Combine(output,"icon0.jpg")).SequenceEqual(test.Icon) ||
                   GetTime(info)!=edits[-1]/30 || info.Length!=test.Info.Length)throw new Exception("metadata mismatch");
                foreach(var f in ProgressField.All)if(f.Read(next.Raw)!=edits[f.Id])throw new Exception("numeric round trip");
                if(!test.OriginalSeal(reveal) && next.Regions!=test.Source.Regions+1)throw new Exception("reveal not isolated");
                if(!names.All(name=>File.ReadAllBytes(Path.Combine(original,name)).SequenceEqual(File.ReadAllBytes(Path.Combine(slot.PathName,name)))) ||
                   Directory.GetDirectories(SaveChoice.DirectoryOf(dir)).Length!=1)throw new Exception("original changed");
                count++;
            }
            Console.WriteLine("Roundtrip ms "+watch.ElapsedMilliseconds+", conditional spawns "+conditional);
            Check(count==files.Length,"read, edit and export each sandbox slot x "+count);
            Check(count*16>0,"numeric, time and counter checks x "+(count*16)+"; original, retry, icon and unrequested bytes preserved");
            var draft=new ProgressCopy(dir,original);
            var clock=ProgressField.ClockField;
            byte[] label;string[] diff;
            Check(Refuse(()=>draft.Build(out label,out diff)),"no empty export");
            var empty=(byte[])draft.Source.Raw.Clone();
            Array.Clear(empty,Exploration.Offset,Exploration.Bytes);IslandSave.Verify(empty,true);
            File.WriteAllBytes(Path.Combine(original,"savedata.dat"),empty);
            var probe=new ProgressCopy(dir,original);probe.Attach(map.Chart);
            Check(probe.Score.Total==0,"empty footprint probe");
            foreach(var region in map.Chart.Areas){
                var all=Enumerable.Range(0,region.Layers).SelectMany(k=>probe.Score.Missing(region,k)).ToArray();
                if(all.Length!=region.Count || all.Select(c=>c.Bit).Distinct().Count()!=region.Count ||
                    probe.Score.Missing(region,-1).Any() || probe.Score.Missing(region,region.Layers).Any())throw new IOException("invalid grid layers");
                var loc=new SurveyRegion(region.Page,region.PageId,1,1,new SurveyCell[0]);
                loc.Locate(new[]{"1","1","2","3","4","5","6"},100,100);
                if(loc.Located)throw new IOException("unverified bounds");
            }
            Check(true,"all map cells assigned to exactly one layer and incorrect ranges disabled");
            var allowed=new bool[409600];for(int i=0;i<Exploration.Bytes;i++)allowed[Exploration.Offset+i]=true;
            foreach(var region in map.Chart.Areas){
                probe.Reset();probe.Regions.Add(region.Page);
                var sample=probe.Simulate(out diff);
                var row=new SurveyScore(map.Chart,sample.Raw);
                if(Enumerable.Range(0,region.Layers).Any(k=>row.Missing(region,k).Any()))throw new Exception("stale overlay");
                if(row.Total!=region.Count || row.Hits[region.Page]!=region.Count ||
                    Exploration.Cells(sample.Raw)!=region.Count*16)throw new Exception("region spill "+region.Page);
                CheckBytes(empty,sample.Raw,allowed);
            }
            Check(true,"all 51 areas complete independently, no spill, unchanged icons, seals and permissions");
            probe.Reset();probe.Target=2198;
            var less=probe.Simulate(out diff);
            Check(new SurveyScore(map.Chart,less.Raw).Total==2198 && SurveyGrid.Percent(probe.Projected)=="40.000%","40 percent dry run");
            probe.Reset();probe.Regions.Add(jungle.Page);probe.Target=SurveyGrid.Total-1;
            Check(new SurveyScore(map.Chart,probe.Simulate(out diff).Raw).Total==5494,"one short, including the chosen region");
            probe.Reset();probe.Target=SurveyGrid.Total;
            var data=probe.Build(out label,out diff);
            CheckBytes(empty,data,allowed);
            Check(Exploration.Cells(data)==5495*16 && new SurveyScore(map.Chart,data).Total==5495 && label.SequenceEqual(draft.Info),
                "100 percent fills scored cells only and preserves every non-map byte");
            Check(Enumerable.Range(0,Exploration.Bytes).All(i=>i>=32+128 || data[Exploration.Offset+i]==0),
                "reserved prefix left intact");
            probe.Reset();probe.Target=5496;Check(Refuse(()=>probe.Simulate(out diff)),"invalid area count refused");
            probe.Reset();probe.Regions.Add("invalid");Check(Refuse(()=>probe.Build(out label,out diff)),"invalid region refused");
            File.WriteAllBytes(Path.Combine(original,"savedata.dat"),draft.Source.Raw);
            draft.Reset();draft.Reveal.Add(308);
            Check(Refuse(()=>draft.Build(out label,out diff)),"invalid reveal refused");
            draft.Reset();draft.Changes[559]=0;
            Check(Refuse(()=>draft.Build(out label,out diff)),"unlisted flags refused");
            draft.Reset();draft.Changes[-1]=int.MaxValue;
            Check(Refuse(()=>draft.Build(out label,out diff)),"out-of-range play time refused");
            draft.Reset();
            foreach(var input in new[]{"-1:00:00","1000:00:00","01:60:00","12:45:99","123","1e2","00:00:00x"})
                if(!Refuse(()=>draft.Stage(clock,input)))throw new Exception("bad time accepted");
            Check(clock.Parse("999:59:59",0)==clock.Max && clock.Parse("01：02：03",0)==111690,"time limits and full-width input");
            var distance=ProgressField.All.First(f=>f.Id==6976);
            Check(distance.Parse("299.99",0)==29999000 && Refuse(()=>distance.Parse("2.000001",0)) && Refuse(()=>distance.Parse("NaN",0)) &&
                Refuse(()=>distance.Parse("-0.1",0)),"distance precision, finite and positive");
            var first=Spot.Box(3279);var note=Spot.Box(3179);
            Check(!first.Available(k=>0) && first.Available(k=>k==746?1:0) && !first.Available(k=>k==746 || k==456?1:0) &&
                !note.Available(k=>k==928 || k==929?1:0),"story chest guards");
            var source=Path.Combine(original,"savedata.dat");
            byte[] stale=(byte[])draft.Source.Raw.Clone();
            stale[0x48]^=1;IslandSave.Verify(stale,true);File.WriteAllBytes(source,stale);
            draft.Stage(clock,"03:20:11");
            Check(Refuse(()=>draft.Export()),"reject source altered after preview");
            File.WriteAllBytes(source,draft.Source.Raw);
            draft.Info[Array.IndexOf(draft.Info,(byte)'P',Math.Max(0,Encoding.ASCII.GetString(draft.Info).IndexOf("Play Time",StringComparison.Ordinal)))]=(byte)'X';
            Check(Refuse(()=>draft.Build(out label,out diff)),"damaged clock label refused");
            Check(Refuse(()=>new ProgressCopy(dir,Path.Combine(dir,"data0001"))),"unrelated source refused");
            TestRecords(game,dir,original);
            Console.WriteLine("Total "+timer.ElapsedMilliseconds+"ms");
        }
    }
}
