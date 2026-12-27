using System;
using System.Net.Http;
using System.Text;
using Args=System.Collections.Generic.Dictionary<string,object>;
sealed partial class Glass{
    bool feedbackPending;
    async void SendFeedback(Args args){
        int id=Number(args,"id"),status=503;
        bool ok=false;string reason=null;
        if(feedbackPending){Send("feedbackResult",new{id,status=429,ok,reason="busy"});return;}
        feedbackPending=true;
        try{
            string text=Convert.ToString(args["text"]),image=Convert.ToString(args["image"]);
            if(String.IsNullOrWhiteSpace(text)||text.Length>2500||image.Length>5600000)status=400;
            else using(var client=new HttpClient(new HttpClientHandler{UseCookies=false,AllowAutoRedirect=false})){
                var origin=PublicAccountOrigin;
                int timeout=75;
#if TEST
                // Only an explicitly selected local fixture may stand in for the production endpoint.
                if(Environment.GetEnvironmentVariable("GLASS_FEEDBACK_TEST_ORIGIN")=="http://127.0.0.1:18474"){
                    origin="http://127.0.0.1:18474";timeout=3;
                }
#endif
                client.Timeout=TimeSpan.FromSeconds(timeout);
                client.MaxResponseContentBufferSize=65536;
                using(var reply=await client.PostAsync(origin+"/api/feedback",new StringContent(json.Serialize(new{text,image}),Encoding.UTF8,"application/json"))){
                    status=(int)reply.StatusCode;
                    if(reply.IsSuccessStatusCode){
                        var result=json.Deserialize<Args>(await reply.Content.ReadAsStringAsync());
                        object value;
                        ok=result!=null&&result.TryGetValue("ok",out value)&&value is bool&&(bool)value;
                        if(!ok){reason="response";status=502;}
                    }
                }
            }
        }catch(OperationCanceledException){status=504;reason="timeout";}
        catch(HttpRequestException){status=503;reason="connection";}
        catch(Exception e){status=502;reason="response";System.Diagnostics.Debug.WriteLine(e.GetType().Name);}
        finally{feedbackPending=false;if(!IsDisposed&&!resetting)Send("feedbackResult",new{id,status,ok,reason});}
    }
}
