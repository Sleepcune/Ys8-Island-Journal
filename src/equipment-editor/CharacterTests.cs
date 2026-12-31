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
                if(args.Length>=3)Preview(live,args);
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
            System.Threading.SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());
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
            WorkshopTests(live,cat,Path.GetDirectoryName(args[1]),args.Length>3?args[3]:cat.Root);
            app.Shutdown();
        }
        static void OfflineTests(Catalog cat,string dir){
            byte[] before=File.ReadAllBytes(Path.Combine(dir,"savedata.dat"));
            var w=new Workshop(cat,8,false,true){ShowActivated=false,ShowInTaskbar=false,
                WindowStartupLocation=WindowStartupLocation.Manual,Left=-8000,Top=-8000};
            w.Show();w.UpdateLayout();
            var panel=(Workshop.ProgressDesk)Get(w,"offlineDraft");
            Check(panel!=null && panel.draft!=null && Get(w,"live")==null &&
                !((System.Windows.Threading.DispatcherTimer)Get(w,"poll")).IsEnabled,"offline window does not connect or poll");
            panel.Tab(3);
            var book=(ListBox)Get(panel,"list");
            var search=(TextBox)Get(panel,"search");
            var kind=(ComboBox)Get(panel,"kind");
            Check(book.Items.Count==36,"editable achievement filter");
            kind.SelectedIndex=3;
            Check(book.Items.Count==18,"read-only achievement filter");
            kind.SelectedIndex=1;
            Check(book.Items.Count==54,"all achievement rows");
            panel.Browse(11);
            Check(book.Items.Count==10 && !panel.Pending,"rescue checklist is read only");
            panel.Browse(0);panel.Browse(13);
            Check(book.Items.Count==38 && !panel.Pending,"village checklist is read only");
            panel.Browse(0);panel.Browse(35);
            Check(book.Items.Count==11 && !panel.Pending,"past checklist includes the counted quests only");
            panel.Browse(0);panel.Browse(2);
            w.UpdateLayout();
            int all=book.Items.Count;
            if(all>=15){
                var row=(Workshop.ProgressDesk.ChoiceLine)book.Items[all-2];
                book.SelectedItem=row;book.ScrollIntoView(row);w.UpdateLayout();
                var items=book.ItemsSource;
                Call(panel,"Activate",row);w.UpdateLayout();
                Check(row.Active && items==book.ItemsSource && ReferenceEquals(row,book.SelectedItem) &&
                    book.ItemContainerGenerator.ContainerFromItem(row)!=null,"toggle row in place with focus and viewport preserved");
                Call(panel,"Activate",row);
                search.Text="剑";
                if(book.Items.Count>=2 && book.Items.Count<all){
                    panel.ChooseVisible(true,true);
                    Check(panel.draft.RecordCount==book.Items.Count-1,"choose only matched records, leave exactly one");
                    panel.Simulate();
                    Check(Get(panel,"verified")!=null,"record selection reads back without exporting");
                }
            }
            panel.Reset();
            Check(!panel.Pending && Get(panel,"verified")==null && book.Items.Count==36,"reset clears proof and selects original");
            panel.Tab(2);
            var watch=Stopwatch.StartNew();
            while(panel.atlas==null && watch.ElapsedMilliseconds<8000){
                w.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.Background,new Action(()=>{}));
                System.Threading.Thread.Sleep(5);
            }
            Check(panel.atlas!=null && panel.draft.Score!=null,"load offline survey");
            panel.ViewRegion("PAGE_MP230x");
            var map=(Workshop.IslandDesk)Get(w,"desk");
            WaitForWorld(map,()=>map.ground.ShowingPaper && map.detail && !map.loading);
            Check(map.ground.Highlight && !map.survey.Live && map.ground.Uncharted!=null &&
                  map.ground.Uncharted.Length==164-map.survey.Score.Hits["PAGE_MP230x"],"direct region opens on original with missing cells");
            map.Back();
            map.filter.SelectedItem="未开宝箱";w.UpdateLayout();
            var allRooms=map.index.Rooms.Values;
            var unopened=allRooms.SelectMany(r=>r.Boxes).Where(p=>!map.survey.Open.Contains(p.Id)).ToArray();
            var chestList=map.rooms.Items.Cast<Workshop.IslandDesk.Entry>().ToArray();
            Check(chestList.Length==unopened.Length && chestList.Select(x=>x.Place.Id).Distinct().Count()==unopened.Length,
                "unopened filter lists individual rewards without duplicate flags");
            var query=(TextBox)Get(map,"search");
            var repeat=unopened.GroupBy(p=>p.RewardLabel).OrderByDescending(g=>g.Count()).FirstOrDefault();
            if(repeat!=null){
                query.Text=repeat.Key;
                Check(repeat.All(p=>map.rooms.Items.Cast<Workshop.IslandDesk.Entry>().Any(e=>e.Place.Id==p.Id)),
                    "reward search keeps every repeated item, even inside the same area");
                query.Text=repeat.First().Id.ToString();
                Check(map.rooms.Items.Cast<Workshop.IslandDesk.Entry>().Any(e=>e.Place.Id==repeat.First().Id),"chest number searches the selected filter");
                query.Clear();
            }
            map.filter.SelectedItem="已访未开";w.UpdateLayout();
            var visitedChests=unopened.Where(p=>(p.Map==map.survey.Here || map.survey.Visited.Contains(p.Map)) && !map.survey.Hidden.Contains(p.Id));
            Check(visitedChests.Select(p=>p.Id).OrderBy(x=>x).SequenceEqual(
                map.rooms.Items.Cast<Workshop.IslandDesk.Entry>().Select(e=>e.Place.Id).OrderBy(x=>x)),
                "visited-only filter excludes gated, opened and unvisited chests");
            map.filter.SelectedItem="探索未满";w.UpdateLayout();
            var forest=map.rooms.Items.Cast<Workshop.IslandDesk.Entry>().FirstOrDefault(x=>x.Room.Zone.Page=="PAGE_MP230x");
            if(forest!=null){
                map.rooms.SelectedItem=forest;map.Enter();
                WaitForWorld(map,()=>map.ground.ShowingPaper && map.detail && !map.loading);
                Check(map.ground.Highlight && map.nextGap.IsEnabled,"unfinished region opens a layer containing missing cells");
                map.FocusGap(1);
                Check(!map.record.IsVisible && !map.go.IsEnabled && map.ground.SurveyFocus.HasValue,"offline gap navigator never enables travel");
            }
            Call(map,"OpenExploration");
            var target=(TextBox)Get(panel,"target");
            target.Text="100.1";
            Check(!((Button)Get(panel,"export")).IsEnabled && !((Button)Get(panel,"simulate")).IsEnabled,"bad percentage blocks simulation and export");
            target.Text="100";panel.inputs[ProgressField.Clock].Text=ProgressField.ClockField.Read(before)==540000?"06:00:00":"05:00:00";
            panel.Simulate();Check(Get(panel,"verified")!=null,"valid replacement enables dry run");
            panel.PreviewMap();var world=(Workshop.IslandDesk)Get(w,"desk");
            WaitForWorld(world,()=>world.survey!=null && world.island.Image!=null);
            Check(world.index==panel.atlas && !world.survey.Live && world.survey.Score.Total==SurveyGrid.Total &&
                ((SaveChoice)world.sources.SelectedItem).Snapshot!=null,"same index, preview score from generated bytes");
            Call(world,"OpenExploration");
            Check(panel.IsVisible && panel.Pending && panel.draft.Changes.ContainsKey(ProgressField.Clock),"return from map preserves draft");
            panel.Reset();w.Close();
            Check(before.SequenceEqual(File.ReadAllBytes(Path.Combine(dir,"savedata.dat"))) &&
                !Directory.Exists(Path.Combine(cat.Root,@"Ys8-ModProject\equipment\progress-copies")),"simulation creates no export or source changes");
        }
        static void WaitUi(Workshop w,Func<bool> done){
            var ms=Stopwatch.StartNew();
            while(!done() && ms.ElapsedMilliseconds<10000){
                w.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.Background,new Action(()=>{}));
                System.Threading.Thread.Sleep(6);
            }
            if(!done())throw new Exception("Async fixture timeout.");
        }
        static void CapacityCheck(Workshop w,string root,string from){
            // A new slot in the generated fixture, not the input save sandbox.
            var slot=Path.Combine(Archive45.Slots(root),"data0142");
            var library=Archive45.Library(root);
            Field(w,"autoOn",true);
            Call(w,"SetBaseline");
            Directory.CreateDirectory(slot);
            foreach(var file in Archive45.Parts)File.Copy(Path.Combine(from,file),Path.Combine(slot,file));
            string data=Path.Combine(slot,"savedata.dat");
            File.SetLastWriteTimeUtc(data,DateTime.UtcNow.AddMinutes(-2));
            string first=null;
            for(int i=0;i<Archive45.Limit;i++){
                var folder=Path.Combine(library,"A_"+i.ToString("D17")+"_data0160_A12345678901");
                if(first==null)first=folder;
                Directory.CreateDirectory(folder);
                foreach(string n in Archive45.Parts)File.WriteAllText(Path.Combine(folder,n),"test");
            }
            Field(w,"vaultNext",DateTime.MinValue);Call(w,"CheckVaultClock");
            var next=(DateTime)Get(w,"vaultNext");
            Check((bool)Get(w,"vaultFull") && !(bool)Get(w,"vaultBusy") && next>DateTime.UtcNow.AddSeconds(50) &&
                ((TextBlock)Get(w,"vaultCapacity")).Text.Contains("暂停"),"full automatic vault pauses without starting an archive");
            Call(w,"CheckVaultClock");
            Check((DateTime)Get(w,"vaultNext")==next && Archive45.AtLimit(Archive45.List(root,true)),"full vault avoids repeated attempts");
            var manual=Archive45.Copy(root,from,false);
            Check(Archive45.Check(manual).Raw.SequenceEqual(new IslandSave(from).Raw),"manual backup works while automatic queue is paused");
            Directory.Move(first,Path.Combine(library,"out-of-rotation"));
            using(var held=File.Open(data,FileMode.Open,FileAccess.ReadWrite,FileShare.None)){
                Field(w,"vaultNext",DateTime.MinValue);Call(w,"CheckVaultClock");
                WaitUi(w,()=>!(bool)Get(w,"vaultBusy"));
                Check(!(bool)Get(w,"vaultFull") && (DateTime)Get(w,"vaultNext")>DateTime.UtcNow.AddSeconds(50) &&
                    !Archive45.AtLimit(Archive45.List(root,true)),"locked file backs off and stays pending");
            }
            Field(w,"vaultNext",DateTime.MinValue);Call(w,"CheckVaultClock");
            WaitUi(w,()=>!(bool)Get(w,"vaultBusy"));
            var history=Archive45.List(root,true);
            Check(Archive45.AtLimit(history) && history.Any(p=>p.Contains("_data0142_") && Archive45.Check(p).Raw.SequenceEqual(new IslandSave(from).Raw)),
                "one released slot resumes and copies the pending save");
            Check(Archive45.Copy(root,slot,true)==null && !Directory.EnumerateDirectories(library,"pending_*").Any(),
                "complete duplicate ignored without leaving temporary copies");
            Field(w,"autoOn",false);Call(w,"VaultStatus",false);
        }
        static void QuickChecks(Workshop w,Catalog cat,string dest){
            Call(w,"RefreshKeyDraft");
            var draft56=(int[])Get(w,"draftKeys");
            var buttons56=(Button[])Get(w,"keyButtons");
            Check(draft56.Length==26 && buttons56.Length==26 && BindingKeys.Current(draft56) && buttons56[25].Content.ToString()==BindingKeys.Name(25),
                "post-import refresh shows all 26 controls");
            draft56[25]=BindingKeys.Code(25)==0?67:0;
            Check(!BindingKeys.Current(draft56) && (bool)typeof(Workshop).GetProperty("PendingKeys",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(w,null),"draft cannot mutate currently bound keys");
            Call(w,"RefreshKeyDraft");
            Call(w,"EditQuick");w.UpdateLayout();
            var inputs=(ComboBox[])Get(w,"quickBoxes");
            Check(inputs.Length==9 && inputs.All(x=>x.Items.Count==26),"nine independent quick slots");
            inputs[1].SelectedIndex=4;
            Check(inputs[4].SelectedIndex==1 && inputs[1].SelectedIndex==4,"editing a duplicate swaps both slots");
            inputs[1].SelectedIndex=11;inputs[0].SelectedIndex=9;
            var card=(Border)Get(w,"quickEditor");
            var strip=(Grid)((DockPanel)card.Child).Children[0];
            Render(w,Path.Combine(dest,"quick-layout.png"));
            strip.Children.OfType<Button>().Single(b=>b.Content.ToString()=="保存布局").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var reopened=new Workshop(cat);
            var order=(int[])Get(reopened,"quickOrder");
            Check(order[0]==9 && order[1]==11 && order[4]==1 && order.Distinct().Count()==9 && card.Visibility==Visibility.Collapsed,
                "save and reopen custom quick layout");
            Call(w,"EditQuick");
            strip.Children.OfType<Button>().Single(b=>b.Content.ToString()=="恢复默认").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            strip.Children.OfType<Button>().Single(b=>b.Content.ToString()=="取消").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(((int[])Get(w,"quickOrder")).SequenceEqual(order),"cancel does not commit quick defaults");
            Call(w,"EditQuick");
            strip.Children.OfType<Button>().Single(b=>b.Content.ToString()=="恢复默认").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            strip.Children.OfType<Button>().Single(b=>b.Content.ToString()=="保存布局").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(((int[])Get(w,"quickOrder")).SequenceEqual(QuickGrid.Default()),"commit quick defaults");
        }
        static void WorkshopTests(LiveGear live,Catalog cat,string dest,string saves){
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
            Check(eligible==329,"all chest landings grounded 329/329");
            Directory.CreateDirectory(Path.Combine(root,"inc"));Directory.CreateDirectory(Path.Combine(root,@"text\ja"));
            foreach(string file in new[]{@"text\ja\timeatk.csv",@"inc\3dicon.h",@"inc\scr_inc.h"})File.Copy(Path.Combine(cat.Root,file),Path.Combine(root,file));
            var files=Directory.GetDirectories(Path.Combine(saves,@"savedata\steamsave"),"data????").Where(x=>File.Exists(Path.Combine(x,"savedata.dat"))).OrderByDescending(x=>File.GetLastWriteTime(Path.Combine(x,"savedata.dat"))).ToArray();
            foreach(string folder in files){
                var data=new IslandSave(folder);
                var full=data.Build(true,true,true,true,true,new System.Collections.Generic.Dictionary<int,int>{{1205,2}});
                IslandSave.Verify(full,false);
                if(!full.Skip(409600).Take(409592).SequenceEqual(data.Raw.Skip(409600).Take(409592)))throw new Exception("retry altered");
            }
            Check(files.Length>0,"old save checksum, map, fish, boxes, supplies and unchanged retry snapshot x "+files.Length);
            foreach(string name in new[]{"savedata.dat","icon0.jpg","info.txt"})File.Copy(Path.Combine(files[0],name),Path.Combine(dir,name));
            Directory.CreateDirectory(Path.Combine(root,@"text\ja"));
            foreach(string part in new[]{@"map\entry\mp2302.ent",@"map\entry\mp2303.ent",@"script\mp1201.scp",@"inc\flag.h",@"text\ja\mapname.csv",@"text\ja\mapmstbl.csv",
                    @"visual\map\mp_world.itp",@"visual\map\wmaparea.it3",@"text\mapmmsr.dat",@"text\ja\mapainfo.csv",@"text\ja\maprange.csv",
                    @"text\ja\minimap.csv",@"text\ja\mapopen.csv",@"map\minimap\mp120x.it3",@"map\minimap\mp230x.it3",@"map\minimap\mp130x.it3",
                    @"visual\map\am_120x.itp",@"visual\map\am_230x.itp",@"visual\map\am_130x1.itp",@"visual\map\am_130x2.itp"}){
                Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(root,part)));
                File.Copy(Path.Combine(cat.Root,part),Path.Combine(root,part));
            }
            foreach(string code in new[]{"mp1304","mp1201","mp2302","mp2303"}){
                var folder=Path.Combine("map",code);
                Directory.CreateDirectory(Path.Combine(root,folder));
                foreach(string ext in new[]{".arg",".it3"})File.Copy(Path.Combine(cat.Root,folder,code+ext),Path.Combine(root,folder,code+ext));
            }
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
            foreach(string csv in new[]{"fish","fisharea","status","itempt","quest","drchara","item","monslib"})File.Copy(Path.Combine(real,@"text\ja",csv+".csv"),Path.Combine(root,@"text\ja",csv+".csv"));
            var latest=new IslandSave(files.Where(x=>!x.EndsWith("0255")).OrderByDescending(x=>File.GetLastWriteTime(Path.Combine(x,"savedata.dat"))).First());
            var steam=new AchievementCache(saves);
            Console.WriteLine("Steam "+steam.Count+" "+steam.Status);
            var oldKeys=BindingKeys.Parse("17 117 118 113 0 0 0 0");
            Check(oldKeys.Length==26 && oldKeys[8]==0 && oldKeys[3]==113 && oldKeys[15]==32,"legacy eight keys retain priority");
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
            Check(hints[8].Contains("/ 300") && hints[28].Contains("05:00:00"),"distance and play counter goals");
            Check(steam.Results.Count==0 || !steam.Changed(saves),"unchanged Steam cache uses metadata only");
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
            OfflineTests(cat,dir);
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
            var lastStock=live.StockFrame();
            var snapStock=LiveGear.StockView(lastStock,out locks);
            var copyStock=(byte[])lastStock.Clone();
            copyStock[4340]^=1;
            Check(LiveGear.SameStock(lastStock,copyStock),"ignore unrelated state between stock sections");
            copyStock[0x22c92-0x20f34+530/4]^=(byte)(1<<((530%4)*2));
            Check(!LiveGear.SameStock(lastStock,copyStock),"detect changed obtained flags even at same quantity");
            Check(snapStock[530]==57 && !locks.Contains(530),"set absolute creates and flags");
            Check(Refused(()=>live.SetStockCount(berry,30,seen)) && Refused(()=>live.SetStockCount(berry,0,snapStock)) && Refused(()=>live.SetStockCount(berry,100,snapStock)),"absolute rejects stale, zero, over limit");
            live.SetStockCount(berry,12,snapStock);
            Check(!LiveGear.SameStock(lastStock,live.StockFrame()) && snapStock[530]==57,"inventory poll preserves stale-write protection");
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
            AdventureTests(live,source,raw,location,real);
            var w=new Workshop(cat){ShowActivated=false,ShowInTaskbar=false,WindowStartupLocation=WindowStartupLocation.Manual,Left=-8000,Top=-8000};
            Field(w,"live",live);
            w.Show();
            ((System.Windows.Threading.DispatcherTimer)Get(w,"poll")).Stop();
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
            CapacityCheck(w,root,dir);
            Call(w,"SelectPage",10);w.UpdateLayout();
            Call(w,"ApplyTint",2,false);Check(((Grid)Get(w,"homeGrid")).Children.Count==4,"home layout cards");
            Call(w,"EditHome");w.UpdateLayout();Check(((Border)Get(w,"layoutSheet")).Visibility==Visibility.Visible,"home layout editor");Render(w,Path.Combine(dest,"layout.png"));
            Call(w,"SelectPage",11);w.UpdateLayout();Check((bool)Get(w,"padEnabled"),"controller settings");Render(w,Path.Combine(dest,"pad-settings.png"));
            QuickChecks(w,cat,dest);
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
            // Use the test root with its own slot copies and quest tables.
            // SaveSandbox is a read-only source and need not contain game assets.
            var journey=new Workshop.Journey(w,root);
            var journeyHost=TestHost(journey,985,732);
            journeyHost.Show();
            if(((List<string>)Get(journey,"paths"))[0]=="@")((ComboBox)Get(journey,"slot")).SelectedIndex=1;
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
            var incense=Stock.ById[580];
            live.SetStockCount(incense,3,live.StockCounts());
            Call(w,"ReadStock",false);
            Check(((TextBlock)Get(w,"stockInfo")).Text.Contains("0 至 99") && incense.Special,"incense edit hint and batch protection");
            ((TextBox)Get(w,"amount")).Text="1";
            Call(w,"WriteItem",0);
            Check(live.StockCounts()[580]==1,"incense UI lowers without generation prompt");
            Call(w,"Undo");
            Check(live.StockCounts()[580]==3,"incense UI undo restores three");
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
            Check(points.Count(p=>p.Type=="宝箱")==329 && points.Count(p=>p.Type=="传送点")>=60,"guide catalog");
            ((TextBox)Get(w,"keyword")).Text="七色瀑布";
            Check(((ListBox)Get(w,"targets")).Items.Count>0 && ((TextBlock)Get(w,"via")).Text.Contains("珊瑚林"),"found landmark and nearby crystals");
            Render(w,Path.Combine(dest,"guide.png"));
            var atlas=w.Atlas(points.First(p=>p.Map=="mp1304" && p.Id==3046));
            atlas.ShowActivated=false;atlas.ShowInTaskbar=false;atlas.Show();
            var frame=(DockPanel)((Border)atlas.Content).Child;
            var atlasMap=(MapPanel)frame.Children[2];
            PumpPaper(atlasMap);
            atlasMap.Pick(-74.23,14.74);
            Check(atlasMap.Goal!=null && atlasMap.Goal.Map=="mp1304","preview floor selected");
            atlasMap.Pick(-9000,-9000);
            Check(atlasMap.Goal==null,"void clears preview selection");
            atlasMap.Pick(-74.23,14.74);
            Render(atlas,Path.Combine(dest,"atlas.png"));
            Check(atlas.IsLoaded,"area preview opens");atlas.Close();
            Call(w,"SelectPage",5);Call(w,"ShowIsland",false);
            var panel=(MapPanel)Get(w,"terrain");
            PumpPaper(panel);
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
            var current56=live.PlayerSpot();
            foreach(var type in new[]{"水域","采集","魔物"}){
                var rawPin=new Spot(0,"",current56.Map,"",current56.X+1,current56.Y,current56.Z){Type=type};
                Check(Refused(()=>live.Jump(rawPin)) && live.PlayerSpot().Distance(current56)<.001,"reject raw reference "+type);
            }
            Field(live,"ViewMode",true);
            try{
                Check(Refused(()=>live.Jump(new Spot(0,"",current56.Map,"",current56.X+1,current56.Y,current56.Z))) &&
                    live.PlayerSpot().Distance(current56)<.001,"observer stops same scene jump");
                bool failed=false;
                try{Call(live,"StoreMemory",IntPtr.Zero,new byte[]{1},new IntPtr(1),IntPtr.Zero);}
                catch(TargetInvocationException e){failed=e.InnerException is IOException && e.InnerException.Message.Contains("只读");}
                Check(failed,"shared write gate rejects observer even with writable fixture handle");
            }finally{Field(live,"ViewMode",false);}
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
            RouteTests(w,cat,live,dest);
            Field(w,"live",null);
            w.Close();
        }
        // Own process only. No synthesized keys or actual game dialogs are used by this fixture.
        static void DirectTravelTests(LiveGear live,Spot target,Func<bool> restored){
            long a=(long)Get(live,"module"),m=a+0x500000,table=a+0x700000,names=table+90*80;
            long menu=a+0x710000,box=a+0x720000,language=a+0x730000;
            Action<long,int> set=(at,n)=>Marshal.WriteInt32(new IntPtr(at),n);
            Action<long,long> ptr=(at,n)=>Marshal.WriteInt64(new IntPtr(at),n);
            Action<long,string> write=(at,text)=>{
                byte[] bytes=System.Text.Encoding.UTF8.GetBytes(text+"\0");
                Marshal.Copy(bytes,0,new IntPtr(at),bytes.Length);
            };
            int state=Marshal.ReadInt32(new IntPtr(a+0x251bf0));
            set(a+0x251bf0,32);set(m+0x1e08,1);set(a+0x4f9b98,90);
            ptr(m+0x1e10,0);
            set(m+0x19afa8,-1);
            set(table+40,96);write(names+96,"测试据点");
            ptr(a+0x4efed0,language);write(language,"移动至 %s ?");
            ptr(a+0x4f09d0,language+256);write(language+256,"Travel to %s?");
            ptr(a+0x4efeb8,language+512);write(language+512,"Yes");
            ptr(a+0x4efec0,language+576);write(language+576,"No");
            var markers=new byte[36*3];
            Check(LiveGear.VillageMarker(markers)==-1,"empty map has no automatic anchor");
            markers[0]=13;markers[32]=14;markers[36]=13;markers[68]=1;
            Check(LiveGear.VillageMarker(markers)==36,"home shortcut ignores other crystals");
            Check(!LiveGear.Disabled(new byte[]{4,255,1},1) && LiveGear.Disabled(new byte[]{4,1,255},1),"native disabled list is terminated");
            foreach(int offset in new[]{0x2c7068,0x2c7080,0x2c7274,0x2c71cc}){
                set(a+offset,1);
                Check(Refused(()=>live.NewVillageRoute()) && restored(),"reject scripted, locked or nonstandard return "+offset);
                set(a+offset,0);
            }
            set(a+0x2c726c,-1);Check(Refused(()=>live.NewVillageRoute()),"reject absent map move command");
            set(a+0x2c726c,0);
            ptr(m+0x1dd58,box);Check(Refused(()=>live.NewVillageRoute()),"do not submit a prior dialog");
            ptr(m+0x1dd58,0);
            var trip=live.NewVillageRoute();
            Check(trip.Via.Page==243 && trip.Via.Crystal==1 && trip.Via.Scene==12,"choose the village marker used by the game");
            set(m+0x1815fc,1);
            Check(Refused(()=>live.RequestGameMap(trip)) && !trip.Requested,"do not replace unrelated requests");
            set(m+0x1815fc,0);live.RequestGameMap(trip);
            Check(trip.Requested && Marshal.ReadInt32(new IntPtr(m+0x181610))==1 && !live.ReadyForVillage(trip),"opening a closed map only queues its own request");
            live.CancelGameMap(trip);
            Check(Marshal.ReadInt32(new IntPtr(m+0x181610))==0 && !trip.Requested,"clear an unconsumed request on cancel");
            live.RequestGameMap(trip);set(m+0x181610,2);live.CancelGameMap(trip);
            Check(Marshal.ReadInt32(new IntPtr(m+0x181610))==2,"preserve externally changed request");
            set(m+0x181610,0);
            ptr(m+0x1e10,menu);set(m+0x1e08,12);
            Check(Refused(()=>live.NewVillageRoute()),"never confirm an unrelated menu");
            set(m+0x1e08,1);live.RequestGameMap(trip);
            Check(!trip.Requested && Marshal.ReadInt32(new IntPtr(m+0x181610))==0,"open map remains open");
            set(menu+0x14,4);Check(!live.ReadyForVillage(trip),"wait until map fade is over");
            set(menu+0x14,0);set(m+0x19afa8,0xff01);
            Check(Refused(()=>live.ReadyForVillage(trip)) && restored(),"respect the game's per-crystal exclusion");
            set(m+0x19afa8,-1);set(a+0x4f9c7c,1);
            Check(!live.ReadyForVillage(trip),"wait for previous shortcut to release");
            set(a+0x4f9c7c,0);set(a+0x2c726c,1);
            Check(live.ReadyForVillage(trip) && trip.Question=="Travel to 测试据点?","localized alternate prompt");
            set(a+0x2c726c,0);
            Check(live.ReadyForVillage(trip) && trip.Question=="移动至 测试据点 ?" && !live.Confirmable(trip),"build exact expected prompt from current game strings");
            set(a+0x4f9c7c,1);ptr(m+0x1dd58,box);
            write(box,"继续游戏？");write(box+256,"Yes");write(box+320,"No");
            Marshal.Copy(new int[]{-1,-1,1,0,0,0,1,10,0,0},0,new IntPtr(box+0x180),10);
            Check(!live.Confirmable(trip),"wait for opening dialog");
            set(box+0x194,1);Check(!live.Confirmable(trip),"animation completed but controls not yet active");
            set(box+0x1a4,1);set(a+0x4f9c70,1);
            Check(!live.Confirmable(trip),"blocked confirmation input is never sent");
            set(a+0x4f9c70,0);
            Check(Refused(()=>live.ArmVillage(target,trip)) && restored(),"dialog mismatch leaves all warp data unchanged");
            write(box,trip.Question);write(box+256,"No");
            Check(Refused(()=>live.Confirmable(trip)) && restored(),"verify prompt actions too");
            write(box+256,"Yes");ptr(m+0x1dd58,box+2048);
            Check(Refused(()=>live.Confirmable(trip)) && restored(),"do not reuse confirmation in a different window");
            ptr(m+0x1dd58,box);set(box+0x180,0);
            Check(Refused(()=>live.Confirmable(trip)),"do not acknowledge an existing user choice");
            set(box+0x180,-1);set(m+0x19afa8,0xff01);
            Check(Refused(()=>live.ArmVillage(target,trip)) && restored(),"restriction added during menu blocks submit");
            set(m+0x19afa8,-1);set(menu+0x248,0);ptr(menu+0x250,0);
            Check(live.Confirmable(trip),"return command needs no map cursor or selected crystal");
            live.ArmVillage(target,trip);
            var dest=new float[3];Marshal.Copy(new IntPtr(table+20),dest,0,3);
            Check(live.Armed && Marshal.PtrToStringAnsi(new IntPtr(names+12))=="map/mp2303/mp2303.arg" &&
                Math.Abs(dest[0]-target.X)<.001 && Math.Abs(dest[1]-target.Y)<.001 && Math.Abs(dest[2]-target.Z-.08)<.001,
                "automatic cross-map transfer receives exact selected ground XYZ");
            Check(!live.PromptDismissed(trip),"active return dialog retained");
            ptr(m+0x1dd58,0);Check(live.PromptDismissed(trip),"dismissal ends the temporary route");
            ptr(m+0x19a410,box);Check(!live.PromptDismissed(trip),"game accepted transfer is not a dismissal");
            ptr(m+0x19a410,0);live.ResetRoute();
            Check(restored(),"automatic route restores original coordinates and path");
            set(menu+0x248,2);ptr(menu+0x250,m+0x22f84);set(a+0x4f9c7c,0);
            set(a+0x251bf0,state);set(a+0x4f9b98,0);set(m+0x1e08,0);
            set(m+0x19afa8,0);set(table+40,0);
        }

        // Synthetic player, menu and crystal table in this test process. No game or real saves are written.
        static void CollectionChecks(Catalog cat,LiveGear live,MapIndex atlas,string dest){
            IslandSave snap;
            var state=live.ReadIsland(atlas,out snap,true);
            var grid=atlas.Rooms[state.Here].Zone.Grid;
            Check(!live.FieldChanged(snap,0,null) && !live.FieldChanged(snap,1,null) && !live.FieldChanged(snap,2,grid),
                "no refresh on stable collection data");
            var row=new IntPtr(snap.World+0x2ec588+0x54+24);
            short before=Marshal.ReadInt16(row);
            try{
                Marshal.WriteInt16(row,1);
                live.ReadIsland(atlas,out snap,true);
                Marshal.WriteInt16(row,2);
                Check(live.FieldChanged(snap,0,null) && !live.FieldChanged(snap,1,null),
                    "repeat catch changes the fish count only");
            }finally{Marshal.WriteInt16(row,before);}
            live.ReadIsland(atlas,out snap,true);
            var flags=new IntPtr(snap.Manager+0x22c92+100);
            byte was=Marshal.ReadByte(flags);
            try{
                Marshal.WriteByte(flags,(byte)(was^1));
                Check(!live.FieldChanged(snap,0,null) && live.FieldChanged(snap,1,null) && live.FieldChanged(snap,2,grid),
                    "material mark refreshes source and route");
            }finally{Marshal.WriteByte(flags,was);}
            var firstCell=new IntPtr(snap.Manager+0x310c0+grid.Start-Exploration.Offset);
            byte cell=Marshal.ReadByte(firstCell);
            try{
                Marshal.WriteByte(firstCell,(byte)(cell^1));
                Check(live.FieldChanged(snap,2,grid) && !live.FieldChanged(snap,0,grid),"only active survey samples footprint");
            }finally{Marshal.WriteByte(firstCell,cell);}
            var data=new FieldCatalog(cat.Root,atlas);
            var w=new Workshop(cat,16,false,false,true){ShowActivated=false,ShowInTaskbar=false,
                WindowStartupLocation=WindowStartupLocation.Manual,Left=-8000,Top=-8000};
            Field(w,"fieldData",System.Threading.Tasks.Task.FromResult(data));
            w.Show();((System.Windows.Threading.DispatcherTimer)Get(w,"poll")).Stop();
            try{
                Field(w,"live",live);
                var page=(Workshop.FieldDesk)Get(w,"fields");
                page.Resume();
                Call(page,"SetMask",FishPlans.All,true);
                var pools=page.places.Items.Cast<Workshop.FieldDesk.Entry>().Where(i=>i.Pin.Map=="mp1201").ToArray();
                Check(pools.Length==2,"both dock locations appear in collection UI");
                var cmd=(Button)Get(page,"go");
                for(int i=0;i<14;i++)page.places.SelectedItem=pools[i%2];
                Check(Get(page,"target")==null && !cmd.IsEnabled,"invalidate previous location synchronously");
                WaitUi(w,()=>!(bool)Get(page,"working"));
                var landing=(Spot)Get(page,"target");
                var sketch=(MapPanel)Get(page,"sketch");
                Check(sketch.Feature==pools[1].Pin && sketch.Pool==pools[1].Water && landing!=null &&
                    landing.Map==pools[1].Pin.Map && landing==sketch.Goal,"last click wins after rapid changes");
                Check(!cmd.IsEnabled && !((Button)Get(page,"back")).IsEnabled && !((Button)Get(page,"capture")).IsVisible,
                    "read-only UI never offers travel or recording");
                Check(Refused(()=>page.Depart()),"read-only route rejects programmatic departure");
                var old=live.PlayerSpot();cmd.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(live.PlayerSpot().Distance(old)<.001 && !live.Armed,"no arrival after observer button event");
                page.places.SelectedItem=pools[0];page.Suspend();
                WaitUi(w,()=>{return !cmd.IsEnabled;});
                Check(Get(page,"target")==null,"suspending invalidates pending preview");
                page.Release();
                Check(sketch.Faces.Count==0 && (string)Get(page,"lastMap")=="","off-page terrain release clears scene key");
                page.Resume();Call(page,"SetMask",FishPlans.All,true);
                ((CheckBox)Get(page,"shore")).IsChecked=true;Call(page,"RenderRows");
                WaitUi(w,()=>Get(page,"banks")!=null && !(bool)Get(page,"working"));
                Check(sketch.Faces.Count>0 && sketch.Feature!=null,"same map reloads after terrain release");
                Check(page.places.Items.Count>=2 && page.places.Items.Cast<Workshop.FieldDesk.Entry>().All(i=>((ShoreIndex)Get(page,"banks")).Includes(i.Water)),
                    "asynchronous shore index filters unavailable rooms");
                ((CheckBox)Get(page,"shore")).IsChecked=false;
                page.MoveTo(1,0,null);
                Check(page.master.Items.Count>0,"source UI builds from local tables");
                page.MoveTo(2,0,null);Check(page.master.Items.Count>0,"regional plan in reader");
                page.MoveTo(3,0,null);WaitUi(w,()=>!(bool)Get(page,"working"));
                Check(page.master.Items.Count>0 && !((FrameworkElement)Get(page,"markEditor")).IsVisible,"bookmarks in reader have no edit controls");
                page.MoveTo(4,0,null);
                Check(page.master.Items.Count>0,"beast placements in reader");
                page.MoveTo(0,0,null);Call(page,"SetMask",FishPlans.All,true);
                WaitUi(w,()=>!(bool)Get(page,"working"));w.UpdateLayout();
                Render(w,Path.Combine(dest,"collection-readonly.png"));
                Call(w,"ViewOnly",6);
                Check((int)Get(w,"tabIndex")==16,"unknown reader route cannot open character editor");
            }finally{Field(w,"live",null);w.Close();}
        }
        static void RouteTests(Workshop w,Catalog cat,LiveGear live,string dest){
            ((CheckBox)Get(w,"autoTravel")).IsChecked=false;
            long addr=(long)Get(live,"module"),owner=addr+0x500000,table=addr+0x700000,strings=table+90*80;
            long menu=addr+0x710000,icon=owner+0x22f84;
            var module=new IntPtr(addr);
            var state=new IntPtr(owner);
            var row=new IntPtr(table);
            var screen=new IntPtr(menu);
            Action<Spot> stand=p=>{
                var path=System.Text.Encoding.ASCII.GetBytes("map/"+p.Map+"/"+p.Map+".arg\0");
                Marshal.Copy(path,0,new IntPtr(owner+0x1cb5),path.Length);
                Marshal.WriteInt32(state,0x1df4,0);
                Marshal.Copy(new[]{(float)p.X,(float)p.Y,(float)p.Z},0,new IntPtr(addr+0x1400),3);
                var area=cat.Maps.Get(p.Map);
                Marshal.WriteInt32(state,0x20c,area.Scene);Marshal.WriteInt32(state,0x210,area.PageId);
            };
            var village=cat.Maps.Places.First(p=>p.Type=="传送点" && p.Map=="mp1201");
            var jungle=cat.Maps.Places.First(p=>p.Type=="传送点" && p.Map=="mp2303");
            var orig=System.Text.Encoding.ASCII.GetBytes("map/mp1201/mp1201.arg\0");
            var coords=new[]{(float)village.X,(float)village.Y,(float)village.Z};
            Marshal.WriteInt64(module,0x4f9ba0,table);
            Marshal.WriteInt64(module,0x4f9ba8,strings);
            Marshal.WriteInt32(row,0,1);Marshal.WriteInt32(row,12,243);Marshal.WriteInt32(row,44,12);
            Marshal.Copy(coords,0,new IntPtr(table+20),3);Marshal.Copy(orig,0,new IntPtr(strings+12),orig.Length);
            var manifest=new byte[1600*36];Marshal.Copy(manifest,0,new IntPtr(icon),manifest.Length);
            Marshal.WriteInt64(state,0x1e10,menu);
            foreach(int at in new[]{0x9c,0x238,0x23c})Marshal.WriteInt32(screen,at,243);
            Marshal.Copy(new float[]{40,1417,40,1417,1,1,0,0},0,new IntPtr(menu+0xe4),8);
            Marshal.WriteInt32(screen,0x248,2);Marshal.WriteInt64(screen,0x250,icon);
            Marshal.Copy(new int[]{13,40,-1417,243,0,0,0,12,1},0,new IntPtr(icon),9);
            var init=typeof(LiveGear).GetField("route",BindingFlags.NonPublic|BindingFlags.Instance);
            init.SetValue(live,Activator.CreateInstance(init.FieldType));
            stand(village);
            Check(Refused(()=>live.ValidateRoute(jungle)),"reject a route to a scene with no visit record");
            Marshal.Copy(new int[]{13,64,70,261,0,0,0,32,18},0,new IntPtr(icon+36),9);
            live.ValidateRoute(jungle);
            var hpCell=new IntPtr((long)Get(live,"leader")+0x1088);
            int hpBits=Marshal.ReadInt32(hpCell);
            Marshal.WriteInt32(hpCell,0);
            try{
                Check(Refused(()=>live.ValidateRoute(jungle)) && Refused(()=>live.Jump(village)) && !live.Armed,
                    "defeated leader cannot travel locally or queue an inter-map route");
            }finally{Marshal.WriteInt32(hpCell,hpBits);}
            Check(live.Crosshair().Crystal==1,"match blue crystal by map page and cursor");
            foreach(int i in Voyage.BusyFlags.Concat(new[]{479,537}).Distinct()){
                Marshal.WriteInt32(module,0x2c6a10+4*i,1);
                Check(Refused(()=>live.ValidateRoute(jungle)),"block unsafe travel flag "+i);
                Marshal.WriteInt32(module,0x2c6a10+4*i,0);
            }
            Func<bool> restored=()=>{
                var path=new byte[orig.Length];var vec=new float[3];
                Marshal.Copy(new IntPtr(strings+12),path,0,path.Length);
                Marshal.Copy(new IntPtr(table+20),vec,0,vec.Length);
                return !live.Armed && path.SequenceEqual(orig) && vec.SequenceEqual(coords);
            };
            Marshal.WriteInt32(screen,0x9c,0);
            var overview=live.Crosshair();
            Check(overview.Overview && overview.Crystal==1 && !live.LocalAim(overview),"world view accepts a registered blue crystal, not local ground");
            live.ArmRoute(jungle,overview);live.ResetRoute();
            Check(restored(),"restore borrowed crystal from world view");
            Marshal.WriteInt32(screen,0x248,1);
            Check(Refused(()=>live.Crosshair()) && restored(),"reject world view ground and inactive icons without patching");
            Marshal.WriteInt32(screen,0x248,2);Marshal.WriteInt32(screen,0x9c,243);
            var aim=live.Crosshair();
            Marshal.WriteInt32(screen,0x248,1);
            Check(Refused(()=>live.ArmRoute(jungle,aim)) && restored(),"cursor change cancels without writes");
            Marshal.WriteInt32(screen,0x248,2);
            live.ArmRoute(jungle,live.Crosshair());
            Check(live.Armed && Marshal.PtrToStringAnsi(new IntPtr(strings+12))=="map/mp2303/mp2303.arg","same game cross-scene crystal patch");
            live.ResetRoute();Check(restored(),"crystal cancellation restores original path and coordinates");
            live.ArmRoute(jungle,live.Crosshair());
            Marshal.WriteInt32(row,20,0);live.ResetRoute();
            Check(Marshal.ReadInt32(row,20)==0 && !live.Armed,"do not overwrite externally changed crystal fields");
            Marshal.Copy(coords,0,new IntPtr(table+20),3);
            ((CheckBox)Get(w,"chainMode")).IsChecked=false;
            stand(jungle);
            ((TextBox)Get(w,"tagName")).Text="丛林营地";
            Call(w,"CapturePlace");
            var beforeRename=(Spot)Get(w,"selectedMark");
            var markCoords=Path.Combine(cat.Root,@"Ys8-ModProject\equipment\locations.txt");
            var originalCoordinates=File.ReadAllBytes(markCoords);
            Call(w,"UpdateNote",beforeRename,"采集","蜂蜜在河畔",2,true);
            Check(beforeRename.Star && beforeRename.Tint==2 && beforeRename.Group=="采集" && beforeRename.Memo=="蜂蜜在河畔" &&
                File.ReadAllBytes(markCoords).SequenceEqual(originalCoordinates),"mark metadata leaves legacy coordinates untouched");
            var notesPath=Path.Combine(cat.Root,@"Ys8-ModProject\equipment\marker-notes56.tsv");
            var beforeExternal=File.ReadAllBytes(notesPath);
            File.AppendAllText(notesPath,"external\n");
            bool abortedRename=false;
            ((TextBox)Get(w,"tagName")).Text="未提交";
            try{Call(w,"RenamePlace");}catch(TargetInvocationException e){abortedRename=e.InnerException is IOException;}
            Check(abortedRename && File.ReadAllBytes(markCoords).SequenceEqual(originalCoordinates) &&
                File.ReadAllText(notesPath).Contains("external") && Get(w,"selectedMark")==beforeRename,"external marker notes block both halves of rename");
            File.WriteAllBytes(notesPath,beforeExternal);
            ((TextBox)Get(w,"tagName")).Text="林间水晶";
            Call(w,"RenamePlace");
            var mark=(Spot)Get(w,"selectedMark");
            Check(mark.Map=="mp2303" && mark.Title=="林间水晶" && Math.Abs(mark.Z-jungle.Z)<.001,"rename without moving a bookmark");
            Check(mark.Star && mark.Prefix.Contains("采集") && mark.SearchMark.Contains("蜂蜜") && mark.Tint==2,"rename retains bookmark details");
            // A new session from the village, before mounting the travel page.
            stand(village);
            var fresh=new Workshop(cat);
            Field(fresh,"live",live);
            ((CheckBox)Get(fresh,"autoTravel")).IsChecked=false;
            var persisted=(Spot)Get(fresh,"selectedMark");
            Check(persisted.NoteKey==mark.NoteKey && persisted.Star && persisted.Group==mark.Group && persisted.Tint==2 &&
                persisted.Memo==mark.Memo,"renamed marker metadata survives restart");
            Call(fresh,"ReturnMark");
            var clock=(System.Windows.Threading.DispatcherTimer)Get(fresh,"routeClock");
            Check(((Grid[])Get(fresh,"slots"))[5].Children.Count==0 && clock.IsEnabled &&
                ((Spot)Get(fresh,"pending")).Map=="mp2303","F2 return to saved forest point from village before opening map");
            Call(fresh,"CancelRoute");
            Check(!clock.IsEnabled,"no idle navigation timer after cancel");
            Field(fresh,"live",null);fresh.Close();
            Call(w,"ClearTrip");
            ((TextBox)Get(w,"lookup")).Text="林间水晶";
            Call(w,"RunHit");
            var targetList=(ListBox)Get(w,"targets");
            Check((int)Get(w,"tabIndex")==4 && targetList.SelectedIndex>=0 &&
                ((Spot[])Get(w,"shown"))[targetList.SelectedIndex]==mark && Get(w,"pending")==null && live.PlayerSpot().Map==village.Map,
                "command search selects an existing bookmark without moving");
            const int missionOffset=0x2c6a10+544*4;
            int oldMission=Marshal.ReadInt32(module,missionOffset),ms;
            Marshal.WriteInt32(module,missionOffset,28);
            Marshal.Copy(new[]{4|(27<<16),119,200,261,0,0,0,31,27},0,new IntPtr(icon+72),9);
            var objectives=cat.Maps.Objectives(live.TravelMarkers(out ms),ms);
            var pin=objectives.Single();
            Check(ms==28 && !pin.Visited && pin.Area.Code=="mp2302" && Refused(()=>live.ValidateRoute(pin.Pin)),
                "a story icon alone never opens a new scene");
            var trail=cat.Maps.TrailTo(pin,live.TravelMarkers(out ms),village.Map);
            Check(trail!=null && trail.Steps.Length==2 && trail.Pin.Map==jungle.Map && Refused(()=>live.ValidateRoute(trail.Pin)),
                "reciprocal exit ends on the visited side; portal center cannot be a landing");
            Check(cat.Maps.TrailTo(pin,new byte[1600*36],village.Map)==null,"no routes through unverified locations");
            var entry=w.Atlas(trail.Pin);entry.ShowActivated=false;entry.ShowInTaskbar=false;entry.Show();
            var map=(MapPanel)((DockPanel)((Border)entry.Content).Child).Children[2];
            PumpPaper(map);
            var stage=map.Goal;
            Check(stage!=null && stage.Trail==trail && stage.Map==jungle.Map && stage.Distance(trail.Pin)>6,
                "entrance preview lands back from the gate on supported ground");
            live.ValidateRoute(stage);
            Render(entry,Path.Combine(dest,"trail.png"));entry.Close();
            var point=pin.Approach(Terrain.Load(cat.Root,pin.Area.Code));
            Check(pin.IsTrigger && point.Story==pin && Math.Abs(point.Z-8.64)<.35 && point.Distance(pin.Pin)>8 &&
                Refused(()=>live.ValidateRoute(point)),"resolve trigger to an outer same-floor approach; keep unvisited area closed");
            Marshal.Copy(new[]{3,108,191,261,0,0,0,31,0},0,new IntPtr(icon+108),9);
            live.ValidateRoute(point);
            Check(Refused(()=>live.ValidateRoute(pin.Pin)),"never use raw marker coordinates as a landing");
            live.VerifyObjective(point);
            Marshal.WriteInt32(module,missionOffset,29);
            Check(Refused(()=>live.ValidateRoute(stage)) && Refused(()=>live.VerifyObjective(stage)),"cancel obsolete route to an exit");
            Check(Refused(()=>live.VerifyObjective(point)) && Refused(()=>live.ValidateRoute(point)),"reject stale quest before same-map or cross-map transfer");
            Marshal.WriteInt32(module,missionOffset,28);
            Call(w,"SelectPage",5);Call(w,"ShowIsland",false);
            var panel=(MapPanel)Get(w,"terrain");PumpPaper(panel);
            var world=(Workshop.IslandDesk)Get(w,"desk");
            Call(w,"ShowIsland",true);
            WaitForWorld(world,()=>world.index!=null && world.island.Image!=null && world.survey!=null && world.survey.Live);
            CollectionChecks(cat,live,world.index,dest);
            var forestRoom=world.index.Rooms["mp2303"];
            Check(world.survey.Here=="mp1201" && world.survey.Visited.Contains("mp2303"),"island loads current player and visited forest");
            Check(world.island.Image.PixelWidth==2048 && world.island.Image.PixelHeight==2048,"half-size world rendering");
            w.UpdateLayout();Render(w,Path.Combine(dest,"island-live.png"));
            var keyToggle=(CheckBox)Get(w,"travelKeys");
            world.markKeys.SetCurrentValue(CheckBox.IsCheckedProperty,true);
            Check(keyToggle.IsChecked==true && ((System.Windows.Threading.DispatcherTimer)Get(w,"routeClock")).IsEnabled,
                "world and local bookmark controls use one hotkey timer");
            keyToggle.IsChecked=false;
            Check(world.markKeys.IsChecked==false && world.markKeys.ToolTip.ToString().Contains(BindingKeys.Name(12)),
                "disabling the local hotkey updates the world switch and shows actual binding");
            Check(world.recall.IsEnabled && world.record.IsEnabled && !world.undoTrip.IsEnabled,"world toolbar follows selected forest bookmark");
            world.recall.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));w.UpdateLayout();
            Check(world.directions.Text.Contains("1/3") && world.directions.Text.Contains(BindingKeys.Name(14)) &&
                Get(w,"pending")==mark && !live.Armed,"direct world return waits for player confirmation");
            Render(w,Path.Combine(dest,"island-cross.png"));
            Marshal.WriteInt32(hpCell,0);
            try{
                Call(w,"CheckRoute",DateTime.UtcNow.AddSeconds(2));
                Check(Get(w,"pending")==null && restored() && Get(w,"selectedMark")==mark,
                    "game over while waiting cancels route and keeps bookmark");
            }finally{Marshal.WriteInt32(hpCell,hpBits);}
            world.recall.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            world.cancel.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(Get(w,"pending")==null && restored() && world.recall.IsEnabled,"world cancel discards only pending route");
            Call(world,"SuspendPosition");
            Check(!world.recall.IsVisible && world.survey.Live && ((SaveChoice)world.sources.SelectedItem).InGame,"temporary player loss keeps live source and hides movement");
            world.Observe(true);
            Check(world.recall.IsVisible && world.survey.Live && world.recall.IsEnabled,"relocation restores live controls");
            world.Choose(forestRoom,null,true);w.UpdateLayout();
            var pixel=world.island.Screen(forestRoom.Anchor);var before=world.island.Address(pixel);
            world.island.ZoomAt(pixel,1.45,false);
            Check((world.island.Address(pixel)-before).Length<.001 && world.island.Zoom>3,"world cursor anchored at zoom");
            world.island.ZoomAt(world.island.Screen(forestRoom.Anchor),1.28,true);
            WaitForWorld(world,()=>world.detail && !world.loading && world.ground.ShowingPaper);
            Check(world.chosen.Area.Code=="mp2303","wheel enters forest from island pin");
            var mode=(CheckBox)Get(w,"autoTravel");
            mode.IsChecked=true;
            world.ground.FocusPosition(61.25,118.75);
            var free=world.ground.ToPoint(61.25,118.75);
            Check(world.ground.Marks.Concat(world.ground.Crystals).Concat(world.ground.Boxes).Concat(world.ground.StoryPins)
                .All(v=>(world.ground.ToPoint(v.X,v.Y)-free).Length>14),"free pick outside every marker");
            var tile=world.ground.World(free);
            world.ground.Pick(tile.X,tile.Y);
            w.UpdateLayout();
            var picked=world.ground.Goal;
            Check(picked!=null && picked.Map=="mp2303" && picked.Type=="落点" && picked.Id==0 &&
                Math.Abs(picked.X-61.25)<.001 && Math.Abs(picked.Y-118.75)<.001 &&
                world.go.IsEnabled && (string)world.go.Content=="传送到此" && !live.Armed && Get(w,"pending")==null,
                "free ground in another region uses the same action and only previews before click");
            Render(w,Path.Combine(dest,"direct-travel.png"));
            DirectTravelTests(live,picked,restored);
            mode.IsChecked=false;w.UpdateLayout();
            Check(world.go.IsEnabled && (string)world.go.Content=="设为跨图目标" && world.ground.Goal==picked,"manual fallback preserves the selected height and point");
            world.ground.Fit();
            world.ground.CrystalPick(forestRoom.Stones.First());
            Check(world.ground.Goal!=null && world.go.IsEnabled && Get(w,"pending")==null && !live.Armed,"world selection previews first, leaves crystal alone");
            world.Travel();
            Check(Get(w,"pending")!=null && ((Spot)Get(w,"pending")).Map=="mp2303" && !live.Armed,"island UI queues authorized forest destination");
            Check(world.detail && !world.go.IsEnabled && world.cancel.IsVisible && world.Visibility==Visibility.Visible,"keep target visible and prevent a duplicate trip");
            Call(w,"CancelRoute");Check(restored(),"cancel world selection before confirmation");
            Check(world.go.IsEnabled && world.detail,"cancel preserves the user's selected landing");
            Call(w,"ShowIsland",true);
            world.sources.SelectedIndex=1;
            world.Inspect(forestRoom,mark);
            WaitForWorld(world,()=>!world.loading && world.ground.ShowingPaper);
            Check(world.survey!=null && !world.survey.Live && !world.go.IsEnabled && world.ground.Goal!=null,"save preview cannot start travel");
            world.Travel();Check(Get(w,"pending")==null && restored(),"offline travel inert while player is active");
            world.recall.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(!world.markKeys.IsVisible && !world.record.IsVisible && Get(w,"pending")==null && restored(),"archive preview also rejects bookmark command");
            Call(world,"LoadSources",true);
            Check(!world.survey.Live && !world.go.IsEnabled,"offline source stays offline across refresh");
            world.Preview(new IslandSave(new IslandSave(((SaveChoice)world.sources.SelectedItem).PathName).Raw),"试算");
            Check(!world.survey.Live && ((SaveChoice)world.sources.SelectedItem).Snapshot!=null,"memory-only proof never selects a running game");
            world.sources.SelectedIndex=0;
            world.Inspect(world.index.Rooms["mp1201"],null);
            world.Inspect(forestRoom,null);
            WaitForWorld(world,()=>world.ground.ShowingPaper && !world.loading);
            Check(world.chosen==forestRoom && world.ground.Sheet.Page=="PAGE_MP230x","late map result cannot replace newer scene");
            Check(world.ground.Uncharted!=null && world.ground.Uncharted.Length==164-world.survey.Score.Hits["PAGE_MP230x"],
                "forest layer uses only the unscored cells");
            world.ground.CrystalPick(forestRoom.Stones.First());
            var unscored=world.ground.Uncharted;
            Check(unscored.Length>1 && world.ground.Goal!=null && world.nextGap.IsEnabled,"layer has a navigable backlog");
            world.FocusGap(1);
            var firstGap=world.ground.SurveyFocus;
            Check(firstGap.HasValue && unscored.Contains(firstGap.Value) && world.ground.Highlight &&
                world.ground.Goal==null && !world.go.IsEnabled && restored(),"gap focuses without retaining a landing or writing a crystal");
            var gapCenter=world.ground.ToPoint(firstGap.Value.X+12.5,firstGap.Value.Y+12.5);
            Check(Math.Abs(gapCenter.X-world.ground.ActualWidth/2)<.02 && Math.Abs(gapCenter.Y-world.ground.ActualHeight/2)<.02,"gap center is actually on-screen");
            var seenGaps=new HashSet<Point>();
            for(int i=0;i<unscored.Length;i++){
                seenGaps.Add(world.ground.SurveyFocus.Value);world.FocusGap(1);
            }
            Check(seenGaps.Count==unscored.Length && firstGap==world.ground.SurveyFocus,"forward gap cycle visits every missing cell exactly once");
            world.FocusGap(-1);world.FocusGap(1);
            Check(firstGap==world.ground.SurveyFocus && Get(w,"pending")==null,"previous and next leave travel inert");
            Render(w,Path.Combine(dest,"island-gap.png"));
            world.ground.SheetPicker.SelectedIndex=world.ground.SheetPicker.Items.Count-1;
            Check(world.ground.Uncharted==null && !world.missing.IsEnabled,"terrain fallback drops stale mask");

            Check(world.ground.SurveyFocus==null && !world.nextGap.IsEnabled && !world.prevGap.IsEnabled,"switching floors clears the focused cell");
            world.Back();Call(w,"ShowIsland",false);PumpPaper(panel);
            Call(w,"RefreshStory",true);Call(w,"GoStory");
            Check(((Spot)Get(w,"pending")).Story!=null && !live.Armed,"the quest action queues its approach, leaving the crystal intact");
            Call(w,"CancelRoute");
            stand(point);Call(w,"RefreshTravel");PumpPaper(panel);Call(w,"ViewStory");
            Check(panel.StoryPins.Length==1 && panel.Goal!=null && panel.Goal.Story!=null && panel.Goal.Distance(point)<.05,
                "local preview selects a separate landing and preserves story marker");
            var near=panel.Goal;var zone=near.Story;
            Check(Math.Sqrt(Math.Pow(near.X-zone.EventX,2)+Math.Pow(near.Y-zone.EventY,2))>zone.MarginRadius,"visible event buffer excludes the proposed landing");
            Render(w,Path.Combine(dest,"story.png"));
            panel.SheetPicker.SelectedIndex=panel.SheetPicker.Items.Count-1;
            Check(panel.Goal==null && !panel.ShowingPaper,"manual floor change clears an old story destination");
            stand(village);Call(w,"RefreshTravel");PumpPaper(panel);
            Check(((Spot)((ComboBox)Get(w,"marks")).SelectedItem)==mark && panel.Marks.Length==0,"foreign bookmark retained on empty local map");
            Call(w,"ReturnMark");
            Check(((Spot)Get(w,"pending"))==mark,"route queued to forest despite no main chests");
            Check(!((Button)Get(w,"returnButton")).IsEnabled && !((Button)Get(w,"storyGo")).IsEnabled,"pending travel disables duplicate actions");
            Render(w,Path.Combine(dest,"route.png"));
            live.ArmRoute(mark,live.Crosshair());
            Call(w,"CancelRoute");Check(restored() && ((List<Spot>)Get(w,"history")).Count==0,"cancel does not consume or add history");
            Call(w,"ReturnMark");live.ArmRoute(mark,live.Crosshair());
            Marshal.WriteInt64(state,0x1e10,0);
            var now=DateTime.UtcNow;
            Call(w,"CheckRoute",now);Check(live.Armed,"wait for game to consume temporary destination");
            Call(w,"CheckRoute",now.AddSeconds(2));
            Check(restored() && Get(w,"pending")==mark,"restore before a slow map has loaded");
            Call(w,"CheckRoute",now.AddSeconds(8));
            Check(Get(w,"pending")==mark,"stay pending while the origin is still current");
            stand(new Spot(0,"test","mp2303","",jungle.X+25,jungle.Y,50));
            Call(w,"CheckRoute",now.AddSeconds(9));
            Check(Get(w,"pending")==mark,"wrong coordinates in requested map do not confirm arrival");
            stand(jungle);Call(w,"CheckRoute",now.AddSeconds(11));
            Check(Get(w,"pending")==null && ((List<Spot>)Get(w,"history")).Single().Map=="mp1201","finish after delayed arrival and keep village return point");
            PumpPaper(panel);
            Render(w,Path.Combine(dest,"forest.png"));
            Call(w,"GoBack");
            Check(((Spot)Get(w,"pending")).Map=="mp1201","return to village can also be queued");
            Call(w,"CheckRoute",DateTime.UtcNow.AddMinutes(3));
            Check(Get(w,"pending")==null && ((List<Spot>)Get(w,"history")).Count==1,"timeout keeps return point");
            Call(w,"GoBack");Call(w,"CancelRoute");
            Check(((List<Spot>)Get(w,"history")).Count==1,"cancel keeps return point");
            for(int n=0;n<10;n++)Call(w,"RememberTrip",village,false);
            Check(((List<Spot>)Get(w,"history")).Count==8,"history size is bounded");
            stand(village);
            Marshal.WriteInt32(module,missionOffset,36);
            Marshal.Copy(new[]{28|(36<<16),-3,-1476,243,0,0,0,12,0},0,new IntPtr(icon+72),9);
            Call(w,"RefreshTravel");PumpPaper(panel);
            Call(w,"RefreshStory",true);
            Check(Refused(()=>live.ValidateRoute(jungle)) && (bool)Get(w,"pursuit") &&
                !((Button)Get(w,"returnButton")).IsEnabled && ((Button)Get(w,"storyGo")).IsEnabled,
                "village pursuit explains unavailable warps but keeps local quest usable");
            Call(w,"ShowIsland",true);
            world.Observe(true);world.Inspect(forestRoom,mark);
            WaitForWorld(world,()=>!world.loading && world.ground.ShowingPaper);
            Check(world.survey.Locked && !world.go.IsEnabled && world.go.Content.ToString()=="剧情限制","story restriction visible in island selection");
            Check(!world.recall.IsEnabled && world.recall.Content.ToString()=="剧情限制",
                "island toolbar directly explains an unavailable cross-map bookmark");
            world.Back();Call(w,"ShowIsland",false);
            Call(w,"ViewStory");
            Check(panel.Goal!=null && panel.Goal.Story!=null && panel.Goal.Map==village.Map,"village pursuit local approach");
            Render(w,Path.Combine(dest,"pursuit.png"));
            double wide=w.Width,high=w.Height;w.Width=1000;w.Height=680;w.UpdateLayout();
            Render(w,Path.Combine(dest,"compact.png"));
            w.Width=wide;w.Height=high;
            Marshal.WriteInt32(module,missionOffset,oldMission);
            Marshal.Copy(new int[18],0,new IntPtr(icon+72),18);
            Call(w,"RefreshStory",true);
            Check(panel.Goal==null && !(bool)Get(w,"pursuit"),"clear obsolete quest target and pursuit notice");
            Call(w,"ShowIsland",true);
            world.Observe(true);w.UpdateLayout();
            var typed=(TextBox)Get(w,"tagName");typed.Text="未完成的改名";
            int existing=((List<Spot>)Get(w,"bookmarks")).Count;
            world.record.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(((List<Spot>)Get(w,"bookmarks")).Count==existing+1 && ((Spot)Get(w,"selectedMark")).Map==village.Map &&
                typed.Text=="未完成的改名" && ((Spot)Get(w,"selectedMark")).Title!=typed.Text,"world capture does not consume hidden editor text");
            Check(((ComboBox)Get(world,"markList")).SelectedItem==Get(w,"selectedMark"),"world and local views share the new bookmark selection");
            Call(w,"ShowIsland",false);
            var pathFile=Path.Combine(cat.Root,@"Ys8-ModProject\equipment\locations.txt");
            File.AppendAllText(pathFile,"\nexternal update\n");
            string old=File.ReadAllText(pathFile);bool refused=false;
            try{Call(w,"CapturePlace");}catch(TargetInvocationException e){refused=e.InnerException is IOException;}
            Check(refused && File.ReadAllText(pathFile)==old,"do not overwrite external bookmark edits");
        }
        static void AdventureTests(LiveGear live,IslandSave source,byte[] initial,long location,string root){
            long addr=(long)Get(live,"module");
            long m=addr+0x500000;
            var engine=new IntPtr(addr);
            Field(live,"factor",1);
            var field=typeof(LiveGear).GetField("activeBonus",BindingFlags.Instance|BindingFlags.NonPublic);
            field.SetValue(live,Activator.CreateInstance(field.FieldType));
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
            var incense=Stock.ById[580];
            Check(incense.Minimum(0)==1 && incense.Minimum(3)==0 &&
                Stock.ById.Values.Where(s=>s.Id!=580).All(s=>s.Minimum(3)==1),"only held incense permits zero");
            live.SetStockCount(incense,3,live.StockCounts());
            var beforeClear=live.StockCounts();
            var markAt=new IntPtr(m+0x22c92+580/4);
            byte incenseMark=Marshal.ReadByte(markAt);
            Check(Refused(()=>live.SetStockCount(incense,-1,beforeClear)) &&
                Refused(()=>live.SetStockCount(incense,100,beforeClear)) &&
                Refused(()=>live.Give(new[]{incense},0,beforeClear)),"incense rejects invalid set and zero addition");
            live.SetStockCount(incense,0,beforeClear);
            var afterClear=live.StockCounts();
            Check(afterClear[580]==0 && beforeClear.All(x=>x.Key==580 || afterClear[x.Key]==x.Value)
                && Marshal.ReadByte(markAt)==incenseMark,"incense clear keeps all other counts and acquisition flags");
            Check(Refused(()=>live.SetStockCount(incense,1,beforeClear)),"incense rejects stale count");
            live.UndoWorkshop();
            Check(live.StockCounts()[580]==3 && Marshal.ReadByte(markAt)==incenseMark,"incense clear can be undone");
            live.SetStockCount(incense,0,live.StockCounts());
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
        static void WaitForWorld(Workshop.IslandDesk view,Func<bool> ready){
            var watch=Stopwatch.StartNew();
            while(!ready() && watch.ElapsedMilliseconds<8000){
                view.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.Background,new Action(()=>{}));
                System.Threading.Thread.Sleep(5);
            }
            if(!ready())throw new Exception("island loading timeout, detail="+view.detail+" loading="+view.loading+" source="+(view.survey!=null));
        }
        static void PumpPaper(MapPanel map){
            var watch=Stopwatch.StartNew();
            while(!map.ShowingPaper && map.Sheet!=null && watch.ElapsedMilliseconds<5000){
                map.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.Background,new Action(()=>{}));
                System.Threading.Thread.Sleep(4);
            }
            Check(map.ShowingPaper && map.Roads!=null,"load fitted game map for "+(map.Sheet==null?"terrain":map.Sheet.FileId));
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
