using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
namespace Ys8Gear {
    internal sealed class ShoreIndex {
        readonly Dictionary<FishingWater,Spot> safe=new Dictionary<FishingWater,Spot>();
        internal bool Includes(FishingWater w){return safe.ContainsKey(w);}
        internal int Count{get{return safe.Count;}}
        internal Spot Get(FishingWater water){Spot p;return safe.TryGetValue(water,out p)?p:null;}
        // Keep the small result, not 87 maps. Background checks never evict
        // the two surfaces being previewed in the UI.
        internal static ShoreIndex Scan(FieldCatalog book,Func<string,List<FloorFace>> load,CancellationToken stop){
            var result=new ShoreIndex();
            foreach(var room in book.Waters.GroupBy(w=>w.Center.Map)){
                stop.ThrowIfCancellationRequested();
                List<FloorFace> mesh;
                try{mesh=load(room.Key);}
                catch(IOException){continue;}
                catch(InvalidDataException){continue;}
                catch(UnauthorizedAccessException){continue;}
                foreach(var w in room){
                    stop.ThrowIfCancellationRequested();
                    try{
                        var bank=FieldLanding.Find(w.Center,w,mesh);
                        if(bank!=null)result.safe[w]=bank;
                    }catch(IOException){}
                }
            }
            return result;
        }
    }
    internal sealed partial class Workshop {
        internal sealed partial class FieldDesk {
            readonly CheckBox shore=Check("有岸边");
            ShoreIndex banks;
            CancellationTokenSource checking;
            void CancelBanks(){
                var task=checking;checking=null;
                if(task!=null)task.Cancel();
            }
            async void CheckBanks(){
                if(checking!=null || book==null || !active)return;
                var source=checking=new CancellationTokenSource();
                string root=host.catalog.Root;
                try{
                    var list=await Task.Run(()=>ShoreIndex.Scan(book,mapCode=>Terrain.Load(root,mapCode),source.Token));
                    if(checking!=source || !active)return;
                    banks=list;
                    if(mode==0 && shore.IsChecked==true)RenderRows();
                }catch(OperationCanceledException){}
                catch(Exception ex){
                    if(checking!=source)return;
                    shore.IsChecked=false;RenderRows();host.Say("无法核对全部岸边。"+ex.Message,true);
                }finally{
                    if(checking==source)checking=null;
                    source.Dispose();
                }
            }
        }
    }
}
