// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Xml;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace Ys8Gear {
 internal sealed class PublicRelease {
    internal const string Project="https://github.com/Sleepcune/Ys8-Island-Journal";
    internal const string Current="v1.0.0-rc.11";
    internal const int Revision=56;
    internal string Tag,Summary;
    internal bool Preview;
    internal string Page{get{return Project+"/releases/tag/"+Tag;}}
    internal sealed class Entry {
        public string tag_name {get;set;}
        public bool draft {get;set;}
        public bool prerelease {get;set;}
        public string body {get;set;}
        public string name {get;set;}
    }
    static readonly Regex VersionForm=new Regex(@"\Av(0|[1-9][0-9]{0,7})\.(0|[1-9][0-9]{0,7})\.(0|[1-9][0-9]{0,7})(?:-(alpha|beta|rc)\.(0|[1-9][0-9]{0,7}))?\z",RegexOptions.CultureInvariant);
    static int[] Parts(string tag){
        var m=VersionForm.Match(tag??"");
        if(!m.Success)return null;
        var a=m.Groups;
        return new[]{int.Parse(a[1].Value),int.Parse(a[2].Value),int.Parse(a[3].Value),
            Array.IndexOf(new[]{"alpha","beta","rc",""},a[4].Value),a[5].Success?int.Parse(a[5].Value):0};
    }
    internal static int Compare(string a,string b){
        int[] x=Parts(a),y=Parts(b);
        if(x==null || y==null)throw new FormatException();
        for(int i=0;i<x.Length;i++)if(x[i]!=y[i])return x[i].CompareTo(y[i]);
        return 0;
    }
    internal string Heading;
    internal static bool ValidTag(string tag){return Parts(tag)!=null;}
    static string Clean(string s){
        string line=Regex.Replace(s,@"<[^>\r\n]{1,1024}>"," ");
        line=WebUtility.HtmlDecode(line);
        line=Regex.Replace(line,@"!?\[([^\]]{1,300})\]\([^)]{1,1000}\)","$1");
        line=Regex.Replace(line,@"https?://\S+","");
        line=Regex.Replace(line,@"[\u200b-\u200f\u202a-\u202e\u2066-\u2069]","");
        line=Regex.Replace(line.Replace("**","").Replace("__","").Replace("\u0060",""),@"\s+"," ").Trim();
        return Regex.Replace(line,@"^(?:[#>*•+\-\s]+|\d{1,2}\.\s+)","").Trim();
    }
    internal static PublicRelease Describe(string tag,bool preview,string title,string body,bool html){
        string raw=body??"";
        if(raw.Length>16384)raw=raw.Substring(0,16384);
        string label=Clean((title??"").Substring(0,Math.Min(160,(title??"").Length)));
        var rev=Regex.Match(label+" "+raw.Substring(0,Math.Min(120,raw.Length)),@"\bR[1-9]\d{0,5}\b");
        var info=new PublicRelease{Tag=tag,Preview=preview,Heading=rev.Success?rev.Value:tag};
        if(html){
            raw=Regex.Replace(raw,@"(?is)<(style|script|pre)\b[^>]*>.*?</\1>","");
            raw=Regex.Replace(raw,@"(?i)</(?:li|p|div|h[1-6])>|<br\s*/?>","\n");
        }
        var lines=new List<string>();
        foreach(string part in raw.Split('\n')){
            string line=Clean(part);
            if(line.Length==0 || line==label || line==tag)continue;
            if(Regex.IsMatch(line,@"^(?:海岛手记\s*)?R\d+\s*(?:公开测试版|正式版|测试版|版本更新)?$|^(?:本次更新|更新内容|更新亮点|主要改动|新功能|What's new)[：:]?$",RegexOptions.IgnoreCase))continue;
            if(Regex.IsMatch(line,@"^(?:下载与升级|如何安装|安装与升级|适用 Windows|从 R\d+ 升级|项目自有|完整源码|SHA256SUMS|已知限制|升级方法|安装说明|兼容性说明|R\d+ 及更早版本)"))break;
            foreach(var segment in line.Length>54?Regex.Split(line,@"(?<=[。！？])"):new[]{line}){
                string sentence=segment.Trim();
                if(sentence.Length<2 || lines.Contains(sentence))continue;
                if(sentence.Length>78){
                    int cut=sentence.LastIndexOfAny(new[]{'。','，','；',' '},74);
                    sentence=sentence.Substring(0,cut>=34?cut:74).TrimEnd('，','。')+"…";
                }
                lines.Add(sentence);
                if(lines.Count==3)break;
            }
            if(lines.Count==3)break;
        }
        if(lines.Count==0){
            string fallback=Regex.Replace(label,@"^(?:海岛手记\s*)?R\d+\s*[·\-\s]*","").Trim();
            lines.Add(fallback.Length>1 && fallback!=tag && fallback.Length<=78?fallback:"此版本没有简短说明，可在发布页查看详情。");
        }
        info.Summary=string.Join("\n",lines);
        return info;
    }
    internal static PublicRelease Select(string json,bool preview){
        var list=new JavaScriptSerializer{MaxJsonLength=2097152,RecursionLimit=36}.Deserialize<Entry[]>(json);
        if(list==null)throw new InvalidDataException();
        PublicRelease best=null;
        foreach(var item in list){
            if(item==null || item.draft || Parts(item.tag_name)==null)continue;
            bool test=item.prerelease || item.tag_name.Contains("-");
            if(!preview && test)continue;
            if(best!=null && Compare(best.Tag,item.tag_name)>=0)continue;
            best=Describe(item.tag_name,test,item.name,item.body,false);
        }
        return best;
    }
    internal static PublicRelease Feed(string xml,bool preview){
        const string atom="http://www.w3.org/2005/Atom";
        string prefix=Project+"/releases/tag/";
        var document=new XmlDocument{XmlResolver=null};
        var settings=new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=2097152};
        using(var reader=XmlReader.Create(new StringReader(xml),settings))document.Load(reader);
        if(document.DocumentElement.LocalName!="feed" || document.DocumentElement.NamespaceURI!=atom)throw new InvalidDataException();
        PublicRelease best=null;
        foreach(XmlElement entry in document.GetElementsByTagName("entry",atom)){
            var link=entry["link",atom];
            if(link==null)continue;
            string url=link.GetAttribute("href");
            if(!url.StartsWith(prefix,StringComparison.Ordinal))continue;
            var tag=url.Substring(prefix.Length);
            if(Parts(tag)==null || (!preview && tag.Contains("-")) || (best!=null && Compare(tag,best.Tag)<=0))continue;
            var title=entry["title",atom];
            var content=entry["content",atom]??entry["summary",atom];
            best=Describe(tag,tag.Contains("-"),title==null?null:title.InnerText,content==null?null:content.InnerText,true);
        }
        return best;
    }
    internal static PublicRelease Fetch(bool preview,bool background=false){
        try{return Select(Download("https://api.github.com/repos/Sleepcune/Ys8-Island-Journal/releases?per_page="+(background?"10":"100"),"application/vnd.github+json"),preview);}
        catch(WebException ex){
            using(var response=ex.Response as HttpWebResponse){
                if(response!=null && (int)response.StatusCode!=403 && (int)response.StatusCode!=429 && (int)response.StatusCode<500)throw;
            }
        }
        var release=Feed(Download(Project+"/releases.atom","application/atom+xml"),preview);
        if(release==null && preview)throw new InvalidDataException();
        return release;
    }
    static string Download(string url,string accept){
        if((int)ServicePointManager.SecurityProtocol!=0)ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
        var request=(HttpWebRequest)WebRequest.Create(url);
        request.UserAgent="Ys8-Island-Journal/51";
        request.Accept=accept;
        request.AllowAutoRedirect=false;
        request.Timeout=9000;request.ReadWriteTimeout=9000;
        request.AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate;
        using(var response=(HttpWebResponse)request.GetResponse()){
            if(response.StatusCode!=HttpStatusCode.OK)throw new IOException();
            using(var stream=response.GetResponseStream())
            using(var ms=new MemoryStream()){
                byte[] buf=new byte[16384];int n;
                while((n=stream.Read(buf,0,buf.Length))>0){
                    if(ms.Length+n>2097152)throw new InvalidDataException();
                    ms.Write(buf,0,n);
                }
                return Encoding.UTF8.GetString(ms.ToArray());
            }
        }
    }
 }
 internal sealed class KeyTransfer {
    internal readonly string Folder;
    internal static readonly string AppDir=AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
    internal KeyTransfer(string folder){Folder=Path.GetFullPath(folder).TrimEnd('\\');}
    string Keys{get{return Path.Combine(Folder,"hotkeys.txt");}}
    string Old{get{return Path.Combine(Folder,"hotkeys.previous.txt");}}
    string Marker{get{return Path.Combine(Folder,"migration-r"+PublicRelease.Revision+".txt");}}
    internal bool CanRestore{get{return TryRead(Old)!=null;}}
    static bool Linked(string path){return (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0;}
    internal static int[] TryRead(string file){
        try{
            if(!File.Exists(file) || Linked(file) || new FileInfo(file).Length>4096)return null;
            return BindingKeys.Validated(File.ReadAllText(file));
        }catch(IOException){return null;}catch(UnauthorizedAccessException){return null;}
    }
    string Previous(int id){
        if(id<1 || id>=PublicRelease.Revision)throw new InvalidDataException();
        return Path.Combine(Directory.GetParent(Folder).FullName,"伊苏8修改器-R"+id);
    }
    int[] OldKeys(int id){
        var dir=Previous(id);
        if(!Directory.Exists(dir) || Linked(dir) || string.Equals(dir,Folder,StringComparison.OrdinalIgnoreCase) ||
           !File.Exists(Path.Combine(dir,"伊苏8修改器.exe")))return null;
        return TryRead(Path.Combine(dir,"hotkeys.txt"));
    }
    internal int[] Available(){
        var found=new List<int>();
        for(int i=PublicRelease.Revision-1;i>0;i--)try{if(OldKeys(i)!=null)found.Add(i);}catch(IOException){}catch(UnauthorizedAccessException){}
        return found.ToArray();
    }
    static void Atomic(string file,string[] data){
        if(File.Exists(file) && Linked(file))throw new IOException("检测到链接文件，未改动配置。");
        string tmp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            File.WriteAllLines(tmp,data,Encoding.ASCII);
            if(File.Exists(file))File.Replace(tmp,file,null);else File.Move(tmp,file);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    internal void Import(int id,bool restore,bool automatic){
        var before=TryRead(Keys);
        if(File.Exists(Keys) && before==null)throw new IOException("当前快捷键格式异常，保留原文件。请先在快捷键页保存有效设置。");
        if(automatic && before!=null && !before.SequenceEqual(BindingKeys.Factory()))throw new IOException("已保留自定义键位。");
        int[] next=restore?TryRead(Old):OldKeys(id);
        if(next==null)throw new IOException("旧版快捷键无效或文件已变化。");
        if(!restore)Atomic(Old,(before??BindingKeys.Factory()).Select(x=>x.ToString()).ToArray());
        Atomic(Keys,next.Select(x=>x.ToString()).ToArray());
        Atomic(Marker,new[]{restore?"restored":"R"+id});
        if(restore && File.Exists(Old) && !Linked(Old))File.Delete(Old);
    }
    internal string Status(){
        try{
            if(!File.Exists(Marker) || Linked(Marker) || new FileInfo(Marker).Length>32)return "本版未导入";
            var value=File.ReadAllText(Marker).Trim();
            if(Regex.IsMatch(value,@"\AR[0-9]{1,2}\z"))return "已从 "+value+" 导入";
            if(value=="restored")return "已撤销导入";
            if(value=="custom")return "已保留本版键位";
            if(value=="invalid")return "键位异常，未覆盖";
        }catch(IOException){}catch(UnauthorizedAccessException){}
        return "使用本版键位";
    }
    internal static string StartupWarning="";
    internal void FirstStart(){
        if(File.Exists(Marker))return;
        var before=TryRead(Keys);
        if(File.Exists(Keys) && before==null){Atomic(Marker,new[]{"invalid"});return;}
        if(before!=null && !before.SequenceEqual(BindingKeys.Factory())){Atomic(Marker,new[]{"custom"});return;}
        int source=Available().FirstOrDefault();
        if(source>0)Import(source,false,true);
        else Atomic(Marker,new[]{"none"});
    }
    internal static void Start(){
        try{new KeyTransfer(AppDir).FirstStart();}
        catch(Exception){StartupWarning="自动迁移未完成，请检查文件夹权限。";}
    }
 }
}
