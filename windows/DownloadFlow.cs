using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

sealed partial class Glass{
    readonly Dictionary<int,Page> detachedDownloads=new Dictionary<int,Page>();
    // Only the scheme/host/port are retained. Never persist full pages,
    // paths, search strings, fragments, credentials or signed download URLs.
    static string DownloadOrigin(string address){
        Uri u;
        if(!Uri.TryCreate(address,UriKind.Absolute,out u)||u.Scheme!="https"&&u.Scheme!="http"||String.IsNullOrEmpty(u.Host)||!String.IsNullOrEmpty(u.UserInfo))return "";
        string origin=u.GetLeftPart(UriPartial.Authority);return origin.Length<=2048?origin:"";
    }
    static string DownloadSource(Page p,CoreWebView2 core,string downloader){
        string origin=p.committed?DownloadOrigin(p.committedUri):"";
        if(String.IsNullOrEmpty(origin))origin=DownloadOrigin(p.popupDownloadOrigin);
        if(String.IsNullOrEmpty(origin))origin=DownloadOrigin(core.Source);
        if(String.IsNullOrEmpty(origin))origin=DownloadOrigin(downloader);
        return origin;
    }
    static bool SecureDownloadOrigin(string address){
        Uri u;
        return Uri.TryCreate(address,UriKind.Absolute,out u)&&u.Scheme=="https"&&String.IsNullOrEmpty(u.UserInfo);
    }
    static bool DownloadNeedsReview(string path,string uri,string source){
        string name=Path.GetFileName(path??"").TrimEnd(' ','.');
        if(name.Any(x=>Char.IsControl(x)||x>='\u202a'&&x<='\u202e'||x>='\u2066'&&x<='\u2069'||x>='\u200b'&&x<='\u200f'))return true;
        string ext=Path.GetExtension(name).ToLowerInvariant();
        if(!Risky(name))return false;
        string previous=Path.GetExtension(Path.GetFileNameWithoutExtension(name)).ToLowerInvariant();
        if("|.pdf|.doc|.docx|.txt|.xls|.xlsx|.ppt|.pptx|.jpg|.jpeg|.png|.gif|.webp|.mp3|.mp4|.zip|.rar|.7z|".Contains("|"+previous+"|")&&previous.Length>0)return true;
        if("|.dll|.scr|.com|.bat|.cmd|.ps1|.psm1|.js|.jse|.vbs|.vbe|.wsf|.hta|.lnk|.url|.reg|.cpl|.docm|.xlsm|.jar|".Contains("|"+ext+"|"))return true;
        // HTTPS does not make an executable trustworthy. This only avoids
        // a duplicate Glass confirmation at download time. WebView2 safety
        // UI and the existing explicit warning before opening it stay on.
        return !SecureDownloadOrigin(uri)||(IsWeb(source)&&!SecureDownloadOrigin(source));
    }
    static bool SameDownloadUrl(string x,string y){
        Uri a,b;
        return Uri.TryCreate(x,UriKind.Absolute,out a)&&Uri.TryCreate(y,UriKind.Absolute,out b)&&
            String.Equals(a.GetLeftPart(UriPartial.Query),b.GetLeftPart(UriPartial.Query),StringComparison.Ordinal);
    }
    void ReleaseDownloadStateGuard(Page p,CoreWebView2 core){
        // Keep the failed navigation identity but allow the original page to
        // resume normal title/history updates after WebView2 returns to it.
        if(p.downloadNavigationKnown&&p.downloadRestored&&p.committed&&p.downloadNavigation!=0&&p.completedNavigation==p.downloadNavigation&&
            IsWeb(core.Source)&&String.Equals(core.Source,p.committedUri,StringComparison.Ordinal))p.downloadNavigationKnown=false;
    }
    void RestoreDownloadNavigation(Page p,CoreWebView2 core){
        if(p.view.IsDisposed)return;
        if(p.downloadRestored){ReleaseDownloadStateGuard(p,core);return;}
        p.downloadRestored=true;
        p.loading=false;p.initialLoadPending=false;p.status=p.committedStatus;
        p.pending=p.committed?p.committedUri:"";
        bool discardPopup=p.popupCandidate&&!p.committed;
        Send("downloadNavigation",new{tabId=p.id,blank=!p.committed,discardPopup,sourceTab=p.popupSourceTab,
            uri=p.committedUri??"",title=p.committedTitle??"",canGoBack=core.CanGoBack,canGoForward=core.CanGoForward});
        if(!discardPopup)Position(p);
        ReleaseDownloadStateGuard(p,core);
    }
    bool AwaitingNavigationResult(Page p,ulong navigation){
        Page live;
        return !IsDisposed&&!Disposing&&p.view!=null&&!p.view.IsDisposed&&pages.TryGetValue(p.id,out live)&&object.ReferenceEquals(live,p)&&
            p.navigation==navigation&&!p.loading&&p.domainWarning==null&&!(navigation!=0&&p.downloadNavigation==navigation);
    }
    async void FinishCanceledNavigation(Page p,CoreWebView2 core,ulong navigation){
        // A canceled navigation may be an attachment; don't destroy the view
        // until its native download callback had time to classify it.
        await Task.Delay(4000);
        if(!AwaitingNavigationResult(p,navigation))return;
        if(p.popupCandidate&&!p.committed||p.documentNavigation!=navigation)RestoreDownloadNavigation(p,core);
        else UpdateState(p,6);
    }
    async void ReportNavigationFailure(Page p,ulong navigation,CoreWebView2WebErrorStatus status){
        await Task.Delay(p.popupCandidate?1800:900);
        if(!AwaitingNavigationResult(p,navigation))return;
        if(p.provisionalPopup){p.provisionalPopup=false;Position(p);}
        // Security/authentication/cancellation/HTTP failures remain manual.
        string retryToken=p.status==0&&TransientInitialFailure(status,p.retryEvidence)?OfferInitialRetry(p,true,navigation):"";
        ClearInitialRetry(p);
        RecordIssue("Ошибка сети");Send("pageError",new{tabId=p.id,kind="network",uri=p.pending,retryToken});
    }
    void HandleDownload(Page p,CoreWebView2 core,CoreWebView2DownloadStartingEventArgs e){
        var op=e.DownloadOperation;
        string requested=e.ResultFilePath,actual=op.ResultFilePath;
        // Preserve the never-committed popup identity through a late error.
        // Downloads initiated by actual, already committed content do not
        // represent failed main-frame navigations.
        bool navigation=p.popupCandidate&&!p.committed||
            !p.downloadRestored&&p.documentNavigation!=p.navigation&&p.navigation!=0&&SameDownloadUrl(p.pending,op.Uri);
        if(navigation){ClearInitialRetry(p);autoRetryOffers.Remove(p.id);p.downloadNavigationKnown=true;p.downloadNavigation=p.navigation;}
#if TEST
        bool flow=Array.IndexOf(Environment.GetCommandLineArgs(),"--download-flow-fixture")>=0;
        if(flow){e.ResultFilePath=Path.Combine(Root,"testing","download-"+Guid.NewGuid().ToString("N")+Path.GetExtension(requested));}
        else {e.ResultFilePath=Path.Combine(Root,"testing","sample.txt");requested=actual=e.ResultFilePath;}
        e.Handled=true;
        Log("Download starting navigation="+navigation+" provisional="+p.provisionalPopup);
#endif
        bool review=DownloadNeedsReview(requested,op.Uri,core.Source)||DownloadNeedsReview(actual,op.Uri,core.Source);
        bool allow=true;
        if(review){
#if TEST
            if(flow){Log("High risk download review");allow=false;}
            else
#endif
            allow=MessageBox.Show(Frame,"У файла есть признаки повышенного риска. Загружайте только из доверенного источника.\n\n"+Path.GetFileName(requested)+"\n"+SiteHost(op.Uri)+"\n\nПродолжить загрузку?","Проверка загрузки",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)==DialogResult.Yes;
        }
        if(!allow){e.Cancel=true;if(navigation)RestoreDownloadNavigation(p,core);Note("Загрузка отменена");return;}
        int id=++sequence;
        var transfer=new Transfer{op=op,tab=p.id,path=e.ResultFilePath,sourceOrigin=DownloadSource(p,core,op.Uri),started=DownloadNow(),historyId=incognito?null:Guid.NewGuid().ToString("N")};downloads.Add(id,transfer);CaptureTransfer(transfer);SaveTransferHistory(transfer);
        op.BytesReceivedChanged+=(x,y)=>dirty=true;
        op.StateChanged+=(x,y)=>{
            CaptureTransfer(transfer);SaveTransferHistory(transfer);dirty=true;
#if TEST
            Log("Download state "+op.State+" reason "+op.InterruptReason+" bytes "+op.BytesReceived);
#endif
        };
        dirty=true;
        if(navigation)RestoreDownloadNavigation(p,core);
        // Keep WebView2's own file prompts and safety dialogs enabled.
        Note("Загрузка началась. Все загрузки — Ctrl+J");
    }
    bool TransferNeedsView(int tab){
        foreach(var d in downloads.Values.Where(x=>x.tab==tab)){
            CaptureTransfer(d);
            if(!d.observed||d.active||d.resume&&!d.complete)return true;
        }
        return false;
    }
    void CloseContentPage(Page p){
        ClearInitialRetry(p);
        pages.Remove(p.id);
#if TEST
        Log("Closing content "+p.id+" active transfer="+TransferNeedsView(p.id));
#endif
        if(TransferNeedsView(p.id)&&!p.view.IsDisposed){
            p.view.Visible=false;detachedDownloads[p.id]=p; // preserve the active transfer
        }else if(!p.view.IsDisposed)p.view.Dispose();
    }
    void ReleaseDetachedDownloadPages(){
        foreach(var id in detachedDownloads.Keys.ToArray()){
            if(TransferNeedsView(id))continue;
            var p=detachedDownloads[id];detachedDownloads.Remove(id);
#if TEST
            Log("Releasing detached content "+id);
#endif
            if(!p.view.IsDisposed)p.view.Dispose();
        }
    }
}
