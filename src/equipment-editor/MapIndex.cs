using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Ys8Gear {
    // Identity comes from [MAP_SET], independently of whether this room has chests.
    internal sealed class AreaInfo {
        internal string Code,Title,Page,SceneToken;
        internal int Scene,PageId;
        internal bool Regular;
        internal static bool VisitKind(int kind){
            // Excludes quest, story and generated open-chest icons.
            return kind==1 || kind==2 || kind==3 || kind==5 || kind==6 || kind==7 || kind==8 ||
                kind==12 || kind==13 || kind==14 || kind==15 || kind==16 || kind==33 || kind==45;
        }
        internal bool Visited(byte[] markers){
            if(!Regular || markers.Length!=1600*36)return false;
            for(int i=0;i<markers.Length;i+=36){
                int kind=BitConverter.ToUInt16(markers,i);
                if(VisitKind(kind) && BitConverter.ToInt32(markers,i+28)==Scene &&
                   BitConverter.ToInt32(markers,i+12)==PageId)return true;
            }
            return false;
        }
    }

    internal sealed partial class MapIndex {
        readonly string root;
        readonly Dictionary<string,AreaInfo> loaded=new Dictionary<string,AreaInfo>();
        readonly Dictionary<string,int> scenes,pages;
        readonly Dictionary<string,string> names=new Dictionary<string,string>();
        List<Spot> places;
        internal List<Spot> Places{get{return places??(places=Spot.Points(root));}}
        static readonly Regex Code=new Regex(@"^mp[0-9]{4}[a-z0-9]*\z");
        static readonly Regex Header=new Regex(@"(?im)^\s*\[MAP_SET\]\s+(MN_\w+)\s+\S+\s+\S+\s+(PAGE_\w+)");
        static string Strip(string s){return Regex.Replace(s,@"//[^\r\n]*|/\*[\s\S]*?\*/","");}
        static Dictionary<string,int> Ordinals(string file,string start,string stop,string first="0"){
            var result=new Dictionary<string,int>();
            if(!File.Exists(file))return result;
            string s=Strip(File.ReadAllText(file,Encoding.ASCII));
            var match=Regex.Match(s,@"\b"+start+@"\s*=\s*"+first+@"\s*,([^{}]*)\b"+stop+@"\b");
            if(!match.Success)return result;
            foreach(string raw in match.Groups[1].Value.Split(',')){
                var token=raw.Trim();
                if(token.Length==0)continue;
                if(!Regex.IsMatch(token,@"^\w+$") || result.ContainsKey(token))return new Dictionary<string,int>();
                result.Add(token,result.Count+1);
            }
            return result;
        }
        internal MapIndex(string root){
            this.root=root;
            scenes=Ordinals(Path.Combine(root,@"inc\flag.h"),"MN_NONE","MN_MAX");
            pages=Ordinals(Path.Combine(root,@"inc\scr_inc.h"),"PAGE_FIELD","PAGE_MAX");
            string file=Path.Combine(root,@"text\ja\mapname.csv");
            if(File.Exists(file))foreach(var line in File.ReadLines(file)){
                var r=line.Split('\t');
                if(r.Length>1 && r[0].StartsWith("MN_") && r[1].Trim().Length>0)names[r[0].Trim()]=r[1].Trim();
            }
        }
        internal static bool IsCode(string map){return !string.IsNullOrEmpty(map) && Code.IsMatch(map);}
        // MAP_SET is near the start of every stock .arg. Avoid decoding and
        // stripping comments from hundreds of complete scene definitions.
        static Match SceneHeader(string path){
            using(var reader=new StreamReader(path,Encoding.ASCII,false,4096)){
                var head=new char[2048];int n=reader.ReadBlock(head,0,head.Length);
                string first=new string(head,0,n);
                var m=Header.Match(Strip(first));
                if(n<head.Length || (m.Success && m.Index+m.Length<n-1 &&
                    first.LastIndexOf("/*",StringComparison.Ordinal)<=first.LastIndexOf("*/",StringComparison.Ordinal)))return m;
                return Header.Match(Strip(first+reader.ReadToEnd()));
            }
        }
        internal AreaInfo Get(string map){lock(loaded)return ReadArea(map);}
        AreaInfo ReadArea(string map){
            if(!IsCode(map))throw new IOException("无法识别场景编号。");
            AreaInfo info;
            if(loaded.TryGetValue(map,out info))return info;
            info=new AreaInfo{Code=map,Title=map,Page=""};
            string path=Path.Combine(root,"map",map,map+".arg");
            if(File.Exists(path)){
                var m=SceneHeader(path);
                string token=m.Groups[1].Value,title;
                info.SceneToken=token;
                info.Page=m.Groups[2].Value;
                if(names.TryGetValue(token,out title))info.Title=title;
                if(map=="mp1201")info.Title="漂流村";
                if(scenes.TryGetValue(token,out info.Scene) && pages.TryGetValue(info.Page,out info.PageId)){
                    int village,forest;
                    info.Regular=map.Length==6 && token.EndsWith("_"+map,StringComparison.OrdinalIgnoreCase) &&
                        scenes.TryGetValue("MN_T_VILLAGE_MP1201",out village) && village==12 &&
                        pages.TryGetValue("PAGE_MP230x",out forest) && forest==261;
                }
            }
            loaded[map]=info;
            return info;
        }
    }
}
