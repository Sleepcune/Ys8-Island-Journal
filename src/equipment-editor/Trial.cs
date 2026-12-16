using System;
using System.IO;
using System.Diagnostics;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;

namespace Ys8Gear {
    public sealed partial class LiveGear {
        // Read only. SF_TIMEATK, SF_TIMEATK_RUSH and GF_TIMEATK_STAGENO in inc/flag.h.
        internal int TrialStage(out bool rush){
            rush=false;
            if(!Alive)return 0;
            var world=Pointer(module+EngineRva);
            if(world==0 || world!=engine)return 0;
            long flags=world+0x2c6a10;
            if(Num(flags+456*4)!=1)return 0;
            int stage=Num(flags+6972*4);
            rush=Num(flags+554*4)==1;
            return Pointer(module+EngineRva)==world && stage>=2 && stage<=42?stage:0;
        }
    }

    internal sealed class TrialRun {
        internal static readonly int[] Starts={0,8,17,33,0},Lengths={8,9,16,7,40};
        internal readonly Stopwatch Watch=new Stopwatch();
        internal readonly List<TimeSpan> Times=new List<TimeSpan>();
        internal readonly string[] Names;
        internal readonly int[] Ids;
        internal readonly int Gate;
        internal bool Active,Failed;
        bool observed;
        internal bool Complete{get{return Times.Count==Names.Length;}}
        internal int Index{get{return Times.Count;}}
        internal TrialRun(string root,int gate,int boss=-1){
            Gate=gate;
            var rows=File.ReadLines(Path.Combine(root,@"text\ja\timeatk.csv")).Where(x=>x.StartsWith("TIMEATK_MONS_") &&
                !x.StartsWith("TIMEATK_MONS_BOSSRUSH")).Select(x=>x.Split('\t')).ToArray();
            var enums=File.ReadLines(Path.Combine(root,@"inc\scr_inc.h"),System.Text.Encoding.ASCII)
                .Select(l=>l.Trim().Split(',')[0].Trim()).Where(l=>l.StartsWith("TIMEATK_MONS_") && !l.Contains("=")).ToList();
            if(rows.Length!=40 || rows.Any(l=>l.Length<2) || enums.IndexOf("TIMEATK_MONS_NULL")!=0 ||
                enums.IndexOf("TIMEATK_MONS_BOSSRUSH")!=35)throw new IOException("计时战表与当前版本不符。");
            if(boss>=40 || boss< -1)throw new ArgumentOutOfRangeException("boss");
            var seq=boss<0?rows.Skip(Starts[gate]).Take(Lengths[gate]).ToArray():rows.Skip(boss).Take(1).ToArray();
            Names=seq.Select(l=>l[1].Trim()).ToArray();
            Ids=seq.Select(l=>enums.IndexOf(l[0].Trim())).ToArray();
            if(Ids.Any(id=>id<2 || id>42 || id==35) || Ids.Distinct().Count()!=Names.Length)throw new IOException("未识别的试炼场次。");
        }
        internal TrialRun(TrialRun catalog,int[] order){
            if(order==null || order.Length<2 || order.Length>40 || order.Distinct().Count()!=order.Length ||
               order.Any(i=>i<0 || i>=catalog.Ids.Length))throw new IOException("请选择 2 至 40 个不同的首领。");
            Gate=4;Names=order.Select(i=>catalog.Names[i]).ToArray();Ids=order.Select(i=>catalog.Ids[i]).ToArray();
        }
        internal void Begin(){Times.Clear();Failed=false;observed=false;Active=true;Watch.Restart();}
        internal void Fail(){if(!Active)return;Watch.Stop();Failed=true;Active=false;observed=false;}
        internal void Pass(){
            if(!Active || Complete)return;
            Times.Add(Watch.Elapsed);observed=false;
            if(Complete){Watch.Stop();Active=false;}
        }
        internal bool Observe(int stage,bool rush){
            if(!Active || !rush || stage<=0 || stage==35)return false;
            if(stage==Ids[Index]){observed=true;return false;}
            // Advancing within a native streak is the only automatic split.
            // No credit on a menu transition, a retry, a skipped stage or the final fight.
            if(observed && Index+1<Ids.Length && stage==Ids[Index+1]){
                Pass();observed=true;return true;
            }
            observed=false;return false;
        }
        internal void Forget(){observed=false;}
    }

    internal sealed partial class Workshop {
        TrialWindow trials;
        void OpenTrials(){SelectPage(9);}
    }
}
