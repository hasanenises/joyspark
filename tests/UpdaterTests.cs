using System;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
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
    // Optional live verification is separate from deterministic CI tests.
    // Reads the actual official latest release and downloads only to an
    // isolated temporary path. Never executes or installs the asset.
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern SafeFileHandle CreateFileW(string name,uint access,uint share,IntPtr security,uint disposition,uint flags,IntPtr template);
    static string ReadZone(string path){
        using(var handle=CreateFileW(path+":Zone.Identifier",0x80000000,7,IntPtr.Zero,3,0x80,IntPtr.Zero)){
            if(handle.IsInvalid)return "";
            using(var stream=new FileStream(handle,FileAccess.Read))using(var reader=new StreamReader(stream))return reader.ReadToEnd();
        }
    }
    static int Live(){
        var originalValidator=ServicePointManager.ServerCertificateValidationCallback;
        if(originalValidator!=null)return 40;
        Console.WriteLine("Prior process protocol: "+ServicePointManager.SecurityProtocol);
        var update=JoySparkUpdater.Check(new Version(0,2,2));
        if(update==null||update.Version.CompareTo(new Version(0,2,6))<0)return 41;
        if(ServicePointManager.SecurityProtocol!=SecurityProtocolType.Tls12||ServicePointManager.ServerCertificateValidationCallback!=originalValidator)return 42;
        if(JoySparkUpdater.Check(update.Version)!=null)return 43;
        Console.WriteLine("Live official latest: "+update.Version+" size="+update.Size+" SHA256="+update.Sha256+" protocol="+ServicePointManager.SecurityProtocol);
        string path=null;
        try{
            path=JoySparkUpdater.Download(update);
            if(!JoySparkUpdater.Verify(path,update))return 44;
            if(!ReadZone(path).Contains("ZoneId=3"))return 45;
            Console.WriteLine("PASS official release asset download, SHA256, size, normal Windows Internet security zone. No installer executed.");
        }finally{JoySparkUpdater.Cleanup(path);}
        if(path!=null&&File.Exists(path))return 46;
        return 0;
    }
    static int Main(string[] args){
        if(args.Length==1&&args[0]=="--live")return Live();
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
            JoySparkUpdater.PreserveInternetZone(path,info.Url);if(!ReadZone(path).Contains("ZoneId=3")||!JoySparkUpdater.Verify(path,info))return 37;
            File.WriteAllBytes(path,new byte[]{1,2,4});if(JoySparkUpdater.Verify(path,info))return 23;
            File.WriteAllBytes(path,new byte[]{1,2});if(JoySparkUpdater.Verify(path,info))return 24;
            if(JoySparkUpdater.IsAssetRedirect(new Uri("https://release-assets.githubusercontent.com:444/example")))return 25;
            JoySparkUpdater.Cleanup(path);if(!File.Exists(path))return 26;
        }finally{if(File.Exists(path))File.Delete(path);}
        // Simulate the legacy runtime defaults and assert exact modern policy,
        // retaining the platform’s default certificate validator.
        var validator=ServicePointManager.ServerCertificateValidationCallback;
        JoySparkUpdater.ConfigureTransport();
        if(ServicePointManager.SecurityProtocol!=SecurityProtocolType.Tls12||ServicePointManager.ServerCertificateValidationCallback!=validator)return 27;
        if(!JoySparkUpdater.CanRetry(new WebException("sample",WebExceptionStatus.NameResolutionFailure)))return 28;
        if(JoySparkUpdater.CanRetry(new WebException("sample",WebExceptionStatus.TrustFailure))||JoySparkUpdater.CanRetry(new WebException("sample",WebExceptionStatus.SecureChannelFailure)))return 29;
        int attempts=0;var delays=new List<int>();
        int value=JoySparkUpdater.WithRetry(()=>{
            if(++attempts<3)throw new WebException("temporary",WebExceptionStatus.NameResolutionFailure);
            return 7;
        },d=>delays.Add(d));
        if(value!=7||attempts!=3||delays.Count!=2||delays[0]!=750||delays[1]!=2000)return 30;
        attempts=0;delays.Clear();
        try{JoySparkUpdater.WithRetry<int>(()=>{attempts++;throw new WebException("temporary",WebExceptionStatus.Timeout);},d=>delays.Add(d));return 31;}
        catch(WebException){if(attempts!=3||delays.Count!=2)return 32;}
        attempts=0;delays.Clear();
        try{JoySparkUpdater.WithRetry<int>(()=>{attempts++;throw new WebException("untrusted",WebExceptionStatus.TrustFailure);},d=>delays.Add(d));return 33;}
        catch(WebException){if(attempts!=1||delays.Count!=0)return 34;}
        if(!JoySparkUpdater.FailureMessage(new WebException("sample",WebExceptionStatus.NameResolutionFailure)).Contains("DNS"))return 35;
        if(!JoySparkUpdater.FailureMessage(new WebException("sample",WebExceptionStatus.TrustFailure)).Contains("certificate validation failed"))return 36;
        Console.WriteLine("Updater version, release provenance, redirect and integrity checks passed. TLS 1.2, unchanged certificate validation, bounded retries, DNS/trust error messages passed.");return 0;
    }
}
