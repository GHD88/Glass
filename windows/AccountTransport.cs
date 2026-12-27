using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

sealed partial class Glass {
    // Only the original endpoint receives a request. No fallback hosts or redirected credentials.
    static bool AccountTransient(int code){return code==502||code==503||code==504;}
    static bool AccountMayRetry(HttpRequestException error,bool replaySafe){
        if(NetworkFailureCode(error)=="tls"||NetworkFailureCode(error)=="proxy")return false;
        for(Exception e=error;e!=null;e=e.InnerException){
            var web=e as WebException;
            if(web!=null&&(web.Status==WebExceptionStatus.ConnectFailure||web.Status==WebExceptionStatus.NameResolutionFailure))
                return true; // No application data reached the service.
        }
        return replaySafe;
    }
    static async Task<HttpResponseMessage> PostAccountJson(HttpClient client,Uri url,string body,bool replaySafe,
                                                          string token,CancellationToken cancel){
        using(var budget=CancellationTokenSource.CreateLinkedTokenSource(cancel)){
            budget.CancelAfter(client.Timeout);
            for(int attempt=0;;attempt++){
                using(var request=new HttpRequestMessage(HttpMethod.Post,url)){
                    request.Headers.ExpectContinue=false;
                    if(attempt>0)request.Headers.ConnectionClose=true;
                    if(!String.IsNullOrEmpty(token))request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",token);
                    request.Content=new StringContent(body,Encoding.UTF8,"application/json");
                    try{
                        var response=await client.SendAsync(request,budget.Token);
                        if(attempt!=0||!replaySafe||!AccountTransient((int)response.StatusCode)||response.Headers.RetryAfter!=null)
                            return response;
                        response.Dispose();
                    }catch(HttpRequestException e){
                        if(attempt!=0||!AccountMayRetry(e,replaySafe))throw;
                    }
                }
                await Task.Delay(750,budget.Token);
            }
        }
    }
}
