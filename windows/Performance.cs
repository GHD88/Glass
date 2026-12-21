using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Core;
using Args=System.Collections.Generic.Dictionary<string,object>;

sealed partial class Glass {
    bool saving, sampling;
    readonly HashSet<int> foreground=new HashSet<int>();
    readonly HashSet<string> exceptions=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string,bool> decisions=new Dictionary<string,bool>(StringComparer.OrdinalIgnoreCase);
    Dictionary<int,double> priorCpu=new Dictionary<int,double>();
    long priorTime;
    DateTime nextSweep;
    static string SiteHost(string uri){
        Uri u;
        return Uri.TryCreate(uri,UriKind.Absolute,out u)&&IsWeb(uri)?u.IdnHost.TrimEnd('.'):"";
    }
    void Options(Args a){
        ComfortOptions(a);
        saving=a.ContainsKey("eco")&&Convert.ToBoolean(a["eco"]);
        exceptions.Clear();
        if(a.ContainsKey("allowed"))foreach(var s in (System.Collections.ArrayList)a["allowed"])
            exceptions.Add(Convert.ToString(s));
        foreach(var p in pages.Values)if(p.loaded)Lean(p,p.view.CoreWebView2.IsSuspended);
        nextSweep=DateTime.MinValue;
    }
    void Lean(Page p,bool low){
        try{
            var c=p.view.CoreWebView2;
            var target=low?CoreWebView2MemoryUsageTargetLevel.Low:CoreWebView2MemoryUsageTargetLevel.Normal;
            if(c.MemoryUsageTargetLevel!=target)c.MemoryUsageTargetLevel=target;
        }catch(Exception){ /* Older runtime: suspension still works. */ }
    }
    bool Protected(Page p){
        return p.id<=0||layout.ContainsKey(p.id)||foreground.Contains(p.id);
    }
    string SleepReason(Page p){
        if(p.keepAwake)return "Закреплена";
        if(p.loading)return "Загрузка страницы";
        if(p.view.CoreWebView2.IsDocumentPlayingAudio)return "Звук";
        if(downloads.Values.Any(d=>d.tab==p.id&&d.op.State==CoreWebView2DownloadState.InProgress))return "Скачивание файла";

        return "";
    }
    bool Busy(Page p){return SleepReason(p)!="";}
    void Sweep(bool now){
        var time=DateTime.UtcNow;
        if(!now&&time<nextSweep)return;
        nextSweep=time.AddSeconds(10);
        int limit=saving?2:minutes;
        if(!now&&limit==0)return;
        foreach(var p in pages.Values.ToArray()){
            if(p.loaded&&!p.view.IsDisposed&&!Protected(p)&&!p.view.CoreWebView2.IsSuspended&&(now||(time-p.hiddenSince).TotalMinutes>=limit))Suspend(p,false);
        }
    }
    async void Measure(){
        if(sampling||!ready)return;
        sampling=true;
        try{
            var kinds=new Dictionary<int,string>();
            var frames=new Dictionary<uint,int>();
            var own=Process.GetCurrentProcess();
            using(own)kinds[own.Id]="GLASS";
            bool partialData=false;
            foreach(var env in new[]{ui.CoreWebView2.Environment,await content}){
                if(!ready)return;
                try{
                    foreach(var proc in env.GetProcessInfos())kinds[(int)proc.ProcessId]=proc.Kind.ToString();
                    if(env==await content){
                        foreach(var detail in await env.GetProcessExtendedInfosAsync()){
                            foreach(var frame in detail.AssociatedFrameInfos)
                                frames[(uint)frame.FrameId]=(int)detail.ProcessInfo.ProcessId;
                        }
                    }
                }catch(Exception){partialData=true;}
            }
            if(!ready)return;
            var clock=Stopwatch.GetTimestamp();
            double elapsed=(clock-priorTime)/(double)Stopwatch.Frequency;
            var cpuNow=new Dictionary<int,double>();
            var processes=new List<object>();
            foreach(var item in kinds){
                try{
                    using(var p=Process.GetProcessById(item.Key)){
                        double seconds=p.TotalProcessorTime.TotalSeconds,old;
                        double cpu=priorCpu.TryGetValue(item.Key,out old)&&elapsed>0?
                            Math.Min(100,Math.Max(0,100*(seconds-old)/elapsed/Environment.ProcessorCount)):-1;
                        cpuNow[item.Key]=seconds;
                        processes.Add(new{pid=item.Key,kind=item.Value,bytes=p.WorkingSet64,cpu});
                    }
                }catch(Exception){partialData=true;}
            }
            priorTime=clock;priorCpu=cpuNow;
            var states=new List<object>();
            foreach(var p in pages.Values){
                if(!p.loaded||p.view.IsDisposed)continue;
                var c=p.view.CoreWebView2;
                int pid=0;
                try{frames.TryGetValue((uint)c.FrameId,out pid);}catch(Exception){}
                states.Add(new{id=p.id,pid,asleep=c.IsSuspended,busy=Busy(p)||p.checkVideo,reason=p.checkVideo?"Видео":SleepReason(p),visible=Protected(p),hits=p.hits});
            }
            Send("usage",new{processes,states,partialData});
        }catch(Exception){if(ready)Send("usage",new{error=true});}
        finally{sampling=false;}
    }
}
