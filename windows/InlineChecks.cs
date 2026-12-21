#if TEST
using System;
using System.IO;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;
sealed partial class Glass{
    async Task CheckInline(){
        bool live=Array.IndexOf(Environment.GetCommandLineArgs(),"--google-check")>=0;
        var path=Path.Combine(Root,"testing","inline.html");
        File.WriteAllText(path,"<!doctype html><meta charset=utf-8><title>Студия</title><style>body{margin:0;padding:65px 8%;color:#302540;background:linear-gradient(125deg,#f8f6ff,#e6def5);font:20px Segoe UI;min-height:1800px}h1{font:56px Georgia}input{padding:10px}</style><h1>Good morning</h1><input value='Private'><script>window.kept=12</script>");
        await Eval("navigate('https://sample.invalid/inline.html')");
        for(int i=0;i<60;i++){await Task.Delay(180);if(await Eval("active().title==='Студия'")=="true")break;}
        var view=pages[1].view;
        var core=view.CoreWebView2;
        await core.ExecuteScriptAsync("window.scrollTo(0,30)");
        await Eval("$('translateButton').click()");await Task.Delay(330);
        await WindowPreview("TranslateMenu");
        await Eval("$('googlePage').click()");
        for(int i=0;i<70;i++){
            await Task.Delay(300);
            if(await Eval("['error','active'].includes(active().translation?.phase)")=="true")break;
        }
        Log("Translated "+await core.ExecuteScriptAsync("document.querySelector('h1').innerText")+" "+await Eval("active().translation?.phase"));
        await AssertUI("Google inline","active().translation?.phase==='active'&&!modal");
        Check("Same document",await core.ExecuteScriptAsync("window.kept===12&&scrollY===30&&document.querySelector('input').value==='Private'&&document.querySelector('h1').textContent.toLowerCase().includes('утро')")=="true");
        await WindowPreview("Translated");
        await core.ExecuteScriptAsync("document.body.insertAdjacentHTML('beforeend','<p>New paragraph</p>')");
        for(int i=0;i<40;i++){await Task.Delay(300);if(await core.ExecuteScriptAsync("document.querySelector('p').textContent!=='New paragraph'")=="true")break;}
        Check("Dynamic text",await core.ExecuteScriptAsync("document.querySelector('p').textContent!=='New paragraph'")=="true");
        await Eval("act('translateNow');$('originalPage').click()");await Task.Delay(350);
        Check("Original",await core.ExecuteScriptAsync("document.querySelector('h1').textContent==='Good morning'&&document.querySelector('p').textContent==='New paragraph'")=="true");
        var bounds=view.Bounds;
        foreach(string action in new[]{"history","favorites","downloads","ai"}){
            await Eval("act('"+action+"')");await Task.Delay(450);
            Check(action+" no resize",view.Visible&&view.Bounds==bounds&&view.Region!=null);
            await AssertUI("Below toolbar","$('"+(action=="ai"?"side":"library")+"').getBoundingClientRect().top>=$('bookShelf').getBoundingClientRect().bottom");
            await WindowPreview("Layer-"+action);
            await Eval("act('"+action+"')");await Task.Delay(340);
            Check("Clear clip "+action,view.Visible&&view.Region==null&&view.Bounds==bounds);
        }
        await Eval("const item='https://chromewebstore.google.com/detail/google-translate/aapbdbdomjkkjkaonfhkkikfgjllcleb/reviews/my-review?utm_source=ext_review_context_menu';updateStoreButton({uri:item})");
        await AssertUI("Review path","!$('installFromStore').hidden");
        Log(live?"Live Google done":"Inline fixture done");
    }
}
#endif
