using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Drawing;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Web.Script.Serialization;
using Microsoft.Web.WebView2.Core;
using Args=System.Collections.Generic.Dictionary<string,object>;

// Local opt-in wallet. Never reads page values, never asks for CVV, never
// syncs or exposes the PAN to the trusted shell. Only explicit native fill of
// an ordinary, exact HTTPS top-level origin is permitted.
sealed partial class Glass{
    readonly HashSet<Form> localCardDialogs=new HashSet<Form>();
    void CancelCardDialogs(){
        var dialogs=Frame.localCardDialogs.ToArray();
        foreach(var dlg in dialogs)if(!dlg.IsDisposed){try{dlg.DialogResult=DialogResult.Cancel;dlg.Close();}catch(Exception){}}
    }
    void ShowLocalCardDialog(Form dlg){
        Frame.localCardDialogs.Add(dlg);
        try{dlg.ShowDialog(Frame);}finally{Frame.localCardDialogs.Remove(dlg);}
    }
    static readonly byte[] CardEntropy=Encoding.UTF8.GetBytes("Glass/local-card-wallet/v1");
    string LocalCardPath{get{return Path.Combine(DeviceRoot,"cards.local.bin");}}
    sealed class LocalCard{
        public string Id{get;set;}
        public string Holder{get;set;}
        public string Number{get;set;}
        public int Month{get;set;}
        public int Year{get;set;}
        public override string ToString(){return "•••• "+Number.Substring(Number.Length-4)+" — "+Month.ToString("00")+"/"+Year;}
    }
    static bool ValidCardNumber(string value){
        if(value==null||value.Length<12||value.Length>19)return false;
        int sum=0;bool alternate=false;
        for(int i=value.Length-1;i>=0;i--){
            char c=value[i];if(c<'0'||c>'9')return false;
            int n=c-'0';if(alternate){n*=2;if(n>9)n-=9;}sum+=n;alternate=!alternate;
        }
        return sum%10==0&&value.Trim(value[0]).Length>0;
    }
    static bool ValidLocalCard(LocalCard value,bool requireCurrent){
        Guid id;
        if(value==null||!Guid.TryParseExact(value.Id,"N",out id)||!ValidCardNumber(value.Number)||String.IsNullOrWhiteSpace(value.Holder)||value.Holder.Length>80||value.Holder.Any(c=>Char.IsControl(c))||
            value.Month<1||value.Month>12||value.Year<2000||value.Year>2100)return false;
        var now=DateTime.UtcNow;
        return !requireCurrent||(value.Year*12+value.Month>=now.Year*12+now.Month&&value.Year<=now.Year+20);
    }
    List<LocalCard> ReadLocalCards(){
        if(!File.Exists(LocalCardPath))return new List<LocalCard>();
        byte[] clear=ReadLocalProtected(LocalCardPath,CardEntropy,65536);
        try{
            var cards=new JavaScriptSerializer().Deserialize<List<LocalCard>>(Encoding.UTF8.GetString(clear));
            if(cards==null||cards.Count>20||cards.Any(x=>!ValidLocalCard(x,false))||cards.Select(x=>x.Id).Distinct().Count()!=cards.Count)throw new InvalidDataException();
            return cards;
        }finally{Array.Clear(clear,0,clear.Length);}
    }
    void WriteLocalCards(List<LocalCard> cards){
        if(cards.Count>20||cards.Any(x=>!ValidLocalCard(x,false)))throw new InvalidDataException();
        byte[] clear=Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(cards));
        try{WriteLocalProtected(LocalCardPath,clear,CardEntropy);}finally{Array.Clear(clear,0,clear.Length);}
    }
    LocalCard AskLocalCard(){
        LocalCard result=null;
        using(var dlg=new Form{Text="GLASS — добавить локальную карту",ClientSize=new Size(460,340),StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,ShowInTaskbar=false,BackColor=Color.FromArgb(25,21,36),ForeColor=Color.White,Font=new Font("Segoe UI",10f)}){
            var desc=new Label{Left=24,Top=15,Width=412,Height=54,Text="Вводите карту вручную. Данные шифруются средствами Windows для этой учётной записи, не отправляются в облако. CVV не сохраняется."};
            var label1=new Label{Left=24,Top=74,Width=412,Height=23,Text="Номер карты"};
            var number=new TextBox{Left=24,Top=100,Width=412,MaxLength=27,UseSystemPasswordChar=true,ShortcutsEnabled=false};
            var label2=new Label{Left=24,Top=137,Width=412,Height=23,Text="Имя держателя"};
            var name=new TextBox{Left=24,Top=160,Width=412,MaxLength=80};
            var label3=new Label{Left=24,Top=194,Width=412,Height=23,Text="Срок действия (месяц и год)"};
            var month=new NumericUpDown{Left=24,Top=220,Width=110,Minimum=1,Maximum=12,Value=1};
            var year=new NumericUpDown{Left=146,Top=220,Width=110,Minimum=DateTime.UtcNow.Year,Maximum=DateTime.UtcNow.Year+20,Value=DateTime.UtcNow.Year};
            var error=new Label{Left=24,Top=255,Width=412,Height=26,ForeColor=Color.FromArgb(240,190,126)};
            var ok=new Button{Left=244,Top=288,Width=192,Height=35,Text="Сохранить локально"};
            var cancel=new Button{Left=24,Top=288,Width=192,Height=35,Text="Отмена",DialogResult=DialogResult.Cancel};
            dlg.Controls.AddRange(new Control[]{desc,label1,number,label2,name,label3,month,year,error,ok,cancel});dlg.AcceptButton=ok;dlg.CancelButton=cancel;
            ok.Click+=delegate{
                var row=new LocalCard{Id=Guid.NewGuid().ToString("N"),Number=number.Text.Replace(" ","").Replace("-",""),Holder=name.Text.Trim(),Month=(int)month.Value,Year=(int)year.Value};
                if(!ValidLocalCard(row,true)){error.Text="Проверьте номер карты, имя и срок действия.";return;}
                result=row;number.Clear();name.Clear();dlg.DialogResult=DialogResult.OK;dlg.Close();
            };
#if TEST
            if(Frame.cardFixtureMode)dlg.Shown+=delegate{var qt=new Timer{Interval=140};qt.Tick+=delegate{qt.Stop();qt.Dispose();number.Text="4111111111111111";name.Text="SYNTHETIC TEST";month.Value=12;year.Value=DateTime.UtcNow.Year+1;ok.PerformClick();};qt.Start();};
#endif
            ShowLocalCardDialog(dlg);number.Clear();name.Clear();
        }
        return result;
    }
    void ManageLocalCards(){
        if(!ProfileSecurityAvailable()||!ReauthenticateProfile("GLASS — доступ к локальным картам"))return;
        try{
            using(var dlg=new Form{Text="GLASS — локальные карты",ClientSize=new Size(460,320),StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,ShowInTaskbar=false,BackColor=Color.FromArgb(25,21,36),ForeColor=Color.White,Font=new Font("Segoe UI",10f)}){
                var desc=new Label{Left=24,Top=16,Width=412,Height=66,Text="Список показывает только последние четыре цифры. Карты не синхронизируются, не сохраняются из веб-форм и не оплачивают покупки автоматически. Отключение PIN закрывает доступ из интерфейса."};
                var list=new ListBox{Left=24,Top=86,Width=412,Height=136};
                var add=new Button{Left=24,Top=234,Width=192,Height=34,Text="Добавить карту"};
                var remove=new Button{Left=244,Top=234,Width=192,Height=34,Text="Удалить выбранную"};
                var done=new Button{Left=244,Top=274,Width=192,Height=34,Text="Готово",DialogResult=DialogResult.OK};
                Action reload=()=>{
                    list.Items.Clear();
                    foreach(var card in WithLocalSecurity("cards",()=>ReadLocalCards()))list.Items.Add(card);
                    if(list.Items.Count>0)list.SelectedIndex=0;
                    add.Enabled=list.Items.Count<20;remove.Enabled=list.Items.Count>0;
                };
                reload();
                dlg.Controls.AddRange(new Control[]{desc,list,add,remove,done});dlg.CancelButton=done;
                add.Click+=delegate{
                    if(Frame.profileBlocked)return;
                    var row=AskLocalCard();if(row==null||Frame.profileBlocked)return;
                    try{
                        bool stored=WithLocalSecurity("cards",()=>{
                            var rows=ReadLocalCards();
                            if(rows.Count>=20||rows.Any(x=>x.Number==row.Number))return false;
                            rows.Add(row);WriteLocalCards(rows);return true;
                        });
                        if(!stored)MessageBox.Show(dlg,"Карта уже сохранена или достигнут лимит.","GLASS",MessageBoxButtons.OK,MessageBoxIcon.Information);
                        reload();
                    }catch(Exception){MessageBox.Show(dlg,"Не удалось сохранить карту.","GLASS",MessageBoxButtons.OK,MessageBoxIcon.Error);}
                };
                remove.Click+=delegate{
                    var selected=list.SelectedItem as LocalCard;if(selected==null||Frame.profileBlocked)return;
                    if(MessageBox.Show(dlg,"Удалить выбранную карту "+selected+"?","GLASS",MessageBoxButtons.YesNo,MessageBoxIcon.Warning)!=DialogResult.Yes)return;
                    try{WithLocalSecurity("cards",()=>{var rows=ReadLocalCards();rows.RemoveAll(x=>x.Id==selected.Id);WriteLocalCards(rows);return true;});reload();}
                    catch(Exception){MessageBox.Show(dlg,"Не удалось удалить карту.","GLASS",MessageBoxButtons.OK,MessageBoxIcon.Error);}
                };
#if TEST
                if(Frame.cardFixtureMode)dlg.Shown+=delegate{var qt=new Timer{Interval=170};qt.Tick+=delegate{qt.Stop();qt.Dispose();add.PerformClick();done.PerformClick();};qt.Start();};
#endif
                ShowLocalCardDialog(dlg);list.Items.Clear();
            }
        }catch(Exception){Note("Локальное хранилище карт недоступно.");}
    }
    LocalCard PickLocalCard(string origin){
        var rows=WithLocalSecurity("cards",()=>ReadLocalCards()).Where(x=>ValidLocalCard(x,true)).ToArray();
        if(rows.Length==0){Note("Добавьте действующую карту в настройках Glass.");return null;}
        LocalCard chosen=null;
        using(var dlg=new Form{Text="GLASS — подтверждение заполнения карты",ClientSize=new Size(480,288),StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,ShowInTaskbar=false,BackColor=Color.FromArgb(25,21,36),ForeColor=Color.White,Font=new Font("Segoe UI",10f)}){
            var desc=new Label{Left=24,Top=16,Width=432,Height=77,Text="Сайт: "+origin+"\r\nЗаполнить поля карты? Сайт сможет прочитать введённые данные. Glass не отправляет форму и не нажимает оплату."};
            var list=new ListBox{Left=24,Top=98,Width=432,Height=108};
            foreach(var row in rows)list.Items.Add(row);list.SelectedIndex=0;
            var yes=new Button{Left=224,Top=228,Width=232,Height=36,Text="Заполнить без отправки"};
            var no=new Button{Left=24,Top=228,Width=176,Height=36,Text="Отмена",DialogResult=DialogResult.Cancel};
            yes.Click+=delegate{chosen=list.SelectedItem as LocalCard;dlg.DialogResult=DialogResult.OK;dlg.Close();};
            dlg.Controls.AddRange(new Control[]{desc,list,yes,no});dlg.CancelButton=no; // no default acceptance
#if TEST
            if(Frame.cardFixtureMode)dlg.Shown+=delegate{var qt=new Timer{Interval=150};qt.Tick+=delegate{qt.Stop();qt.Dispose();yes.PerformClick();};qt.Start();};
#endif
            ShowLocalCardDialog(dlg);list.Items.Clear();
        }
        return chosen;
    }
    const string LocalCardFillScript=@"(v=>{
       if(window!==top||!isSecureContext||location.origin!==v.origin||location.href!==new URL(v.href).href)return 'origin';
       const token=e=>(e.getAttribute('autocomplete')||'').trim().toLowerCase().split(/\s+/).pop();
       const usable=e=>{const r=e.getBoundingClientRect(),s=getComputedStyle(e);
          return !e.disabled&&!e.readOnly&&e.getClientRects().length&&r.width>4&&r.height>4&&r.bottom>0&&r.right>0&&r.left<innerWidth&&r.top<innerHeight&&s.visibility==='visible'&&s.display!=='none'&&Number(s.opacity)>0};
       const all=[...document.querySelectorAll('input,select')],numbers=all.filter(e=>token(e)==='cc-number');
       if(numbers.length!==1)return 'fields';
       const number=numbers[0],form=number.form;
       if(!form||!usable(number)||!(number instanceof HTMLInputElement)||!['text','tel'].includes(number.type))return 'fields';
       if(new URL(form.getAttribute('action')||location.href,location.href).origin!==v.origin)return 'origin';
       const keys=['cc-number','cc-name','cc-exp-month','cc-exp-year','cc-exp'];
       const plan=[];
       for(const key of keys){
          const found=all.filter(e=>e.form===form&&token(e)===key);
          if(found.length>1)return 'fields';if(!found.length)continue;
          const e=found[0];if(!usable(e)||e.value&&e.value!=='0')return 'fields';
          let value=key==='cc-number'?v.number:key==='cc-name'?v.holder:key==='cc-exp-month'?String(v.month).padStart(2,'0'):key==='cc-exp-year'?String(v.year):String(v.month).padStart(2,'0')+'/'+String(v.year).slice(-2);
          if(e instanceof HTMLSelectElement){
             if(key!=='cc-exp-month'&&key!=='cc-exp-year')return 'fields';
             const option=[...e.options].find(o=>!o.disabled&&Number(o.value)===Number(value));if(!option)return 'fields';value=option.value;
          }else if(e instanceof HTMLInputElement){
             if(key==='cc-exp'&&e.type==='month')value=String(v.year)+'-'+String(v.month).padStart(2,'0');
             else if(!['text','tel'].includes(e.type))return 'fields';
             if(key==='cc-exp-year'&&e.maxLength===2)value=value.slice(-2);
             if(e.maxLength>=0&&value.length>e.maxLength)return 'fields';
          }else return 'fields';
          plan.push([e,value]);
       }
       if(!plan.some(([e])=>e===number))return 'fields';
       for(const [e,value] of plan){
          const proto=e instanceof HTMLSelectElement?HTMLSelectElement.prototype:HTMLInputElement.prototype;
          Object.getOwnPropertyDescriptor(proto,'value').set.call(e,value);
       }
       for(const [e] of plan)e.dispatchEvent(new Event('input',{bubbles:true}));
       return 'filled';
    })";
    async void FillLocalCard(Page p,Args args){
        if(!ProfileSecurityAvailable()||p==null||p.id<=0||!p.loaded||p.loading||p.view.IsDisposed||!p.view.Visible||!layout.ContainsKey(p.id))return;
        try{
            var core=p.view.CoreWebView2;var address=new Uri(core.Source);
            if(address.Scheme!="https"||!String.IsNullOrEmpty(address.UserInfo))return;
            string origin=address.GetLeftPart(UriPartial.Authority),href=core.Source;
            var navigation=p.navigation;
            if(!ReauthenticateProfile("GLASS — подтвердить доступ к картам"))return;
            var card=PickLocalCard(origin);if(card==null)return;
            Page current;
            if(!ProfileSecurityAvailable()||!pages.TryGetValue(p.id,out current)||current!=p||p.navigation!=navigation||p.view.IsDisposed||!p.view.Visible||!layout.ContainsKey(p.id)||core.Source!=href)return;
            var data=json.Serialize(new{origin,href,number=card.Number,holder=card.Holder,month=card.Month,year=card.Year});
            var result=await core.ExecuteScriptAsync(LocalCardFillScript+"("+data+")");
            data=null;
            if(result=="\"filled\"")Note("Поля заполнены. Проверьте данные перед оплатой.");
            else Note("Откройте видимую пустую HTTPS-форму оплаты с поддерживаемыми полями.");
        }catch(Exception){Note("Не удалось заполнить карту.");}
    }
#if TEST
    bool cardFixtureMode;
#endif
}
