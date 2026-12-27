#if TEST
using System;
using System.IO;
using System.Threading.Tasks;
sealed partial class Glass{
    async Task WaitAvatar(string condition){
        for(int i=0;i<80;i++){if(await Eval(condition)=="true")return;await Task.Delay(100);}
        throw new InvalidOperationException("Avatar wait: "+condition);
    }
    async Task AvatarEditorFixture(){
        await Eval("if(modal){if(modal==='sessionRecovery'){modal='';$('overlay').hidden=true}else dismiss()}");
        await Eval("window.qaErrors=[];addEventListener('error',e=>qaErrors.push(e.message));window.qaFilesReady=false;window.qaImg=document.createElement('canvas');qaImg.width=400;qaImg.height=200;let cc=qaImg.getContext('2d');cc.fillStyle='#ff0000';cc.fillRect(0,0,200,200);cc.fillStyle='#0000ff';cc.fillRect(200,0,200,200);qaImg.toBlob(b=>{window.qaFile=new File([b],'fixture.png',{type:'image/png'});qaFilesReady=true},'image/png');window.qaChoose=f=>{let dt=new DataTransfer();dt.items.add(f);$('glassAvatarFile').files=dt.files;$('glassAvatarFile').dispatchEvent(new Event('change'))}");
        await WaitAvatar("qaFilesReady");
        await Eval("window.oldAvatar=localProfileAvatar();profileMenu();$('glassAvatarEdit').click();qaChoose(qaFile)");
        await WaitAvatar("!$('glassAvatarEditor').hidden");
        Check("Photo is staged only",await Eval("localProfileAvatar()===oldAvatar&&$('dialog').classList.contains('avatarEditing')")=="true");
        int[][] sizes={new[]{1366,768},new[]{800,450},new[]{520,360},new[]{360,280}};
        foreach(var size in sizes){
            await ui.CoreWebView2.CallDevToolsProtocolMethodAsync("Emulation.setDeviceMetricsOverride",json.Serialize(new{width=size[0],height=size[1],deviceScaleFactor=1,mobile=false}));
            await Task.Delay(240);
            await Eval("document.body.style.setProperty('--dockInset','32px')");
            Check("Dialog within viewport "+size[0],await Eval("(()=>{let d=$('dialog'),r=d.getBoundingClientRect(),c=d.querySelector('.content');return r.left>=-1&&r.right<=innerWidth+1&&r.top>=-1&&r.bottom<=innerHeight+1&&c.scrollWidth<=c.clientWidth+2})()")=="true");
            await Eval("$('glassCropSave').scrollIntoView({block:'center'})");
            Check("Save button reachable "+size[0],await Eval("(()=>{let b=$('glassCropSave').getBoundingClientRect(),el=document.elementFromPoint(b.x+b.width/2,b.y+b.height/2);return b.bottom<=innerHeight-32+1&&b.top>=0&&el&&$('glassCropSave').contains(el)})()")=="true");
        }
        await ui.CoreWebView2.CallDevToolsProtocolMethodAsync("Emulation.setDeviceMetricsOverride",json.Serialize(new{width=800,height=620,deviceScaleFactor=1,mobile=false}));
        await Task.Delay(250);
        await Eval("$('glassCropReset').click();$('glassCropCanvas').scrollIntoView({block:'center'});window.pixel=(x,y)=>[...$('glassCropCanvas').getContext('2d').getImageData(x,y,1,1).data]");
        Check("Centered crop two colors",await Eval("pixel(50,144)[0]>240&&pixel(238,144)[2]>240")=="true");
        var point=json.Deserialize<double[]>(await Eval("(()=>{let r=$('glassCropCanvas').getBoundingClientRect();return [r.x+r.width/2,r.y+r.height/2]})()"));
        await ui.CoreWebView2.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent",json.Serialize(new{type="mousePressed",x=point[0],y=point[1],button="left",buttons=1,clickCount=1}));
        await ui.CoreWebView2.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent",json.Serialize(new{type="mouseMoved",x=point[0]+65,y=point[1],button="left",buttons=1}));
        await ui.CoreWebView2.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent",json.Serialize(new{type="mouseReleased",x=point[0]+65,y=point[1],button="left",buttons=0,clickCount=1}));
        Check("Pointer drag moves photo",await Eval("pixel(144,144)[0]>240&&pixel(144,144)[2]<10&&!$('glassCropCanvas').classList.contains('dragging')")=="true");
        await Eval("$('glassCropReset').click()");
        await Eval("$('glassCropRight').click()");
        Check("Right rotation changes orientation",await Eval("pixel(144,50)[0]>240&&pixel(144,238)[2]>240")=="true");
        await Eval("$('glassCropLeft').click();$('glassCropZoom').value='2';$('glassCropZoom').dispatchEvent(new Event('input'))");
        Check("Zoom updates",await Eval("$('glassCropZoomValue').textContent==='200%'")=="true");
        await Eval("for(let i=0;i<20;i++)$('glassCropCanvas').dispatchEvent(new KeyboardEvent('keydown',{key:'ArrowRight',shiftKey:true,bubbles:true}))");
        Check("Clamped crop pan",await Eval("pixel(144,144)[0]>240&&pixel(144,144)[2]<10")=="true");
        await Snapshot("AvatarEditor",ui.CoreWebView2);
        await Eval("$('glassCropCancel').click()");
        Check("Cancel preserves old photo",await Eval("$('glassAvatarEditor').hidden&&localProfileAvatar()===oldAvatar")=="true");
        await Eval("qaChoose(qaFile)");await WaitAvatar("!$('glassAvatarEditor').hidden");
        await Eval("$('glassCropZoom').value='2';$('glassCropZoom').dispatchEvent(new Event('input'));for(let i=0;i<20;i++)$('glassCropCanvas').dispatchEvent(new KeyboardEvent('keydown',{key:'ArrowRight',shiftKey:true,bubbles:true}));$('glassCropSave').click()");
        Check("Save updates only cropped PNG",await Eval("$('glassAvatarEditor').hidden&&profileAvatarSafe.test(localProfileAvatar())&&localProfileAvatar().length<=156000&&localProfileAvatar()!==oldAvatar")=="true");
        await Eval("window.qaSaved=localProfileAvatar();window.qaSavedReady=false;window.qaPhoto=new Image();qaPhoto.onload=()=>{let c=document.createElement('canvas');c.width=c.height=144;let x=c.getContext('2d');x.drawImage(qaPhoto,0,0);window.qaSavedPixel=[...x.getImageData(72,72,1,1).data];qaSavedReady=true};qaPhoto.src=qaSaved");
        await WaitAvatar("qaSavedReady");
        Check("Saved exact 144x144 visible crop",await Eval("qaPhoto.naturalWidth===144&&qaPhoto.naturalHeight===144&&qaSavedPixel[0]>240&&qaSavedPixel[2]<10")=="true");
        Check("Toolbar avatar refreshed",await Eval("$('profileButton').querySelector('img')?.src===qaSaved")=="true");
        await Eval("qaChoose(new File(['not image'],'bad.txt',{type:'text/plain'}))");
        await WaitAvatar("$('glassAvatarStatus').textContent.length>0&&!$('glassAvatarPick').disabled");
        Check("Invalid file preserves saved photo",await Eval("$('glassAvatarEditor').hidden&&localProfileAvatar()===qaSaved")=="true");
        await Eval("qaChoose(qaFile)");await WaitAvatar("!$('glassAvatarEditor').hidden");
        await Eval("dismiss()");
        Check("Dismiss never saves",await Eval("localProfileAvatar()===qaSaved&&modal===''")=="true");
        await Eval("profileSettings();$('profileSettingsPhoto').click();qaChoose(qaFile)");await WaitAvatar("!$('glassAvatarEditor').hidden");
        await Eval("window.qaOwner=glassLogin;glassLogin='qa-other';$('glassCropSave').click();glassLogin=qaOwner");
        Check("Account change cannot save",await Eval("localProfileAvatar()===qaSaved&&!localStorage.getItem(profileAvatarKey('qa-other'))")=="true");
        await Eval("dismiss();editGlassPhoto();$('glassAvatarRemove').click()");
        Check("Existing photo removal still works",await Eval("!localProfileAvatar()")=="true");
        Check("No JS errors",await Eval("qaErrors.length===0")=="true");
        Log("Avatar editor done");Close();
    }
}
#endif