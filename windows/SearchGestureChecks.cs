#if TEST
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using Microsoft.Web.WebView2.Core;
sealed partial class Glass {
    async Task SearchFixture(){
        Check("Isolated profile",DeviceRoot==Path.Combine(Root,"testing"));
        Check("Native gesture straight left",GestureDirection(-70,6,56)=="left");
        Check("Native gesture straight right",GestureDirection(80,-10,56)=="right");
        Check("Native gesture straight down",GestureDirection(3,78,56)=="down");
        Check("Native gesture straight up",GestureDirection(9,-100,56)=="up");
        Check("Short and ambiguous drag ignored",GestureDirection(42,4,56)==""&&GestureDirection(70,65,56)=="");
        Check("Native action whitelist rejects arbitrary code",!gestureAllowed.Contains("exec")&&!gestureAllowed.Contains("external")&&!gestureAllowed.Contains("clearHistory"));
        using(var request=new CancellationTokenSource()){
            hintsRequest=request;hintToken=17;CancelHints(new Dictionary<string,object>{{"token",16}});
            Check("Old cancellation cannot cancel current query",!request.IsCancellationRequested);
            CancelHints(new Dictionary<string,object>{{"token",17}});
            Check("Matching cancellation cancels native request",request.IsCancellationRequested);hintsRequest=null;
        }
        await Eval("if(modal)dismiss();closeLibrary(false);act('home');window.qaErrors=[];addEventListener('error',e=>qaErrors.push(e.message));window.qaPackets=[];window.realHost=host;host=(message,args={})=>{if(message==='webHints'||message==='cancelWebHints')qaPackets.push({message,args});else realHost(message,args)};pref.networkHints=true;window.qaSearchHistory=false;addHistoryItem({title:'alpha actual history',uri:'https://sample.invalid/actual',timestamp:new Date()},()=>qaSearchHistory=true);$('query').focus();$('query').value='';$('query').setSelectionRange(0,0)");
        for(int i=0;i<80;i++){if(await Eval("qaSearchHistory")== "true")break;await Task.Delay(50);}
        await ui.CoreWebView2.CallDevToolsProtocolMethodAsync("Input.insertText",json.Serialize(new{text="alpha"}));
        await Task.Delay(700);
        await AssertUI("Typed query sends one request to consented selected engine","qaPackets.filter(x=>x.message==='webHints').length===1&&qaPackets.find(x=>x.message==='webHints').args.text==='alpha'");
        await AssertUI("Immediate local match contains actual history","matchItems.some(x=>x.uri==='https://sample.invalid/actual'&&historySuggestion(x))");
        await Eval("window.qaFirst=qaPackets.find(x=>x.message==='webHints').args;receiveHints({...qaFirst,items:['alphabet','alpha','alpha notes','alphabet']})");
        await AssertUI("Network before real history and duplicates removed","matchItems.filter(x=>x.title==='alphabet').length===1&&matchItems.findIndex(x=>x.title==='alphabet')<matchItems.findIndex(x=>x.uri==='https://sample.invalid/actual')");
        await AssertUI("Inline ghost does not alter draft","ghostCandidate==='alphabet'&&$('addressGhost').textContent==='bet'&&!$('addressGhost').hidden&&$('query').value==='alpha'");
        await Eval("$('query').dispatchEvent(new KeyboardEvent('keydown',{key:'ArrowDown',bubbles:true,cancelable:true}))");
        await AssertUI("Explicit selection highlights but preserves draft","highlight===0&&$('query').value==='alpha'&&$('addressGhost').hidden");
        await Eval("$('query').dispatchEvent(new KeyboardEvent('keydown',{key:'Escape',bubbles:true,cancelable:true}))");
        await AssertUI("Escape preserves draft and clears actionable match","!matchSource&&$('query').value==='alpha'&&$('addressMatches').inert");
        await Eval("suggestLocal($('query'),matchGeneration,true)");
        await Task.Delay(400);
        await AssertUI("Cached prefix reuses response without extra request","qaPackets.filter(x=>x.message==='webHints').length===1&&ghostCandidate==='alphabet'");
        await Eval("$('query').dispatchEvent(new KeyboardEvent('keydown',{key:'ArrowRight',bubbles:true,cancelable:true}))");
        await Task.Delay(400);
        await AssertUI("Right arrow explicitly accepts ghost without automatic request","$('query').value==='alphabet'&&qaPackets.filter(x=>x.message==='webHints').length===1&&$('addressGhost').hidden");
        await Eval("clearMatches();$('query').value='bravo';$('query').setSelectionRange(5,5);suggestLocal($('query'),matchGeneration,true)");
        for(int i=0;i<100;i++){if(await Eval("matchResults?.raw==='bravo'&&matchResults.nativePending===true&&qaPackets.some(x=>x.message==='webHints'&&x.args.text==='bravo'&&x.args.token===matchResults.token)")=="true")break;await Task.Delay(100);}
        await AssertUI("Observed request bravo","matchResults?.raw==='bravo'&&matchResults.nativePending===true&&qaPackets.some(x=>x.message==='webHints'&&x.args.text==='bravo'&&x.args.token===matchResults.token)");
        await Eval("window.qaOld=qaPackets.find(x=>x.message==='webHints'&&x.args.text==='bravo'&&x.args.token===matchResults.token).args;clearMatches();$('query').value='bravos';$('query').setSelectionRange(6,6);suggestLocal($('query'),matchGeneration,true)");
        for(int i=0;i<100;i++){if(await Eval("matchResults?.raw==='bravos'&&matchResults.nativePending===true&&qaPackets.some(x=>x.message==='webHints'&&x.args.text==='bravos'&&x.args.token===matchResults.token)")=="true")break;await Task.Delay(100);}
        await AssertUI("Observed request bravos","matchResults?.raw==='bravos'&&matchResults.nativePending===true&&qaPackets.some(x=>x.message==='webHints'&&x.args.text==='bravos'&&x.args.token===matchResults.token)");
        await AssertUI("Superseded query cancellation uses exact generation","qaPackets.some(x=>x.message==='cancelWebHints'&&x.args.token===qaOld.token)");
        await Eval("receiveHints({...qaOld,items:['bravo stale']})");
        await AssertUI("Stale response cannot become a clickable item","!matchItems.some(x=>x.title==='bravo stale')&&matchResults.raw==='bravos'");
        await Eval("window.qaNew=qaPackets.find(x=>x.message==='webHints'&&x.args.text==='bravos'&&x.args.token===matchResults.token).args;receiveHints({...qaNew,items:['bravos current']});window.qaNav='';window.realNav=navigate;navigate=uri=>{qaNav=uri};$('search').dispatchEvent(new Event('submit',{bubbles:true,cancelable:true}));navigate=realNav");
        await AssertUI("No explicit selection means raw query, never first remote match","qaNav===engines[pref.engine]+encodeURIComponent('bravos')");
        await Eval("clearMatches();$('query').value='';$('query').dispatchEvent(new InputEvent('input',{inputType:'deleteContentBackward'}));$('query').value='charlie';$('query').dispatchEvent(new InputEvent('input',{inputType:'insertFromPaste'}));window.qaNetCount=qaPackets.filter(x=>x.message==='webHints').length");
        await Task.Delay(300);
        await ui.CoreWebView2.CallDevToolsProtocolMethodAsync("Input.insertText",json.Serialize(new{text="z"}));
        await Task.Delay(400);
        await AssertUI("Paste and typing after paste remain local","qaPackets.filter(x=>x.message==='webHints').length===qaNetCount&&!matchResults.hintsEligible");
        await AssertUI("Credential and address patterns ineligible","!publicHintText($('query'),'password',true)&&!publicHintText($('query'),'api key',true)&&!publicHintText($('query'),'пароль',true)&&!publicHintText($('query'),'hello@example.test',true)&&!publicHintText($('query'),'1234',true)");
        await Eval("setNetworkHintsConsent(false);clearMatches();$('query').value='alpha';$('query').focus();suggestLocal($('query'),matchGeneration,true)");
        await Task.Delay(400);
        await AssertUI("Revocation clears cache and no network suggestions","hintCache.size===0&&qaPackets.filter(x=>x.message==='webHints').length===qaNetCount&&!matchItems.some(x=>x.label.startsWith('Из сети'))");
        await Eval("clearMatches();pref.networkHints=true;window.qaState={engine:'Google',hintsEligible:true,raw:'sample'};for(let i=0;i<150;i++){storeHints({...qaState,raw:'sample'+i},['test'])};storeHints(qaState,['correct']);window.qaOther=cachedHints({...qaState,engine:'Bing'})");
        await AssertUI("Cache max 120 and isolated by provider","hintCache.size===120&&qaOther===null&&cachedHints(qaState)[0]==='correct'");
        await Eval("hintCache.get(hintsKey(qaState)).at=Date.now()-hintCacheTTL-1");
        await AssertUI("Cache expires","cachedHints(qaState)===null");
        await Eval("setNetworkHintsConsent(false);openConfig('Вкладки')");
        await AssertUI("Gesture settings off by default and discoverable","$('gestureEnabled')&&!$('gestureEnabled').checked&&document.querySelectorAll('[data-gesture-direction]').length===4");
        await Eval("$('gestureEnabled').click()");
        await Task.Delay(200);
        Check("Native preference enabled",gestureEnabled&&gestureActions["left"]=="back");
        await AssertUI("First enable opens genuine interactive tutorial","modal==='gestureTraining'&&!!$('gesturePractice')&&gestureOptions().trained");
        await Eval("dismiss();document.querySelector('[data-gesture-direction=left]').value='previous';document.querySelector('[data-gesture-direction=left]').dispatchEvent(new Event('change'))");
        await Task.Delay(200);
        Check("Native configurable allowlisted gesture",gestureActions["left"]=="previous");
        await Eval("$('gestureEnabled').click()");
        await Task.Delay(200);
        Check("Disable stops native watcher",!gestureEnabled&&!gestureTimer.Enabled);
        await AssertUI("Training math and preference validation","classifyGesture(-77,7)==='left'&&classifyGesture(5,-70)==='up'&&classifyGesture(44,0)===''&&classifyGesture(70,65)===''&&gestureOptions({left:'evil'}).left==='back'");
        await AssertUI("No JavaScript errors", "qaErrors.length===0");
        Log("SEARCH AND GESTURE FIXTURE PASS");Close();
    }
}
#endif
