#if TEST
using System;
using System.IO;
using System.Threading.Tasks;
sealed partial class Glass{
    async Task HomePinsFixture(){
        Check("Isolated profile",DeviceRoot==Path.Combine(Root,"testing"));
        await Eval("if(modal){if(modal==='sessionRecovery'){modal='';$('overlay').hidden=true}else dismiss()}act('home');window.qaErrors=[];addEventListener('error',e=>qaErrors.push(e.message));window.qaPin={title:'Pinned example',uri:'https://example.invalid/a'};pref.spaces=[{title:'QA room',quick:[{title:'First',uri:'https://example.invalid/first'},qaPin,{title:'Last',uri:'https://example.invalid/last'}],groups:[{title:'QA group',icon:'folder',links:[qaPin]}]},{title:'Other room',quick:[qaPin],groups:[]}];pref.space=0;save();drawHome();window.qaBookmark=false;window.qaHistory=false;addFavorite(qaPin,()=>qaBookmark=true);addHistoryItem({...qaPin,timestamp:new Date()},()=>qaHistory=true)");
        for(int i=0;i<60&&await Eval("qaBookmark&&qaHistory")!="true";i++)await Task.Delay(100);
        await AssertUI("Test records created","qaBookmark&&qaHistory");
        await AssertUI("Independent native buttons","document.querySelectorAll('#quick .quickSlot').length===3&&document.querySelectorAll('#quick .quickRemove').length===3&&document.querySelectorAll('#quick button button').length===0&&document.querySelectorAll('#quick [data-act=addLink]').length===1");
        foreach(var size in new[]{new[]{1366,768},new[]{800,620},new[]{520,360},new[]{360,280}}){
            await ui.CoreWebView2.CallDevToolsProtocolMethodAsync("Emulation.setDeviceMetricsOverride",json.Serialize(new{width=size[0],height=size[1],deviceScaleFactor=1,mobile=false}));
            await Task.Delay(180);
            await Eval("document.querySelector('#quick .quickRemove').focus();document.querySelector('#quick .quickSlot').scrollIntoView({block:'center',inline:'nearest'})");
            for(int i=0;i<30&&await Eval("getComputedStyle(document.querySelector('#quick .quickRemove')).opacity==='1'")!="true";i++)await Task.Delay(50);
            Log("PIN GEOMETRY "+await Eval("(()=>{const b=document.querySelector('#quick .quickRemove'),r=b.getBoundingClientRect(),c=getComputedStyle(b),hit=document.elementFromPoint(r.x+r.width/2,r.y+r.height/2);return [r.toJSON(),c.opacity,c.pointerEvents,hit?.outerHTML.slice(0,200),document.activeElement?.outerHTML.slice(0,200),document.body.className]})()"));
            await AssertUI("Delete button fits "+size[0],"(()=>{const b=document.querySelector('#quick .quickRemove'),r=b.getBoundingClientRect();return r.width>=22&&r.height>=22&&r.left>=0&&r.right<=innerWidth+1&&r.top>=0&&r.bottom<=innerHeight+1&&getComputedStyle(b).opacity==='1'&&getComputedStyle(b).pointerEvents==='auto'&&b.contains(document.elementFromPoint(r.x+r.width/2,r.y+r.height/2))})()");
        }
        await ui.CoreWebView2.CallDevToolsProtocolMethodAsync("Emulation.setDeviceMetricsOverride",json.Serialize(new{width=1000,height=700,deviceScaleFactor=1,mobile=false}));
        await Task.Delay(240);
        await Eval("document.activeElement.blur();window.qaActive=activeTabId;window.qaTabs=tabs.size;window.qaUri=active().uri");
        var hover=json.Deserialize<double[]>(await Eval("(()=>{const r=document.querySelector('#quick [data-act=quick][data-arg=\"1\"] .tile').getBoundingClientRect();return [r.x+r.width/2,r.y+r.height/2]})()"));
        await ui.CoreWebView2.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent",json.Serialize(new{type="mouseMoved",x=hover[0],y=hover[1]}));
        await Task.Delay(250);
        await AssertUI("Hover reveals independent X","getComputedStyle(document.querySelector('#quick [data-act=removeQuick][data-arg=\"1\"]')).opacity==='1'");
        await Task.Delay(200);
        await Snapshot("HomeRemove",ui.CoreWebView2);
        var point=json.Deserialize<double[]>(await Eval("(()=>{const b=document.querySelector('#quick [data-act=removeQuick][data-arg=\"1\"]'),r=b.getBoundingClientRect();return [r.x+r.width/2,r.y+r.height/2]})()"));
        await ui.CoreWebView2.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent",json.Serialize(new{type="mouseMoved",x=point[0],y=point[1]}));
        await Task.Delay(180);
        await ui.CoreWebView2.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent",json.Serialize(new{type="mousePressed",x=point[0],y=point[1],button="left",buttons=1,clickCount=1}));
        await ui.CoreWebView2.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent",json.Serialize(new{type="mouseReleased",x=point[0],y=point[1],button="left",buttons=0,clickCount=1}));
        await Task.Delay(350);
        await AssertUI("Mouse removes only selected shortcut","space().quick.map(x=>x.title).join(',')==='First,Last'&&document.querySelectorAll('#quick .quickSlot').length===2");
        await AssertUI("Removal does not navigate","activeTabId===qaActive&&tabs.size===qaTabs&&active().uri===qaUri&&active().home");
        await AssertUI("Other room and group intact","pref.spaces[1].quick.length===1&&space().groups[0].links[0].uri===qaPin.uri");
        await AssertUI("Persistent settings updated","JSON.parse(localStorage.getItem('glass.v1')).spaces[0].quick.map(x=>x.title).join(',')==='First,Last'");
        await Eval("window.qaFavoriteAfter=false;window.qaHistoryAfter=false;isFavorite(qaPin.uri,x=>qaFavoriteAfter=!!x);getHistoryItems(0,100,x=>qaHistoryAfter=x.some(v=>v.item.uri===qaPin.uri))");
        for(int i=0;i<60&&await Eval("qaFavoriteAfter&&qaHistoryAfter")!="true";i++)await Task.Delay(100);
        await AssertUI("Bookmark and history remain","qaFavoriteAfter&&qaHistoryAfter");
        await Eval("document.querySelector('#quick [data-act=removeQuick][data-arg=\"0\"]').focus()");
        await ui.CoreWebView2.CallDevToolsProtocolMethodAsync("Input.dispatchKeyEvent","{\"type\":\"keyDown\",\"key\":\"Enter\",\"code\":\"Enter\",\"windowsVirtualKeyCode\":13,\"nativeVirtualKeyCode\":13}");
        await ui.CoreWebView2.CallDevToolsProtocolMethodAsync("Input.dispatchKeyEvent","{\"type\":\"keyUp\",\"key\":\"Enter\",\"code\":\"Enter\",\"windowsVirtualKeyCode\":13,\"nativeVirtualKeyCode\":13}");
        await Task.Delay(200);
        Log("Keyboard state "+await Eval("[space().quick.map(x=>x.title),document.activeElement?.dataset.act]"));
        await AssertUI("Keyboard removes and restores focus","space().quick.length===1&&space().quick[0].title==='Last'&&document.activeElement?.dataset.act==='quick'");
        await Eval("document.querySelector('#quick .quickRemove').click()");
        await AssertUI("Empty state keeps add button","space().quick.length===0&&document.querySelectorAll('#quick .quickRemove').length===0&&!!document.querySelector('#quick [data-act=addLink]')");
        await AssertUI("No JavaScript errors","qaErrors.length===0");
        Log("Home pins fixture done");Close();
    }
}
#endif
