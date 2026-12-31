using System;
using System.IO;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Web.Script.Serialization;
internal static class UpdaterTests {
    const string Asset="JoySpark-Setup-x64.exe";
    static string Url(string tag){return "https://github.com/hasanenises/joyspark/releases/download/"+tag+"/"+Asset;}
    static string Fixture(string tag,bool draft,bool pre,string url,string digest,long size,string state="uploaded",string name=Asset,bool duplicate=false) {
        var a=new Dictionary<string,object>{{"name",name},{"state",state},{"size",size},{"browser_download_url",url}};
        if(digest!=null)a.Add("digest",digest);
        object[] assets=duplicate?new object[]{a,a}:new object[]{a};
        return new JavaScriptSerializer().Serialize(new Dictionary<string,object>{{"tag_name",tag},{"draft",draft},{"prerelease",pre},{"assets",assets}});
    }
    static int Main(){
        Version current=new Version(0,2,0); string tag="v0.3.0", url=Url(tag), digest="sha256:"+new string('a',64);
        Func<string,bool> rejected=json=>JoySparkUpdater.ParseRelease(json,current)==null;
        var good=JoySparkUpdater.ParseRelease(Fixture(tag,false,false,url,digest,100),current);
        if(good==null||!good.Version.Equals(new Version(0,3,0))||good.Url.AbsoluteUri!=url||good.Size!=100)return 1;
        if(!rejected(Fixture(tag,true,false,url,digest,100)))return 2;
        if(!rejected(Fixture(tag,false,true,url,digest,100)))return 3;
        if(!rejected(Fixture(tag,false,false,url,null,100)))return 4;
        if(!rejected(Fixture(tag,false,false,"https://evil.example/setup.exe",digest,100)))return 5;
        if(!rejected(Fixture(tag,false,false,url,"sha256:abc",100)))return 6;
        if(!rejected(Fixture(tag,false,false,url,digest,0)))return 7;
        if(!rejected(Fixture(tag,false,false,url,digest,256L*1024*1024+1)))return 8;
        if(!rejected(Fixture("v0.2.0",false,false,Url("v0.2.0"),digest,100)))return 9;
        if(!rejected(Fixture("v0.1.9",false,false,Url("v0.1.9"),digest,100)))return 10;
        if(!rejected(Fixture("v0.3.0-beta",false,false,Url("v0.3.0-beta"),digest,100)))return 11;
        if(!rejected(Fixture(tag,false,false,url,digest,100,"new")))return 12;
        if(!rejected(Fixture(tag,false,false,url,digest,100,"uploaded","other.exe")))return 13;
        if(!rejected(Fixture(tag,false,false,url,digest,100,"uploaded",Asset,true)))return 14;
        if(!JoySparkUpdater.IsAssetRedirect(new Uri("https://release-assets.githubusercontent.com/example")))return 15;
        if(!JoySparkUpdater.IsAssetRedirect(new Uri("https://objects.githubusercontent.com/example")))return 16;
        if(JoySparkUpdater.IsAssetRedirect(new Uri("http://release-assets.githubusercontent.com/example")))return 17;
        if(JoySparkUpdater.IsAssetRedirect(new Uri("https://release-assets.githubusercontent.com.evil.example/example")))return 18;
        if(JoySparkUpdater.IsAssetRedirect(new Uri("https://user@release-assets.githubusercontent.com/example")))return 19;
        if(!rejected("not json"))return 20;
        if(JoySparkUpdater.ParseRelease(Fixture(tag,false,false,url,digest,100),null)!=null)return 21;
        string path=Path.Combine(Path.GetTempPath(),"JoySpark-Update-Test-"+Guid.NewGuid().ToString("N"));
        try {
            byte[] bytes={1,2,3}; string hash;
            using(var sha=SHA256.Create())hash=BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();
            File.WriteAllBytes(path,bytes);
            var info=new JoySparkUpdateInfo(new Version(0,3,0),new Uri(url),3,hash);
            if(!JoySparkUpdater.Verify(path,info))return 22;
            File.WriteAllBytes(path,new byte[]{1,2,4});if(JoySparkUpdater.Verify(path,info))return 23;
            File.WriteAllBytes(path,new byte[]{1,2});if(JoySparkUpdater.Verify(path,info))return 24;
            if(JoySparkUpdater.IsAssetRedirect(new Uri("https://release-assets.githubusercontent.com:444/example")))return 25;
            JoySparkUpdater.Cleanup(path);if(!File.Exists(path))return 26;
        }finally{if(File.Exists(path))File.Delete(path);}
        Console.WriteLine("Updater version, release provenance, redirect and integrity checks passed.");return 0;
    }
}
