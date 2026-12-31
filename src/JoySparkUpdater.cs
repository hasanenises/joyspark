using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

internal sealed class JoySparkUpdateInfo {
    internal readonly Version Version;
    internal readonly Uri Url;
    internal readonly long Size;
    internal readonly string Sha256;
    internal JoySparkUpdateInfo(Version version, Uri url, long size, string sha256) { Version=version; Url=url; Size=size; Sha256=sha256; }
}
internal static class JoySparkUpdater {
    const string Api="https://api.github.com/repos/hasanenises/joyspark/releases/latest";
    const string Asset="JoySpark-Setup-x64.exe";
    const long MaxInstaller=256L*1024*1024;
    const int MaxMetadata=1024*1024;
    static Version ParseVersion(string value) {
        Version version;
        if(value==null || !Regex.IsMatch(value,@"^[0-9]+\.[0-9]+\.[0-9]+\z") || !Version.TryParse(value,out version) || version.ToString(3)!=value) return null;
        return version;
    }
    internal static Version InstalledVersion(string root) {
        try { return ParseVersion(File.ReadAllText(Path.Combine(root,"version.txt")).Trim()); } catch { return null; }
    }
    static object Get(Dictionary<string,object> obj,string key) { object value; return obj!=null && obj.TryGetValue(key,out value)?value:null; }
    internal static JoySparkUpdateInfo ParseRelease(string json,Version installed) {
        if(installed==null || String.IsNullOrEmpty(json) || json.Length>MaxMetadata) return null;
        try {
            var document=new JavaScriptSerializer().DeserializeObject(json) as Dictionary<string,object>;
            object draft=Get(document,"draft"), prerelease=Get(document,"prerelease");
            if(!(draft is bool) || (bool)draft || !(prerelease is bool) || (bool)prerelease) return null;
            string tag=Get(document,"tag_name") as string;
            if(String.IsNullOrEmpty(tag)||tag[0]!='v')return null;
            Version candidate=ParseVersion(tag.Substring(1));
            if(candidate==null || candidate.CompareTo(installed)<=0)return null;
            var assets=Get(document,"assets") as object[];
            if(assets==null)return null;
            JoySparkUpdateInfo found=null;
            foreach(object obj in assets){
                var asset=obj as Dictionary<string,object>;
                if((Get(asset,"name") as string)!=Asset)continue;
                if(found!=null)return null;
                if((Get(asset,"state") as string)!="uploaded")return null;
                string expected="https://github.com/hasanenises/joyspark/releases/download/"+tag+"/"+Asset;
                if((Get(asset,"browser_download_url") as string)!=expected)return null;
                string digest=Get(asset,"digest") as string;
                if(digest==null || !Regex.IsMatch(digest,@"^sha256:[0-9a-fA-F]{64}\z"))return null;
                object rawSize=Get(asset,"size"); long size;
                if(!(rawSize is int)&&!(rawSize is long))return null;
                size=Convert.ToInt64(rawSize,CultureInfo.InvariantCulture);
                if(size<=0 || size>MaxInstaller)return null;
                found=new JoySparkUpdateInfo(candidate,new Uri(expected),size,digest.Substring(7).ToLowerInvariant());
            }
            return found;
        }catch(ArgumentException){return null;}catch(InvalidOperationException){return null;}catch(OverflowException){return null;}
    }
    internal static bool IsAssetRedirect(Uri uri) {
        return uri!=null && uri.IsAbsoluteUri && uri.Scheme==Uri.UriSchemeHttps && uri.IsDefaultPort && String.IsNullOrEmpty(uri.UserInfo) && (String.Equals(uri.Host,"release-assets.githubusercontent.com",StringComparison.OrdinalIgnoreCase)||String.Equals(uri.Host,"objects.githubusercontent.com",StringComparison.OrdinalIgnoreCase));
    }
    static HttpWebResponse Request(Uri uri,bool metadata) {
        var req=(HttpWebRequest)WebRequest.Create(uri);
        req.Method="GET"; req.AllowAutoRedirect=false; req.UserAgent="JoySpark-Updater/1.0"; req.Timeout=15000; req.ReadWriteTimeout=15000;
        req.Accept=metadata?"application/vnd.github+json":"application/octet-stream";
        return (HttpWebResponse)req.GetResponse();
    }
    internal static JoySparkUpdateInfo Check(Version installed) {
        if(installed==null)return null;
        try {
            using(var response=Request(new Uri(Api),true)) {
                if(response.StatusCode!=HttpStatusCode.OK)throw new IOException("Release lookup did not succeed.");
                using(var input=response.GetResponseStream())using(var output=new MemoryStream()){
                    byte[] data=new byte[8192];int n;while((n=input.Read(data,0,data.Length))>0){if(output.Length+n>MaxMetadata)throw new IOException("Release metadata exceeds limit.");output.Write(data,0,n);}
                    return ParseRelease(Encoding.UTF8.GetString(output.ToArray()),installed);
                }
            }
        }catch(WebException e){var response=e.Response as HttpWebResponse;if(response!=null){var code=response.StatusCode;response.Dispose();if(code==HttpStatusCode.NotFound)return null;}throw;}
    }
    internal static bool Verify(string path,JoySparkUpdateInfo info) {
        try {
            if(info==null || new FileInfo(path).Length!=info.Size || (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)return false;
            using(var input=File.OpenRead(path))using(var sha=SHA256.Create()){
                string hex=BitConverter.ToString(sha.ComputeHash(input)).Replace("-","").ToLowerInvariant();
                return String.Equals(hex,info.Sha256,StringComparison.Ordinal);
            }
        }catch{return false;}
    }
    internal static void Cleanup(string path){
        if(String.IsNullOrEmpty(path))return;
        try{
            string expected=Path.GetFullPath(path),dir=Path.GetDirectoryName(expected);
            string parent=Path.GetDirectoryName(dir);
            string temp=Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar);
            if(!String.Equals(parent,temp,StringComparison.OrdinalIgnoreCase)||!Path.GetFileName(dir).StartsWith("JoySpark-Update-",StringComparison.Ordinal)||Path.GetFileName(expected)!=Asset)return;
            if(!Directory.Exists(dir)||(File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)return;
            if(File.Exists(expected)&&(File.GetAttributes(expected)&FileAttributes.ReparsePoint)==0)File.Delete(expected);
            Directory.Delete(dir,false);
        }catch{}
    }
    internal static string Download(JoySparkUpdateInfo info) {
        if(info==null)throw new ArgumentNullException("info");
        string dir=Path.Combine(Path.GetTempPath(),"JoySpark-Update-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir); string path=Path.Combine(dir,Asset); bool verified=false;
        try {
            Uri uri=info.Url; bool complete=false;
            for(int redirects=0;redirects<=4;redirects++) {
                using(var response=Request(uri,false)){
                    int code=(int)response.StatusCode;
                    if(code==301 || code==302 || code==303 || code==307 || code==308) {
                        Uri next; string location=response.Headers[HttpResponseHeader.Location];
                        if(String.IsNullOrEmpty(location)||!Uri.TryCreate(uri,location,out next)||!IsAssetRedirect(next))throw new IOException("Unexpected installer download redirect.");
                        uri=next; continue;
                    }
                    if(response.StatusCode!=HttpStatusCode.OK)throw new IOException("Installer download did not succeed.");
                    if(response.ContentLength>=0 && response.ContentLength!=info.Size)throw new IOException("Installer size mismatch.");
                    using(var input=response.GetResponseStream())using(var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                        byte[] data=new byte[65536];int n;while((n=input.Read(data,0,data.Length))>0){if(output.Length+n>info.Size)throw new IOException("Installer too large.");output.Write(data,0,n);}
                    }
                    complete=true;break;
                }
            }
            if(!complete || !Verify(path,info))throw new IOException("Installer SHA-256 or size verification failed.");
            // Preserve the internet security zone for normal Windows executable checks.
            File.WriteAllText(path+":Zone.Identifier","[ZoneTransfer]\r\nZoneId=3\r\nHostUrl="+info.Url.AbsoluteUri+"\r\n");
            verified=true;return path;
        }finally{if(!verified)Cleanup(path);}
    }
}
