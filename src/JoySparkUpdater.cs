using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using System.Globalization;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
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
    // The Framework compiler targets the CLR v4 compatibility defaults
    // (SSL 3 / TLS 1.0 on some current Windows installations). Select TLS
    // 1.2 for this process before making any GitHub request. Do not modify
    // Windows/registry TLS settings or certificate validation.
    internal static void ConfigureTransport() {
        ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
    }
    internal static bool CanRetry(Exception failure) {
        var e=failure as WebException;if(e==null)return false;
        switch(e.Status) {
            case WebExceptionStatus.NameResolutionFailure:
            case WebExceptionStatus.ProxyNameResolutionFailure:
            case WebExceptionStatus.ConnectFailure:
            case WebExceptionStatus.Timeout:
            case WebExceptionStatus.ConnectionClosed:
            case WebExceptionStatus.ReceiveFailure:
            case WebExceptionStatus.SendFailure:
            case WebExceptionStatus.KeepAliveFailure:
            case WebExceptionStatus.PipelineFailure:
                return true;
            case WebExceptionStatus.ProtocolError:
                var response=e.Response as HttpWebResponse;
                if(response==null||!String.IsNullOrEmpty(response.Headers["Retry-After"]))return false;
                int code=(int)response.StatusCode;
                return code==502||code==503||code==504;
            default: return false; // No retry on invalid certificates, TLS errors or access/rate-limit errors.
        }
    }
    internal static T WithRetry<T>(Func<T> operation,Action<int> delay) {
        for(int attempt=0;;attempt++){
            try{return operation();}
            catch(WebException e){
                if(attempt>=2||!CanRetry(e))throw;
                if(e.Response!=null)e.Response.Dispose();
                delay(attempt==0?750:2000);
            }
        }
    }
    internal static string FailureMessage(Exception failure) {
        var e=failure as WebException;
        if(e==null)return "Update could not complete. "+failure.Message;
        try {
            switch(e.Status) {
                case WebExceptionStatus.NameResolutionFailure:
                case WebExceptionStatus.ProxyNameResolutionFailure:
                    return "GitHub DNS lookup failed. Check internet/DNS or try a different network.";
                case WebExceptionStatus.SecureChannelFailure:
                    return "Secure TLS connection to GitHub failed. Check Windows updates, date/time and network.";
                case WebExceptionStatus.TrustFailure:
                    return "GitHub certificate validation failed. Check Windows date/time and trusted certificates.";
                case WebExceptionStatus.Timeout:
                    return "GitHub connection timed out. Try again when internet is stable.";
                case WebExceptionStatus.ProtocolError:
                    var response=e.Response as HttpWebResponse;int code=response==null?0:(int)response.StatusCode;
                    if(code==403||code==429)return "GitHub access is limited or rate-limited. Try again later.";
                    return "GitHub returned HTTP "+code+". Try again later.";
                default:return "GitHub connection failed ("+e.Status+"). Check the internet connection.";
            }
        }finally{if(e.Response!=null)e.Response.Dispose();}
    }
    static HttpWebResponse Request(Uri uri,bool metadata) {
        ConfigureTransport();
        var req=(HttpWebRequest)WebRequest.Create(uri);
        req.Method="GET"; req.AllowAutoRedirect=false; req.UserAgent="JoySpark-Updater/1.0"; req.Timeout=15000; req.ReadWriteTimeout=15000;
        req.Accept=metadata?"application/vnd.github+json":"application/octet-stream";
        return (HttpWebResponse)req.GetResponse();
    }
    internal static JoySparkUpdateInfo Check(Version installed) {
        if(installed==null)return null;
        return WithRetry(()=>CheckOnce(installed),Thread.Sleep);
    }
    static JoySparkUpdateInfo CheckOnce(Version installed) {
        try {
            using(var response=Request(new Uri(Api),true)) {
                if(response.StatusCode!=HttpStatusCode.OK)throw new IOException("Release lookup did not succeed.");
                using(var input=response.GetResponseStream())using(var output=new MemoryStream()){
                    byte[] data=new byte[8192];int n;while((n=input.Read(data,0,data.Length))>0){if(output.Length+n>MaxMetadata)throw new IOException("Release metadata exceeds limit.");output.Write(data,0,n);}
                    return ParseRelease(Encoding.UTF8.GetString(output.ToArray()),installed);
                }
            }
        }catch(WebException e){var response=e.Response as HttpWebResponse;if(response!=null&&response.StatusCode==HttpStatusCode.NotFound){response.Dispose();return null;}throw;}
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
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern SafeFileHandle CreateFileW(string name,uint access,uint share,IntPtr security,uint disposition,uint flags,IntPtr template);
    internal static void PreserveInternetZone(string path,Uri origin) {
        // The CLR v4 legacy path parser rejects NTFS alternate data streams
        // before reaching the OS. Open only the intended stream via the native
        // Unicode file API; never launch the installer if marking fails.
        using(var handle=CreateFileW(path+":Zone.Identifier",0x40000000,1,IntPtr.Zero,2,0x80,IntPtr.Zero)){
            if(handle.IsInvalid)throw new Win32Exception(Marshal.GetLastWin32Error(),"Could not preserve the installer Internet security zone.");
            using(var stream=new FileStream(handle,FileAccess.Write)){
                byte[] mark=Encoding.UTF8.GetBytes("[ZoneTransfer]\r\nZoneId=3\r\nHostUrl="+origin.AbsoluteUri+"\r\n");
                stream.Write(mark,0,mark.Length);stream.Flush(true);
            }
        }
    }
    internal static string Download(JoySparkUpdateInfo info) {
        if(info==null)throw new ArgumentNullException("info");
        string dir=Path.Combine(Path.GetTempPath(),"JoySpark-Update-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir); string path=Path.Combine(dir,Asset); bool verified=false;
        try {
            Uri uri=info.Url; bool complete=false;
            for(int redirects=0;redirects<=4;redirects++) {
                // Only retry a failed GET before its response body/file is opened.
                using(var response=WithRetry(()=>Request(uri,false),Thread.Sleep)){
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
            PreserveInternetZone(path,info.Url);
            verified=true;return path;
        }finally{if(!verified)Cleanup(path);}
    }
}
