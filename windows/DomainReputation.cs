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
using System.Text.RegularExpressions;

// Local candidate list. The endpoint is fixed: no visited URLs, hostnames,
// cookies, authorization headers or referrers are sent for a lookup.
// Source: https://cert.pl/en/warning-list/ (Data usage policy).
internal static class GlassDomainList {
    internal const string Feed="https://hole.cert.pl/domains/v2/domains.txt";
    internal const string DestroyFeed="https://raw.githubusercontent.com/phishdestroy/destroylist/main/rootlist/formats/primary_active/domains.txt";
    const int MaxBytes=8*1024*1024,MaxDomains=350000,MinDomains=1000;
    internal static readonly TimeSpan DestroyMaxAge=TimeSpan.FromHours(36);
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
        internal readonly TimeSpan Lifetime;
        internal Snapshot(HashSet<string> hosts,DateTime published,DateTime checkedAt,string etag,TimeSpan? lifetime=null){
            Hosts=hosts;Published=published;Checked=checkedAt;ETag=etag;Lifetime=lifetime??MaxAge;
        }
        internal bool Current(DateTime now){
            return Published<=now.AddMinutes(5)&&Checked<=now.AddMinutes(5)&&
                now-Published<=Lifetime&&now-Checked<=Lifetime&&Checked>=Published.AddMinutes(-5);
        }
    }
    sealed class FeedState {
        internal readonly string Id,Name,Url,FileName;
        internal readonly TimeSpan Interval,Lifetime;
        internal readonly bool Exact;
        internal Snapshot Value;
        internal DateTime Next=DateTime.MinValue;
        internal bool Busy,Failed;
        internal FeedState(string id,string name,string url,string file,TimeSpan interval,TimeSpan lifetime,bool exact){
            Id=id;Name=name;Url=url;FileName=file;Interval=interval;Lifetime=lifetime;Exact=exact;
        }
    }
    static readonly FeedState cert=new FeedState("cert","CERT Polska",Feed,"cert-warning-domains",RefreshInterval,MaxAge,false);
    // Primary Live is the independently curated, DNS-active subset. We do not
    // use Community aggregates whose upstream licensing/precision varies.
    static readonly FeedState destroy=new FeedState("destroy","PhishDestroy · Primary Live",DestroyFeed,"destroy-primary-active",TimeSpan.FromHours(6),DestroyMaxAge,true);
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
    internal sealed class MatchInfo {
        internal readonly string Host,Source;
        internal MatchInfo(string host,string source){Host=host;Source=source;}
    }
    internal static string ExactListedHost(Snapshot list,string raw,DateTime now){
        string host=HostOf(raw);
        return list!=null&&list.Current(now)&&host!=null&&list.Hosts.Contains(host)?host:null;
    }
    internal static MatchInfo MatchDetail(string raw){
        Snapshot a,b;lock(gate){a=cert.Value;b=destroy.Value;}
        var now=DateTime.UtcNow;
        string host=ListedHost(a,raw,now);
        if(host!=null)return new MatchInfo(host,cert.Name);
        host=ExactListedHost(b,raw,now);
        return host==null?null:new MatchInfo(host,destroy.Name);
    }
    internal static string Match(string raw){var info=MatchDetail(raw);return info==null?null:info.Host;}
    static string Hash(byte[] bytes){
        using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();
    }
    // Parse the publisher's format, not a local download time or a CDN Date
    // header. A stale primary revision must never become fresh via a 304.
    static readonly Regex DestroyHeader=new Regex(@"^# Destroylist - Primary Active \| plain \| ([0-9,]+) domains \| ([0-9]{4}-[0-9]{2}-[0-9]{2} [0-9]{2}:[0-9]{2}) UTC$",RegexOptions.CultureInvariant);
    internal static Snapshot ParseDestroy(byte[] bytes,DateTime checkedAt,string etag,int min=MinDomains){
        if(bytes==null||bytes.Length==0||bytes.Length>MaxBytes)throw new FormatException("List size");
        string first;
        using(var stream=new MemoryStream(bytes,false))using(var reader=new StreamReader(stream,new UTF8Encoding(false,true),true,1024)){
            first=reader.ReadLine();
        }
        var match=DestroyHeader.Match(first??"");
        int count;DateTime published;
        if(!match.Success||!Int32.TryParse(match.Groups[1].Value.Replace(",",""),NumberStyles.None,CultureInfo.InvariantCulture,out count)||
            count<min||count>MaxDomains||!DateTime.TryParseExact(match.Groups[2].Value,"yyyy-MM-dd HH:mm",CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal|DateTimeStyles.AdjustToUniversal,out published))throw new FormatException("Invalid publisher metadata");
        var hosts=Parse(bytes,min);
        if(hosts.Count!=count)throw new FormatException("Incomplete/duplicate dataset");
        var value=new Snapshot(hosts,published,checkedAt,etag,DestroyMaxAge);
        if(!value.Current(checkedAt))throw new FormatException("Expired revision");
        return value;
    }
    static byte[] ReadBounded(string path,int limit){
        using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read)){
            if(stream.Length<=0||stream.Length>limit)throw new IOException("List size");
            var buffer=new byte[(int)stream.Length];int offset=0;
            while(offset<buffer.Length){int n=stream.Read(buffer,offset,buffer.Length-offset);if(n==0)throw new IOException("Incomplete list");offset+=n;}
            if(stream.ReadByte()!=-1)throw new IOException("List changed");
            return buffer;
        }
    }
    static Snapshot ParseStored(FeedState feed,byte[] raw,string[] lines){
        DateTime published;EntityTagHeaderValue etag;
        if(lines.Length!=3||!DateTime.TryParseExact(lines[0],"yyyy-MM-dd'T'HH:mm:ss'Z'",CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal|DateTimeStyles.AdjustToUniversal,out published)||
            !EntityTagHeaderValue.TryParse(lines[1],out etag)||lines[2].Length!=64||
            !String.Equals(Hash(raw),lines[2],StringComparison.OrdinalIgnoreCase))throw new FormatException("Invalid local feed metadata");
        var value=feed.Exact?ParseDestroy(raw,published,etag.ToString()):
            new Snapshot(Parse(raw),published,published,etag.ToString(),feed.Lifetime);
        if(value.Published!=published||!value.Current(DateTime.UtcNow))throw new FormatException("Expired or mismatched local revision");
        return value;
    }
    static bool SafeCacheDirectory(string deviceRoot,bool create,out string dir){
        dir=null;if(String.IsNullOrEmpty(deviceRoot))return false;
        try{
            // Reject reparse points along the complete existing ancestry. Never
            // write through a junction/symlink into another directory/profile.
            var parent=new DirectoryInfo(Path.GetFullPath(deviceRoot));
            for(var p=parent;p!=null;p=p.Parent)
                if(!p.Exists||p.Attributes.HasFlag(FileAttributes.ReparsePoint))return false;
            string child=Path.Combine(parent.FullName,"ReputationCache");
            if(create)Directory.CreateDirectory(child);
            var d=new DirectoryInfo(child);
            if(!d.Exists||d.Attributes.HasFlag(FileAttributes.ReparsePoint))return false;
            dir=d.FullName;return true;
        }catch{return false;}
    }
    static Snapshot ReadCache(FeedState feed,string deviceRoot){
        string dir;
        if(!SafeCacheDirectory(deviceRoot,false,out dir))return null;
        var path=Path.Combine(dir,feed.Id+".snapshot");
        if(!File.Exists(path)||File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))return null;
        byte[] all=ReadBounded(path,MaxBytes+2048);
        int start=0;var lines=new string[3];
        for(int i=0;i<3;i++){
            int next=Array.IndexOf(all,(byte)'\n',start);
            if(next<start||next-start>1024)throw new FormatException("Cache header");
            lines[i]=Encoding.ASCII.GetString(all,start,next-start).TrimEnd('\r');start=next+1;
        }
        if(all.Length-start<=0||all.Length-start>MaxBytes)throw new FormatException("Cache size");
        var raw=new byte[all.Length-start];Buffer.BlockCopy(all,start,raw,0,raw.Length);
        return ParseStored(feed,raw,lines);
    }
    static void WriteCache(FeedState feed,string deviceRoot,Snapshot value,byte[] raw){
        string dir;
        if(String.IsNullOrEmpty(value.ETag)||!SafeCacheDirectory(deviceRoot,true,out dir))return;
        string dst=Path.Combine(dir,feed.Id+".snapshot"),temp=Path.Combine(dir,feed.Id+"."+Guid.NewGuid().ToString("N")+".tmp");
        try{
            if(File.Exists(dst)&&File.GetAttributes(dst).HasFlag(FileAttributes.ReparsePoint))return;
            byte[] header=Encoding.ASCII.GetBytes(value.Published.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'",CultureInfo.InvariantCulture)+"\n"+value.ETag+"\n"+Hash(raw)+"\n");
            using(var file=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                file.Write(header,0,header.Length);file.Write(raw,0,raw.Length);file.Flush(true);
            }
            // Revalidate the directory and target immediately before atomic replacement.
            string checkedDir;
            if(!SafeCacheDirectory(deviceRoot,false,out checkedDir)||!String.Equals(dir,checkedDir,StringComparison.OrdinalIgnoreCase))return;
            if(File.Exists(dst)){
                if(File.GetAttributes(dst).HasFlag(FileAttributes.ReparsePoint))return;
                File.Replace(temp,dst,null);
            }else File.Move(temp,dst);
        }catch{}finally{try{string checkedDir;if(SafeCacheDirectory(deviceRoot,false,out checkedDir)&&String.Equals(dir,checkedDir,StringComparison.OrdinalIgnoreCase)&&File.Exists(temp)&&!File.GetAttributes(temp).HasFlag(FileAttributes.ReparsePoint))File.Delete(temp);}catch{}}
    }
    static void LoadOne(FeedState feed,string root,string deviceRoot){
        Snapshot cached=null,bundle=null;
        try{cached=ReadCache(feed,deviceRoot);}catch{}
        try{
            string dir=Path.Combine(root,"filters"),meta=Path.Combine(dir,feed.FileName+".meta.txt");
            if(new FileInfo(meta).Length>2048)throw new FormatException();
            byte[] raw=ReadBounded(Path.Combine(dir,feed.FileName+".txt"),MaxBytes);
            bundle=ParseStored(feed,raw,File.ReadAllLines(meta));
        }catch{}
        var best=cached!=null&&(bundle==null||cached.Published>=bundle.Published)?cached:bundle;
        if(best!=null)lock(gate)if(feed.Value==null||feed.Value.Published<best.Published)feed.Value=best;
    }
    internal static Task StartBundled(string root,string deviceRoot=null){
        lock(gate){
            if(bundled==null)bundled=Task.Run(()=>{LoadOne(cert,root,deviceRoot);LoadOne(destroy,root,deviceRoot);});
            return bundled;
        }
    }
    internal static async Task Refresh(string root,string deviceRoot=null){
        await StartBundled(root,deviceRoot).ConfigureAwait(false);
        await Task.WhenAll(RefreshOne(cert,deviceRoot),RefreshOne(destroy,deviceRoot)).ConfigureAwait(false);
    }
    static async Task RefreshOne(FeedState feed,string deviceRoot){
        Snapshot old;
        lock(gate){
            var now=DateTime.UtcNow;
            if(feed.Busy||now<feed.Next)return;
            feed.Busy=true;feed.Next=now+feed.Interval;old=feed.Value;
        }
        bool success=false;
        try{
            // Fixed feed URLs, independent cadence, no browsing data or
            // cookies, no redirect, no user-specific lookup.
            using(var request=new HttpRequestMessage(HttpMethod.Get,feed.Url))
            using(var timeout=new CancellationTokenSource(30000)){
                EntityTagHeaderValue tag;
                if(old!=null&&old.Current(DateTime.UtcNow)&&EntityTagHeaderValue.TryParse(old.ETag,out tag))request.Headers.IfNoneMatch.Add(tag);
                using(var response=await client.SendAsync(request,HttpCompletionOption.ResponseContentRead,timeout.Token).ConfigureAwait(false)){
                    var now=DateTime.UtcNow;
                    if(response.StatusCode==HttpStatusCode.NotModified&&old!=null){
                        DateTime? lm=response.Content==null||!response.Content.Headers.LastModified.HasValue?
                            (DateTime?)null:response.Content.Headers.LastModified.Value.UtcDateTime;
                        if(!feed.Exact&&lm.HasValue&&Math.Abs((lm.Value-old.Published).TotalSeconds)>1)throw new FormatException("Different revision");
                        var updated=new Snapshot(old.Hosts,old.Published,now,old.ETag,feed.Lifetime);
                        if(!updated.Current(now))throw new FormatException("Expired revision");
                        lock(gate)feed.Value=updated;
                    }else{
                        if(response.StatusCode!=HttpStatusCode.OK||response.Content==null||
                            response.Content.Headers.ContentType==null||
                            !String.Equals(response.Content.Headers.ContentType.MediaType,"text/plain",StringComparison.OrdinalIgnoreCase)||
                            response.Content.Headers.ContentLength.HasValue&&response.Content.Headers.ContentLength.Value>MaxBytes||
                            !feed.Exact&&!response.Content.Headers.LastModified.HasValue)throw new FormatException("Unexpected source response");
                        var raw=await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                        string etag=response.Headers.ETag==null?null:response.Headers.ETag.ToString();
                        Snapshot updated;
                        if(feed.Exact)updated=await Task.Run(()=>ParseDestroy(raw,now,etag)).ConfigureAwait(false);
                        else{
                            var published=response.Content.Headers.LastModified.Value.UtcDateTime;
                            updated=new Snapshot(await Task.Run(()=>Parse(raw)).ConfigureAwait(false),published,now,etag,feed.Lifetime);
                        }
                        if(!updated.Current(now)||old!=null&&updated.Published.AddSeconds(1)<old.Published)throw new FormatException("Old revision");
                        lock(gate)feed.Value=updated;
                        await Task.Run(()=>WriteCache(feed,deviceRoot,updated,raw)).ConfigureAwait(false);
                    }
                    success=true;
                }
            }
        }catch(Exception){/* Keep last usable revision, expiry still enforced. */}
        finally{lock(gate){feed.Busy=false;feed.Failed=!success;if(!success&&feed.Exact)feed.Next=DateTime.UtcNow.AddMinutes(30);}}
    }
    static object FeedStatus(FeedState feed,bool enabled,DateTime now){
        var current=feed.Value;bool usable=enabled&&current!=null&&current.Current(now);
        return new{id=feed.Id,name=feed.Name,usable,busy=feed.Busy,failed=feed.Failed,count=usable?current.Hosts.Count:0,
            published=current==null?"":current.Published.ToString("o"),checkedAt=current==null?"":current.Checked.ToString("o"),maxAgeHours=feed.Lifetime.TotalHours};
    }
    internal static object Status(bool enabled,bool? smartScreenRequested=null){
        lock(gate){
            var now=DateTime.UtcNow;
            bool a=enabled&&cert.Value!=null&&cert.Value.Current(now),b=enabled&&destroy.Value!=null&&destroy.Value.Current(now);
            return new{enabled,smartScreenRequested,usable=a||b,busy=cert.Busy||destroy.Busy,failed=cert.Failed||destroy.Failed,
                count=(a?cert.Value.Hosts.Count:0)+(b?destroy.Value.Hosts.Count:0),feeds=new[]{FeedStatus(cert,enabled,now),FeedStatus(destroy,enabled,now)}};
        }
    }
#if TEST
    internal static void TestSnapshot(Snapshot value){lock(gate){cert.Value=value;cert.Failed=cert.Busy=false;destroy.Value=null;destroy.Failed=destroy.Busy=false;}}
    internal static void TestDestroySnapshot(Snapshot value){lock(gate){destroy.Value=value;destroy.Failed=destroy.Busy=false;}}
    internal static void TestWriteDestroyCache(string deviceRoot,Snapshot value,byte[] raw){WriteCache(destroy,deviceRoot,value,raw);}
    internal static Snapshot TestReadDestroyCache(string deviceRoot){return ReadCache(destroy,deviceRoot);}
#endif
}
