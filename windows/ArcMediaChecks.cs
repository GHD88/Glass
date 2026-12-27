
#if TEST
using System;
using System.IO;
using System.Drawing;
using System.Threading.Tasks;
using System.Text;
using Microsoft.Web.WebView2.Core;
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
        await Eval("glassCommand.action('gFullShot','')");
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
}
#endif
