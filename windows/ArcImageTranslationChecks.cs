#if TEST
using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
sealed partial class Glass{
    async Task ArcImageTranslationFixture(){
        await Eval("setAiPageAccess(true)");
        Check("Isolated image translation profile",DeviceRoot==Path.Combine(Root,"testing"));
        using(var b=new Bitmap(700,230))using(var g=Graphics.FromImage(b))using(var font=new Font("Arial",39))using(var m=new MemoryStream()){
            g.Clear(Color.White);g.DrawString("GLASS TEST",font,Brushes.Black,20,20);g.DrawString("OPEN WINDOW",font,Brushes.Black,20,120);b.Save(m,ImageFormat.Png);
            File.WriteAllBytes(Path.Combine(DeviceRoot,"arc-trans-image.png"),m.ToArray());
            using(var cancel=new CancellationTokenSource()){
                var layout=await ArcRecognizeLayout(m.ToArray(),cancel.Token);
                Log("OCR synthetic layout "+json.Serialize(layout));
                Check("Windows OCR actual two lines and normalized bounding boxes",layout.lines.Length>=2&&layout.lines.Any(x=>x.text.ToUpperInvariant().Contains("GLASS"))&&layout.lines.All(x=>!String.IsNullOrWhiteSpace(x.text))&&layout.lines.Where(x=>x.box).Count()>=2&&layout.lines.All(x=>!x.box||x.x>=0&&x.y>=0&&x.w>0&&x.h>0&&x.x+x.w<=1.00001&&x.y+x.h<=1.00001));
            }
        }
        File.WriteAllText(Path.Combine(DeviceRoot,"arc-trans-test.html"),"<title>Image translation fixture</title><article><img src='arc-trans-image.png' width='700' height='230'></article>");
        await Eval("dismiss();createNewTab(true,'https://sample.invalid/arc-trans-test.html')");
        await WaitBackground("active().uri==='https://sample.invalid/arc-trans-test.html'&&!active().isLoading&&active().title==='Image translation fixture'");
        int id=Int32.Parse(await Eval("activeTabId"));var p=pages[id];
        ArcTarget target=null;
        for(int i=0;i<35&&target==null;i++){
            await Task.Delay(130);
            target=await ArcProbeImage(p,0,0,"https://sample.invalid/arc-trans-image.png");
        }
        Check("Authorized visible image target",target!=null&&target.crop.Width>20);
        ArcOpenImage(target,"translate");
        await WaitBackground("modal==='arcAIWork'&&!!$('arcImageReview')&&!$('arcImageReview').hidden&&$$('[data-arc-review-row]').length>=2");
        await AssertUI("Image translation reviews real local OCR before transmitting","$('arcImagePreview').src.startsWith('data:image/png;base64,')&&!$('arcImageReview').hidden&&$('arcImageReviewRows').textContent.toUpperCase().includes('GLASS')&&$('arcImageReview').textContent.includes('Изображение и адрес сайта не отправляются')");
        Check("No translation before explicit approval",arcImageTestCalls==0);
        await Eval("window.arcImagePayloads=[];window.arcImageOldHost=host;host=(m,a={})=>{if(m==='arcTranslateReview')arcImagePayloads.push(a);arcImageOldHost(m,a)};let arcFixtureRow=$$('[data-arc-review-row]')[0].querySelector('textarea');arcFixtureRow.value='Password: synthetic';arcFixtureRow.dispatchEvent(new Event('input',{bubbles:true}));$('arcImageReviewSend').click()");
        await Task.Delay(150);Log("Sensitive review state "+await Eval("({status:$('arcStatus').textContent,payloads:arcImagePayloads.length,disabled:$('arcImageReviewSend').disabled})"));
        await WaitBackground("$('arcStatus').textContent.includes('пароль')");
        Check("Sensitive reviewed line rejected before provider",arcImageTestCalls==0);
        await Eval("let arcFixtureRows=$$('[data-arc-review-row]');arcFixtureRows[0].querySelector('textarea').value='Good morning';arcFixtureRows[0].querySelector('textarea').dispatchEvent(new Event('input',{bubbles:true}));arcFixtureRows[1].querySelector('textarea').value='Open the window';arcFixtureRows[1].querySelector('textarea').dispatchEvent(new Event('input',{bubbles:true}));for(let i=2;i<arcFixtureRows.length;i++){let c=arcFixtureRows[i].querySelector('input');c.checked=false;c.dispatchEvent(new Event('change',{bubbles:true}));}$('arcImageLanguage').value='ru';$('arcImageLanguage').dispatchEvent(new Event('change'));$('arcImageReviewSend').click()");
        await WaitBackground("!$('arcTranslatedPane').hidden&&$('arcTranslatedText').value.includes('Доброе утро')");
        Check("Exact reviewed text and approved target only",arcImageTestCalls==1&&arcImageTestSubmitted.SequenceEqual(new[]{"Good morning","Open the window"})&&arcImageTestLanguage=="ru");
        await AssertUI("No image or page URL in translation payload","arcImagePayloads.length===2&&Object.keys(arcImagePayloads[1]).every(k=>['request','token','language','lines'].includes(k))&&arcImagePayloads[1].lines.every(x=>Object.keys(x).every(k=>['index','text'].includes(k)))");
        await AssertUI("Complete translation and two mapped overlay boxes","$('arcTranslatedText').value.includes('Открой окно')&&$('arcImageOverlay').children.length===2&&!$('arcOverlayToggle').disabled");
        await Eval("$('arcOverlayToggle').click()");
        await AssertUI("Optional overlay visible while source image retained","!$('arcImageOverlay').hidden&&$('arcImagePreview').src.startsWith('data:image/png;base64,')");
        await Eval("$('arcImageReviewSend').click()");
        await WaitBackground("$('arcTranslatedText').value.includes('без надёжной привязки')");
        await AssertUI("Unmapped provider output uses clear whole-text fallback","$('arcImageOverlay').hidden&&$('arcImageOverlay').children.length===0&&$('arcOverlayToggle').disabled&&$('arcTranslatedText').value.includes('Общий перевод')");
        int prior=arcImageTestCalls;
        ArcTranslateImageReview(new System.Collections.Generic.Dictionary<string,object>{{"request",99999},{"token","bad"},{"language","ru"},{"lines",new System.Collections.ArrayList()}});
        await Task.Delay(100);Check("Wrong image token cannot invoke provider",arcImageTestCalls==prior);
        await Eval("host=arcImageOldHost;dismiss()");
        Check("Credential and long payment-like string guards",ArcImageSensitive("API key: synthetic")&&ArcImageSensitive("4111 1111 1111 1111")&&!ArcImageSensitive("Good morning"));
        Log("ARC IMAGE TRANSLATION PASS");Close();
    }
}
#endif
