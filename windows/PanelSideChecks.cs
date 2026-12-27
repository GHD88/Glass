
#if TEST
using System;
using System.IO;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

sealed partial class Glass {
    async Task WaitPanel(){
        await Task.Delay(480);
        for(int i=0;i<20&&await Eval("$('library').getAnimations().some(a=>a.playState==='running')")=="true";i++)await Task.Delay(60);
    }
    async Task AssertLibraryEdge(string kind,string edge){
        await WaitPanel();
        Log("Panel geometry "+await Eval("[librarySide(),$('library').getBoundingClientRect().toJSON(),$('overlay').hidden]"));
        await AssertUI(kind+" panel on "+edge,"libraryType==='"+kind+"'&&librarySide()==='"+edge+"'&&!$('library').hidden&&$('overlay').hidden&&(()=>{const b=$('library').getBoundingClientRect();return b.width>250&&b.height>150&&b.left>=0&&b.right<=innerWidth+2&&"+(edge=="left"?"b.left<innerWidth/2":"b.right>innerWidth-15")+"})()");
    }
    async Task CheckPanelNativeCutout(Page page,string label,bool left){
        var box=json.Deserialize<int[]>(await Eval("(()=>{const r=$('library').getBoundingClientRect(),d=devicePixelRatio;return [Math.round(r.left*d),Math.round(r.top*d),Math.round(r.right*d),Math.round(r.bottom*d)]})()"));
        var bounds=page.view.Bounds;
        var hit=Rectangle.Intersect(bounds,Rectangle.FromLTRB(box[0],box[1],box[2],box[3]));
        Check(label+" native page remains visible",page.view.Visible&&!hit.IsEmpty&&page.view.Region!=null);
        var center=new Point(hit.Left+hit.Width/2-bounds.Left,hit.Top+hit.Height/2-bounds.Top);
        var visible=new Point(left?bounds.Width-16:16,Math.Min(bounds.Height-16,40));
        Check(label+" correct clipping only under panel",!page.view.Region.IsVisible(center)&&page.view.Region.IsVisible(visible));
    }
    async Task PanelSideFixture(){
        Check("Isolated profile",DeviceRoot==Path.Combine(Root,"testing"));
        Size=new Size(1160,700);
        await Eval("dismiss();pref.pc.vertical=false;railLayout();fitWorkspace();");
        File.WriteAllText(Path.Combine(DeviceRoot,"panel-side-fixture.html"),"<!doctype html><title>Side panel fixture</title><body style='background:#ece0ff;color:#312145'><h1>Page remains visible</h1><p id='sample'>Selected local text for note fixture</p><script>window.marker=77</script>");
        await Eval("window.qaTab=createNewTab(true,'https://sample.invalid/panel-side-fixture.html')");
        int id=Int32.Parse(await Eval("window.qaTab"));
        for(int i=0;i<100;i++){
            Page candidate;
            if(pages.TryGetValue(id,out candidate)&&candidate.loaded&&candidate.view.Visible&&candidate.view.CoreWebView2.DocumentTitle=="Side panel fixture")break;
            await Task.Delay(150);
        }
        var tab=pages[id];var doc=tab.view.CoreWebView2;
        Check("Local site ready",tab.view.Visible&&doc.DocumentTitle=="Side panel fixture");
        var before=tab.view.Bounds;
        await Eval("$('glassCommandButton').click();document.querySelector('#dialog [data-act=gNotes]').click()");
        await AssertLibraryEdge("notes","left");
        await AssertUI("Notes open only in side panel","!!$('glassPlainNoteText')&&!$('dialog').querySelector('#glassPlainNoteText')&&!$('library').querySelector('[data-act=notes],[data-act=gNotes]')&&!document.querySelector('#rail [data-act=notes],#rail [data-act=gNotes]')");
        Check("Notes do not resize native page",tab.view.Bounds==before);
        await CheckPanelNativeCutout(tab,"Notes",true);
        await Eval("$('glassPlainNoteText').value='Fixture note';$('glassPlainNoteText').dispatchEvent(new Event('input'));$('glassPlainNotes').requestSubmit()");
        await AssertUI("Saved personal note","readPlainGlassNotes().length===1&&readPlainGlassNotes()[0].text==='Fixture note'&&libraryType==='notes'");
        await Eval("$('library').querySelector('[data-edit-plain]').click();$('glassPlainNoteText').value='Edited fixture';$('glassPlainNoteText').dispatchEvent(new Event('input'));$('glassPlainNotes').requestSubmit()");
        await AssertUI("Edited personal note","readPlainGlassNotes()[0].text==='Edited fixture'");
        await Eval("$('glassPlainNoteText').value='Unsaved text';$('glassPlainNoteText').dispatchEvent(new Event('input'));$('library').querySelector('[data-drop-plain]').click()");
        await AssertUI("Delete confirmation stays in panel","!!$('library').querySelector('.glassNoteConfirm')&&modal===''&&readPlainGlassNotes().length===1");
        await Eval("$('library').querySelector('.glassNoteConfirm .secondary').click()");
        await AssertUI("Cancel deletion","readPlainGlassNotes().length===1&&$('glassPlainNoteText').value==='Unsaved text'");
        await Eval("$('library').querySelector('[data-drop-plain]').click();$('library').querySelector('.glassNoteConfirm .primary').click()");
        await AssertUI("Delete keeps separate unsaved text","readPlainGlassNotes().length===0&&$('glassPlainNoteText').value==='Unsaved text'");
        await Eval("closeLibrary(false)");await WaitPanel();
        for(int i=0;i<30&&(!tab.view.Visible||tab.view.Region!=null);i++)await Task.Delay(50);
        Log("Panel closed: visible="+tab.view.Visible+" clipped="+(tab.view.Region!=null)+" marker="+await doc.ExecuteScriptAsync("window.marker"));
        Check("Closing panel restores page without reload",tab.view.Visible&&tab.view.Region==null&&await doc.ExecuteScriptAsync("window.marker")=="77");
        await doc.ExecuteScriptAsync("window.getSelection().selectAllChildren(document.querySelector('#sample'))");
        await Eval("act('snippet')");
        for(int i=0;i<60&&await Eval("!!(pref.notes||[]).find(n=>n.text.includes('Selected local text'))")!="true";i++)await Task.Delay(100);
        await AssertUI("Selecting page text saves without opening notes","!!(pref.notes||[]).find(n=>n.text.includes('Selected local text'))&&libraryType===''&&modal===''");
        await Eval("$('glassCommandButton').click();document.querySelector('#dialog [data-act=gNotes]').click()");
        await AssertLibraryEdge("notes","left");
        await AssertUI("Draft and saved clipping survive panel reopen","$('glassPlainNoteText').value==='Unsaved text'&&$('glassNoteClips').textContent.includes('Selected local text')");
        await WindowPreview("NotesLeft");
        await Eval("$('glassCommandButton').click();document.querySelector('#dialog [data-act=history]').click()");
        await AssertLibraryEdge("history","left");
        await CheckPanelNativeCutout(tab,"History left",true);
        await Eval("$('library').querySelector('[data-act=favorites]').click()");
        await AssertLibraryEdge("favorites","left");
        await Eval("document.querySelector('#bar [data-act=menu]').click();document.querySelector('#dialog [data-act=history]').click()");
        await AssertLibraryEdge("history","right");
        await CheckPanelNativeCutout(tab,"History right",false);
        await Eval("closeLibrary(false)");await WaitPanel();
        await Eval("act('favorites')");
        await AssertLibraryEdge("favorites","right");
        await Eval("closeLibrary(false)");await WaitPanel();
        await Eval("$('transfers').click();document.querySelector('#dialog [data-act=downloads]').click()");
        await AssertLibraryEdge("downloads","right");
        await Eval("$('glassCommandButton').click();act('tasks')");
        await AssertLibraryEdge("tasks","left");
        await Eval("closeLibrary(false);pref.pc.vertical=true;railLayout();fitWorkspace()");await WaitPanel();
        await AssertUI("Vertical rail visible","!$('rail').hidden");
        var rail=await Eval("JSON.stringify([$('rail').getBoundingClientRect().left,$('rail').getBoundingClientRect().right])");
        var railBounds=tab.view.Bounds;
        await Eval("document.querySelector('#rail [data-act=history]').click()");
        await AssertLibraryEdge("history","left");
        await AssertUI("Left panel clears the fixed rail","$('library').getBoundingClientRect().left>=$('rail').getBoundingClientRect().right+5");
        Check("Vertical tabs stay in their original place",rail==await Eval("JSON.stringify([$('rail').getBoundingClientRect().left,$('rail').getBoundingClientRect().right])")&&tab.view.Bounds==railBounds);
        await CheckPanelNativeCutout(tab,"Vertical history left",true);
        await WindowPreview("VerticalHistoryLeft");
        await Eval("closeLibrary(false);document.querySelector('#bar [data-act=menu]').click();$('findAction').value='заметки';$('findAction').oninput()");
        await AssertUI("Regular menu has no Notes opener","!$('dialog').querySelector('[data-act=notes],[data-act=gNotes]')");
        Log("PANEL SIDE FIXTURE PASS");Close();
    }
}
#endif

