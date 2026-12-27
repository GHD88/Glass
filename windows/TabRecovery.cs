using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Core;

sealed partial class Glass {
    static readonly TimeSpan TabStartupTimeout=TimeSpan.FromSeconds(20);

    static async Task<T> AwaitTabStartup<T>(Task<T> operation,Task deadline){
        await AwaitTabStartup((Task)operation,deadline);
        return await operation;
    }
    static async Task AwaitTabStartup(Task operation,Task deadline){
        if(await Task.WhenAny(operation,deadline)==operation || operation.IsCompleted){
            await operation;
            return;
        }
        // WebView2 startup accepts no cancellation token. Observe a late fault, but
        // never let it act on this tab once the caller disposed the stale controller.
        ObserveLateFault(operation);
        throw new TimeoutException();
    }
    static void ObserveLateFault(Task operation){
        operation.ContinueWith(fault=>{var ignored=fault.Exception;},CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted|TaskContinuationOptions.ExecuteSynchronously,TaskScheduler.Default);
    }

    void RefreshFailedTabEnvironment(Lazy<Task<CoreWebView2Environment>> environment,bool force){
        if(object.ReferenceEquals(environment,webEnv)&&environment!=null&&
            (force||(environment.IsValueCreated&&(environment.Value.IsFaulted||environment.Value.IsCanceled))))
            webEnv=NewContentEnvironment();
    }

    void NavigateTab(Page p,string uri){
        p.domainWarning=null;
        p.pending=uri;
        if(!p.loaded||p.view.IsDisposed)return;
        try {
            Resume(p);
            p.view.CoreWebView2.Navigate(uri);
        } catch(Exception) { FailTab(p,"renderer"); }
    }
    void ReloadTab(Page p){
        if(p.domainWarning!=null){NavigateTab(p,p.domainWarning.uri);return;}
        if(!p.loaded||p.view.IsDisposed)return;
        try {
            Resume(p);
            p.view.CoreWebView2.Reload();
        } catch(Exception) { FailTab(p,"renderer"); }
    }
    void FailTab(Page p,string kind){
        Page live;
        if(IsDisposed||Disposing||!pages.TryGetValue(p.id,out live)||
            !object.ReferenceEquals(live,p))return;
        pages.Remove(p.id);
        ForgetTranslation(p.id);
        if(!p.view.IsDisposed)p.view.Dispose();
        RecordIssue("Ошибка вкладки: "+kind);
        Send("pageError",new{tabId=p.id,kind,uri=p.pending});
    }
}
