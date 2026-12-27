#if TEST
using System;
using System.IO;
using System.Drawing;
using System.Collections.Generic;
using System.Threading.Tasks;
sealed partial class Glass{
    async Task HoverMove(int id){
        string coords=await Eval("JSON.stringify((()=>{const r=$('tab-"+id+"').getBoundingClientRect();return {x:r.left+r.width/2,y:r.top+r.height/2}})())");
        var d=json.Deserialize<Dictionary<string,object>>(json.Deserialize<string>(coords));
        await ui.CoreWebView2.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent",json.Serialize(new{type="mouseMoved",x=d["x"],y=d["y"],button="none"}));
        for(int i=0;i<100&&(peek==null||!peek.Visible||peekTabId!=id);i++)await Task.Delay(100);
    }
    async Task LeaveHover(){
        await ui.CoreWebView2.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent","{\"type\":\"mouseMoved\",\"x\":3,\"y\":220,\"button\":\"none\"}");
        await Task.Delay(170);
    }
    void CheckHoverCard(string label,int id,bool compact=false){
        Check(label+" native card visible",peek!=null&&peek.Visible&&peekTabId==id&&peek.Image!=null);
        Check(label+" bounded",peek.Left>=0&&peek.Top>=0&&peek.Right<=surface.ClientSize.Width&&peek.Bottom<=surface.ClientSize.Height);
        Check(label+" rounded",peek.Region!=null);
        Check(label+" readable height",compact?peek.Height<150:peek.Height>145);
    }
    async Task TabHoverFixture(){
        Check("Isolated profile",DeviceRoot==Path.Combine(Root,"testing"));
        await Eval("dismiss();pref.pc.noPeek=false;pref.pc.eco=false;pref.pc.vertical=false;railLayout();window.qaHome=activeTabId");
        int home=Int32.Parse(await Eval("window.qaHome"));
        await HoverMove(home);CheckHoverCard("Home",home,incognito);peek.Image.Save(Path.Combine(Root,"preview-home.png"),System.Drawing.Imaging.ImageFormat.Png);
        await LeaveHover();Check("Pointer leave clears card",peek==null);
        File.WriteAllText(Path.Combine(DeviceRoot,"hover-preview.html"),"<!doctype html><title>Hover preview site</title><body style='margin:0;background:#00d9a8;height:100vh'><h1>Test preview site</h1><script>window.marker=37</script>");
        await Eval("window.qaSite=createNewTab(true,'https://sample.invalid/hover-preview.html')");
        int id=Int32.Parse(await Eval("qaSite"));
        for(int i=0;i<100;i++){Page q;if(pages.TryGetValue(id,out q)&&q.loaded&&q.view.CoreWebView2.DocumentTitle=="Hover preview site")break;await Task.Delay(100);}
        var tab=pages[id];
        Check("Local site ready",tab.loaded&&tab.view.Visible);
        if(!incognito){
            for(int i=0;i<60&&await Eval("thumbnails.has(qaSite)")!="true";i++)await Task.Delay(100);
            Check("Real WebView2 screenshot delivered",await Eval("thumbnails.has(qaSite)")=="true");
        }else Check("Private no screenshots",await Eval("thumbnails.size===0")=="true");
        await HoverMove(id);CheckHoverCard("Loaded active",id,incognito);peek.Image.Save(Path.Combine(Root,"preview-site.png"),System.Drawing.Imaging.ImageFormat.Png);
        if(!incognito){
            var pixel=((Bitmap)peek.Image).GetPixel(peek.Width/2,peek.Height/3);
            Log("Preview image pixel "+pixel.R+","+pixel.G+","+pixel.B);
            Check("Preview contains actual WebView page",Math.Abs(pixel.G-217)<30&&Math.Abs(pixel.B-168)<30&&pixel.R<40);
        }
        Check("Hover doesn't navigate",await tab.view.CoreWebView2.ExecuteScriptAsync("window.marker")=="37");
        await LeaveHover();
        int old=pages.Count;
        await Eval("window.qaLazy=createNewTab(false);Object.assign(tabs.get(qaLazy),{home:false,uri:'https://sample.invalid/sleeping.html',title:'Sleeping fixture',lazy:true,sleeping:true});drawTabs();");
        int lazy=Int32.Parse(await Eval("qaLazy"));
        await HoverMove(lazy);CheckHoverCard("Sleeping fallback",lazy,incognito);
        Check("Sleeping hover never creates renderer",!pages.ContainsKey(lazy)&&pages.Count==old&&await Eval("tabs.get(qaLazy).lazy&&activeTabId===qaSite")=="true");
        await LeaveHover();
        await Eval("pin(qaLazy);pref.pc.vertical=true;railLayout();drawTabs();");
        await Task.Delay(300);Check("Vertical layout enabled",await Eval("document.body.classList.contains('vertical')")=="true");
        await HoverMove(lazy);CheckHoverCard("Vertical pinned sleeping",lazy,incognito);peek.Image.Save(Path.Combine(Root,"preview-sleeping.png"),System.Drawing.Imaging.ImageFormat.Png);
        int right=Int32.Parse(await Eval("Math.round($('tab-'+qaLazy).getBoundingClientRect().right*devicePixelRatio)"));Check("Vertical beside tab",peek.Left>=right||peek.Right<=right);
        Check("No active tab switch",await Eval("activeTabId===qaSite")=="true");
        await LeaveHover();
        await Eval("window.qaError=createNewTab(false);Object.assign(tabs.get(qaError),{home:false,uri:'https://sample.invalid/error.html',title:'Error fixture',failure:'Offline',lazy:true});drawTabs();");
        int err=Int32.Parse(await Eval("qaError"));await HoverMove(err);CheckHoverCard("Error fallback",err,incognito);
        await LeaveHover();
        await Eval("pref.pc.eco=true;");await HoverMove(id);CheckHoverCard("Eco fallback",id,true);
        await LeaveHover();
        await Eval("pref.pc.noPeek=true;");await HoverMove(id);
        CheckHoverCard("Old disabled setting no longer suppresses preview",id,true);
        await AssertUI("No native text tooltip on tab","!document.querySelector(\"#tab-\"+qaSite+\" [data-act=switch]\").hasAttribute(\"title\")");
        Check("No accidental page wake",!pages.ContainsKey(lazy)&&!pages.ContainsKey(err));
        Log("TAB HOVER FIXTURE PASS");Close();
    }
}
#endif
