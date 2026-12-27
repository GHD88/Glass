using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

// Local candidate list. The endpoint is fixed: no visited URLs, hostnames,
// cookies, authorization headers or referrers are sent for a lookup.
// Source: https://cert.pl/en/warning-list/ (Data usage policy).
internal static class GlassDomainList {
    internal const string Feed="https://hole.cert.pl/domains/v2/domains.txt";
    const int MaxBytes=8*1024*1024,MaxDomains=350000,MinDomains=1000;
    internal static readonly TimeSpan RefreshInterval=TimeSpan.FromMinutes(5),MaxAge=TimeSpan.FromHours(24);
    static readonly object gate=new object();
    static readonly HttpClient client=new HttpClient(new HttpClientHandler{
        AllowAutoRedirect=false,UseCookies=false,UseDefaultCredentials=false,
        AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate
    }){Timeout=TimeSpan.FromSeconds(30),MaxResponseContentBufferSize=MaxBytes};
    internal sealed class Snapshot {
        internal readonly HashSet<string> Hosts;
        internal readonly DateTime Published,Checked;
        internal readonly string ETag;
        internal Snapshot(HashSet<string> hosts,DateTime published,DateTime checkedAt,string etag){
            Hosts=hosts;Published=published;Checked=checkedAt;ETag=etag;
        }
        internal bool Current(DateTime now){
            return Published<=now.AddMinutes(5)&&Checked<=now.AddMinutes(5)&&
                now-Published<=MaxAge&&now-Checked<=MaxAge;
        }
    }
    static Snapshot snapshot;
    static DateTime nextAttempt=DateTime.MinValue;
    static bool busy,failed;
    static Task bundled;
    // DNS names are validated and converted to ASCII, using exact label boundaries.
    // No wildcard, URL, credentials, numeric IP or arbitrary rule syntax accepted.
    internal static string Canonical(string value){
        if(String.IsNullOrEmpty(value)||value.Length>1024)return null;
        if(value.EndsWith(".",StringComparison.Ordinal))value=value.Substring(0,value.Length-1);
        bool ascii=true;
        foreach(char c in value)if(c>127){ascii=false;break;}
        if(!ascii){
            try{value=new IdnMapping{UseStd3AsciiRules=true}.GetAscii(value);}
            catch(ArgumentException){return null;}
        }
        value=value.ToLowerInvariant();
        if(value.Length<3||value.Length>253||value.IndexOf('.')<1)return null;
        int labelLength=0;bool tldLetter=false;char previous='.';
        foreach(char c in value){
            if(c=='.'){
                if(labelLength<1||labelLength>63||previous=='-')return null;
                labelLength=0;tldLetter=false;
            }else{
                bool letter=c>='a'&&c<='z';
                if(!letter&&!(c>='0'&&c<='9')&&c!='-')return null;
                if(labelLength==0&&c=='-')return null;
                if(++labelLength>63)return null;
                if(letter)tldLetter=true;
            }
            previous=c;
        }
        if(labelLength==0||previous=='-'||!tldLetter)return null;
        IPAddress ip;if(IPAddress.TryParse(value,out ip))return null;
        return value;
    }
    internal static string HostOf(string raw){
        Uri uri;
        try{
            if(String.IsNullOrEmpty(raw)||raw.Length>32768||!Uri.TryCreate(raw,UriKind.Absolute,out uri)||
                uri.Scheme!="https"&&uri.Scheme!="http"||!String.IsNullOrEmpty(uri.UserInfo))return null;
            return Canonical(uri.IdnHost);
        }catch(ArgumentException){return null;}catch(UriFormatException){return null;}
    }
    internal static HashSet<string> Parse(byte[] bytes,int min=MinDomains){
        if(bytes==null||bytes.Length==0||bytes.Length>MaxBytes)throw new FormatException("List size");
        var text=new UTF8Encoding(false,true).GetString(bytes);
        if(text.Length>0&&text[0]=='\ufeff')text=text.Substring(1);
        var hosts=new HashSet<string>(StringComparer.Ordinal);
        using(var reader=new StringReader(text)){
            string line;int physical=0;
            while((line=reader.ReadLine())!=null){
                if(++physical>MaxDomains||line.Length>1024)throw new FormatException("Too many entries");
                line=line.Trim();
                if(line.Length==0||line.StartsWith("#",StringComparison.Ordinal))continue;
                string host=Canonical(line);
                if(host==null)throw new FormatException("Invalid domain entry");
                hosts.Add(host);
            }
        }
        if(hosts.Count<min||hosts.Count>MaxDomains)throw new FormatException("Incomplete list");
        return hosts;
    }
    internal static string ListedHost(Snapshot list,string raw,DateTime now){
        if(list==null||!list.Current(now))return null;
        string host=HostOf(raw);
        if(host==null)return null;
        while(host.IndexOf('.')>0){
            if(list.Hosts.Contains(host))return host;
            host=host.Substring(host.IndexOf('.')+1);
        }
        return null;
    }
    internal static string Match(string raw){
        Snapshot current;lock(gate)current=snapshot;
        return ListedHost(current,raw,DateTime.UtcNow);
    }
    static string Hash(byte[] bytes){
        using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();
    }
    static byte[] ReadBundle(string path){
        using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read)){
            if(stream.Length<=0||stream.Length>MaxBytes)throw new IOException("List size");
            var buffer=new byte[(int)stream.Length];int offset=0;
            while(offset<buffer.Length){int n=stream.Read(buffer,offset,buffer.Length-offset);if(n==0)throw new IOException("Incomplete list");offset+=n;}
            if(stream.ReadByte()!=-1)throw new IOException("List changed");
            return buffer;
        }
    }
    internal static Task StartBundled(string root){
        lock(gate){
            if(bundled==null)bundled=Task.Run(()=>{
                try{
                    string dir=Path.Combine(root,"filters"),meta=Path.Combine(dir,"cert-warning-domains.meta.txt");
                    if(new FileInfo(meta).Length>2048)return;
                    string[] lines=File.ReadAllLines(meta);
                    DateTime published;EntityTagHeaderValue etag;
                    if(lines.Length!=3||!DateTime.TryParseExact(lines[0],"yyyy-MM-dd'T'HH:mm:ss'Z'",CultureInfo.InvariantCulture,
                        DateTimeStyles.AssumeUniversal|DateTimeStyles.AdjustToUniversal,out published)||
                        !EntityTagHeaderValue.TryParse(lines[1],out etag)||lines[2].Length!=64||
                        published>DateTime.UtcNow.AddMinutes(5)||DateTime.UtcNow-published>MaxAge)return;
                    byte[] raw=ReadBundle(Path.Combine(dir,"cert-warning-domains.txt"));
                    if(!String.Equals(Hash(raw),lines[2],StringComparison.OrdinalIgnoreCase))return;
                    var parsed=new Snapshot(Parse(raw),published,published,etag.ToString());
                    lock(gate)if(snapshot==null)snapshot=parsed;
                }catch(Exception){/* A bad/stale bundle must fail open, not claim safety. */}
            });
            return bundled;
        }
    }
    internal static async Task Refresh(string root){
        await StartBundled(root).ConfigureAwait(false);
        Snapshot old;
        lock(gate){
            var now=DateTime.UtcNow;
            if(busy||now<nextAttempt)return;
            busy=true;nextAttempt=now+RefreshInterval;old=snapshot;
        }
        bool success=false;
        try{
            using(var request=new HttpRequestMessage(HttpMethod.Get,Feed))
            using(var timeout=new CancellationTokenSource(30000)){
                // Revalidate the list, never reveal browsing history. A stale
                // source cannot be made fresh merely by receiving another 304.
                EntityTagHeaderValue tag;
                if(old!=null&&EntityTagHeaderValue.TryParse(old.ETag,out tag))request.Headers.IfNoneMatch.Add(tag);
                using(var response=await client.SendAsync(request,HttpCompletionOption.ResponseContentRead,timeout.Token).ConfigureAwait(false)){
                    var now=DateTime.UtcNow;
                    if(response.StatusCode==HttpStatusCode.NotModified&&old!=null){
                        DateTime? lm=response.Content==null||!response.Content.Headers.LastModified.HasValue?
                            (DateTime?)null:response.Content.Headers.LastModified.Value.UtcDateTime;
                        if(lm.HasValue&&Math.Abs((lm.Value-old.Published).TotalSeconds)>1)throw new FormatException("Different revision");
                        var updated=new Snapshot(old.Hosts,old.Published,now,old.ETag);
                        if(!updated.Current(now))throw new FormatException("Expired revision");
                        lock(gate)snapshot=updated;
                    }else{
                        if(response.StatusCode!=HttpStatusCode.OK||response.Content==null||
                            response.Content.Headers.ContentType==null||
                            !String.Equals(response.Content.Headers.ContentType.MediaType,"text/plain",StringComparison.OrdinalIgnoreCase)||
                            !response.Content.Headers.LastModified.HasValue||
                            response.Content.Headers.ContentLength.HasValue&&response.Content.Headers.ContentLength.Value>MaxBytes)
                            throw new FormatException("Unexpected source response");
                        DateTime published=response.Content.Headers.LastModified.Value.UtcDateTime;
                        if(published>now.AddMinutes(5)||now-published>MaxAge||
                            old!=null&&published.AddSeconds(1)<old.Published)throw new FormatException("Old revision");
                        var raw=await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                        var hosts=await Task.Run(()=>Parse(raw)).ConfigureAwait(false);
                        var updated=new Snapshot(hosts,published,now,response.Headers.ETag==null?null:response.Headers.ETag.ToString());
                        lock(gate)snapshot=updated;
                    }
                    success=true;
                }
            }
        }catch(Exception){/* Keep last usable revision; current() enforces expiry. */}
        finally{lock(gate){busy=false;failed=!success;}}
    }
    internal static object Status(bool enabled){
        lock(gate){
            var now=DateTime.UtcNow;var current=snapshot;bool usable=enabled&&current!=null&&current.Current(now);
            return new{enabled,usable,busy,failed,count=usable?current.Hosts.Count:0,
                published=current==null?"":current.Published.ToString("o"),
                checkedAt=current==null?"":current.Checked.ToString("o")};
        }
    }
#if TEST
    internal static void TestSnapshot(Snapshot value){lock(gate){snapshot=value;failed=false;busy=false;}}
#endif
}
