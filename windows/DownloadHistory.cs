using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

sealed partial class Glass {
    // One atomic record per transfer. Separate Glass windows never overwrite
    // each other's history. Only local path/size/date/status and the source site origin are recorded.
    sealed class DownloadRecord {
        public DownloadRecord(){}
        public string id {get;set;}
        public string path {get;set;}
        public string sourceOrigin {get;set;}
        public long started {get;set;}
        public long received {get;set;}
        public ulong? total {get;set;}
        public bool complete {get;set;}
        public bool active {get;set;}
        public string reason {get;set;}
        public int pid {get;set;}
        public long processStart {get;set;}
    }
    static readonly long DownloadProcessStart=Process.GetCurrentProcess().StartTime.ToUniversalTime().Ticks;
    static readonly int DownloadProcessId=Process.GetCurrentProcess().Id;
    bool downloadHistoryError;
    string DownloadHistoryRoot {get{return Path.Combine(DeviceRoot,"DownloadHistory");}}
    static long DownloadNow(){return (long)(DateTime.UtcNow-new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc)).TotalMilliseconds;}
    static bool HistoryKey(string key){Guid g;return Guid.TryParseExact(key,"N",out g);}
    // DPAPI CurrentUser binds history to this Windows account. Extra entropy binds
    // each authenticated record to its filename so copying a ciphertext cannot
    // substitute another download. Old plaintext records remain readable once.
    const int HistoryRecordLimit=256000;
    static readonly byte[] HistoryMagic=Encoding.ASCII.GetBytes("GLASS-DOWNLOAD-1\n");
    static byte[] HistoryEntropy(string key){return Encoding.ASCII.GetBytes("Glass.DownloadHistory.v1:"+key);}
    static bool HistoryProtected(byte[] data){return data!=null&&data.Length>HistoryMagic.Length&&HistoryMagic.SequenceEqual(data.Take(HistoryMagic.Length));}
    static byte[] EncodeHistory(string content,string key){
        if(!HistoryKey(key))throw new InvalidDataException("Invalid history record key");
        byte[] plain=Encoding.UTF8.GetBytes(content),cipher=null;
        try{
            cipher=ProtectedData.Protect(plain,HistoryEntropy(key),DataProtectionScope.CurrentUser);
            if(cipher.Length+HistoryMagic.Length>HistoryRecordLimit)throw new InvalidDataException("History record too large");
            var bytes=new byte[HistoryMagic.Length+cipher.Length];Buffer.BlockCopy(HistoryMagic,0,bytes,0,HistoryMagic.Length);Buffer.BlockCopy(cipher,0,bytes,HistoryMagic.Length,cipher.Length);return bytes;
        }finally{Array.Clear(plain,0,plain.Length);if(cipher!=null)Array.Clear(cipher,0,cipher.Length);}
    }
    static string DecodeHistory(byte[] data,string key,out bool legacy){
        legacy=false;if(!HistoryKey(key)||data==null||data.Length==0||data.Length>HistoryRecordLimit)throw new InvalidDataException("Invalid history record");
        if(HistoryProtected(data)){
            byte[] cipher=data.Skip(HistoryMagic.Length).ToArray(),plain=null;
            try{plain=ProtectedData.Unprotect(cipher,HistoryEntropy(key),DataProtectionScope.CurrentUser);return new UTF8Encoding(false,true).GetString(plain);}
            finally{Array.Clear(cipher,0,cipher.Length);if(plain!=null)Array.Clear(plain,0,plain.Length);}
        }
        // Legacy JSON only; neither failed DPAPI nor unknown formats downgrade.
        int start=data.Length>=3&&data[0]==239&&data[1]==187&&data[2]==191?3:0;
        while(start<data.Length&&(data[start]==32||data[start]==9||data[start]==10||data[start]==13))start++;
        if(start>=data.Length||data[start]!=123)throw new InvalidDataException("Unknown history record format");
        legacy=true;return new UTF8Encoding(false,true).GetString(data,start,data.Length-start);
    }
    static byte[] ReadHistoryRecordBytes(string file){
        using(var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
            if(stream.Length<=0||stream.Length>HistoryRecordLimit)throw new InvalidDataException("Invalid history size");
            byte[] bytes=new byte[(int)stream.Length];int count=0;
            while(count<bytes.Length){int n=stream.Read(bytes,count,bytes.Length-count);if(n==0)throw new EndOfStreamException();count+=n;}
            if(stream.ReadByte()!=-1)throw new InvalidDataException("History changed during read");return bytes;
        }
    }
    static void MigrateLegacyHistory(string file,string key,string text,byte[] original){
        string tmp=Path.Combine(Path.GetDirectoryName(file),Guid.NewGuid().ToString("N")+".tmp");
        try{
            byte[] protectedRecord=EncodeHistory(text,key);
            using(var fs=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){fs.Write(protectedRecord,0,protectedRecord.Length);fs.Flush(true);}
            // Never resurrect a record cleared from another window. Only migrate
            // completed/stale records whose bytes are still exactly what was read.
            if(File.Exists(file)&&ReadHistoryRecordBytes(file).SequenceEqual(original))File.Replace(tmp,file,null);
        }catch(Exception){}finally{try{File.Delete(tmp);}catch(Exception){}}
    }

    static bool HistoryPathValid(string path){
        if(String.IsNullOrWhiteSpace(path)||path.Length>32760)return false;
        try{return Path.IsPathRooted(path)&&String.Equals(path,Path.GetFullPath(path),StringComparison.OrdinalIgnoreCase)&&!String.IsNullOrEmpty(Path.GetFileName(path));}
        catch(Exception){return false;}
    }
    static bool HistoryOwnerAlive(DownloadRecord record){
        if(!record.active||record.pid<=0)return false;
        try{using(var p=Process.GetProcessById(record.pid))return !p.HasExited&&p.StartTime.ToUniversalTime().Ticks==record.processStart;}
        catch(Exception){return false;}
    }
    void HistoryError(){
        if(downloadHistoryError)return;
        downloadHistoryError=true;Note("Не удалось сохранить или прочитать историю загрузок");
    }
    void SaveTransferHistory(Transfer d,bool closing=false){
        if(incognito||resetting||d.op==null||!HistoryKey(d.historyId)||!HistoryPathValid(d.path))return;
        var inProgress=!d.observed||d.active;
        // Throttle progress metadata writes; start, completion and shutdown are immediate.
        if(!closing&&inProgress&&d.savedHistory!=null&&DownloadNow()-d.historySavedAt<3000)return;
        var record=new DownloadRecord{id=d.historyId,path=d.path,sourceOrigin=DownloadOrigin(d.sourceOrigin),started=d.started,received=Math.Max(0,d.received),total=d.total,
            complete=d.complete,active=!closing&&!d.complete&&(inProgress||d.resume),
            reason=closing&&!d.complete&&inProgress?"BrowserClosed":d.reason,
            pid=DownloadProcessId,processStart=DownloadProcessStart};
        string content=json.Serialize(record);
        if(content==d.savedHistory)return;
        string folder=DownloadHistoryRoot, file=Path.Combine(folder,d.historyId+".json"),tmp=null;
        try{
            Directory.CreateDirectory(folder);
            // A history entry explicitly removed by a different regular window
            // should not be resurrected by a late completion poll.
            if(d.savedHistory!=null&&!File.Exists(file)){d.savedHistory=content;return;}
            tmp=Path.Combine(folder,Guid.NewGuid().ToString("N")+".tmp");
            byte[] protectedRecord=EncodeHistory(content,d.historyId);
            using(var fs=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){fs.Write(protectedRecord,0,protectedRecord.Length);fs.Flush(true);}
            if(File.Exists(file))File.Replace(tmp,file,null);
            else File.Move(tmp,file);
            d.savedHistory=content;d.historySavedAt=DownloadNow();downloadHistoryError=false;
        }catch(Exception){HistoryError();}
        finally{if(tmp!=null){try{File.Delete(tmp);}catch(Exception){}}}
    }
    void RefreshDownloadHistory(){
        if(incognito||resetting)return;
        var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var known=downloads.Values.Where(x=>HistoryKey(x.historyId)).ToDictionary(x=>x.historyId,StringComparer.OrdinalIgnoreCase);
        try{
            if(Directory.Exists(DownloadHistoryRoot))
            foreach(var file in Directory.EnumerateFiles(DownloadHistoryRoot,"*.json",SearchOption.TopDirectoryOnly)){
                string key=Path.GetFileNameWithoutExtension(file);
                if(!HistoryKey(key))continue;
                DownloadRecord record;
                try{
                    // Avoid malformed/oversized records blocking the remaining list.
                    byte[] bytes=ReadHistoryRecordBytes(file);bool legacy;
                    string text=DecodeHistory(bytes,key,out legacy);record=json.Deserialize<DownloadRecord>(text);
                    if(record==null||record.id!=key||!HistoryPathValid(record.path)||record.started<=0||record.started>253402300799999L||record.received<0)continue;
                    if(legacy&&!HistoryOwnerAlive(record))MigrateLegacyHistory(file,key,text,bytes);
                }catch(Exception){continue;}
                seen.Add(key);
                Transfer d;
                if(known.TryGetValue(key,out d)){if(d.op!=null)continue;}
                else{
                    d=new Transfer{tab=-999,historyId=key,observed=true};
                    downloads.Add(++sequence,d);
                }
                if(d.path!=record.path)d.existenceKnown=false;
                d.path=record.path;d.sourceOrigin=DownloadOrigin(record.sourceOrigin);d.started=record.started;d.received=record.received;d.total=record.total;
                d.complete=record.complete&&!record.active;d.external=!d.complete&&HistoryOwnerAlive(record);
                d.active=false;d.resume=false;d.paused=false;
                d.reason=d.complete?"":d.external?"OtherWindow":record.active?"BrowserClosed":record.reason??"";
            }
            foreach(var key in downloads.Where(x=>!String.IsNullOrEmpty(x.Value.historyId)&&!seen.Contains(x.Value.historyId)&&
                    (x.Value.op==null||x.Value.observed&&!x.Value.active&&!x.Value.resume&&x.Value.savedHistory!=null)).Select(x=>x.Key).ToArray())downloads.Remove(key);
            downloadHistoryError=false;
        }catch(Exception){HistoryError();}
    }
    void SaveDownloadsOnClose(){
        if(incognito||resetting)return;
        foreach(var d in downloads.Values.Where(x=>x.op!=null)){CaptureTransfer(d);SaveTransferHistory(d,true);}
    }
    bool ForgetDownload(int id){
        Transfer d;
        if(!downloads.TryGetValue(id,out d))return false;
        CaptureTransfer(d);
        if(!d.observed||d.active||d.resume||d.external)return false;
        try{
            if(!incognito&&HistoryKey(d.historyId)&&Directory.Exists(DownloadHistoryRoot))File.Delete(Path.Combine(DownloadHistoryRoot,d.historyId+".json"));
            downloads.Remove(id);return true;
        }catch(Exception){HistoryError();return false;}
    }
    void ClearDownloadHistory(){
        RefreshDownloadHistory();
        foreach(var id in downloads.Keys.ToArray())ForgetDownload(id);
        Transfers(true);
    }
    void ClearPersistentDownloadHistory(){
        // Full profile reset is already separately confirmed and excludes active
        // downloads. Only history metadata files are removed, never payloads.
        if(incognito||!Directory.Exists(DownloadHistoryRoot))return;
        foreach(var file in Directory.EnumerateFiles(DownloadHistoryRoot,"*",SearchOption.TopDirectoryOnly))
            if((Path.GetExtension(file)==".json"||Path.GetExtension(file)==".tmp")&&HistoryKey(Path.GetFileNameWithoutExtension(file)))File.Delete(file);
        downloads.Clear();
    }
}
