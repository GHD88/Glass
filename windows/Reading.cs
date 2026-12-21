using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Linq;
using Args=System.Collections.Generic.Dictionary<string,object>;
sealed partial class Glass {
    int readingToken;
    const string VisibleText="(()=>{const s=(document.body?.innerText||'').trim();return s.slice(0,250001)})()";
    async Task<string> PageWords(Page page,string address,bool article=false){
        if(page==null||page.id<=0||page.view.IsDisposed||!page.loaded||page.loading)return null;
        var core=page.view.CoreWebView2;
        if(!IsWeb(address)||core.Source!=address)return null;
        bool sleeping=core.IsSuspended;
        var nav=page.navigation;
        if(sleeping)core.Resume();
        try{
            var result=await core.ExecuteScriptAsync(article?ArticleScript:VisibleText);
            if(page.view.IsDisposed||core.Source!=address||nav!=page.navigation)return null;
            return json.Deserialize<string>(result);
        }finally{
            if(sleeping&&!page.view.IsDisposed)Suspend(page,false);
        }
    }
    async void ReadForTools(string action,Args a,Page page){
        int token=readingToken=Number(a,"token");
        if(action=="stopReading")return;
        try{
            if(action=="readPage"||action=="readArticle"){
                string uri=Convert.ToString(a["uri"]);
                string value=await PageWords(page,uri,action=="readArticle");
                if(token==readingToken)Send(action=="readArticle"?"articleWords":"pageWords",new{token,uri,text=value});
                return;
            }
            string q=Convert.ToString(a["query"]).Trim();
            if(q.Length==0||q.Length>160)return;
            int skipped=0,limited=0;
            var hits=new List<object>();
            foreach(Args item in (System.Collections.ArrayList)a["sources"]){
                if(token!=readingToken)return;
                int id=Number(item,"id");
                Page p;
                string uri=Convert.ToString(item["uri"]);
                string value=null;
                try{if(pages.TryGetValue(id,out p))value=await PageWords(p,uri);}catch(Exception){}
                if(String.IsNullOrWhiteSpace(value)){skipped++;continue;}
                if(value.Length>250000){limited++;value=value.Substring(0,250000);}
                var pos=value.IndexOf(q,StringComparison.OrdinalIgnoreCase);
                if(pos<0)continue;
                int start=Math.Max(0,pos-70),end=Math.Min(value.Length,pos+q.Length+110);
                if(start>0&&Char.IsLowSurrogate(value[start]))start--;
                if(end<value.Length&&Char.IsLowSurrogate(value[end]))end++;
                hits.Add(new{id,uri,before=value.Substring(start,pos-start),match=value.Substring(pos,q.Length),after=value.Substring(pos+q.Length,end-pos-q.Length)});
            }
            if(token==readingToken)Send("wordHits",new{token,hits,skipped,limited});
        }catch(Exception){if(token==readingToken)Send("readingError",new{token});}
    }
}
