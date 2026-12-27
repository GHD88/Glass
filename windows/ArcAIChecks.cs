#if TEST
using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Threading;
using System.Threading.Tasks;
sealed partial class Glass{
    async Task ArcAIFixture(){
        await Eval("setAiPageAccess(true)");
        Check("Isolated profile",DeviceRoot==Path.Combine(Root,"testing"));
        using(var b=new Bitmap(600,180))using(var g=Graphics.FromImage(b))using(var font=new Font("Arial",40))using(var m=new MemoryStream()){
            g.Clear(Color.White);g.DrawString("GLASS TEST",font,Brushes.Black,10,35);b.Save(m,ImageFormat.Png);
            File.WriteAllBytes(Path.Combine(DeviceRoot,"arc-image.png"),m.ToArray());
            using(var cancel=new CancellationTokenSource())Check("Local Windows OCR recognizes real bitmap",(await ArcRecognize(m.ToArray(),cancel.Token)).Contains("GLASS TEST"));
        }
        File.WriteAllText(Path.Combine(DeviceRoot,"arc-test.html"),"<title>Original site title</title><article><h1>Glass fixture heading</h1><p>This unique example demonstrates a meaningful browser feature and processing of public text without remote upload.</p><p>All source content in this test is synthetic, and all assistant requests remain within the local application.</p><textarea id='writing'>ORIGINAL</textarea><input type='password' id='password' value='SECRET'><img src='arc-image.png' width='300' height='90'><video id='v'></video><script>let t=v.addTextTrack('captions','English','en');t.mode='hidden';t.addCue(new VTTCue(0,20,'Fixture captions are available.'))</script></article>");
        await Eval("dismiss();act('arcAI')");
        await AssertUI("G AI workbench opens","modal==='arcAIMenu'&&!!document.querySelector('[data-act=arcSummary]')");
        await Eval("dismiss();createNewTab(true,'https://sample.invalid/arc-test.html')");
        await WaitBackground("active().uri==='https://sample.invalid/arc-test.html'&&!active().isLoading&&active().title==='Original site title'");
        int id=Int32.Parse(await Eval("activeTabId"));var p=pages[id];
        await Eval("act('arcSummary')");
        await WaitBackground("modal==='arcAIWork'&&!!$('arcResult')&&$('arcResult').value.includes('meaningful browser feature')");
        await AssertUI("Summary displays local source and editable results","$('arcQuestion').value.includes('meaningful browser feature')&&$('arcResult').value.includes('•')&&!$('arcQuestion').disabled");
        await Eval("dismiss();act('arcRename')");
        await WaitBackground("modal==='arcAIWork'&&$('arcResult')?.value==='Glass fixture heading'");
        await Eval("$('arcApply').click()");
        await AssertUI("Smart label visible without changing real page title","glassArcAI.title(active())==='Glass fixture heading'&&active().title==='Original site title'");
        await Eval("act('arcCaption')");
        await WaitBackground("modal==='arcAIWork'&&$('arcResult')?.value.includes('Fixture captions are available')");
        await AssertUI("Caption track includes translation draft","$('arcQuestion').value.includes('Переведи')&&$('arcQuestion').value.includes('Fixture captions')");
        await Eval("dismiss();act('arcHistory')");
        await Eval("$('arcHistoryQuery').value='Original site';$('arcHistoryQuery').dispatchEvent(new Event('input',{bubbles:true}))");
        await WaitBackground("modal==='arcAIHistory'&&!!document.querySelector('[data-arc-history]')");
        await AssertUI("Local history search finds real visited fixture","$('arcHistoryResults').textContent.includes('Original site title')");
        await Eval("dismiss()");
        await Task.Delay(200);
        await p.view.CoreWebView2.ExecuteScriptAsync("document.getElementById('writing').focus()");
        ArcCaptureField(p);
        await WaitBackground("modal==='arcAIWork'&&!!$('arcResult')&&$('modalName').textContent.includes('Черновик для поля')");
        Check("No existing field data read",await Eval("!$('arcQuestion').value.includes('ORIGINAL')&&!$('arcResult').value.includes('ORIGINAL')")=="true");
        await Eval("$('arcResult').value='Review approved text';$('arcResult').dispatchEvent(new Event('input',{bubbles:true}));$('arcApply').click()");
        await Task.Delay(300);
        Check("Explicit approved insertion reaches native site field",await p.view.CoreWebView2.ExecuteScriptAsync("document.getElementById('writing').value==='Review approved text'")=="true");
        await Eval("dismiss()");await Task.Delay(200);
        await p.view.CoreWebView2.ExecuteScriptAsync("document.getElementById('password').focus()");ArcCaptureField(p);await Task.Delay(300);
        Check("Password field is rejected",arcTarget==null);
        await Eval("act('arcImageSettings')");
        await AssertUI("Image settings shows exclusions and three controls","modal==='arcAISettings'&&document.querySelectorAll('[data-arc-opt]').length===4&&!!$('arcExcludeForm')");
        await Eval("dismiss()");await Task.Delay(200);
        var offer=await ArcProbeImage(p,0,0,"https://sample.invalid/arc-image.png");
        Check("Real loaded image probe returns visible crop",offer!=null&&offer.crop.Width>20);
        ArcShowHover(offer);Check("Three native image actions available",arcHover!=null&&arcHover.Controls.Count==3);ArcHideHover();
        ArcOpenImage(offer,"image");
        await WaitBackground("modal==='arcAIWork'&&!!$('arcImagePreview')");
        await AssertUI("Image preview captured without remote request","$('arcImagePreview').src.startsWith('data:image/png;base64,')");
        await Eval("$('arcOCR').click()");
        await WaitBackground("modal==='arcAIWork'&&$('arcResult')?.value.includes('GLASS TEST')");
        await AssertUI("Local image OCR from page crop","$('arcResult').value.includes('GLASS TEST')");
        await Eval("dismiss();act('arcImageSettings');let i=$('arcExcludeForm').querySelector('input');i.value='sample.invalid';$('arcExcludeForm').requestSubmit()");
        await Task.Delay(200);
        Check("Site exclusion blocks native probe",!ArcDomainAllowed(p));
        Log("ARC AI FIXTURE PASS");Close();
    }
}
#endif
