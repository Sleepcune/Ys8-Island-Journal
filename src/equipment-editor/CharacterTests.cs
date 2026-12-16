using System;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using Microsoft.Win32.SafeHandles;
using System.IO;
using System.Windows.Controls;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Linq;
using System.Collections.Generic;

namespace Ys8Gear
{
    // Compile as a separate entry point. All write tests use our own local allocation.
    internal static class CharacterTests
    {
        static void Check(bool ok,string name)
        {
            if(!ok)throw new Exception(name);
            Console.WriteLine("PASS "+name);
        }
        static bool Refused(Action run)
        {
            try{run();return false;}catch(IOException){return true;}
        }
        static void Field(object target,string name,object v)
        {
            target.GetType().GetField(name,BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Instance).SetValue(target,v);
        }
        static void Fixture(string[] args)
        {
            IntPtr memory=Marshal.AllocHGlobal(0x800000);
            long addr=memory.ToInt64(), manager=addr+0x500000;
            using(var self=Process.GetCurrentProcess())
            using(var live=(LiveGear)FormatterServices.GetUninitializedObject(typeof(LiveGear)))
            {
                Field(live,"handle",new SafeProcessHandle(self.Handle,false));
                Field(live,"module",addr);
                Field(live,"engine",addr);
                Field(live,"leader",addr+0x1000);
                Field(live,"table",addr+0x10000);
                Field(live,"equipment",manager+0x1e6e4);
                Field(live,"<Worn>k__BackingField",new[]{16,244,-1,-1,-1});
                var weapons=new[]{16,32,30,38}.ToDictionary(id=>id,id=>new Gear{Id=id,Category="武器",
                    Data=new[]{"","","","","",id==16 || id==30?"EQ_WP_SWORD":"EQ_WP_RAPIER"}});
                Field(live,"disk",weapons);
                Marshal.Copy(new byte[0x800000],0,memory,0x800000);
                Marshal.WriteInt64(memory,0x4f90c8,addr);
                Marshal.WriteInt64(memory,0x4f90d0,manager);
                Marshal.WriteInt64(memory,0x501e00,addr);
                Marshal.WriteInt64(memory,0x2e0b88,addr+0x10000);
                Marshal.WriteInt64(memory,0x2e61f8,addr+0x1000);
                for(int i=0;i<2;i++){
                    long actor=addr+0x1000+0x4000*i,slots=manager+0x1e6e4+0x1dc*i;
                    Marshal.WriteInt64(memory,0x2ebc28+i*0x78,actor);
                    Marshal.WriteInt64(new IntPtr(actor),0x37b8,slots);
                    Marshal.WriteInt32(new IntPtr(actor),0x78,1);
                    Marshal.WriteInt32(new IntPtr(actor),0x3550,1+i);
                    Marshal.Copy(new short[]{(short)(16+16*i),244,-1,-1,-1},0,new IntPtr(slots+0x150),5);
                    Marshal.Copy(i==0?new float[]{75,4000,2,410,1.5f,385,100,500000}:new float[]{60,3600,1.75f,374,1,395,95,450000},
                        0,new IntPtr(manager+0x180778+32*i),8);
                    Marshal.WriteInt32(new IntPtr(actor),0x1080,20);
                    Marshal.Copy(new float[]{596.6114f,520.125f,70.45496f,73.71928f},0,new IntPtr(actor+0x1084),4);
                    Marshal.Copy(new float[]{43000.375f},0,new IntPtr(actor+0x10a8),1);
                    Marshal.Copy(new int[]{65537+i*62,2,301,65538+i*62,1,151},0,new IntPtr(slots),6);
                    for(int n=2;n<12;n++)Marshal.Copy(new[]{n+1+i*62,0,-1},0,new IntPtr(slots+n*12),3);
                }
                Check(live.Party().SequenceEqual(new[]{0,1}),"team excludes absent members");
                Action<int,int> flag=(i,v)=>Marshal.WriteInt32(memory,0x2c6a10+i*4,v);
                flag(456,1);flag(6972,2);flag(6974,2);flag(6971,1);
                Marshal.WriteInt32(new IntPtr(manager+0x20e58),3200);
                var state=live.TrialRead();
                Check(state.Stage==2 && state.Hp==520.125f && state.Sp==3200,"trial HP / SP snapshot");
                flag(6972,3);
                Check(Refused(()=>live.Relay(state,3,false)),"block story relay");
                flag(492,1);flag(6972,2);state=live.TrialRead();flag(6972,3);flag(493,1);
                Check(Refused(()=>live.Relay(state,3,false)),"block autosave relay");
                flag(493,0);
                Marshal.WriteInt32(new IntPtr(manager+0x20e58),1000);
                Marshal.Copy(new float[]{210},0,new IntPtr(addr+0x2088),1);
                Marshal.WriteInt16(new IntPtr(manager+0x20f34+1000),2);
                live.Relay(state,3,false);
                var resumed=live.TrialRead();
                Check(resumed.Sp==3200 && resumed.Hp==520.125f && Marshal.ReadInt16(new IntPtr(manager+0x20f34+1000))==0,"relay HP SP and medicine");
                live.Relay(state,3,true);
                Check(live.TrialRead().Sp==10000 && live.TrialRead().Hp>520,"rest recovers HP SP");
                live.Relay(state,3,false);
                flag(6974,1);
                Marshal.WriteInt32(memory,0x2088,0);
                Check(!live.TrialRead().Wiped,"living teammate prevents wipe");
                Marshal.WriteInt32(memory,0x6088,0);
                Check(live.TrialRead().Wiped,"two downed teammates");
                foreach(int offset in new[]{0x2088,0x6088})Marshal.Copy(new float[]{520.125f},0,new IntPtr(addr+offset),1);
                foreach(int id in new[]{456,492,6972,6974,6971})flag(id,0);
                Marshal.WriteInt32(new IntPtr(manager+0x20e58),0);
                var lead=live.Inspect(0);
                var start=live.Inspect(1);
                Check(start.Curve.Level(start.Exp)==20 && lead.Curve.Level(lead.Exp)==20,"separate XP curves");
                Check(start.Curve.Floor(20)!=lead.Curve.Floor(20),"per-member thresholds");
                Check(Math.Abs(start.Curve.Stat(20,0)-start.Values[0])<0.001,"real growth formula");
                Check(Enumerable.Range(1,99).All(l=>start.Curve.Level(start.Curve.Floor(l))==l),"all 99 thresholds");
                Check(Enumerable.Range(2,98).All(l=>start.Curve.Level(start.Curve.Floor(l)-1)==l-1),"below threshold");
                Check(Refused(()=>start.Copy().SetProgress(float.NaN)) && Refused(()=>start.Copy().SetProgress(start.Curve.Max+1)),"invalid XP");
                Check(Refused(()=>start.Copy().SetSkill(2,123)),"unlearned skill blocked");
                Check(Refused(()=>start.Copy().SetSkill(1,671)),"skill out of range");
                Check(SkillTable.Rank(0,214)==1 && SkillTable.Rank(0,215)==2 && SkillTable.Rank(0,670)==3 &&
                    SkillTable.Rank(4,500)==3 && SkillTable.Rank(10,300)==3,"three skill tiers");
                var target=start.Copy();
                target.SetProgress(start.Curve.Floor(42)+150);
                target.SetSkill(0,670);
                target.SetSkill(1,215);
                target.Values[2]=222;
                var edited=live.CommitHero(start,target,false,null);
                Check(edited.Level==42 && edited.Exp==target.Exp && edited.Hp==start.Hp && edited.Values[2]==222,"edit reserve teammate");
                Check(edited.Rank[0]==3 && edited.Rank[1]==2 && edited.Skill[0]==670 && edited.Skill[2]==-1,"batch skill write");
                Check(lead.Matches(live.Inspect(0)),"leader unaffected");
                Check(Refused(()=>live.CommitHero(start,target,false,null)),"stale values");
                var restored=live.CommitHero(edited,start,false,start);
                Check(start.Matches(restored),"exact fractional undo");
                var learn=start.Copy();
                learn.Learn(2);
                var one=live.CommitHero(start,learn,false,null);
                Check(one.Rank[2]==1 && one.Skill[2]==1 && one.Skill[3]==-1,"learn one");
                IntPtr hot=new IntPtr(start.Slots+0xf0);
                Marshal.WriteInt16(hot,2);
                Check(Refused(()=>live.CommitHero(one,start,false,start)),"block unlearning assigned skill");
                Marshal.WriteInt16(hot,0);
                Check(start.Matches(live.CommitHero(one,start,false,start)),"revert learned flag, rank, progress");
                var learned=start.Copy();
                for(int n=2;n<12;n++){learned.Learn(n);learned.SetSkill(n,SkillTable.Max(n));}
                var bulk=live.CommitHero(start,learned,false,null);
                Check(bulk.Rank.Skip(2).All(n=>n==3) && bulk.Skill[0]==301 && bulk.Skill[1]==151,"learn all and max new");
                Check(start.Matches(live.CommitHero(bulk,start,false,start)),"revert batch");
                Check(Refused(()=>live.EquipWeapon(weapons[38],lead,null)),"reject mismatched weapon");
                IntPtr mark=new IntPtr(manager+0x22c92+30/4);
                Marshal.WriteByte(mark,0xa5);
                var sword=live.EquipWeapon(weapons[30],lead,null);
                Check(live.Inspect(0).Weapon==30 && live.Worn[0]==30 && Marshal.ReadByte(mark)==0xb5,"generate and equip leader, adjacent flags preserved");
                Check(Refused(()=>live.EquipWeapon(weapons[16],lead,null)),"stale weapon rejected");
                live.EquipWeapon(weapons[16],sword.Who,sword);
                Check(lead.Matches(live.Inspect(0)) && Marshal.ReadByte(mark)==0xa5,"restore original sword and flags");
                var rapier=live.EquipWeapon(weapons[38],start,null);
                Check(live.Inspect(1).Weapon==38 && lead.Matches(live.Inspect(0)),"equip reserve teammate");
                live.EquipWeapon(weapons[32],rapier.Who,rapier);
                Check(start.Matches(live.Inspect(1)),"undo reserve weapon");
                if(args.Length==3)Preview(live,args);
                var low=start.Copy();
                low.SetProgress(0);
                Check(Refused(()=>live.CommitHero(start,low,false,null)) && start.Matches(live.Inspect(1)),"reject unsafe HP reduction");
                var lowered=live.CommitHero(restored,low,true,null);
                Check(lowered.Hp==60 && lowered.Level==1,"confirmed HP clamp");
                var high=lowered.Copy();
                high.SetProgress(high.Curve.Max);
                var capped=live.CommitHero(lowered,high,false,null);
                Check(capped.Level==99 && capped.Values[0]==3600 && capped.Exp==high.Curve.Max,"max level");
                var invalid=capped.Copy();
                invalid.Level=98;
                Check(Refused(()=>live.CommitHero(capped,invalid,false,null)),"inconsistent XP and level");
                Marshal.WriteInt32(memory,0x2c717c,1);
                Check(Refused(()=>live.CommitHero(capped,low,false,null)),"scene blocked");
                Marshal.WriteInt32(memory,0x2c717c,0);
                Marshal.WriteInt64(memory,0x2ebc28+0x78,addr+0x1000);
                Check(Refused(()=>live.CommitHero(capped,low,false,null)),"actor changed");
                Check(lead.Matches(live.Inspect(0)),"leader intact after rejection");
            }
            Marshal.FreeHGlobal(memory);
        }
        [STAThread] public static void Main(string[] args){
            try{Fixture(args);}catch(Exception ex){
                while(ex!=null){Console.WriteLine(ex.Message+" "+ex.StackTrace);ex=ex.InnerException;}
                Environment.ExitCode=1;
            }
        }
        static object Get(object w,string key){
            return w.GetType().GetField(key,BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Instance).GetValue(w);
        }
        static void Call(object w,string name,params object[] args){
            w.GetType().GetMethod(name,BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Instance).Invoke(w,args);
        }
        static void Preview(LiveGear live,string[] args){
            var init=typeof(LiveGear).GetField("activeBonus",BindingFlags.NonPublic|BindingFlags.Instance);
            init.SetValue(live,Activator.CreateInstance(init.FieldType));
            Field(live,"factor",1);
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            var cat=new Catalog(args[0]);
            Field(live,"Items",cat.Items.ToList());
            Field(live,"disk",cat.Items.ToDictionary(g=>g.Id));
            Field(live,"catalog",cat);
            var win=new CharacterWindow(cat);
            var winHost=TestHost(win,924,642);
            Field(win,"live",live);
            winHost.Show();
            win.UpdateLayout();
            var choose=(ComboBox)Get(win,"choose");
            choose.SelectedIndex=2;
            var h=(Hero)Get(win,"shown");
            Check(h!=null && h.Index==1,"fixed selection");
            Button[] learn=(Button[])Get(win,"learn");
            learn[2].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Call(win,"Commit",false);
            Check(live.Inspect(1).Skill[2]==1,"UI learn and commit in fixture");
            Call(win,"Commit",true);
            Check(live.Inspect(1).Skill[2]==-1,"UI undo in fixture");
            ((Button)Get(win,"learnAll")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            ((Button)Get(win,"all")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Call(win,"Commit",false);
            Check(live.Inspect(1).Rank.All(n=>n==3),"UI learn all + max");
            Call(win,"Commit",true);
            choose.SelectedIndex=0;
            Render(winHost,args[1]);
            Field(win,"live",null);
            win.Finish();winHost.Close();
            var editor=new Editor(cat);
            var editorHost=TestHost(editor,974,789);
            Field(editor,"live",live);
            Field(editor,"gameRunning",true);
            editorHost.Show();
            Call(editor,"UpdateLoadout",false,0,null);
            var filter=(ComboBox)Get(editor,"filter");
            filter.SelectedIndex=7;
            var list=(ListBox)Get(editor,"list");
            Check(list.Items.Count==27,"filter by owner");
            ((TextBox)Get(editor,"str")).Text="177";
            ((Button)Get(editor,"copyBuild")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            list.SelectedItem=cat.Items.First(g=>g.Id==30);
            ((Button)Get(editor,"pasteBuild")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(((TextBox)Get(editor,"str")).Text=="177" && cat.Items.First(g=>g.Id==30).Data[28]!="177","copy build stays in draft");
            ((System.Collections.Generic.Dictionary<int,string>)Get(editor,"sessionDrafts")).Clear();
            Call(editor,"SelectItem",list.SelectedItem);
            Render(editorHost,args[2]);
            var type=((ComboBox[])Get(editor,"types"))[0];
            var amount=((ComboBox[])Get(editor,"values"))[0];
            type.SelectedValue="ZOKU_ABILITY_SPEEDUP";
            amount.SelectedValue=25;
            Check(amount.IsEnabled && (int)amount.SelectedValue==25 && Effects.Level("ZOKU_ABILITY_SPEEDUP",25)=="+25%","editable speed and percent");
            var baseGear=cat.Items.First(item=>item.Id==30);
            var eff=new[]{"ZOKU_ABILITY_DROPUP","0","0","0","0","0"};
            var bad=new[]{400,0,0,0,0,0};
            bool rejected=false;
            try{baseGear.Edit(10,10,eff,bad);}catch(InvalidDataException){rejected=true;}
            Check(rejected && baseGear.Edit(10,10,eff,bad,true)[17]=="400","legacy drop values readable but blocked on new edits");
            Check(!Effects.Labels.Keys.Any(k=>Effects.Levels[k].Any(v=>Effects.Level(k,v)=="固定")),"explicit effect values");
            Render(editorHost,Path.Combine(Path.GetDirectoryName(args[1]),"speed.png"));
            ((System.Collections.Generic.Dictionary<int,string>)Get(editor,"sessionDrafts")).Clear();
            Field(editor,"live",null);
            editor.Finish();editorHost.Close();
            WorkshopTests(live,cat,Path.GetDirectoryName(args[1]));
            app.Shutdown();
        }
        static void WorkshopTests(LiveGear live,Catalog cat,string dest){
            string root=Path.Combine(dest,"qa-"+Guid.NewGuid().ToString("N"));
            string dir=Path.Combine(root,@"savedata\steamsave\data0001");
            Directory.CreateDirectory(dir);
            int eligible=0;
            foreach(var group in Spot.Boxes.GroupBy(t=>t.Map)){
                var sceneMesh=Terrain.Load(cat.Root,group.Key);
                foreach(var box in group){
                    var pos=Landing.Near(box,sceneMesh);
                    if(pos.Id==box.Id && pos.Map==box.Map && pos.Distance(box)>=1.07 && pos.Distance(box)<3.11 &&
                        Math.Abs(pos.Z-box.Z)<=1.45 && Terrain.Levels(sceneMesh,pos.X,pos.Y).Any(z=>Math.Abs(z-pos.Z)<.001))eligible++;
                }
            }
            Check(eligible==320,"all chest landings grounded 320/320");
            Directory.CreateDirectory(Path.Combine(root,"inc"));Directory.CreateDirectory(Path.Combine(root,@"text\ja"));
            foreach(string file in new[]{@"text\ja\timeatk.csv",@"inc\scr_inc.h"})File.Copy(Path.Combine(cat.Root,file),Path.Combine(root,file));
            var files=Directory.GetDirectories(Path.Combine(cat.Root,@"savedata\steamsave"),"data????").Where(x=>File.Exists(Path.Combine(x,"savedata.dat"))).OrderByDescending(x=>File.GetLastWriteTime(Path.Combine(x,"savedata.dat"))).ToArray();
            foreach(string folder in files){
                var data=new IslandSave(folder);
                var full=data.Build(true,true,true,true,true,new System.Collections.Generic.Dictionary<int,int>{{1205,2}});
                IslandSave.Verify(full,false);
                if(!full.Skip(409600).Take(409592).SequenceEqual(data.Raw.Skip(409600).Take(409592)))throw new Exception("retry altered");
            }
            Check(files.Length>0,"old save checksum, map, fish, boxes, supplies and unchanged retry snapshot x "+files.Length);
            foreach(string name in new[]{"savedata.dat","icon0.jpg","info.txt"})File.Copy(Path.Combine(files[0],name),Path.Combine(dir,name));
            Directory.CreateDirectory(Path.Combine(root,@"text\ja"));
            Directory.CreateDirectory(Path.Combine(root,@"map\mp1304"));
            File.Copy(Path.Combine(cat.Root,@"map\mp1304\mp1304.it3"),Path.Combine(root,@"map\mp1304\mp1304.it3"));
            int matches=0;
            foreach(var folder in files){
                var bytes=File.ReadAllBytes(Path.Combine(folder,"savedata.dat"));
                var mapId=System.Text.Encoding.ASCII.GetString(bytes,8,16).Split('/')[0];
                try{
                    var mesh=Terrain.Load(cat.Root,mapId);
                    double z=BitConverter.ToSingle(bytes,0x26cc);
                    if(Terrain.Levels(mesh,BitConverter.ToSingle(bytes,0x26c4),BitConverter.ToSingle(bytes,0x26c8)).Any(v=>Math.Abs(v-z)<.4))matches++;
                }catch(IOException){}
            }
            Console.WriteLine("terrain within .4: "+matches+"/"+files.Length);
            File.Copy(Path.Combine(cat.Root,@"text\ja\mapwarp.csv"),Path.Combine(root,@"text\ja\mapwarp.csv"));
            var real=cat.Root;
            foreach(string csv in new[]{"fish","quest","drchara","item","monslib"})File.Copy(Path.Combine(real,@"text\ja",csv+".csv"),Path.Combine(root,@"text\ja",csv+".csv"));
            var latest=new IslandSave(files.Where(x=>!x.EndsWith("0255")).OrderByDescending(x=>File.GetLastWriteTime(Path.Combine(x,"savedata.dat"))).First());
            var steam=new AchievementCache(real);
            Console.WriteLine("Steam "+steam.Count+" "+steam.Status);
            var oldKeys=BindingKeys.Parse("17 117 118 113 0 0 0 0");
            Check(oldKeys.Length==25 && oldKeys[8]==0 && oldKeys[3]==113 && oldKeys[15]==32,"legacy eight keys retain priority");
            Check(BindingKeys.Parse("17 117 118 0 0 0 0 0 115 114 116 119 120 121 122 32 0 0")[18]==0,"older panel on F4 has priority over one hit");
            Check(BindingKeys.Parse("17 117 118 0 0 0 0 0 115 115 116 119 120 121 122 32 0 0")[8]==113,"duplicate bindings rejected");
            Check(BindingKeys.Parse("17 117 118 0 0 0 0 0 113 114 116 119 120 121 122 32 0 0 115")[18]==115,"one hit key parsed");
            var targetIds=new[]{2,4,7,8,10,12,15,16,18,19,25,26,27,28,38,39,41,42,53};
            foreach(int id in targetIds)Console.WriteLine("ledger "+id+" "+Voyage.Hint(latest,id));
            foreach(var file in files){
                var checkSlot=new IslandSave(file);
                var bytes=(byte[])checkSlot.Raw.Clone();
                if(!Enumerable.Range(1,54).All(i=>Voyage.Hint(checkSlot,i)!=Voyage.CacheOnly) || !bytes.SequenceEqual(checkSlot.Raw))
                    throw new Exception("Save ledger "+file);
            }
            Check(true,"54 read-only hints per save, slots "+files.Length);
            var sample=new IslandSave(1,2,3);
            Func<int,string> progress=id=>Voyage.Hint(sample,id);
            Check(progress(2).Contains(" 0 / 461") && progress(8).Contains(" 0 / 66"),"empty collectible flags");
            for(int i=0;i<210;i++)sample.Raw[0xc0b4+i]=0x55;
            Check(progress(2).Contains("461 / 461") && progress(8).Contains("66 / 66") && progress(15).Contains("41 把") && progress(16).Contains("41 / 41"),"collected bit and smith paths");
            for(int i=0;i<256;i++)sample.Raw[0xbfb4+i]=1;
            Check(progress(7).Contains("220 / 220"),"bestiary excludes optional entries");
            for(int i=0;i<24;i++)sample.Raw[0xc1b0+36*i]=14;
            Check(progress(10).Contains("24 / 24"),"location markers");
            for(int i=0;i<27;i++){
                sample.Raw[0x41c0c+16*i]=(byte)(i+1);
                sample.Raw[0x41c0d+16*i]=(byte)(i==17?0x15:0x14);
            }
            Check(progress(25).Contains("0 场") && progress(26).Contains("17 / 17") && progress(27).Contains("9 / 9"),"raid 18 excluded, rank nibble");
            sample.Raw[0x41c0d]=0x15;sample.Raw[0x41c0d+16*26]=0x11;
            Check(progress(25).Contains("1 场") && progress(27).Contains("8 / 9"),"S rank, failed suppression");
            for(int i=0;i<6;i++)for(int j=0;j<12;j++){
                int off=0x684+i*0x19c+j*12;
                BitConverter.GetBytes((short)(i*62+j+1)).CopyTo(sample.Raw,off);
                sample.Raw[off+4]=3;
            }
            Check(progress(28).Contains("72 / 72"),"skill stride for all six members");
            foreach(int f in new[]{1926,1956,681,685,7402,7403,7404,7405,7406,7407})sample.Raw[IslandSave.Flag(f)]=1;
            Check(new[]{38,39,41,42}.All(i=>progress(i).StartsWith("已")) && progress(53).Contains("6 / 6"),"story and optional boss flags");
            BitConverter.GetBytes(2000).CopyTo(sample.Raw,IslandSave.Flag(538));
            BitConverter.GetBytes(100).CopyTo(sample.Raw,IslandSave.Flag(526));
            Check(progress(18).Contains("2000 / 2000") && progress(19).Contains("100 / 100"),"kill thresholds");
            sample.Raw[IslandSave.Flag(6855)]=0x60;
            Check(progress(4).Contains(" 2 / 140"),"notebook parent and first note");
            Check(progress(12).Contains(" 0 / 36"),"defense floor");
            ulong fullDefense=0xa0UL|(0x144UL<<12)|(0x143UL<<24)|(0x141UL<<36)|(0x121UL<<48);
            BitConverter.GetBytes(fullDefense).CopyTo(sample.Raw,IslandSave.Flag(6923));
            Check(progress(12).Contains("36 / 36"),"five defense groups span two words");
            var hints=Enumerable.Range(1,54).Select(n=>Voyage.Hint(latest,n)).ToList();
            Console.WriteLine("save hints "+hints.Count(x=>x!=Voyage.CacheOnly)+" "+hints[12]);
            Check(hints.Count(x=>x!=Voyage.CacheOnly)==54 && hints[35].Contains("/ 10"),"story and activity hints distinguished from cache");
            Check(hints[8].Contains("/ 300") && hints[28].Contains("540,000"),"distance and play counter goals");
            Check(steam.Results.Count==0 || !steam.Changed(real),"unchanged Steam cache uses metadata only");
            Check(Voyage.Titles.Length==54 && (steam.Results.Count==54 || steam.Results.Count==0),"Steam schema and offline fallback");
            Check(new AchievementCache(root).Results.Count==0,"absent cache not treated as locked");
            Check(Voyage.People(root,latest,false).Count==28 && Voyage.People(root,latest,true).Count==10,"friend and rescue mapping");
            Check(Voyage.Quests(root,latest,false).Count==38 && Voyage.Quests(root,latest,true).Count==25,"quest bindings");
            Check(Voyage.Collection(root,latest,5).Count(x=>x.Done)==latest.FishCount && Voyage.Collection(root,latest,5).Count==28,"fish journal gap");
            Check(Voyage.Collection(root,latest,6).Count==13 && Voyage.Collection(root,latest,7).Count==329,"recipes and mapped chests");
            foreach(var p in files){
                var cur=new IslandSave(p);
                Check(Voyage.Level(cur)>=0 && Voyage.Collection(root,cur,7).Count(x=>x.Done && x.Id<3700)==cur.ChestCount,"progress read "+Path.GetFileName(p));
            }
            Check(BindingKeys.Parse("17 117 118 0 0 0 0 0 113 114 116 119 120 121 122 32 0 0 115 65 66 67 68 69 70")[24]==70,"25 controls parse");
            Check(Setup.Defaults().All(p=>Setup.Parse(p.Line()).Line()==p.Line()) && Refused(()=>Setup.Parse("bad")),"presets validate and round trip");
            Check(Voyage.Gaps(root,latest,0).Count==SkillTable.Names.Take(6).Sum(x=>x.Length),"skill checklist per hero");
            Check(Voyage.Gaps(root,latest,4).Count==220 && Voyage.Gaps(root,latest,4).All(x=>!String.IsNullOrWhiteSpace(x.Name)),"bestiary gap mapping");
            foreach(int kind in new[]{1,2,3})Check(Voyage.Gaps(root,latest,kind).Count>0,"item gaps "+kind);
            string backup45=Archive45.Copy(root,dir,false);
            Check(Archive45.Check(backup45).Raw.SequenceEqual(new IslandSave(dir).Raw) && Archive45.Copy(root,dir,true)==null,"vault verifies all parts and deduplicates");
            Field(cat,"Root",root);
            var source=new IslandSave(dir);
            var copy=source.Build(true,true,true,true,true,new System.Collections.Generic.Dictionary<int,int>{{1224,2}});
            var annotations=Enumerable.Range(0,1600).Select(i=>0xc1b0+36*i).ToArray();
            Check(annotations.Where(a=>Enumerable.Range(a,36).Any(j=>source.Raw[j]!=0))
                .All(a=>Enumerable.Range(a,36).All(j=>source.Raw[j]==copy[j])),"preserve existing annotations");
            var icons=annotations.Where(a=>BitConverter.ToInt16(copy,a)==27).ToArray();
            Check(IslandData.ChestMarks.Length==271 && IslandData.ChestMarks.All(m=>icons.Any(a=>
                BitConverter.ToInt32(copy,a+12)==m[3] && Math.Abs(BitConverter.ToInt32(copy,a+4)-m[1])<=1 &&
                Math.Abs(BitConverter.ToInt32(copy,a+8)-m[2])<=1)),"all main chest icons");
            if(Process.GetProcessesByName("ys8").Length==0){
                string slot=source.Publish(copy);
                var output=new IslandSave(Path.Combine(Directory.GetParent(dir).FullName,slot));
                Check(slot=="data0002" && output.FishCount==28 && output.Regions==308 && output.ChestCount==271 && output.Get(1224)==2,"new independent slot and completion");
                Check(source.Raw.SequenceEqual(File.ReadAllBytes(Path.Combine(dir,"savedata.dat"))),"source unchanged");
                Check(Refused(()=>output.Build(true,true,true,true,true,new System.Collections.Generic.Dictionary<int,int>())),"no duplicate rewards");
            }
            if(Process.GetProcessesByName("ys8").Length==0){
                var plan=new Dictionary<int,int>{{6917,200},{6894,3},{6977,99},{6982,1080000}};
                Voyage.Mode(source,3,false,plan);
                string file=Voyage.Save(root,source,plan,null);
                var testdir=Path.Combine(Directory.GetParent(dir).FullName,file);
                var edited=new IslandSave(testdir);
                Check(edited.Get(404)==2 && edited.Get(488)==0 && edited.Get(559)==source.Get(559) && edited.Get(6917)==200 && edited.Get(6894)==3 && edited.Get(6977)==99 && edited.Get(6982)==1080000,"independent edited slot");
                Check(System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(testdir,"info.txt"))).Contains(edited.Get(559)==0?"[NIGHTMARE]":"<NIGHTMARE>"),"updated slot label");
                var labelFile=Path.Combine(testdir,"info.txt");
                var tagData=(byte[])edited.Raw.Clone();
                tagData[IslandSave.Flag(559)]=1;Voyage.Label(labelFile,tagData);
                Check(System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(labelFile)).Contains("<NIGHTMARE>"),"changed nightmare label");
                tagData[IslandSave.Flag(559)]=0;Voyage.Label(labelFile,tagData);
                Check(System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(labelFile)).Contains("[NIGHTMARE]"),"restored nightmare label");
                Check(source.Raw.SequenceEqual(File.ReadAllBytes(Path.Combine(dir,"savedata.dat"))) && source.Raw.SequenceEqual(File.ReadAllBytes(Directory.GetFiles(Path.Combine(root,@"Ys8-ModProject\equipment\journey"),"savedata.dat",SearchOption.AllDirectories).Single())),"journey source and backup unchanged");
                Check(Refused(()=>Voyage.Build(source,new Dictionary<int,int>{{1202,1}})) && Refused(()=>Voyage.Build(source,new Dictionary<int,int>{{6894,4}})),"reject ending and invalid bonds");
                Check(Refused(()=>Voyage.Build(source,new Dictionary<int,int>{{488,1}})),"incomplete difficulty blocked");
            }
            copy[5]^=2;
            Check(Refused(()=>IslandSave.Verify(copy,false)),"checksum rejected");
            Check(Workshop.PulseKey(100,0,0,16)==16 && Workshop.PulseKey(160,100,16,16)==16,"start and hold dodge pulse");
            Check(Workshop.PulseKey(166,100,16,16)==0 && Workshop.PulseKey(439,100,0,16)==0 && Workshop.PulseKey(440,100,0,16)==16,"release and repeat dodge timing");
            if(Process.GetProcessesByName("ys8").Length==0){
                string restored=Archive45.Restore(root,backup45);
                Check(new IslandSave(Path.Combine(Archive45.Slots(root),restored)).Raw.SequenceEqual(source.Raw) && restored!="data0001","restore to free slot");
                var corrupt=Archive45.Copy(root,dir,false);
                File.AppendAllText(Path.Combine(corrupt,"info.txt"),"broken");
                Check(Refused(()=>Archive45.Restore(root,corrupt)),"tampered sidecar blocks restore");
            }
            var seen=live.StockCounts();
            Check(seen.Count==444 && cat.Items.Where(g=>!g.Weapon).All(g=>seen.ContainsKey(g.Id)),"stock catalog covers all nonweapon gear");
            live.Give(new[]{Stock.ById[151],Stock.ById[152],Stock.ById[153],Stock.ById[222],Stock.ById[259]},1,seen);
            var current=live.StockCounts();
            Check(current[151]==1 && current[153]==1 && current[222]==1 && current[259]==1,"give unowned items");
            Check(Refused(()=>live.Give(new[]{Stock.ById[151]},1,seen)),"reject stale counts");
            live.UndoWorkshop();
            Check(live.StockCounts().Values.Sum()==0,"undo creation");
            Check(Stock.ById[580].Special && Stock.ById[580].Matches("驱虫剂") && Stock.ById[535].Matches("库鲁丰果") && Stock.ById[530].Matches("Cruberry"),"legacy stock aliases and guarded incense");
            var berry=Stock.ById[530];
            live.SetStockCount(berry,57,seen);
            HashSet<int> locks;
            var snapStock=live.StockView(out locks);
            Check(snapStock[530]==57 && !locks.Contains(530),"set absolute creates and flags");
            Check(Refused(()=>live.SetStockCount(berry,30,seen)) && Refused(()=>live.SetStockCount(berry,0,snapStock)) && Refused(()=>live.SetStockCount(berry,100,snapStock)),"absolute rejects stale, zero, over limit");
            live.SetStockCount(berry,12,snapStock);
            Check(live.StockCounts()[530]==12,"absolute reduction");
            live.UndoWorkshop();
            Check(live.StockCounts()[530]==57,"undo absolute");
            var all=IslandData.Goods.Where(i=>!i.Special).ToArray();
            live.Give(all,999,live.StockCounts());
            var filled=live.StockCounts();
            Check(all.All(x=>filled[x.Id]==x.Limit) && IslandData.Goods.Where(i=>i.Special).All(x=>filled[x.Id]==0),"fill all ordinary goods excluding special items");
            live.UndoWorkshop();
            Check(live.StockCounts().Values.Sum()==57,"batch undo");
            seen=live.StockCounts();
            live.Give(new[]{Stock.ById[151],Stock.ById[152],Stock.ById[222],Stock.ById[259]},1,seen);
            var worn=(int[])live.Worn.Clone();
            var target=new[]{30,222,259,151,152};
            Check(Refused(()=>live.Wear(1,target)),"wrong party member rejected");
            Check(Refused(()=>live.Wear(0,new[]{30,222,259,151,199})),"missing gear rejected");
            live.Wear(0,target);
            Check(live.Worn.SequenceEqual(target) && live.StockCounts()[244]==1 && live.StockCounts()[151]==0,"equip full set with stock movement");
            live.UndoWorkshop();
            Check(live.Worn.SequenceEqual(worn) && live.StockCounts()[244]==0 && live.StockCounts()[151]==1,"restore worn and backpack");
            long table=(long)Get(live,"table"),location=table+0x30000;
            var first=live.Items.First(g=>g.Id==worn[0]);
            var raw=(byte[])typeof(LiveGear).GetMethod("Encode",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,new object[]{first,first.Data});
            Marshal.WriteInt64(new IntPtr(table+first.Id*0x58+0x50),location);
            Marshal.Copy(raw,0,new IntPtr(location),raw.Length);
            var backup=live.Boost(100,25,100,true);
            Check(first.Data.Contains("ZOKU_ABILITY_DROPUP") && first.Data.Contains("ZOKU_ABILITY_AVOID"),"weapon effect slots");
            live.ClearBoost(backup);
            var check=new byte[raw.Length];
            Marshal.Copy(new IntPtr(location),check,0,check.Length);
            Check(raw.SequenceEqual(check),"boost rollback");
            AdventureTests(live,source,raw,location,files[0]);
            var w=new Workshop(cat){ShowActivated=false,ShowInTaskbar=false,WindowStartupLocation=WindowStartupLocation.Manual,Left=-8000,Top=-8000};
            Field(w,"live",live);
            w.Show();
            Check(((Grid[])Get(w,"slots"))[5].Children.Count==0,"map is lazy");
            string compat;
            Check(Workshop.LocalCheck(real,out compat).Contains("程序匹配") && !compat.Contains(real) && !compat.Contains(Environment.UserName),"public compatibility check does not expose username or path");
            Check(Workshop.LocalCheck(root,out compat).Contains("程序不符"),"missing executable reported");
            var toolOwner=(long)Get(live,"module")+0x500000;
            var demoSlots=new IntPtr(toolOwner+0x535d8);
            Marshal.WriteInt32(new IntPtr((long)Get(live,"engine")+0x2c6a10+449*4),1);
            Marshal.WriteInt32(demoSlots,739);
            foreach(int tool in new[]{737,739})Marshal.WriteInt16(new IntPtr(toolOwner+0x20f34+tool*2),1);
            Check(live.ToolInfo()[3]==1 && live.ToolInfo()[5]==2 && live.ToolInfo()[0]==1,"one slot and distinct owned and equipped status");
            Call(w,"SelectPage",14);w.UpdateLayout();
            Call(w,"SetTools",1);Call(w,"TickTools");
            Check(live.ToolMode==1,"adventure tab waits for stable game");
            Call(w,"SaveTools",2,true);
            var session=new Workshop(cat);
            Check((int)Get(session,"desiredTools")==2 && (bool)Get(session,"rememberTools"),"adventure opt in across restart");
            Call(w,"SaveTools",1,false);
            var fresh=new Workshop(cat);
            Check((int)Get(fresh,"desiredTools")==0 && !(bool)Get(fresh,"rememberTools"),"adventure opt out across restart");
            Check(Setup.Parse("legacy\t0\t0\t0\t0\t0\t0").Tools==0 && Refused(()=>Setup.Parse("bad\t0\t0\t0\t0\t0\t0\t4")),"legacy plan and out of range mode");
            Call(w,"SetTools",2);w.UpdateLayout();Render(w,Path.Combine(dest,"adventure-preview.png"));
            Check(live.ToolMode==2,"adventure tab all");
            Call(w,"EndTools");Check(live.ToolMode==0,"adventure normal close rollback");
            Call(w,"SetTools",0);
            session.Close();fresh.Close();
            Marshal.WriteInt32(new IntPtr((long)Get(live,"engine")+0x2c6a10+449*4),0);
            Marshal.WriteInt32(demoSlots,0);
            foreach(int tool in new[]{737,739})Marshal.WriteInt16(new IntPtr(toolOwner+0x20f34+tool*2),0);
            Call(w,"SelectPage",12);w.UpdateLayout();
            ((ComboBox)Get(w,"planTools")).SelectedIndex=2;
            Call(w,"StorePlan");
            Check(File.Exists(Path.Combine(root,@"Ys8-ModProject\equipment\plans46.txt")),"plans persist");
            Call(w,"SelectPage",13);w.UpdateLayout();
            Check(((ListBox)Get(w,"copies")).Items.Count>=1,"history visible");
            Call(w,"SelectPage",10);w.UpdateLayout();
            Call(w,"ApplyTint",2,false);Check(((Grid)Get(w,"homeGrid")).Children.Count==4,"home layout cards");
            Call(w,"EditHome");w.UpdateLayout();Check(((Border)Get(w,"layoutSheet")).Visibility==Visibility.Visible,"home layout editor");Render(w,Path.Combine(dest,"layout.png"));
            Call(w,"SelectPage",11);w.UpdateLayout();Check((bool)Get(w,"padEnabled"),"controller settings");Render(w,Path.Combine(dest,"pad-settings.png"));
            Call(w,"SelectPage",10);w.UpdateLayout();
            Call(w,"SelectPage",10);
            Call(w,"ApplyTint",2,false);
            Render(w,Path.Combine(dest,"evening.png"));
            Call(w,"ApplyTint",0,false);
            Call(w,"ToggleFinder");
            ((TextBox)Get(w,"lookup")).Text="库鲁丰果";
            Call(w,"RunHit");
            Check((int)Get(w,"tabIndex")==0 && ((Stock[])Get(w,"filtered")).Any(s=>s.Id==535),"finder navigates to stock alias");
            ((TextBox)Get(w,"search")).Clear();
            Call(w,"Pin",3);
            Check(File.Exists(Path.Combine(root,@"Ys8-ModProject\equipment\dashboard45.txt")),"favorites persist");
            Call(w,"SelectPage",8);w.UpdateLayout();
            var embedded=(Workshop.Journey)Get(w,"journey");
            Check(Window.GetWindow(embedded)==w && embedded.IsVisible,"journey embedded in workshop");
            var mark=(CheckBox)Get(embedded,"reset");
            var simulated=new IslandSave(1,2,3);
            simulated.Raw[IslandSave.Flag(404)]=2;
            embedded.data=simulated;
            embedded.Go(0);
            Check(mark.Parent==null && !embedded.Pending,"clean flag has no reset action");
            simulated.Raw[IslandSave.Flag(559)]=1;embedded.Go(0);
            Check(mark.Parent!=null && mark.IsEnabled,"changed flag reveals reset");
            ((TextBox)Get(embedded,"fame")).Text="0";
            ((ComboBox)Get(embedded,"level")).SelectedIndex=3;
            mark.IsChecked=true;Call(embedded,"Sync");
            var staged=(Dictionary<int,int>)Get(embedded,"plan");
            Check(staged.Count==1 && staged[559]==0,"clear only the changed-difficulty flag");
            mark.IsChecked=false;Call(embedded,"Sync");
            Check(!embedded.Pending,"unchecking cancels the reset");
            Call(embedded,"Load","");
            Call(w,"SelectPage",6);w.UpdateLayout();
            var heroView=(CharacterWindow)Get(w,"heroPage");
            Check(Window.GetWindow(heroView)==w && !embedded.IsVisible && heroView.IsVisible,"party tab reuses same window");
            Call(w,"SelectPage",7);w.UpdateLayout();
            Check(((Editor)Get(w,"gearPage")).IsVisible && !((System.Windows.Threading.DispatcherTimer)Get(heroView,"timer")).IsEnabled,"hidden party timer paused");
            Call(w,"SelectPage",9);w.UpdateLayout();
            Check(((TrialWindow)Get(w,"trials")).IsVisible && !((System.Windows.Threading.DispatcherTimer)Get(Get(w,"gearPage"),"timer")).IsEnabled,"trial tab and hidden gear timer");
            Call(w,"SelectPage",0);w.UpdateLayout();
            Check(((ScrollViewer)w.Content).ScrollableHeight<2,"default workshop fits viewport");
            Check(((ListBox)Get(w,"goods")).ActualHeight<730,"inventory is constrained");
            var journey=new Workshop.Journey(w,real);
            var journeyHost=TestHost(journey,985,732);
            journeyHost.Show();
            if(((ComboBox)Get(journey,"slot")).Items.Count>files.Length)((ComboBox)Get(journey,"slot")).SelectedIndex=1;
            for(int j=0;j<10;j++){
                journey.Go(j);
                if(j==1 || j==8)Render(journeyHost,Path.Combine(dest,"page"+j+".png"));
            }
            journey.Go(10);journey.UpdateLayout();
            Check(((CheckBox)Get(journey,"left")).IsChecked==true && ((ComboBox)Get(journey,"gap")).IsVisible,"missing skills default to incomplete");
            journey.Go(1);journey.UpdateLayout();
            var scroller=(ScrollViewer)Get(journey,"scroll");
            Check((int)Get(journey,"drawn")<54,"initial journey rows bounded");
            for(int j=0;j<6;j++){scroller.ScrollToBottom();journey.UpdateLayout();}
            Check((int)Get(journey,"drawn")==54,"all achievements reachable by scrolling");
            var term=(TextBox)Get(journey,"query");
            term.Text="古代种";journey.UpdateLayout();
            Check((int)Get(journey,"drawn")==1,"query covers unloaded rows");
            term.Clear();journey.UpdateLayout();
            var slotList=(ComboBox)Get(journey,"slot");
            int was=slotList.SelectedIndex;var firstLedger=journey.data;
            slotList.SelectedIndex=was+1;journey.UpdateLayout();
            Check(journey.data!=null && journey.data.Folder!=firstLedger.Folder && (int)Get(journey,"drawn")<54,"slot switch resets filtered rows");
            slotList.SelectedIndex=was;
            journey.Go(0);Render(journeyHost,Path.Combine(dest,"progress.png"));
            Check(journey.data!=null && ((StackPanel)Get(journey,"body")).Children.Count>=4,"journey ten pages and overview");
            var hud=w.MakeQuick(journey.data,real,IntPtr.Zero);hud.ShowActivated=false;hud.Left=-8000;hud.Top=-8000;hud.Show();
            Render(hud,Path.Combine(dest,"quick.png"));hud.Close();
            Check(Get(w,"quick")==null,"quick panel lifecycle");
            journey.Finish();journeyHost.Close();
            var selectedList=(ListBox)Get(w,"goods");
            var onHand=(Dictionary<int,int>)Get(w,"amounts");
            var heldSet=(Stock[])typeof(Workshop).GetMethod("Candidates",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(w,new object[]{true});
            Check(heldSet.Length>0 && heldSet.All(s=>onHand[s.Id]>0 && onHand[s.Id]<s.Limit && !s.Special),"held batch excludes missing and special");
            object sourceList=selectedList.ItemsSource;
            Call(w,"ReadStock",true);
            Check(ReferenceEquals(sourceList,selectedList.ItemsSource),"stable bag poll keeps rows");
            var bagMode=(ComboBox)Get(w,"holding");
            var bagSearch=(TextBox)Get(w,"search");
            bagMode.SelectedIndex=1;
            Check(((Stock[])Get(w,"filtered")).All(s=>live.StockCounts()[s.Id]>0),"owned filter");
            bagMode.SelectedIndex=2;
            Check(((Stock[])Get(w,"filtered")).All(s=>((Dictionary<int,int>)Get(w,"amounts"))[s.Id]==0),"missing filter");
            bagMode.SelectedIndex=0;
            bagSearch.Text="驱虫剂";
            Check(((Stock[])Get(w,"filtered")).Single().Id==580,"search alternative item name");
            bagSearch.Text="530";
            ((TextBox)Get(w,"amount")).Text="32";
            Call(w,"WriteItem",0);
            Check(live.StockCounts()[530]==32,"bag view set number");
            Call(w,"Undo");
            Check(live.StockCounts()[530]==57,"bag view undo");
            bagSearch.Clear();
            ((ComboBox)Get(w,"groups")).SelectedItem="饰品";
            Check(((TextBox)Get(w,"amount")).Text=="1","changing stock clears prior quantity");
            Call(w,"Say","",false);
            Render(w,Path.Combine(dest,"goods.png"));
            bagMode.SelectedIndex=2;
            Check(((Button)Get(w,"setCount")).Content.ToString()=="生成" && !((Button)Get(w,"fillHeld")).IsEnabled,"unowned mode exposes generation and blocks owned batch");
            Render(w,Path.Combine(dest,"generate.png"));
            bagMode.SelectedIndex=0;
            Call(w,"SelectPage",1);
            ((TextBox)Get(w,"title")).Text="日常探索";
            Call(w,"SaveLook");
            live.Wear(0,target);
            Call(w,"Switch");
            Check(live.Worn.SequenceEqual(worn),"switch from saved UI preset");
            Render(w,Path.Combine(dest,"sets.png"));
            Call(w,"SelectPage",2);
            Render(w,Path.Combine(dest,"fight.png"));
            Check(LiveGear.VictoryEvent("mp7304:battleend_check") && LiveGear.VictoryEvent("mp1103:EV_Boss_Dead") && !LiveGear.VictoryEvent("system:gameover") && !LiveGear.VictoryEvent("mp1103:EV_RetryBoss"),"separate win from retry and defeat");
            var run=new TrialRun(root,4);
            Check(run.Ids.Length==40 && run.Ids[0]==2 && run.Ids[33]==36 && run.Ids[39]==42,"40 time attack entries");
            Check(Enumerable.Range(0,4).SelectMany(i=>new TrialRun(root,i).Ids).SequenceEqual(run.Ids),"four routes cover fifth");
            run.Begin();
            Check(!run.Observe(2,true) && !run.Observe(0,false) && !run.Observe(2,true) && run.Index==0,"menu or retry never counts");
            Check(run.Observe(3,true) && !run.Observe(3,true) && run.Index==1,"one split per transition");
            Check(!run.Observe(5,true) && !run.Observe(6,true) && run.Index==1,"skip rejected");
            run.Fail();run.Pass();Check(run.Failed && run.Index==1 && !run.Active,"failed run stops");
            run.Begin();Check(run.Index==0 && !run.Failed && run.Active,"restart clears splits");
            var trial=new TrialWindow(w,root,()=>null);
            var trialHost=TestHost(trial,975,735);
            trialHost.Show();
            trial.Run.Begin();
            for(int r=0;r<5;r++)trial.Run.Pass();
            trial.Refresh();Render(trialHost,Path.Combine(dest,"trial.png"));
            Call(trial,"ToggleMini");
            Check(((Window)Get(trial,"mini")).IsVisible,"compact timer opens");
            Call(trial,"ToggleMini");Check(Get(trial,"mini")==null,"compact timer closes");
            for(int r=5;r<40;r++)trial.Run.Pass();
            Call(trial,"Changed");
            Check(trial.Run.Complete && !trial.Run.Active && File.Exists(Path.Combine(root,@"Ys8-ModProject\equipment\trials-r37.tsv")),"finish and persist result");
            Call(trial,"Changed");
            var path=Path.Combine(root,@"Ys8-ModProject\equipment\trials-r37.tsv");
            Check(TrialRecord.Read(path).Count()==1,"no double record");
            Check(TrialRecord.GradeFor(true,100,100)=="S" && TrialRecord.GradeFor(true,122,100)=="B" && TrialRecord.GradeFor(false,1,100)=="—","grading thresholds");
            Check(Refused(()=>trial.UseCustom(new[]{0,0})) && Refused(()=>trial.UseCustom(new[]{0,42})),"invalid trial orders");
            trial.UseCustom(new[]{9,1,2,33,6});
            Check(trial.Run.Ids.SequenceEqual(new[]{9,1,2,33,6}.Select(i=>run.Ids[i])),"custom trial ordering");
            Call(trial,"Begin");for(int j=0;j<5;j++)trial.Run.Pass();Call(trial,"Changed");
            Check(TrialRecord.Read(path).Last().Route=="C"+string.Join("-",trial.Run.Ids),"custom records separated by sequence");
            var medals=new Window{Owner=trialHost,Width=565,Height=660,Content=trial.MedalPage(),Background=trial.Background,ShowActivated=false,ShowInTaskbar=false,Left=-8000,Top=-8000};
            medals.Show();Render(medals,Path.Combine(dest,"medals.png"));medals.Close();
            Call(trial,"Choose",5);
            var select=(ComboBox)Get(trial,"boss");
            for(int b=0;b<40;b++){select.SelectedIndex=b;if(trial.Run.Ids.Single()!=run.Ids[b])throw new Exception("practice id");}
            Check(true,"all 40 practice targets");
            select.SelectedIndex=16;Call(trial,"Begin");trial.Run.Pass();Call(trial,"Changed");
            Check(TrialRecord.Read(path).Last().Route=="P16","separate practice record");
            Render(trialHost,Path.Combine(dest,"practice.png"));
            ((CheckBox)Get(trial,"loop")).IsChecked=true;
            Call(trial,"Begin");Call(trial,"Lose","手动结束");
            Check(trial.Run.Active && trial.Run.Index==0 && TrialRecord.Read(path).Last().Route=="P16" && !TrialRecord.Read(path).Last().Won,"practice restart");
            ((CheckBox)Get(trial,"loop")).IsChecked=false;Call(trial,"Lose","手动结束");
            File.AppendAllText(path,"invalid"+Environment.NewLine);
            Check(TrialRecord.Read(path).Count()==5,"skip invalid record");
            Call(trial,"Choose",0);
            ((CheckBox)Get(trial,"auto")).IsChecked=true;
            ((CheckBox)Get(trial,"damage")).IsChecked=true;
            Call(trial,"Begin");
            Func<int,int,TrialFrame> testFrame=(n,h)=>new TrialFrame{Stage=n,World=1,Rush=true,Rank=1,Mode=2,Hp=h,Wiped=h==0,Items=new short[]{3}};
            trial.Observe(testFrame(2,100));trial.Observe(testFrame(3,100));
            Check(trial.Run.Index==1,"native rush split");
            trial.Observe(testFrame(3,90));
            Check(trial.Run.Failed && TrialRecord.Read(path).Last().Reason=="受到伤害","damage fails run");
            Check(testFrame(2,100).RuleBreak(new TrialFrame{Stage=2,World=1,Items=new short[]{4}},2)!=null,"drug loss");
            Check(new TrialFrame{Mode=0}.RuleBreak(null,4)!=null,"solo restriction");
            ((CheckBox)Get(trial,"damage")).IsChecked=false;
            Call(trial,"Begin");trial.Observe(testFrame(2,100));
            for(int i=0;i<5;i++)trial.Observe(testFrame(2,0));
            Check(trial.Run.Failed && trial.Run.Index==0,"solo knockout ends run");
            Call(trial,"Begin");trial.Observe(testFrame(2,100));trial.Observe(testFrame(4,100));trial.Observe(testFrame(3,100));
            Check(trial.Run.Index==0,"skip cannot become automatic win");
            trial.Observe(testFrame(2,100));var retry=testFrame(3,100);retry.Retry=1;trial.Observe(retry);
            Check(trial.Run.Failed,"rush retry stops the run");
            trial.Finish();trialHost.Close();
            var pages=System.Text.Encoding.UTF8.GetBytes("#000e风从海上来。\0下雨了吗？\\p\0等天晴了再走。\0");
            int second=Array.IndexOf(pages,(byte)112)+1;
            Check(PageReader.Page(pages,0,pages.Length)=="风从海上来。\n下雨了吗？","no future pages");
            Check(PageReader.Page(pages,second,pages.Length)=="等天晴了再走。","next page");
            var log=new TalkLog();DateTime now=DateTime.Now;
            log.Push("1","旅人","风从海上来。",now);log.Push("1","旅人","风从海上来。",now);
            Check(log.Rows.Count==1,"dialogue deduplication");
            log.Push("2","船员","等天晴了再走。",now.AddSeconds(5));
            var journal=new JournalWindow(w,log){ShowActivated=false,ShowInTaskbar=false,WindowStartupLocation=WindowStartupLocation.Manual,Left=-8000,Top=-8000};
            journal.Show();Render(journal,Path.Combine(dest,"journal.png"));journal.Close();
            for(int i=0;i<140;i++)log.Push(i.ToString(),"旅人","测试",now.AddSeconds(i));
            Check(log.Rows.Count==120,"dialogue history bound");
            Check(((ScrollViewer)w.Content).ScrollableWidth<1,"default combat panel fits");
            Call(w,"SelectPage",2);Render(w,Path.Combine(dest,"support39.png"));
            Call(w,"SelectPage",3);
            Render(w,Path.Combine(dest,"island.png"));
            ((ComboBox)Get(w,"mode")).SelectedIndex=1;
            ((ComboBox)Get(w,"sources")).SelectedIndex=Array.IndexOf((string[])Get(w,"folders"),dir);
            Render(w,Path.Combine(dest,"save.png"));
            Check(((ScrollViewer)w.Content).ScrollableWidth<1,"default save panel fits");
            Check(Refused(()=>source.Build(false,false,false,false,false,new System.Collections.Generic.Dictionary<int,int>{{1224,3}})),"reject invalid facility level");
            Check(Refused(()=>source.Build(false,false,false,false,false,new System.Collections.Generic.Dictionary<int,int>{{1225,1}})),"reject unrelated flag");
            Call(w,"SelectPage",4);
            var points=(System.Collections.Generic.List<Spot>)Get(w,"places");
            Check(points.Count(p=>p.Type=="宝箱")==320 && points.Count(p=>p.Type=="传送点")>=60,"guide catalog");
            ((TextBox)Get(w,"keyword")).Text="七色瀑布";
            Check(((ListBox)Get(w,"targets")).Items.Count>0 && ((TextBlock)Get(w,"via")).Text.Contains("珊瑚林"),"found landmark and nearby crystals");
            Render(w,Path.Combine(dest,"guide.png"));
            var atlas=w.Atlas(points.First(p=>p.Map=="mp1304" && p.Id==3046));
            atlas.ShowActivated=false;atlas.ShowInTaskbar=false;atlas.Show();
            var frame=(DockPanel)((Border)atlas.Content).Child;
            var atlasMap=(MapPanel)frame.Children[2];
            atlasMap.Pick(-74.23,14.74);
            Check(atlasMap.Goal!=null && atlasMap.Goal.Map=="mp1304","preview floor selected");
            atlasMap.Pick(-9000,-9000);
            Check(atlasMap.Goal==null,"void clears preview selection");
            atlasMap.Pick(-74.23,14.74);
            Render(atlas,Path.Combine(dest,"atlas.png"));
            Check(atlas.IsLoaded,"area preview opens");atlas.Close();
            Call(w,"SelectPage",5);
            var panel=(MapPanel)Get(w,"terrain");
            Check(panel.Faces.Count>100 && panel.Player.Map=="mp1304","map terrain loaded");
            Call(w,"ChooseGround",-74.23,14.74);
            var layers=(ComboBox)Get(w,"layers");
            Check(layers.Items.Count>=2,"stacked map floors");
            ((TextBox)Get(w,"tagName")).Text="瀑布入口";
            Call(w,"CapturePlace");
            Check(File.Exists(Path.Combine(root,@"Ys8-ModProject\equipment\locations.txt")),"write local bookmark");
            panel.Boxes=Spot.Boxes.Where(p=>p.Map=="mp1304").ToArray();
            Call(w,"DisplayRadar");
            Check(((TextBlock)Get(w,"radar")).Text.Contains("附近宝箱"),"distance height and bearing");
            var near=Landing.Near(panel.Boxes.First(p=>p.Id==3046),panel.Faces);
            Check(near.Distance(panel.Boxes[1])<3.2 && Math.Abs(near.Z-panel.Boxes[1].Z)<1.5,"chest floor and clearance");
            Check(Refused(()=>Landing.Near(panel.Boxes[0],new System.Collections.Generic.List<FloorFace>())),"refuse missing ground");
            var oldGoal=panel.Goal;
            panel.Enlarge(1.6);panel.Enlarge(.625);
            Check(panel.Goal==oldGoal,"zoom retains destination");
            Render(w,Path.Combine(dest,"travel.png"));
            Call(w,"TravelTo",panel.Goal);
            Check(Math.Abs(live.PlayerSpot().X+74.23)<.01,"teleport selected point");
            Call(w,"ReturnMark");
            Check(Math.Abs(live.PlayerSpot().X+125)<.01,"return to bookmark");
            Check(Refused(()=>live.Jump(new Spot(0,"","mp1305","",1,2,3))),"reject other maps");
            long base45=(long)Get(live,"engine");
            foreach(var box in panel.Boxes)Marshal.WriteInt32(new IntPtr(base45+0x2c6a10+box.Id*4),0);
            ((CheckBox)Get(w,"chainMode")).IsChecked=true;
            Call(w,"HuntNext",true);
            int first45=(int)Get(w,"waitingBox");
            Check(first45>0 && live.PlayerSpot().Distance(panel.Boxes.First(x=>x.Id==first45))<4,"continuous hunt lands near box");
            Field(w,"jumpAgain",DateTime.MinValue);
            bool blocked45=false;
            try{Call(w,"HuntNext",true);}catch(Exception){blocked45=true;}
            Check(blocked45 && (int)Get(w,"waitingBox")==first45,"requires manual opening");
            Marshal.WriteInt32(new IntPtr(base45+0x2c6a10+first45*4),0x200000);
            Call(w,"HuntNext",true);
            Check((int)Get(w,"waitingBox")!=first45,"continue to next unopened box");
            Field(w,"live",null);
            w.Close();
        }
        static void AdventureTests(LiveGear live,IslandSave source,byte[] initial,long location,string realFolder){
            long addr=(long)Get(live,"module");
            long m=addr+0x500000;
            var engine=new IntPtr(addr);
            Field(live,"factor",1);
            var field=typeof(LiveGear).GetField("activeBonus",BindingFlags.Instance|BindingFlags.NonPublic);
            field.SetValue(live,Activator.CreateInstance(field.FieldType));
            var root=Directory.GetParent(realFolder).Parent.Parent.FullName;
            byte[] game=File.ReadAllBytes(Path.Combine(root,"ys8.exe"));
            foreach(int o in LiveGear.ToolRule.Concat(LiveGear.ToolSlot))
                Marshal.Copy(game,o-0xc00,new IntPtr(addr+o),16);
            var toolMemory=new IntPtr(m+0x535d8);
            var originalSlots=new byte[24];Marshal.Copy(toolMemory,originalSlots,0,24);
            var bagStart=live.StockCounts();
            Check(live.ToolScene(),"adventure eligible regular scene");
            live.ToggleTools(1);
            Check(LiveGear.ToolSlot.All(o=>Marshal.ReadByte(engine,o+2)==0xeb) && live.ToolMode==1,"owned tools retain inventory lookup");
            live.ToggleTools(2);
            Check(LiveGear.ToolSlot.All(o=>Marshal.ReadByte(engine,o+2)==0x74) && LiveGear.ToolRule.All(o=>Marshal.ReadByte(engine,o)==0x98 && Marshal.ReadByte(engine,o+5)==0x75 && Marshal.ReadInt32(engine,o+9)==-735 && Marshal.ReadByte(engine,o+15)==10),"all eleven bounded rules");
            live.ToggleTools(1);live.ToggleTools(0);
            var checkSlots=new byte[24];Marshal.Copy(toolMemory,checkSlots,0,24);
            Check(originalSlots.SequenceEqual(checkSlots) && bagStart.SequenceEqual(live.StockCounts()),"modes preserve slots and item counts");
            Check(LiveGear.ToolRule.Concat(LiveGear.ToolSlot).All(o=>Enumerable.Range(0,16).All(n=>Marshal.ReadByte(engine,o+n)==game[o-0xc00+n])),"all rules restored byte for byte");
            int last=LiveGear.ToolRule.Last();
            Marshal.WriteByte(engine,last,0);
            Check(Refused(()=>live.ToggleTools(2)) && Marshal.ReadByte(engine,LiveGear.ToolRule[0])==0x30,"foreign rule rejects complete set before writing");
            Marshal.WriteByte(engine,last,0x30);
            foreach(int n in new[]{456,482,492,493,554}){
                Marshal.WriteInt32(engine,0x2c6a10+4*n,1);
                Check(Refused(()=>live.ToggleTools(1)) && Refused(()=>live.ToggleTools(2)),"adventure guard "+n);
                Marshal.WriteInt32(engine,0x2c6a10+4*n,0);
            }
            Check(new[]{"蜂巢","蜂窝","驱虫剂","破巢"}.All(q=>IslandData.Goods.Single(s=>s.Matches(q)).Id==580),"hive searches point only to backpack incense");
            live.SetStockCount(Stock.ById[580],3,live.StockCounts());
            Check(live.StockCounts()[580]==3,"standard bag creates incense");
            live.UndoWorkshop();
            Check(live.StockCounts()[580]==0,"standard bag undoes incense");
            foreach(var o in new[]{0x3d95af,0x3f4d93})Marshal.Copy(game,o-0xc00,new IntPtr(addr+o),24);
            var eq=new IntPtr(m+0x1e6e4);
            Marshal.WriteByte(eq,0x147,20);
            live.SetDrops(2,100,50);
            Check(Marshal.ReadByte(engine,0x3d95bb)==0x24 && Marshal.ReadByte(engine,0x3f4d9f)==0x8a && Marshal.ReadByte(eq,0x147)==100 && Marshal.ReadByte(eq,0x143)==50,"x2 and independent bonus cache");
            live.SetDrops(3,60,25);
            Check(Marshal.ReadByte(engine,0x3d95b7)==0 && Marshal.ReadByte(engine,0x3f4d9e)==0 && Marshal.ReadByte(eq,0x147)==60,"x3 applied at both counters");
            Marshal.WriteByte(eq,0x143,75);
            live.RefreshDrops();
            live.StopDrops();
            var data=new byte[initial.Length];
            Marshal.Copy(new IntPtr(location),data,0,data.Length);
            Check(data.SequenceEqual(initial) && Marshal.ReadByte(eq,0x147)==20 && Marshal.ReadByte(eq,0x143)==75,"no weapon slot used and newer game value preserved");
            foreach(var o in new[]{0x3d95af,0x3f4d93}){
                var test=new byte[24];Marshal.Copy(new IntPtr(addr+o),test,0,24);
                Check(test.SequenceEqual(game.Skip(o-0xc00).Take(24)),"native drop math restored "+o);
            }
            Marshal.WriteByte(engine,0x3f4d9e,1);
            Check(Refused(()=>live.SetDrops(2,0,0)) && Marshal.ReadByte(engine,0x3d95b7)==4,"unexpected game version refuses changes");
            Marshal.WriteByte(engine,0x3f4d9e,10);
            foreach(var i in new[]{1205,3017,3701})Marshal.Copy(source.Raw,IslandSave.Flag(i),new IntPtr(addr+0x2c6a10+i*4),(i==1205?20:i==3017?271:59)*4);
            Marshal.Copy(source.Raw,0x1a2b4,new IntPtr(m+0x310c0),0x20f80);
            Marshal.Copy(source.Raw,0x3fb7c,new IntPtr(m+0x5302c),39);
            foreach(var row in IslandData.Fish){
                int i=row[0],at=0x2ec5dc+24*i;
                Marshal.WriteInt16(engine,at,BitConverter.ToInt16(source.Raw,0x40138+i*2));
                Marshal.WriteInt16(engine,at+4,BitConverter.ToInt16(source.Raw,0x409f8+i*2));
                Marshal.WriteInt16(engine,at+12,BitConverter.ToInt16(source.Raw,0x402f8+i*8));
            }
            Marshal.WriteInt64(engine,0x1000,addr+0x8000);
            Marshal.WriteInt64(engine,0x8090,addr+0x48320);
            var map=System.Text.Encoding.ASCII.GetBytes("map/mp1304/mp1304.arg\0");
            Marshal.Copy(map,0,new IntPtr(m+0x1cb5),map.Length);
            var xyz=new float[]{-125,-53,1};
            Marshal.Copy(xyz,0,new IntPtr(addr+0x1400),3);
            Check(live.PlayerSpot().Map=="mp1304" && live.PlayerSpot().X==-125,"current map and height reference");
            Marshal.WriteInt32(engine,0x2c6a10+559*4,1);
            Marshal.WriteInt32(engine,0x2c6a10+450*4,1);
            Marshal.WriteInt32(engine,0x2c6a10+445*4,552);
            Marshal.WriteInt32(engine,0x2c6a10+492*4,1);
            Check(!live.RestoreExtra() && Marshal.ReadInt32(engine,0x2c6a10+445*4)==552,"extra blocked in time attack");
            Marshal.WriteInt32(engine,0x2c6a10+492*4,0);
            Check(live.RestoreExtra() && Marshal.ReadInt32(engine,0x2c6a10+445*4)==100000 && !live.RestoreExtra(),"extra capped and idempotent");
            Marshal.WriteInt32(engine,0x2c6a10+450*4,0);
            Marshal.WriteInt32(engine,0x2c6a10+445*4,0);
            long qaActor=(long)Get(live,"leader");
            Marshal.WriteInt32(new IntPtr(qaActor+0x3910),unchecked((int)0xc1000001));
            Check(!live.ActionStep(false,false,true),"reject jump on ground");
            Marshal.WriteByte(new IntPtr(qaActor+0x3910),0);
            Check(live.ActionStep(false,false,true) && Marshal.ReadInt32(new IntPtr(qaActor+0x8d8))==BitConverter.ToInt32(BitConverter.GetBytes(.59f),0),"air jump checks only grounded byte");
            Marshal.WriteInt32(new IntPtr(qaActor+0x3910),1);
            Marshal.WriteInt32(new IntPtr(qaActor+0x8d8),0);
            live.ActionStep(false,true,false);
            Check(Marshal.ReadInt32(new IntPtr(qaActor+0x38f4))==BitConverter.ToInt32(BitConverter.GetBytes(6f),0),"guard buffer");
            live.ActionStep(true,false,false);
            Check(Marshal.ReadInt32(new IntPtr(qaActor+0x38f8))==BitConverter.ToInt32(BitConverter.GetBytes(4f),0),"dodge buffer");
            Marshal.WriteInt32(engine,0x2c6a10+6978*4,1);
            Marshal.WriteInt32(new IntPtr(qaActor+0x38f8),0);
            live.ActionStep(true,false,false);
            Check(Marshal.ReadInt32(new IntPtr(qaActor+0x38f8))==0,"no immediate repeat after successful flash");
            Marshal.WriteInt32(engine,0x2c6a10+6978*4,0);
            Marshal.Copy(source.Raw,0x41c0c,new IntPtr(m+0x530bc),512);
            Marshal.Copy(source.Raw,0xbfb4,new IntPtr(m+0x22b92),256);
            var beforeTrip=live.ReadVoyage();
            var overview=live.ReadVoyage(true);
            Check(overview.Raw.Length<41000 && overview.ChestCount==beforeTrip.ChestCount && beforeTrip.Raw.Length<271000,"compact overview and achievement views");
            Check(new[]{7,25,26,27}.All(id=>Voyage.Hint(beforeTrip,id)==Voyage.Hint(source,id)),"live ledger matches saved slots");
            var changes=new Dictionary<int,int>{{6917,198},{6871,3},{6977,99}};
            Voyage.Mode(beforeTrip,4,false,changes);
            live.ApplyVoyage(beforeTrip,changes);
            var trip=live.ReadVoyage();
            Check(Voyage.Level(trip)==4 && trip.Get(559)==1 && trip.Get(6917)==198 && trip.Get(6871)==3 && trip.Get(6977)==99,"live journey preserves changed difficulty");
            Check(Refused(()=>live.ApplyVoyage(beforeTrip,changes)),"stale journey rejected");
            live.UndoVoyage();
            Check(live.ReadVoyage().Raw.SequenceEqual(beforeTrip.Raw),"live journey independent rollback");
            live.ApplyVoyage(beforeTrip,new Dictionary<int,int>{{559,0}});
            Check(live.ReadVoyage().Get(559)==0,"independent clear flag");
            live.UndoVoyage();
            Marshal.WriteInt32(engine,0x2c6a10+559*4,0);
            Marshal.WriteInt32(engine,0x2c6a10+492*4,1);
            Check(Refused(()=>live.ApplyVoyage(beforeTrip,changes)),"no journey changes in time attack");
            Marshal.WriteInt32(engine,0x2c6a10+492*4,0);
            var snapshot=live.Snapshot();
            Check(snapshot.Regions==source.Regions && snapshot.FishCount==source.FishCount && snapshot.ChestCount==source.ChestCount,"live progress mirrors save records");
            var camp=new System.Collections.Generic.Dictionary<int,int>{{1224,snapshot.Get(1224)==1?2:1}};
            live.ApplyIsland(snapshot,true,true,true,true,true,camp);
            var after=live.Snapshot();
            Check(after.Regions==308 && after.FishCount==28 && after.ChestCount==271 && after.Get(1224)==camp[1224],"live progress and camp");
            Check(IslandData.Chests.All(c=>(after.Get(c[0])&0x200000)!=0) && live.StockCounts()[628]==999,"live extra chests and supplies");
            Check(Refused(()=>live.ApplyIsland(snapshot,true,true,true,true,true,camp)),"reject stale live progress");
            live.UndoIsland();
            Check(snapshot.Raw.SequenceEqual(live.Snapshot().Raw),"undo exploration and stock byte for byte");
            Marshal.WriteInt32(engine,0x2c6a10+493*4,1);
            Check(Refused(()=>live.ApplyIsland(snapshot,false,false,false,false,false,camp)),"refuse progress during autosave");
            Marshal.WriteInt32(engine,0x2c6a10+493*4,0);
        }
        static Window TestHost(UserControl view,int width,int height){
            return new Window{Content=view,Width=width,Height=height,ShowActivated=false,ShowInTaskbar=false,
                Background=Editor.ColorOf("#DBF3FC"),WindowStartupLocation=WindowStartupLocation.Manual,Left=-8000,Top=-8000};
        }
        static void Render(Window win,string path){
            win.UpdateLayout();
            var body=(FrameworkElement)win.Content;
            int width=(int)Math.Ceiling(body.ActualWidth+body.Margin.Left+body.Margin.Right),height=(int)Math.Ceiling(body.ActualHeight+body.Margin.Top+body.Margin.Bottom);
            var frame=new DrawingVisual();
            var rect=new Rect(0,0,width,height);
            using(var dc=frame.RenderOpen())
            {
                dc.DrawRectangle(win.Background,null,rect);
                dc.DrawRectangle(new VisualBrush(body){ViewboxUnits=BrushMappingMode.Absolute,Viewbox=rect},null,rect);
            }
            var bitmap=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
            bitmap.Render(frame);
            var png=new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bitmap));
            using(var file=File.Create(path))png.Save(file);

        }
    }
}

