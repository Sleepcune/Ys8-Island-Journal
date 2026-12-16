// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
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
    static void Test(string tmp){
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
        finally{Directory.Delete(tmp,true);}
    }
 }
}
