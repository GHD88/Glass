#if TEST
using System;
using System.IO;
using System.Threading.Tasks;
sealed partial class Glass {
    async Task BumperChoicesFixture(){
        Check("Disposable profile",DeviceRoot==Path.Combine(Root,"testing"));
        await Eval("glassBumper.open();window.qaOriginalCreate=createNewTab;window.qaLinks=[];createNewTab=(...args)=>{qaLinks.push(args);return 123};window.qaChoiceRealHost=host;window.qaModelCalls=[];host=function(message,args={}){if(['arcModels','arcChat','bumperGatewayModels','bumperGatewayChat','bumperGeminiModels','bumperGeminiChat'].includes(message)){qaModelCalls.push(message);return}qaChoiceRealHost(message,args)}");
        await AssertUI("Bare named topic parsed as choice","glassBumper.parse('Ютуб').type==='ambiguous'&&glassBumper.parse('ВК').type==='ambiguous'");
        await AssertUI("Explicit commands not ambiguous","glassBumper.parse('открой настройки').type==='settings'&&glassBumper.parse('открой ютуб').type==='navigate'&&glassBumper.parse('закрой текущую вкладку').type==='close'&&glassBumper.parse('найди погода').type==='search'");
        await AssertUI("Explicit question still ordinary question","glassBumper.parse('Что такое Glass?').type==='question'&&glassBumper.parse('Как работает браузер').type==='question'");
        await Eval("glassBumper.handle('Ютуб',true)");
        await AssertUI("Three visible contextual native buttons; no network before click","!$('bumperIntentChoices').hidden&&$('bumperIntentChoices').querySelectorAll('button').length===3&&$('bumperIntentChoices').textContent.includes('Открыть YouTube')&&qaLinks.length===0&&qaModelCalls.length===0");
        await Eval("window.qaStale=$('bumperIntentChoices').querySelector('[data-bumper-intent=\"1\"]');qaStale.click();qaStale.click()");
        await AssertUI("Offline about answer and single-use choice","$('bumperIntentChoices').hidden&&$('bumperLog').textContent.includes('Видеоплатформа')&&$('bumperLog').textContent.split('Видеоплатформа').length===2&&qaLinks.length===0&&qaModelCalls.length===0");
        await Eval("glassBumper.handle('ВК',true);$('bumperIntentChoices').querySelector('[data-bumper-intent=\"0\"]').click()");
        await AssertUI("Open choice uses single foreground navigation","qaLinks.length===1&&qaLinks[0][0]===true&&qaLinks[0][1]==='https://vk.com/'&&$('bumperIntentChoices').hidden");
        await Eval("glassBumper.handle('погода в городе',true)");
        await AssertUI("Generic topic gets two choices","!$('bumperIntentChoices').hidden&&$('bumperIntentChoices').querySelectorAll('button').length===2&&qaLinks.length===1&&qaModelCalls.length===0");
        await Eval("$('bumperInput').value='fixture';$('bumperInput').dispatchEvent(new Event('input',{bubbles:true}))");
        await AssertUI("New input invalidates choices","$('bumperIntentChoices').hidden");
        await Eval("glassBumper.handle('Ютуб',true);hideAssistant(false,true);glassBumper.open()");
        await AssertUI("Closing the chat clears transient choices","$('bumperIntentChoices').hidden");
        await Eval("glassBumper.handle('открой ютуб',true)");
        await AssertUI("Explicit open executes immediately","qaLinks.length===2&&qaLinks[1][1]==='https://www.youtube.com/'&&$('bumperIntentChoices').hidden");
        await Eval("glassBumper.handle('закрой текущую вкладку',true)");
        await AssertUI("Destructive explicit action retains confirmation","!$('bumperConfirmation').hidden");
        await Eval("$('bumperNo').click();createNewTab=qaOriginalCreate;host=qaChoiceRealHost");
        Log("BUMPER CHOICES FIXTURE PASS");Close();
    }
}
#endif
