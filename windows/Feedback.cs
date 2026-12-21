using System;
using System.Net.Http;
using System.Text;
using Args=System.Collections.Generic.Dictionary<string,object>;
sealed partial class Glass{
    bool feedbackPending;
    async void SendFeedback(Args args){
        int id=Number(args,"id"),status=503;
        bool ok=false;
        if(feedbackPending){Send("feedbackResult",new{id,status=429,ok});return;}
        feedbackPending=true;
        try{
            string text=Convert.ToString(args["text"]),image=Convert.ToString(args["image"]);
            if(String.IsNullOrWhiteSpace(text)||text.Length>2500||image.Length>5600000)status=400;
            else using(var client=new HttpClient(new HttpClientHandler{UseCookies=false,AllowAutoRedirect=false})){
                client.Timeout=TimeSpan.FromSeconds(45);
                client.MaxResponseContentBufferSize=65536;
                using(var reply=await client.PostAsync(PublicAccountOrigin+"/api/feedback",new StringContent(json.Serialize(new{text,image}),Encoding.UTF8,"application/json"))){
                    status=(int)reply.StatusCode;
                    if(reply.IsSuccessStatusCode){
                        var result=json.Deserialize<Args>(await reply.Content.ReadAsStringAsync());
                        ok=result.ContainsKey("ok")&&Convert.ToBoolean(result["ok"]);
                    }
                }
            }
        }catch(Exception e){System.Diagnostics.Debug.WriteLine(e.GetType().Name);}
        finally{feedbackPending=false;if(!IsDisposed&&!resetting)Send("feedbackResult",new{id,status,ok});}
    }
}
