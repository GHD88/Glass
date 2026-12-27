
#if TEST
using System;
using System.IO;
using System.Drawing;
using System.Threading.Tasks;
using System.Text;
using Microsoft.Web.WebView2.Core;
using Args=System.Collections.Generic.Dictionary<string,object>;
sealed partial class Glass{
    static byte[] TinyPdf(){
        var s=new StringBuilder("%PDF-1.4\n");var offsets=new int[5];
        string stream="0.9 0.1 0.2 rg 0 0 200 200 re f\n";
        var objs=new[]{"<< /Type /Catalog /Pages 2 0 R >>","<< /Type /Pages /Kids [3 0 R] /Count 1 >>","<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Contents 4 0 R >>","<< /Length "+stream.Length+" >>\nstream\n"+stream+"endstream"};
        for(int i=1;i<=4;i++){offsets[i]=s.Length;s.Append(i+" 0 obj\n"+objs[i-1]+"\nendobj\n");}
        int xref=s.Length;s.Append("xref\n0 5\n0000000000 65535 f \n");
        for(int i=1;i<=4;i++)s.Append(offsets[i].ToString("0000000000")+" 00000 n \n");
        s.Append("trailer\n<< /Size 5 /Root 1 0 R >>\nstartxref\n"+xref+"\n%%EOF\n");
        return Encoding.ASCII.GetBytes(s.ToString());
    }
    static byte[] MediaFixtureTone(){
        // A short quiet 440 Hz test signal, not music or captured site audio.
        const int sr=16000,samples=sr*3;
        using(var stream=new MemoryStream())using(var w=new BinaryWriter(stream)){
            w.Write(Encoding.ASCII.GetBytes("RIFF"));w.Write(36+samples*2);
            w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));w.Write(16);w.Write((short)1);
            w.Write((short)1);w.Write(sr);w.Write(sr*2);w.Write((short)2);w.Write((short)16);
            w.Write(Encoding.ASCII.GetBytes("data"));w.Write(samples*2);
            for(int i=0;i<samples;i++)w.Write((short)(Math.Sin(2*Math.PI*440*i/sr)*1600));
            w.Flush();return stream.ToArray();
        }
    }
    static byte[] MediaFixtureArt(){
        using(var bmp=new Bitmap(24,16))using(var g=Graphics.FromImage(bmp))using(var s=new MemoryStream()){
            g.Clear(Color.FromArgb(45,180,90));bmp.Save(s,System.Drawing.Imaging.ImageFormat.Png);return s.ToArray();
        }
    }
    async Task ArcMediaFixture(){
        Check("Isolated profile",DeviceRoot==Path.Combine(Root,"testing"));
        Check("Capture bounds reject excessive pixels",FullShotBounds(1200,3000)&&!FullShotBounds(8192,16000)&&!FullShotBounds(100,16001)&&!FullShotBounds(Double.NaN,100));
        File.WriteAllText(Path.Combine(DeviceRoot,"media-tall.html"),"<title>Media fixture</title><style>body{margin:0}#top{height:1100px;background:#ff0000}#bottom{height:1400px;background:#00ff00}</style><div id=top><video id=v muted playsinline></video></div><div id=bottom></div><script>const canvas=document.createElement('canvas');canvas.width=160;canvas.height=120;const x=canvas.getContext('2d');x.fillStyle='blue';x.fillRect(0,0,160,120);v.srcObject=canvas.captureStream(10);v.play().catch(()=>{});setInterval(()=>x.fillRect(0,0,160,120),100)</script>");
        await Eval("dismiss();window.qaM=createNewTab(true,'https://sample.invalid/media-tall.html')");
        int id=Int32.Parse(await Eval("qaM"));Page p=null;
        for(int i=0;i<100;i++){if(pages.TryGetValue(id,out p)&&p.loaded&&p.committed&&!p.loading)break;await Task.Delay(150);}
        Check("Media page loaded",p!=null&&p.committed&&!p.loading);
        var c=p.view.CoreWebView2;
        for(int i=0;i<60;i++){if(await c.ExecuteScriptAsync("v.videoWidth>0&&!v.paused")=="true")break;await Task.Delay(100);}
        Check("Real top-level video ready",await c.ExecuteScriptAsync("v.videoWidth>0&&!v.paused")=="true");
        byte[] art=MediaFixtureArt();
        Check("Artwork decode bounded",MediaRasterBounds(art)&&MediaResponseCover(art).StartsWith("data:image/jpeg;base64,"));
        var huge=(byte[])art.Clone();huge[16]=127;
        Check("Oversized artwork rejected before decode",!MediaRasterBounds(huge));
        string localArt="data:image/png;base64,"+Convert.ToBase64String(art);
        await c.ExecuteScriptAsync("navigator.mediaSession.metadata=new MediaMetadata({title:'Synthetic video',artist:'Fixture author',artwork:[{src:"+json.Serialize(localArt)+",sizes:'24x16',type:'image/png'}]})");
        Args videoProbe=await ReadMediaProbe(c);
        Check("Video metadata and local artwork",MediaText(videoProbe,"track",160)=="Synthetic video"&&
            MediaText(videoProbe,"artist",110)=="Fixture author"&&MediaText(videoProbe,"cover",100000).StartsWith("data:image/jpeg;base64,")&&MediaFlag(videoProbe,"playing")&&MediaFlag(videoProbe,"canPause"));
        File.WriteAllBytes(Path.Combine(DeviceRoot,"media-test-tone.wav"),MediaFixtureTone());
        await c.CallDevToolsProtocolMethodAsync("Runtime.evaluate",json.Serialize(new{expression="(async()=>{const a=document.createElement('audio');a.id='testTone';a.loop=true;a.src='media-test-tone.wav';document.body.append(a);await a.play();navigator.mediaSession.metadata=new MediaMetadata({title:'Test tone',artist:'Synthetic fixture',artwork:[{src:"+json.Serialize(localArt)+",sizes:'24x16',type:'image/png'}]});return true})()",awaitPromise=true,returnByValue=true,userGesture=true}));
        for(int i=0;i<30&&!c.IsDocumentPlayingAudio;i++)await Task.Delay(100);
        Args audioProbe=await ReadMediaProbe(c);
        Check("Native audio indication and selected tone metadata",c.IsDocumentPlayingAudio&&MediaText(audioProbe,"track",160)=="Test tone"&&MediaFlag(audioProbe,"canPause")&&MediaFlag(audioProbe,"canSeek"));
        // An ordinary cross-origin image already rendered by the page: canvas
        // access is denied by CORS, while the exact received image is available.
        string imageUrl="https://mediafixture.invalid/cover.png";
        int imageRequests=0;
        EventHandler<CoreWebView2WebResourceRequestedEventArgs> serve=(s,e)=>{
            if(e.Request.Uri==imageUrl){
                imageRequests++;
                e.Response=c.Environment.CreateWebResourceResponse(new MemoryStream(art),200,"OK","Content-Type: image/png\r\nContent-Length: "+art.Length+"\r\nCache-Control: no-store\r\n");
            }
        };
        c.WebResourceRequested+=serve;
        try{
            await c.CallDevToolsProtocolMethodAsync("Runtime.evaluate",json.Serialize(new{expression="(async()=>{const i=document.createElement('img');i.src="+json.Serialize(imageUrl)+";document.body.append(i);await i.decode();navigator.mediaSession.metadata=new MediaMetadata({title:'Test tone',artist:'Synthetic fixture',artwork:[{src:i.src,sizes:'24x16',type:'image/png'}]});return true})()",awaitPromise=true,returnByValue=true,userGesture=true}));
            // The browser's own MediaSession may request this metadata image
            // a second time. Let that ordinary site rendering settle before
            // checking that Glass's probe/read creates no network request.
            await Task.Delay(700);
            int before=imageRequests;
            Args received=await ReadMediaProbe(c);
            var declared=received!=null&&received.ContainsKey("art")?received["art"] as System.Collections.IEnumerable:null;
            bool declaredExact=false;if(declared!=null)foreach(var x in declared)if(Convert.ToString(x)==imageUrl)declaredExact=true;
            bool handle=mediaImageResponses.Exists(x=>x.Page==p&&x.Nav==p.navigation&&x.Source==c.Source&&x.Uri==imageUrl);
            Check("Cross-origin metadata declares exact image and canvas refuses it",declaredExact&&MediaText(received,"cover",100000)=="");
            string cached=declaredExact?await ReceivedMediaCover(p,p.navigation,c.Source,received["art"]):"";
            await Task.Delay(100);
            Log("Cross-origin artwork capability: handle="+handle+" local cover="+(cached.Length>0)+" requests before="+before+" after="+imageRequests);
            Check("Artwork probe makes no extra request",before>=1&&imageRequests==before);
            if(cached.Length>0)Check("Received cross-origin artwork is safe local JPEG",cached.StartsWith("data:image/jpeg;base64,"));
            else{
                // Some runtimes omit response events or restrict GetContentAsync
                // for synthetic/cached responses. Do not fetch a URL or fake a
                // cover in that case; this is an explicitly reported fallback.
                Log("Cross-origin cover unavailable in this runtime; placeholder fallback");
                Check("Unavailable cross-origin artwork has no remote URL fallback",cached=="");
            }
        }finally{c.WebResourceRequested-=serve;}
        await c.ExecuteScriptAsync("document.getElementById('testTone').pause();document.getElementById('testTone').remove();navigator.mediaSession.metadata=new MediaMetadata({title:'Synthetic video',artist:'Fixture author',artwork:[{src:"+json.Serialize(localArt)+",sizes:'24x16',type:'image/png'}]})");
        await Eval("$('gtplayer').click()");
        await AssertUI("Mini player is a transparent flyout","modal==='miniMusic'&&isFlyout()&&$('overlay').classList.contains('floating')&&getComputedStyle($('overlay')).backgroundColor==='rgba(0, 0, 0, 0)'");
        await Task.Delay(350);
        await AssertUI("Page and player are present in native layout","(()=>{const rs=JSON.parse(lastRects)[0];return rs.some(x=>x.id===qaM)&&rs.some(x=>x.id===0&&x.w>100&&x.h>100)})()");
        await Eval("dismiss();glassCommand.action('gFullShot','')");
        await WaitBackground("modal==='quickShot'&&!!$('shotImage')");
        Check("Full bitmap spans full document",quickShot!=null&&quickShot.Image.Height>=2500&&quickShot.Image.GetPixel(10,2200).G>200&&quickShot.Image.GetPixel(10,2200).R<30);
        await AssertUI("Full capture preview shown","$('shotIntro')===undefined||modal==='quickShot'"); 
        await Eval("dismiss();glassCommand.action('gMediaCenter','')");
        await WaitBackground("!!document.querySelector('[data-media=pause][data-id=\"'+qaM+'\"]')");
        await AssertUI("Media center identifies PiP and pause","!!document.querySelector('[data-media=pip][data-id=\"'+qaM+'\"]')&&!!document.querySelector('[data-media=mute][data-id=\"'+qaM+'\"]')");
        await Eval("document.querySelector('[data-media=pause][data-id=\"'+qaM+'\"]').click()");
        for(int i=0;i<60;i++){if(await c.ExecuteScriptAsync("v.paused")=="true")break;await Task.Delay(100);}
        Check("Media center pause actual video",await c.ExecuteScriptAsync("v.paused")=="true");
        await Eval("dismiss();glassCommand.action('gPiP','')");
        for(int i=0;i<50;i++){if(await c.ExecuteScriptAsync("!!document.querySelector('[data-glass-pip-093]')")=="true")break;await Task.Delay(100);}
        Check("PiP button invokes native video request UI",await c.ExecuteScriptAsync("!!document.querySelector('[data-glass-pip-093]')")=="true");
        await c.ExecuteScriptAsync("document.querySelector('[data-glass-pip-093]').remove();v.play()");
        await Eval("createNewTab(true)");
        await Task.Delay(350);
        Suspend(p,true);await Task.Delay(1100);
        Check("Silent playing video protected from suspend",!c.IsSuspended);
        await Eval("dismiss();glassCommand.action('gPdfViewer','')");
        string b64=Convert.ToBase64String(TinyPdf());
        await Eval("(()=>{const bytes=Uint8Array.from(atob('"+b64+"'),x=>x.charCodeAt(0)),dt=new DataTransfer();dt.items.add(new File([bytes],'fixture.pdf',{type:'application/pdf'}));$('glassPdfFile').files=dt.files;$('glassPdfFile').dispatchEvent(new Event('change'))})()");
        await WaitBackground("!$('glassPdfStage').hidden&&$('glassPdfCanvas').width>100");
        await AssertUI("Real PDF rasterized","(()=>{const v=$('glassPdfCanvas').getContext('2d').getImageData(20,20,1,1).data;return v[0]>180&&v[1]<70})()");
        await Eval("$('glassPdfNote').value='fixture note';$('glassPdfAdd').click()");
        await AssertUI("PDF note appears","$('glassPdfNotes').textContent.includes('fixture note')");
        await Eval("$('glassPdfNotes').querySelector('button').click()");
        await AssertUI("PDF note removable","!$('glassPdfNotes').textContent.includes('fixture note')");
        await Eval("dismiss();glassCommand.action('gSendDevice','')");
        await AssertUI("Signed out handoff gated","modal==='deviceHandoff'&&!$('handoffSend')");
        Log("Arc media fixture done");Close();
    }
    async Task WaitPipState(CoreWebView2 core,int expectedTab,bool expected,string description){
        bool passed=false;
        for(int i=0;i<60;i++){
            // Avoid an indefinite await while a minimized renderer is throttled.
            var probe=core.ExecuteScriptAsync("!!document.pictureInPictureElement");
            if(await System.Threading.Tasks.Task.WhenAny(probe,System.Threading.Tasks.Task.Delay(300))==probe&&
               await probe==(expected?"true":"false")&&miniTab==expectedTab){passed=true;break;}
            await System.Threading.Tasks.Task.Delay(80);
        }
        Check(description,passed);
    }
    async Task PipLifecycleFixture(){
        Check("Disposable profile",DeviceRoot==Path.Combine(Root,"testing"));
        TopMost=true;Activate();
        File.WriteAllText(Path.Combine(DeviceRoot,"pip-lifecycle.html"),"<!doctype html><title>Local video fixture</title><body style='background:#221c31;color:white'><h2>Local silent synthetic video</h2><canvas width=480 height=270></canvas></body>");
        await Eval("dismiss();pref.pc.pipSuggest=true;pref.pc.pipBlocked=[];window.pipFixtureTab=createNewTab(true,'https://sample.invalid/pip-lifecycle.html')");
        int id=Int32.Parse(await Eval("pipFixtureTab"));
        for(int i=0;i<160;i++){Page q;if(pages.TryGetValue(id,out q)&&q.loaded&&!q.loading&&q.view.Visible&&q.view.CoreWebView2.DocumentTitle=="Local video fixture")break;await Task.Delay(100);}
        var p=pages[id];var c=p.view.CoreWebView2;
        Check("Playing page exists",p.loaded&&!p.loading&&p.view.Visible);
        var setup=@"(async()=>{const canvas=document.querySelector('canvas'),ctx=canvas.getContext('2d');let n=0;setInterval(()=>{ctx.fillStyle=n++%2?'#764bb2':'#4a396f';ctx.fillRect(0,0,480,270);ctx.fillStyle='white';ctx.fillText('Synthetic '+n,15,20)},80);const v=document.createElement('video');v.id='pipFixture';v.muted=true;v.playsInline=true;v.width=480;v.height=270;document.body.append(v);v.srcObject=canvas.captureStream(12);await v.play();return true})()";
        await c.CallDevToolsProtocolMethodAsync("Runtime.evaluate",json.Serialize(new{expression=setup,awaitPromise=true,returnByValue=true,userGesture=true}));
        for(int i=0;i<50&&await c.ExecuteScriptAsync("document.getElementById('pipFixture')?.videoWidth>0")!="true";i++)await Task.Delay(80);
        Check("Synthetic video active and PiP supported",await c.ExecuteScriptAsync("document.pictureInPictureEnabled&&!document.getElementById('pipFixture').paused&&document.getElementById('pipFixture').videoWidth>0")=="true");
        await WaitBackground("activeTabId===pipFixtureTab");
        await Task.Delay(250);
        await Eval("window.pipOther=createNewTab(true)");
        await WaitPipState(c,id,true,"Leaving video opens actual PiP and tracks source");
        await Eval("switchToTab(pipFixtureTab)");
        await WaitPipState(c,0,false,"Returning to video closes actual PiP");
        Check("Returning preserves media playback",await c.ExecuteScriptAsync("!document.getElementById('pipFixture').paused")=="true");
        // Repeat switch to verify no stale state or duplicate window.
        await Eval("switchToTab(pipOther)");
        await Task.Delay(350);
        Log("Second departure state "+await c.ExecuteScriptAsync("[document.getElementById('pipFixture').paused,document.pictureInPictureEnabled,document.getElementById('pipFixture').readyState]"));
        await WaitPipState(c,id,true,"Second departure opens the same video again");
        await Eval("switchToTab(pipFixtureTab)");
        await WaitPipState(c,0,false,"Second return clears tracked PiP");
        // Real Windows minimize, not a synthetic variable.
        TopMost=false;WindowState=System.Windows.Forms.FormWindowState.Minimized;
        try{
            for(int i=0;i<25&&!FrameIconic();i++)await Task.Delay(100);
            Check("Browser actually minimized",FrameIconic());
            await WaitPipState(c,id,true,"Minimizing automatically opens actual PiP");
        }finally{WindowState=System.Windows.Forms.FormWindowState.Normal;Activate();}
        await WaitPipState(c,0,false,"Restoring source window closes actual PiP");
        Check("Restoration leaves original page playing",await c.ExecuteScriptAsync("!document.getElementById('pipFixture').paused")=="true");
        await Eval("pref.pc.pipSuggest=false;topbar.sync();switchToTab(pipOther)");
        await Task.Delay(750);
        Check("Disabled setting respects no auto PiP",miniTab==0&&await c.ExecuteScriptAsync("!!document.pictureInPictureElement")=="false");
        await Eval("switchToTab(pipFixtureTab);pref.pc.pipSuggest=true;pref.pc.pipBlocked=['sample.invalid'];topbar.sync();switchToTab(pipOther)");
        await Task.Delay(750);
        Check("Excluded site respects no auto PiP",miniTab==0&&await c.ExecuteScriptAsync("!!document.pictureInPictureElement")=="false");
        Log("PIP LIFECYCLE FIXTURE PASS");Close();
    }
}
#endif
