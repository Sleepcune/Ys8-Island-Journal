// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml;
namespace Ys8Gear {
 internal static class MaintenanceTests {
    static int checks;
    static void Assert(bool ok,string name){
        if(!ok)throw new Exception(name);
        Console.WriteLine("PASS "+name);checks++;
    }
    static string Keys(int[] a){return string.Join("\n",a);}
    static byte[] Package(int revision,string extra){
        using(var ms=new MemoryStream()){
            using(var z=new ZipArchive(ms,ZipArchiveMode.Create,true)){
                foreach(string name in Upgrade.Files){
                    if(name=="LICENSE" && extra=="missing")continue;
                    string actual=name=="LICENSE" && extra=="escape"?"../bad":name;
                    using(var writer=new StreamWriter(z.CreateEntry(Upgrade.Prefix+revision+"/"+actual).Open()))
                        writer.Write(name=="hotkeys.txt"?Keys(BindingKeys.Factory()):"stub");
                }
            }
            return ms.ToArray();
        }
    }
    static void Reject(Action action,string label){
        try{action();}catch(InvalidDataException){Assert(true,label);return;}
        throw new Exception("accepted "+label);
    }
    static void CheckUpgrade(string tmp){
        string file,sha;
        string manifest=new string('a',64)+"  Ys8-Island-Journal-R49.zip\n";
        Assert(Upgrade.Manifest(manifest+new string('b',64)+"  Ys8-Island-Journal-R49-source.zip\n",48,out file,out sha)==49 && file.EndsWith("R49.zip"),"binary selection");
        Reject(()=>Upgrade.Manifest(manifest,49,out file,out sha),"no downgrade");
        Reject(()=>Upgrade.Manifest(manifest+manifest,48,out file,out sha),"ambiguous manifest");
        Reject(()=>Upgrade.Manifest(manifest.Replace("R49","../R49"),48,out file,out sha),"manifest traversal");
        Assert(!Upgrade.Trusted(new Uri("https://github.com.invalid/file")) && !Upgrade.Trusted(new Uri("http://github.com/")),"redirect bound");
        Assert(Upgrade.Trusted(new Uri("https://release-assets.githubusercontent.com/a")),"release host");
        string old=Directory.CreateDirectory(Path.Combine(tmp,Upgrade.Prefix+48)).FullName;
        var dir=Upgrade.Sibling(old,49);
        var keys=BindingKeys.Factory();keys[1]=65;
        foreach(string item in Upgrade.Files)File.WriteAllText(Path.Combine(old,item),item=="hotkeys.txt"?Keys(keys):"fixture");
        var zip=Package(49,null);
        Reject(()=>Upgrade.Prepare(old,48,49,zip,new string('0',64)),"checksum mismatch");
        foreach(string kind in new[]{"escape","missing"}){
            var bad=Package(49,kind);
            Reject(()=>Upgrade.Prepare(old,48,49,bad,Upgrade.Digest(bad)),kind);
        }
        Assert(!Directory.Exists(dir) && !File.Exists(Path.Combine(tmp,"bad")),"no partial install");
        Upgrade.Prepare(old,48,49,zip,Upgrade.Digest(zip));
        Assert(Upgrade.ReadKeys(dir).SequenceEqual(keys) && Upgrade.ReadKeys(old).SequenceEqual(keys),"custom mapping retained");
        Assert(Upgrade.Standard(old,48) && Upgrade.Standard(dir,49),"standard version folders");
        Reject(()=>Upgrade.Prepare(old,48,49,zip,Upgrade.Digest(zip)),"never overwrite");
        File.WriteAllText(Path.Combine(old,"personal.txt"),"keep");
        Assert(!Upgrade.Standard(old,48),"personal files block cleanup");
        Assert(!Upgrade.Standard(old,47),"wrong version blocked");
    }
    static void Test(string tmp){
        CheckUpgrade(Path.Combine(tmp,"install"));
        var options=ReleaseOptions.Read(tmp);
        Assert(options.Encode()=="111","automatic by default");
        var newer=new PublicRelease{Tag="v2.0.0-rc.7",Preview=true};
        Assert(options.Offer(newer),"preview notification");
        var skip=Path.Combine(tmp,ReleaseOptions.SkipFile);
        File.WriteAllText(skip,newer.Tag);
        var suppressed=ReleaseOptions.Read(tmp);
        Assert(!suppressed.Offer(newer),"remember exact tag");
        Assert(suppressed.Offer(new PublicRelease{Tag="v2.0.0-rc.8",Preview=true}),"next rc still offered");
        Assert(suppressed.Offer(new PublicRelease{Tag="v2.0.0"}),"stable after skipped rc");
        File.WriteAllText(skip,"");
        Assert(ReleaseOptions.Read(tmp).Offer(newer),"restore prompt");
        File.WriteAllText(skip,"../../not-a-tag");
        Assert(ReleaseOptions.Read(tmp).Skipped=="","invalid skip ignored");
        File.WriteAllText(skip,PublicRelease.Current);
        Assert(ReleaseOptions.Read(tmp).Skipped=="","obsolete skip ignored");
        var parsed=PublicRelease.Select("[{\"tag_name\":\"v2.0.0\",\"name\":\"海岛手记 R99 · 更新\",\"body\":\"## R99 公开测试版\\n- **启动**更快\\n- 支持[跳过](https://example.org)\\n- 可恢复提醒\\n## 下载与升级\\n安装步骤\"}]",true);
        Assert(parsed.Heading=="R99" && parsed.Summary=="启动更快\n支持跳过\n可恢复提醒","clean markdown and limit to three changes");
        var feed=PublicRelease.Feed("<feed xmlns='http://www.w3.org/2005/Atom'><entry><title>海岛手记 R99</title><link href='"+PublicRelease.Project+"/releases/tag/v2.0.0'/><content type='html'>&lt;h2&gt;R99 公开测试版&lt;/h2&gt;&lt;li&gt;启动更快&lt;/li&gt;&lt;li&gt;支持跳过&lt;/li&gt;&lt;li&gt;可恢复提醒&lt;/li&gt;</content></entry></feed>",true);
        Assert(parsed.Summary==feed.Summary && parsed.Heading==feed.Heading,"feed and API match");
        Assert(PublicRelease.Describe("v2.0.0",false,"","",false).Summary.Length>0,"empty notes fallback");
        Assert(PublicRelease.Describe("v2.0.0",false,null,new string('X',900),false).Summary.Length<80,"bound long notes");
        Assert(PublicRelease.Describe("v2.0.0",false,null,"<script>hidden</script><p>one &amp; two</p>",true).Summary=="one & two","ignore active markup");
        Assert(!options.Offer(null),"empty feed silent");
        Assert(!options.Offer(new PublicRelease{Tag=PublicRelease.Current}),"current silent");
        Assert(!options.Offer(new PublicRelease{Tag="v0.1.0"}),"old silent");
        string prefs=Path.Combine(tmp,ReleaseOptions.FileName);
        File.WriteAllText(prefs,"100");
        options=ReleaseOptions.Read(tmp);
        Assert(!options.Offer(newer) && !options.Recycle,"stable filter and keep old");
        Assert(options.Offer(new PublicRelease{Tag="v2.0.0"}),"stable notice");
        File.WriteAllText(prefs,"011");
        Assert(!ReleaseOptions.Read(tmp).Offer(newer),"disabled");
        File.WriteAllText(prefs,"invalid");
        Assert(ReleaseOptions.Read(tmp).Encode()=="000","bad preferences conservative");
        Assert(PublicRelease.Compare("v1.10.0","v1.9.9")>0,"numeric version");
        Assert(PublicRelease.Compare("v1.0.0","v1.0.0-rc.12")>0,"stable release");
        Assert(PublicRelease.Compare("v1.0.0-rc.10","v1.0.0-rc.9")>0,"numeric rc");
        string json="[{\"tag_name\":\"v9.0.0\",\"draft\":true},{\"tag_name\":\"v1.1.0-rc.2\"},{\"tag_name\":\"v4.0.0\",\"prerelease\":true},{\"tag_name\":\"v1.0.0\"},{\"tag_name\":\"v2.0.0/../\"}]";
        Assert(PublicRelease.Select(json,false).Tag=="v1.0.0","stable filter and malformed tag");
        Assert(PublicRelease.Select(json,true).Tag=="v4.0.0","previews");
        Assert(PublicRelease.Select("[]",false)==null,"empty list");
        string atom="<feed xmlns='http://www.w3.org/2005/Atom'><entry><link href='https://example.org/v9.0.0'/></entry><entry><link href='"+PublicRelease.Project+"/releases/tag/v1.0.0-rc.3'/></entry></feed>";
        Assert(PublicRelease.Feed(atom,true).Tag=="v1.0.0-rc.3","feed allowlist");
        Assert(PublicRelease.Feed(atom,false)==null,"feed stable only");
        bool blocked=false;try{PublicRelease.Feed("<!DOCTYPE feed>"+atom,true);}catch(XmlException){blocked=true;}
        Assert(blocked,"reject DTD");
        int[] defaults=BindingKeys.Factory(),old=BindingKeys.Factory();
        old[1]=65;
        foreach(var n in new[]{8,18,19,25})Assert(BindingKeys.Validated(Keys(old.Take(n).ToArray())).SequenceEqual(old),"legacy "+n);
        Assert(BindingKeys.Validated("17 65 65 0 0 0 0 0")==null,"duplicate");
        Assert(BindingKeys.Validated("17 113 0 0 0 0 0 0")[8]==0,"legacy collision");
        var current=Directory.CreateDirectory(Path.Combine(tmp,"new")).FullName;
        var file=Path.Combine(current,"hotkeys.txt");
        File.WriteAllText(file,Keys(defaults));
        foreach(int id in new[]{45,46}){
            string p=Directory.CreateDirectory(Path.Combine(tmp,"伊苏8修改器-R"+id)).FullName;
            File.WriteAllText(Path.Combine(p,"伊苏8修改器.exe"),"");
            File.WriteAllText(Path.Combine(p,"hotkeys.txt"),id==46?"broken":Keys(old));
        }
        var tr=new KeyTransfer(current);
        Assert(tr.Available().SequenceEqual(new[]{45}),"skip damaged source");
        tr.FirstStart();
        Assert(KeyTransfer.TryRead(file).SequenceEqual(old) && tr.CanRestore,"first import");
        tr.Import(0,true,false);
        Assert(KeyTransfer.TryRead(file).SequenceEqual(defaults) && !tr.CanRestore,"undo");
        tr.FirstStart();
        Assert(KeyTransfer.TryRead(file).SequenceEqual(defaults),"only once");
        foreach(string item in new[]{"broken",Keys(old).Replace("65","66")}){
            var p=Directory.CreateDirectory(Path.Combine(tmp,Guid.NewGuid().ToString("N"))).FullName;
            File.WriteAllText(Path.Combine(p,"hotkeys.txt"),item);
            new KeyTransfer(p).FirstStart();
            Assert(File.ReadAllText(Path.Combine(p,"hotkeys.txt"))==item,"preserve existing");
        }
        string status;
        var report=Workshop.Diagnostic(tmp,current,false,false,false,out status);
        Assert(!report.Contains(tmp) && !report.Contains(Path.GetFileName(tmp)) && !report.Contains(Keys(defaults)) && report.Contains(PublicRelease.Current),"diagnostic boundaries");
    }
    static int Main(){
        var tmp=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"Ys8Check-"+Guid.NewGuid().ToString("N"))).FullName;
        try{Test(tmp);Console.WriteLine("Maintenance checks: "+checks);return 0;}
        catch(Exception e){Console.Error.WriteLine(e.Message);return 1;}
        finally{
            for(int i=0;Directory.Exists(tmp);i++){
                try{Directory.Delete(tmp,true);break;}
                catch(IOException){if(i>=8)throw;}
                catch(UnauthorizedAccessException){if(i>=8)throw;}
                System.Threading.Thread.Sleep(100+i*100);
            }
        }
    }
 }
}
