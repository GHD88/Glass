#if TEST
using System;
using System.Windows.Forms;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
sealed partial class Glass {
    async Task ChatDismissFixture(){
        Check("Disposable profile",DeviceRoot==Path.Combine(Root,"testing"));
        Size=new Size(1320,850);Frame.Activate();await Task.Delay(350);
        File.WriteAllText(Path.Combine(DeviceRoot,"chat-dismiss.html"),"<title>Chat outside fixture</title><article style='padding:90px'><p>Safe synthetic text to select for a local operation.</p></article>");
        await Eval("window.qaChatPage=createNewTab(true,'https://sample.invalid/chat-dismiss.html')");
        int id=Int32.Parse(await Eval("qaChatPage"));
        Page page=null;
        for(int i=0;i<180;i++){
            if(pages.TryGetValue(id,out page)&&page.loaded&&!page.loading&&page.view.Visible&&page.view.CoreWebView2.DocumentTitle=="Chat outside fixture")break;
            await Task.Delay(150);
        }
        Check("Native test site loaded",page!=null&&page.loaded&&page.view.Visible&&page.view.CoreWebView2.DocumentTitle=="Chat outside fixture");
        await Eval("glassBumper.open()");
        await Task.Delay(250);
        await ClickChatOutsidePage(page);
        await WaitBackground("$('side').hidden");
        await AssertUI("Real page click dismisses ordinary chat","$('side').hidden");
        await Eval("glassBumper.open();setAiPageAccess(true);glassBumper.quick('translate')");
        await WaitBackground("!$('bumperSend').disabled");
        await AssertUI("Explicit selection workflow is exempt from auto-dismiss","!$('side').hidden&&!assistantCanAutoDismiss()");
        await ClickChatOutsidePage(page);
        await Task.Delay(450);
        await AssertUI("Real page click retains selection mode","!$('side').hidden&&!assistantCanAutoDismiss()");
        await Eval("hideAssistant(false,true);glassBumper.open()");
        await AssertUI("Normal chat restored after explicit close","assistantCanAutoDismiss()");
        await Eval("assistantView('writer')");
        await ClickChatOutsidePage(page);
        await Task.Delay(400);
        await AssertUI("Page-interaction draft mode stays visible","!$('side').hidden&&viewMode==='writer'");
        await Eval("hideAssistant(false,true);dismiss();act('home');toggleHomeQuestion();$('homeAsk').querySelector('textarea').value='fixture home draft';$('homeAsk').querySelector('textarea').focus()");
        await AssertUI("Home composer has no square focus ring","getComputedStyle($('homeAsk').querySelector('textarea')).outlineStyle==='none'&&getComputedStyle($('homeAsk').querySelector('.askLine')).boxShadow!=='none'");
        await Eval("$('query').dispatchEvent(new PointerEvent('pointerdown',{bubbles:true}));");
        await AssertUI("Home composer closes on outside press","!$('homeAsk')");
        await Eval("toggleHomeQuestion()");
        await AssertUI("Home unsent question stays available","$('homeAsk').querySelector('textarea').value==='fixture home draft'");
        await Eval("$('homeAsk').closeQuestion();glassBumper.open();$('bumperInput').value='fixture side draft';$('bumperInput').dispatchEvent(new Event('input',{bubbles:true}));$('bumperInput').click()");
        await AssertUI("Inside chat click keeps it open","!$('side').hidden&&assistantCanAutoDismiss()");
        await Eval("$('query').click()");
        await WaitBackground("$('side').hidden");
        await Eval("glassBumper.open()");
        await AssertUI("Outside close preserves side draft","$('bumperInput').value==='fixture side draft'");
        await Eval("$('tab-'+activeTabId).querySelector('[data-act=switch]').click()");
        await WaitBackground("$('side').hidden");
        await AssertUI("Click on current tab closes ordinary chat","$('side').hidden");
        await Eval("glassBumper.open();act('history');");
        await WaitBackground("$('side').hidden");
        await Eval("closeLibrary()");
        await AssertUI("Opening history closes and does not restore ordinary chat","$('side').hidden");
        Log("CHAT DISMISS FIXTURE PASS");Close();
    }
    async Task ClickChatOutsidePage(Page page){
        Frame.BringToFront();Frame.Activate();await Task.Delay(350);
        var b=page.view.RectangleToScreen(page.view.ClientRectangle);
        var at=Point.Empty;bool found=false;
        foreach(int x in new[]{b.Left+35,b.Left+b.Width/4,b.Left+b.Width/2,b.Right-35})
            foreach(int y in new[]{b.Top+35,b.Top+b.Height/2,b.Bottom-35}){
                var pt=new Point(x,y);IntPtr hit=GestureWindowAt(pt);
                if(!found&&b.Contains(pt)&&hit!=IntPtr.Zero&&(hit==page.view.Handle||GestureIsChild(page.view.Handle,hit))){at=pt;found=true;}
            }
        Log("Chat page bounds "+b+" visible="+page.view.Visible+" foreground="+(DockForegroundWindow()==Frame.Handle));
        Check("Native click target in disposable page",found);
        var saved=Cursor.Position;
        bool pressed=false;
        try{
            Cursor.Position=at;
            ContextFixtureMouse(0x0002,0,0,0,UIntPtr.Zero);pressed=true;
            await Task.Delay(65);
            ContextFixtureMouse(0x0004,0,0,0,UIntPtr.Zero);pressed=false;
        }finally{if(pressed)ContextFixtureMouse(0x0004,0,0,0,UIntPtr.Zero);Cursor.Position=saved;}
    }

    async Task BumperFixture(){
        await Eval("setAiPageAccess(true)");
        Check("Isolated profile",DeviceRoot==Path.Combine(Root,"testing"));
        const string uri="https://sample.invalid/bumper.html";
        File.WriteAllText(Path.Combine(DeviceRoot,"bumper.html"),"<title>Bumper fixture</title><article style='background:white;color:black;font-family:Arial'><h1 style='font-size:52px'>GLASS TEST</h1><p id='sample' style='font-size:25px'>This is a synthetic page about a useful browser assistant. The assistant reads selected content only after the user asks.</p><p>All source material in this fixture is local and harmless.</p><form><label>FORM SECRET MUST NOT ENTER PREVIEW</label><input type='password' value='TESTPASSWORDONLY'></form><video id='v'></video><script>let t=v.addTextTrack('captions','English','en');t.mode='hidden';t.addCue(new VTTCue(0,20,'Fixture video captions are ready.'))</script></article>");
        await Eval("dismiss();act('ai')");
        await AssertUI("AI button opens personalized assistant panel","viewMode==='bumper'&&!$('side').hidden&&$('bumperPanel')&&glassBumper.name()==='Гоша Бампер'");
        await AssertUI("Compact default: tools and provider configuration collapsed, composer visible","$('bumperMenu').hidden&&$('bumperModelPanel').hidden&&getComputedStyle($('modes')).display==='none'&&$('bumperInput').getBoundingClientRect().height>0&&$('bumperWelcome').getBoundingClientRect().height>0");
        await Task.Delay(180);await Snapshot("BumperDefault",ui.CoreWebView2);
        await Eval("$('bumperMore').click()");
        await AssertUI("Ellipsis opens tools, personalization and model selector","!$('bumperMenu').hidden&&$('bumperMore').getAttribute('aria-expanded')==='true'&&$('bumperSettings').getBoundingClientRect().width>0&&document.querySelector('[data-bumper-quick=summary]').getBoundingClientRect().width>0");
        await Snapshot("BumperOverflow",ui.CoreWebView2);
        await Eval("$('bumperModeToggle').click()");
        await AssertUI("Mode selector exclusively revealed by menu","$('bumperMenu').hidden&&!$('bumperModelPanel').hidden&&$('bumperModelPanel').open&&$('bumperProvider').getBoundingClientRect().height>0");
        await Eval("$('bumperModelPanel').querySelector('summary').click()");
        await Eval("window.bumperAliasCalls=[];window.realCreateTab=createNewTab;createNewTab=(...args)=>{bumperAliasCalls.push(args);return 123};$('bumperInput').value='открой ютуб';$('bumperSend').click();$('bumperInput').value='можешь открыть вконтакте в новой вкладке?';$('bumperInput').dispatchEvent(new KeyboardEvent('keydown',{key:'Enter',bubbles:true,cancelable:true}));createNewTab=realCreateTab");
        await AssertUI("Typed Russian commands execute direct browser navigation without model or extra click","bumperAliasCalls.length===2&&bumperAliasCalls[0][0]===true&&bumperAliasCalls[0][1]==='https://www.youtube.com/'&&bumperAliasCalls[1][1]==='https://vk.com/'&&$('bumperLog').children.length===4&&$('bumperReview').hidden");
        await AssertUI("No arbitrary navigation through alias parser","glassBumper.parse('открой javascript:alert(1)').type==='unsupportedNavigation'&&glassBumper.parse('открой ютуб и вк').type==='navigateMany'&&glassBumper.parse('открой ютуб и удали файлы').type==='unsupportedNavigation'");
        await Eval("$('bumperMore').click();$('bumperClear').click();$('bumperMore').click()");
        await Eval("$('bumperSettings').click();$('bumperName').value='Тест помощник';$('bumperName').dispatchEvent(new Event('input',{bubbles:true}));document.querySelector('[data-bumper-avatar=fox]').click();document.querySelector('[data-bumper-color=ocean]').click();$('bumperSave').click()");
        await AssertUI("Name avatar and color saved locally","glassBumper.name()==='Тест помощник'&&glassBumper.appearance().avatar==='fox'&&glassBumper.appearance().color==='ocean'");
        await Task.Delay(180);await Snapshot("BumperCustomized",ui.CoreWebView2);
        await Eval("window.bumperBefore=tabs.size;glassBumper.handle('открой новую вкладку')");
        await AssertUI("Safe new-tab command changes actual tab model","tabs.size===bumperBefore+1&&active().home");
        await Eval("glassBumper.handle('открой javascript:alert(1)')");
        await AssertUI("Unsupported scheme neither navigates nor adds tab","tabs.size===bumperBefore+1&&active().home");
        await Eval("glassBumper.handle('открой "+uri+"')");
        await WaitBackground("active().uri==='"+uri+"'&&!active().isLoading&&active().title==='Bumper fixture'");
        await AssertUI("Explicit URL command loads local fixture","active().title==='Bumper fixture'&&!active().isLoading");
        int id=Int32.Parse(await Eval("activeTabId"));var p=pages[id];
        await Eval("glassBumper.quick('summary')");
        await AssertUI("Local model does not extract a whole page for link summary","$('bumperReview').hidden&&!$('bumperLog').textContent.includes('FORM SECRET')&&!$('bumperLog').textContent.includes('synthetic page')&&$('bumperStatus').textContent.includes('Gemini')");
        await Eval("$('bumperModelPanel').querySelector('summary').click()");
        await p.view.CoreWebView2.ExecuteScriptAsync("(()=>{const r=document.createRange();r.selectNodeContents(document.getElementById('sample'));getSelection().removeAllRanges();getSelection().addRange(r)})()");
        await Eval("glassBumper.quick('explain')");
        await WaitBackground("!!$('bumperPrompt')&&$('bumperPrompt').value.startsWith('Объясни')");
        await AssertUI("Selected-text explanation prepares only selected material","$('bumperPrompt').value.includes('synthetic page')&&!$('bumperPrompt').value.includes('All source material')");
        await Eval("glassBumper.quick('caption')");
        await WaitBackground("!!$('bumperPrompt')&&$('bumperPrompt').value.includes('Fixture video captions')");
        await AssertUI("Video context reads actual enabled caption with timestamp","$('bumperPrompt').value.includes('[00:00] Fixture video')");
        await Eval("glassBumper.quick('screen')");
        await WaitBackground("!!$('bumperImagePreview')&&$('bumperImagePreview').src.startsWith('data:image/jpeg;base64,')");
        await AssertUI("Image capture previews current content locally","$('bumperImagePreview').src.startsWith('data:image/jpeg;base64,')");
        await Eval("$('bumperOcr').click()");
        await WaitBackground("!!$('bumperPrompt')&&$('bumperPrompt').value.toUpperCase().includes('GLASS TEST')");
        await AssertUI("Bumper Windows OCR recognizes actual page screenshot","$('bumperPrompt').value.toUpperCase().includes('GLASS TEST')&&!$('bumperImagePreview')");
        await Eval("window.bumperTabCount=tabs.size;glassBumper.handle('закрой текущую вкладку')");
        await AssertUI("Close command requires visible confirmation","tabs.size===bumperTabCount&&!$('bumperConfirmation').hidden");
        await Eval("$('bumperNo').click()");
        await AssertUI("Cancelling keeps tab and content","tabs.size===bumperTabCount&&active().title==='Bumper fixture'");
        // Native model transport mocked for this test only; never contact an
        // actual local model, provider, or user's FreeLLMAPI account.
        await Eval("window.bumperRealHost=host;window.bumperRecorded=[];host=function(message,args={}){if(['arcModels','arcChat','bumperGatewayModels','bumperGatewayChat'].includes(message)){bumperRecorded.push({message,args});if(message==='arcModels')setTimeout(()=>glassBumper.event('arcResult',{request:args.request,models:['fixture-model']}),0);if(message==='arcChat')setTimeout(()=>glassBumper.event('arcResult',{request:args.request,text:args.text.startsWith('Ты составляешь')?JSON.stringify({actions:[{type:'new'},{type:'navigate',url:'https://sample.invalid/bumper.html'}]}):'закрой текущую вкладку'}),0);if(message==='bumperGatewayModels')setTimeout(()=>glassBumper.event('bumperGatewayResult',{request:args.request,models:['fixture-gateway']}),0);if(message==='bumperGatewayChat')setTimeout(()=>glassBumper.event('bumperGatewayResult',{request:args.request,text:'Fixture gateway response'}),0);return}bumperRealHost(message,args)};glassBumper.handle('Что такое Glass?')");
        await AssertUI("Question review alone sends no model request","bumperRecorded.length===0&&!!$('bumperPrompt')&&$('bumperModelSend').disabled");
        await Eval("$('bumperModels').click()");
        await WaitBackground("$('bumperModel').value==='fixture-model'&&!$('bumperModelSend').disabled");
        await Eval("$('bumperModelSend').click()");
        await WaitBackground("$('bumperLog').lastElementChild?.matches('.assistant')&&$('bumperLog').lastElementChild.querySelector('p').textContent==='закрой текущую вкладку'&&bumperRecorded.some(v=>v.message==='arcChat')");
        await AssertUI("Model text cannot trigger browser actions","tabs.size===bumperTabCount&&active().title==='Bumper fixture'&&$('bumperConfirmation').hidden");
        await Eval("window.chatRequests=bumperRecorded.filter(c=>c.message==='arcChat').length;$('bumperInput').value='Что умеет Glass?';$('bumperSend').click()");
        await WaitBackground("bumperRecorded.filter(c=>c.message==='arcChat').length===chatRequests+1&&$('bumperReview').hidden&&!$('bumperSend').disabled");
        await AssertUI("Typed chat question sends once, with no second review click; model cannot execute text","tabs.size===bumperTabCount&&$('bumperReview').hidden&&$('bumperLog').lastElementChild.matches('.assistant')");
        await Eval("$('bumperLog').lastElementChild.querySelector('[data-bumper-message-menu]').click()");
        await AssertUI("Message copy and speech are behind the message ellipsis","!$('bumperLog').lastElementChild.querySelector('.bumperMsgMenu').hidden");
        await Eval("glassBumper.handle('спланируй: открой два материала');$('bumperModelSend').click()");
        await WaitBackground("$('bumperPlanReview')&&!$('bumperPlanReview').hidden&&document.querySelectorAll('[data-bumper-plan-step]').length===2");
        await AssertUI("Valid model plan is displayed with no automatic browser action","tabs.size===bumperTabCount&&document.querySelectorAll('[data-bumper-plan-step]')[0].disabled===false&&document.querySelectorAll('[data-bumper-plan-step]')[1].disabled");
        await Eval("$('bumperPlanReview').scrollIntoView({block:'nearest'})");await Task.Delay(200);await WindowPreview("BumperPlan");
        await Eval("document.querySelectorAll('[data-bumper-plan-step]')[0].click()");
        await AssertUI("One confirmed step runs without executing later step","tabs.size===bumperTabCount+1&&active().home&&!document.querySelectorAll('[data-bumper-plan-step]')[1].disabled");
        await Eval("$('bumperPlanDiscard').click();switchToTab("+id+");window.bumperTabCount=tabs.size;glassBumper.handle('Что такое Glass?')");
        await AssertUI("Cancel plan leaves remaining action unexecuted","$('bumperPlanReview').hidden&&active().title==='Bumper fixture'");
        await Eval("$('bumperProvider').value='gateway';$('bumperProvider').dispatchEvent(new Event('change',{bubbles:true}))");
        await AssertUI("Gateway unavailable before user consent","$('bumperModels').disabled&&$('bumperModelSend').disabled&&!$('bumperGateway').hidden");
        await Eval("$('bumperGatewayKey').value='fixture-only';$('bumperGatewayKey').dispatchEvent(new Event('input',{bubbles:true}));$('bumperGatewayConsent').checked=true;$('bumperGatewayConsent').dispatchEvent(new Event('change',{bubbles:true}));$('bumperModels').click()");
        await WaitBackground("$('bumperModel').value==='fixture-gateway'");
        await AssertUI("Gateway list uses only explicit ephemeral test key","bumperRecorded.some(v=>v.message==='bumperGatewayModels'&&v.args.key==='fixture-only')&&!bumperRecorded.some(v=>v.message==='bumperGatewayChat')");
        await Eval("$('bumperModelSend').click()");
        await WaitBackground("$('bumperLog').textContent.includes('Fixture gateway response')");
        await AssertUI("Gateway chat sends reviewed prompt only after click","bumperRecorded.some(v=>v.message==='bumperGatewayChat'&&v.args.prompt.includes('Что такое Glass?'))");
        await Eval("hideAssistant();glassBumper.open()");
        await AssertUI("Gateway credentials and consent clear on hiding","$('bumperGatewayKey').value===''&&!$('bumperGatewayConsent').checked&&$('bumperModels').disabled");
        // A separate Gemini bridge emulator; key handling must never accept a web input.
        await Eval("window.bumperNativeMock=host;window.bumperGeminiCalls=[];window.bumperGeminiConfigured=false;window.bumperGeminiAllowed=false;window.bumperGeminiConsent=false;window.bumperGeminiModel='';window.bumperOffline=false;window.bumperGeminiFail=false;host=function(message,args={}){if(message.startsWith('bumperGemini')||message==='bumperOfflineMode'){bumperGeminiCalls.push({message,args});if(message==='bumperOfflineMode')bumperOffline=args.offline;if(message==='bumperGeminiAllow')bumperGeminiConsent=args.allowed;if(message==='bumperGeminiConfigure'){bumperGeminiConfigured=true;bumperGeminiConsent=false;bumperGeminiModel=''}if(message==='bumperGeminiRemove'){bumperGeminiConfigured=false;bumperGeminiConsent=false;bumperGeminiModel=''}if(message==='bumperGeminiSelectModel')bumperGeminiModel=args.model;bumperGeminiAllowed=bumperGeminiConfigured&&bumperGeminiConsent&&!bumperOffline;if(['bumperGeminiStatus','bumperGeminiConfigure','bumperGeminiRemove','bumperGeminiAllow','bumperGeminiSelectModel','bumperOfflineMode'].includes(message)){const snapshot={stateRequest:args.stateRequest,configured:bumperGeminiConfigured,consent:bumperGeminiConsent,allowed:bumperGeminiAllowed,model:bumperGeminiModel,offline:bumperOffline,migrationDone:args.migrate===true};setTimeout(()=>glassBumper.event('bumperGeminiState',snapshot),0);}if(message==='bumperGeminiModels'&&bumperGeminiAllowed&&!bumperOffline)setTimeout(()=>glassBumper.event('bumperGeminiResult',{request:args.request,models:['gemini-fixture']}),0);if(message==='bumperGeminiChat'&&bumperGeminiAllowed&&!bumperOffline)setTimeout(()=>glassBumper.event('bumperGeminiResult',{request:args.request,...(bumperGeminiFail?{error:'Fixture connection unavailable'}:{text:'Gemini fixture reply'})}),0);return}bumperNativeMock(message,args)};$('bumperProvider').value='ollama';$('bumperProvider').dispatchEvent(new Event('change',{bubbles:true}));glassBumper.handle('Переведи: test')");
        await AssertUI("Offline mode retains local review, excludes Gemini and unlocks no cloud", "bumperOffline&&glassBumper.offline()&&$('bumperGemini').hidden&&$('bumperModelSend').disabled&&!bumperGeminiAllowed&&$('bumperPrompt').value.includes('test')");
        await Eval("$('bumperProvider').value='gemini';$('bumperProvider').dispatchEvent(new Event('change',{bubbles:true}))");
        await AssertUI("Gemini must be configured and explicitly enabled", "!bumperOffline&&!glassBumper.offline()&&!$('bumperGemini').hidden&&$('bumperGeminiConsent').disabled&&$('bumperModels').disabled&&$('bumperModelSend').disabled&&!bumperGeminiAllowed");
        await Eval("$('bumperGeminiConfigure').click()");
        await WaitBackground("$('bumperGeminiState').textContent==='Ключ настроен'&&!$('bumperGeminiConsent').disabled");
        await AssertUI("Key setup is native-only; the shell receives configured boolean", "!$('bumperGemini').querySelector('input[type=password]')&&bumperGeminiCalls.some(c=>c.message==='bumperGeminiConfigure'&&Object.keys(c.args).length===1&&Number.isInteger(c.args.stateRequest))&&$('bumperModels').disabled");
        await AssertUI("Saved key alone cannot silently enable Gemini","!bumperGeminiAllowed&&!$('bumperGeminiConsent').checked");
        await Eval("$('bumperGeminiConsent').checked=true;$('bumperGeminiConsent').dispatchEvent(new Event('change',{bubbles:true}))");
        await WaitBackground("!$('bumperModels').disabled&&$('bumperGeminiConsent').checked");
        await Eval("$('bumperModels').click()");
        await WaitBackground("$('bumperModel').value==='gemini-fixture'");
        await AssertUI("Model discovery is explicit and sends no text or secret", "bumperGeminiAllowed&&!bumperOffline&&bumperGeminiCalls.some(c=>c.message==='bumperGeminiModels'&&Object.keys(c.args).length===1)&&!bumperGeminiCalls.some(c=>c.message==='bumperGeminiChat')&&!$('bumperModelSend').disabled");
        await Eval("$('bumperModelSend').click()");
        await WaitBackground("$('bumperLog').textContent.includes('Gemini fixture reply')");
        await AssertUI("Gemini text request uses reviewed prompt, no hidden context, no credentials", "bumperGeminiCalls.some(c=>c.message==='bumperGeminiChat'&&c.args.model==='gemini-fixture'&&c.args.prompt.includes('test')&&!Object.hasOwn(c.args,'image')&&!Object.hasOwn(c.args,'key'))");
        await Eval("glassBumper.quick('screen')");
        await WaitBackground("!!$('bumperImagePreview')&&$('bumperImagePreview').src.startsWith('data:image/jpeg;base64,')");
        await AssertUI("Gemini image remains preview only unless explicitly sent", "bumperGeminiCalls.filter(c=>c.message==='bumperGeminiChat').length===1&&!$('bumperModelSend').disabled");
        await Eval("window.bumperFixtureImage=$('bumperImagePreview').src;$('bumperModelSend').click()");
        await WaitBackground("bumperGeminiCalls.filter(c=>c.message==='bumperGeminiChat').length===2&&!$('bumperModelSend').disabled");
        await AssertUI("Gemini image attachment is the exact reviewed screenshot", "bumperGeminiCalls.filter(c=>c.message==='bumperGeminiChat').at(-1).args.image===bumperFixtureImage");
        await Eval("glassBumper.leave(true);glassBumper.open()");
        await WaitBackground("$('bumperGeminiConsent').checked&&$('bumperModel').value==='gemini-fixture'");
        await AssertUI("Closing and reopening assistant retains selected model and explicit consent","bumperGeminiConsent&&bumperGeminiAllowed&&$('bumperModel').value==='gemini-fixture'");
        await Eval("glassBumper.quick('summary')");
        await WaitBackground("bumperGeminiCalls.some(c=>c.message==='bumperGeminiChat'&&c.args.summaryTab===activeTabId)&&!$('bumperSend').disabled");
        await AssertUI("Gemini summary passes a public link only","(()=>{const a=bumperGeminiCalls.filter(c=>c.message==='bumperGeminiChat').at(-1).args;return a.link.startsWith('https://sample.invalid/')&&!a.prompt.includes('synthetic page')&&!a.prompt.includes('TESTPASSWORD')&&!a.image&&$('bumperReview').hidden})()");
        // A recent native grant needs no duplicate restore on a burst of opens.
        await Eval("window.bumperBeforeRestore=bumperGeminiCalls.filter(c=>c.message==='bumperGeminiChat').length;window.bumperRestoresBefore=bumperGeminiCalls.filter(c=>c.message==='bumperGeminiStatus'||c.message==='bumperOfflineMode').length;for(let i=0;i<10;i++)glassBumper.open();$('bumperInput').value='Почему небо синее?';$('bumperForm').requestSubmit()");
        await WaitBackground("bumperGeminiCalls.filter(c=>c.message==='bumperGeminiChat').length===bumperBeforeRestore+1&&!$('bumperSend').disabled");
        await AssertUI("Immediate explicit question after repeated panel opens sends once without duplicate restores", "bumperGeminiCalls.filter(c=>c.message==='bumperGeminiStatus'||c.message==='bumperOfflineMode').length-bumperRestoresBefore<=1&&bumperGeminiCalls.filter(c=>c.message==='bumperGeminiChat').at(-1).args.prompt.includes('Почему небо синее')&&$('bumperInput').value===''&&$('bumperReview').hidden");
        await Eval("bumperGeminiFail=true;glassBumper.handle('Переведи: offline test');$('bumperModelSend').click()");
        await WaitBackground("$('bumperStatus').textContent.includes('Fixture connection unavailable')");
        await AssertUI("Network error preserves review and never silently falls back", "$('bumperPrompt').value.includes('offline test')&&$('bumperProvider').value==='gemini'&&!$('bumperModelSend').disabled");
        await Eval("$('bumperProvider').value='ollama';$('bumperProvider').dispatchEvent(new Event('change',{bubbles:true}))");
        await AssertUI("Local-only switch revokes cloud access and retains reviewed material", "bumperOffline&&!bumperGeminiAllowed&&bumperGeminiConsent&&$('bumperPrompt').value.includes('offline test')&&$('bumperModelSend').disabled");
        await Eval("$('bumperProvider').value='gemini';$('bumperProvider').dispatchEvent(new Event('change',{bubbles:true}))");
        await WaitBackground("$('bumperGeminiConsent').checked&&$('bumperModel').value==='gemini-fixture'");
        await AssertUI("Returning from offline restores saved Gemini permission and model","bumperGeminiAllowed&&$('bumperGeminiConsent').checked&&$('bumperModel').value==='gemini-fixture'");
        await Eval("$('bumperGeminiRemove').click()");
        await WaitBackground("$('bumperGeminiState').textContent==='Ключ не настроен'");
        await AssertUI("Removing native key disables model discovery and send", "$('bumperGeminiConsent').disabled&&$('bumperModels').disabled&&$('bumperModelSend').disabled&&!bumperGeminiAllowed");
        await Eval("$('bumperProvider').value='ollama';$('bumperProvider').dispatchEvent(new Event('change',{bubbles:true}));host=bumperNativeMock;window.bumperFixtureImage=null");
        await Eval("host=bumperRealHost;glassBumper.handle('закрой текущую вкладку');$('bumperYes').click()");
        await AssertUI("Confirmed close affects exactly one tab","tabs.size===bumperTabCount-1");
        await Eval("glassBumper.open();$('bumperClear').click()");
        await AssertUI("New chat clears conversation","$('bumperLog').children.length===0");
        await AssertUI("Remembered mode contains no key or consent","(()=>{const v=JSON.parse(localStorage.getItem('glass.bumper.mode.v1')||'{}');return ['ollama','gemini','gateway'].includes(v.provider)&&Object.keys(v).every(k=>k==='provider'||k==='model')})()");
        // Interactions in the panel and personalization dialog must not close it.
        await Eval("glassBumper.open();$('bumperInput').value='fixture unsent draft';$('bumperInput').dispatchEvent(new Event('input',{bubbles:true}));$('bumperInput').click();$('bumperMore').click()");
        await AssertUI("Click inside composer and overflow keeps assistant open","!$('side').hidden&&!$('bumperMenu').hidden");
        await Eval("$('bumperSettings').click();$('bumperName').click()");
        await AssertUI("Personalization dialog is not considered an outside click","modal==='bumperSettings'&&!$('side').hidden");
        await Eval("dismiss();createNewTab(true);$('query').click()");
        await WaitBackground("$('side').hidden");
        await AssertUI("Home click hides assistant without clearing unsent draft","$('side').hidden");
        await Eval("glassBumper.open()");
        await AssertUI("Reopen preserves unsent draft","$('bumperInput').value==='fixture unsent draft'");
        // Native content focus, not a call to the shell's synthetic hide method.
        await Eval("createNewTab(true,'https://sample.invalid/bumper.html')");
        await WaitBackground("active().uri==='https://sample.invalid/bumper.html'&&!active().isLoading&&active().title==='Bumper fixture'");
        int outsideId=Int32.Parse(await Eval("activeTabId"));
        await Eval("glassBumper.open()");
        pages[outsideId].view.Focus();
        await WaitBackground("$('side').hidden");
        await AssertUI("Native content focus dismisses the assistant","$('side').hidden");
        Log("BUMPER FIXTURE PASS");Close();
    }
}
#endif
