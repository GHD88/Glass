#if TEST
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Core;
sealed partial class Glass{
    const string BackgroundSite="https://sample.invalid/";
    async Task WaitBackground(string condition){
        for(int i=0;i<100;i++){if(await Eval(condition)=="true")return;await Task.Delay(100);}
        Log("Background wait state "+await Eval("[tabs.size,window.qaCount,activeTabId,window.qaOrig,modal,libraryType]"));throw new InvalidOperationException("Background wait: "+condition);
    }
    async Task MiddleClick(CoreWebView2 core,string expression,string button="middle"){
        var point=json.Deserialize<double[]>(await core.ExecuteScriptAsync(expression));
        Check("Click target coordinates",point!=null&&point.Length==2);
        await core.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent",json.Serialize(new{type="mouseMoved",x=point[0],y=point[1]}));
        await core.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent",json.Serialize(new{type="mousePressed",x=point[0],y=point[1],button,buttons=button=="middle"?4:1,clickCount=1}));
        await core.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent",json.Serialize(new{type="mouseReleased",x=point[0],y=point[1],button,buttons=0,clickCount=1}));
    }
    static string ClickPoint(string selector){
        return "(()=>{const b=document.querySelector("+jsQuote(selector)+");b.scrollIntoView({block:'center',inline:'nearest',behavior:'instant'});const r=b.getBoundingClientRect();return [r.x+r.width/2,r.y+r.height/2]})()";
    }
    static string jsQuote(string s){return "'"+s.Replace("\\","\\\\").Replace("'","\\'")+"'";}
    async Task ExpectBackground(CoreWebView2 core,string exp,string uri,string name){
        await Task.Delay(400); // Let the slide-in library and suggestion animations settle.
        await Eval("window.qaOrig=activeTabId;window.qaCount=tabs.size;window.qaOrigUri=active().uri;window.qaExisting=new Set(tabs.keys())");
        Log("Testing "+name);
        await MiddleClick(core,exp);
        await WaitBackground("tabs.size===qaCount+1");
        await AssertUI(name,"activeTabId===qaOrig&&active().uri===qaOrigUri&&[...tabs].find(([id])=>!qaExisting.has(id))[1].uri==="+jsQuote(uri));
    }
    async Task BackgroundLinksFixture(){
        Check("Isolated profile",DeviceRoot==Path.Combine(Root,"testing"));
        var dir=Path.Combine(Root,"testing");
        foreach(var name in new[]{"ordinary.html","blank.html","frame-target.html","shadow.html","left.html","quick.html","group.html","bookmark.html","history.html","note.html","suggestion.html"})File.WriteAllText(Path.Combine(dir,name),"<html><body>Fixture</body></html>");
        File.WriteAllText(Path.Combine(dir,"frame.html"),"<html><body><a id='frameLink' href='frame-target.html'>Frame link</a></body></html>");
        File.WriteAllText(Path.Combine(dir,"middle.html"),"<html><body style='font:20px Arial'><a id='ordinary' href='ordinary.html?q=one#two'><span>Ordinary link</span></a><br><a id='blank' href='blank.html' target='_blank'>Target blank</a><br><a id='left' href='left.html'>Left click</a><br><iframe id='frame' src='frame.html' width='400' height='80'></iframe><br><iframe id='cross' src='https://sample-frame.invalid/frame.html' width='400' height='80'></iframe><div id='shadow'></div><script>document.getElementById('shadow').attachShadow({mode:'open'}).innerHTML='<a href=\"shadow.html\">Shadow link</a>'</script></body></html>");
        await Eval("if(modal){if(modal==='sessionRecovery'){modal='';$('overlay').hidden=true}else dismiss()}window.qaErrors=[];addEventListener('error',e=>qaErrors.push(e.message));window.qaSite=createNewTab(true,'"+BackgroundSite+"middle.html')");
        int id=Int32.Parse(await Eval("qaSite"));
        Page page=null;
        for(int i=0;i<150;i++){if(pages.TryGetValue(id,out page)&&page.loaded&&!page.loading&&page.view.CoreWebView2.Source==BackgroundSite+"middle.html")break;await Task.Delay(100);}
        Check("Real web page ready",page!=null&&page.loaded&&!page.loading);
        var c=page.view.CoreWebView2;
        Check("No privileged content bridge",!c.Settings.IsWebMessageEnabled&&!c.Settings.AreHostObjectsAllowed);
        await ExpectBackground(c,ClickPoint("#ordinary span"),BackgroundSite+"ordinary.html?q=one#two","Ordinary link in background");
        await ExpectBackground(c,ClickPoint("#blank"),BackgroundSite+"blank.html","Target blank middle stays background");
        await ExpectBackground(c,"(()=>{const f=document.querySelector('#frame'),r=f.getBoundingClientRect(),a=f.contentDocument.querySelector('#frameLink').getBoundingClientRect();return [r.x+f.clientLeft+a.x+a.width/2,r.y+f.clientTop+a.y+a.height/2]})()",BackgroundSite+"frame-target.html","Frame link stays background");
        await ExpectBackground(c,"(()=>{const f=document.querySelector('#cross'),r=f.getBoundingClientRect();return [r.x+f.clientLeft+30,r.y+f.clientTop+17]})()","https://sample-frame.invalid/frame-target.html","Cross-origin frame link stays background");
        await ExpectBackground(c,"(()=>{const r=document.querySelector('#shadow').shadowRoot.querySelector('a').getBoundingClientRect();return [r.x+r.width/2,r.y+r.height/2]})()",BackgroundSite+"shadow.html","Shadow link stays background");
        await Eval("window.qaCount=tabs.size");
        await c.ExecuteScriptAsync("document.querySelector('#ordinary').dispatchEvent(new MouseEvent('auxclick',{button:1,bubbles:true,cancelable:true}))");
        await Task.Delay(400);await AssertUI("Synthetic event ignored","tabs.size===qaCount&&activeTabId===qaSite");
        await MiddleClick(c,ClickPoint("#blank"),"left");
        await WaitBackground("activeTabId!==qaSite&&active().uri==='"+BackgroundSite+"blank.html'");
        await AssertUI("Normal target blank remains foreground","tabs.size===qaCount+1");
        await Eval("switchToTab(qaSite)");
        await Task.Delay(300);
        await MiddleClick(c,ClickPoint("#left"),"left");
        await WaitBackground("activeTabId===qaSite&&active().uri==='"+BackgroundSite+"left.html'");
        await AssertUI("Normal left click stays same tab","tabs.size===qaCount+1");
        await Eval("act('home');pref.spaces[pref.space].quick=[{title:'Quick',uri:'"+BackgroundSite+"quick.html'}];space().groups=[{title:'Group',icon:'folder',links:[{title:'Group link',uri:'"+BackgroundSite+"group.html'}]}];drawHome()");
        await Task.Delay(300);
        await ExpectBackground(ui.CoreWebView2,ClickPoint("#quick [data-act=quick]"),BackgroundSite+"quick.html","Home quick link stays background");
        await ExpectBackground(ui.CoreWebView2,ClickPoint("#cards [data-act=preview]"),BackgroundSite+"group.html","Home group link stays background");
        await Eval("window.qaBook=false;addFavorite({title:'Bookmark',uri:'"+BackgroundSite+"bookmark.html'},()=>{refreshBookmarks();qaBook=true})");
        await WaitBackground("qaBook&&!!document.querySelector('#bookLinks [data-act=bookLink]')");
        await ExpectBackground(ui.CoreWebView2,ClickPoint("#bookLinks [data-act=bookLink]"),BackgroundSite+"bookmark.html","Bookmark bar stays current");
        await Eval("library('favorites')");
        await WaitBackground("!!document.querySelector('#library [data-act=visit]')");
        await ExpectBackground(ui.CoreWebView2,ClickPoint("#library [data-act=visit]"),BackgroundSite+"bookmark.html","Bookmark library stays current");
        await Eval("closeLibrary(false);window.qaHist=false;addHistoryItem({title:'History test',uri:'"+BackgroundSite+"history.html',timestamp:new Date()},()=>qaHist=true)");
        await WaitBackground("qaHist");await Eval("library('history')");
        await WaitBackground("records.some(x=>x.uri==='"+BackgroundSite+"history.html')");
        await Eval("$('filter').value='History test';$('filter').dispatchEvent(new Event('input'));renderLibrary()");
        var row=json.Deserialize<string>(await Eval("'#library [data-act=visit][data-arg=\"'+records.findIndex(x=>x.uri==='"+BackgroundSite+"history.html')+'\"]'"));
        await ExpectBackground(ui.CoreWebView2,ClickPoint(row),BackgroundSite+"history.html","History link stays current");
        await Eval("closeLibrary(false);pref.notes=[{title:'Note',uri:'"+BackgroundSite+"note.html',text:'Note fixture'}];openGlassNotes()");
        await WaitBackground("!!document.querySelector('[data-act=noteLink]')");
        await ExpectBackground(ui.CoreWebView2,ClickPoint("[data-act=noteLink]"),BackgroundSite+"note.html","Note link stays current");
        await Eval("if(modal)dismiss();closeLibrary(false);$('query').focus();drawMatches($('query'),[{title:'Suggestion',uri:'"+BackgroundSite+"suggestion.html',label:'History',icon:'history'}])");
        await WaitBackground("!!$('match-0')");
        await ExpectBackground(ui.CoreWebView2,ClickPoint("#match-0"),BackgroundSite+"suggestion.html","Search suggestion stays current");
        await AssertUI("No JavaScript errors","qaErrors.length===0");
        await Eval("if(modal)dismiss();clearMatches();closeLibrary(false);window.qaRegular=tabs.size;$('privateNew').click()");
        var priv=await WaitPrivate();
        await priv.Eval("window.qaPrivate=createNewTab(true,'"+BackgroundSite+"middle.html')");
        int pid=Int32.Parse(await priv.Eval("qaPrivate"));Page privatePage=null;
        for(int i=0;i<150;i++){if(priv.pages.TryGetValue(pid,out privatePage)&&privatePage.loaded&&!privatePage.loading&&privatePage.view.CoreWebView2.Source==BackgroundSite+"middle.html")break;await Task.Delay(100);}
        Check("Private page ready",privatePage!=null&&privatePage.loaded&&!privatePage.loading&&privatePage.view.CoreWebView2.Profile.IsInPrivateModeEnabled);
        await priv.ExpectBackground(privatePage.view.CoreWebView2,ClickPoint("#ordinary span"),BackgroundSite+"ordinary.html?q=one#two","Private middle click stays in private tab");
        await AssertUI("Regular tab count unchanged","tabs.size===qaRegular");
        Check("Private profile remains isolated",privatePage.view.CoreWebView2.Profile.IsInPrivateModeEnabled);
        Log("Background links fixture done");Close();
    }
}
#endif
