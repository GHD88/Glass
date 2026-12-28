using System;
using System.IO;
using System.Text;
using System.Drawing;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Web.Script.Serialization;

// Interface lock, NOT profile encryption. Other programs running as the same
// Windows user may access the data independently. Never represent this as Hello.
sealed partial class Glass{
    const int ProfilePinIterations=600000;
    static readonly byte[] ProfileGateEntropy=Encoding.UTF8.GetBytes("Glass/profile-interface-lock/v1");
    sealed class ProfileGateRecord{
        public int Version{get;set;}
        public string Generation{get;set;}
        public string Salt{get;set;}
        public string Verifier{get;set;}
        public int Attempts{get;set;}
        public long RetryTicks{get;set;}
    }
    sealed class PinReply{public bool Success;public string Generation,Message;}
    string ProfileGatePath {get{return Path.Combine(DeviceRoot,"profile-interface-lock.bin");}}
    string profileApprovedGeneration="";
    bool profileBlocked,profilePromptOpen,profileChecking;
    DateTime profileGateWriteTime=DateTime.MinValue;
    System.Windows.Forms.Timer profileGateWatch;
    static bool ValidProfilePin(string pin){
        if(pin==null||pin.Length<8||pin.Length>12)return false;
        foreach(char c in pin)if(c<'0'||c>'9')return false;
        return pin.Trim(pin[0]).Length>0&&!"01234567890123456789".Contains(pin)&&!"98765432109876543210".Contains(pin);
    }
    static byte[] ProfilePinHash(string pin,byte[] salt){
        using(var kdf=new Rfc2898DeriveBytes(pin,salt,ProfilePinIterations,HashAlgorithmName.SHA256))return kdf.GetBytes(32);
    }
    static bool ConstantProfileCompare(byte[] a,byte[] b){
        if(a==null||b==null||a.Length!=b.Length)return false;
        int difference=0;for(int i=0;i<a.Length;i++)difference|=a[i]^b[i];return difference==0;
    }
    string LocalSecurityMutex(string kind){
        using(var sha=SHA256.Create()){
            byte[] hash=sha.ComputeHash(Encoding.UTF8.GetBytes(Path.GetFullPath(DeviceRoot).ToUpperInvariant()));
            return "Local\\GlassLocalSecurity-"+kind+"-"+BitConverter.ToString(hash).Replace("-","");
        }
    }
    T WithLocalSecurity<T>(string kind,Func<T> action){
        using(var mutex=new Mutex(false,LocalSecurityMutex(kind))){
            bool held=false;
            try{
                try{held=mutex.WaitOne(12000);}catch(AbandonedMutexException){held=true;}
                if(!held)throw new IOException("Local security store busy.");
                return action();
            }finally{if(held)mutex.ReleaseMutex();}
        }
    }
    static void WriteLocalProtected(string path,byte[] data,byte[] entropy){
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        if(File.Exists(path)&&(File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException();
        var temp=path+"."+Guid.NewGuid().ToString("N");byte[] cipher=null;
        try{
            cipher=ProtectedData.Protect(data,entropy,DataProtectionScope.CurrentUser);
            using(var f=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){f.Write(cipher,0,cipher.Length);f.Flush(true);}
            if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);
        }finally{if(cipher!=null)Array.Clear(cipher,0,cipher.Length);if(File.Exists(temp))File.Delete(temp);}
    }
    static byte[] ReadLocalProtected(string path,byte[] entropy,int limit){
        var info=new FileInfo(path);
        if(!info.Exists||info.Length<1||info.Length>limit||((info.Attributes&FileAttributes.ReparsePoint)!=0))throw new InvalidDataException();
        byte[] cipher=null;
        try{
            using(var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read)){
                if(f.Length<1||f.Length>limit)throw new InvalidDataException();
                cipher=new byte[(int)f.Length];int offset=0;
                while(offset<cipher.Length){int read=f.Read(cipher,offset,cipher.Length-offset);if(read==0)throw new EndOfStreamException();offset+=read;}
                if(f.ReadByte()!=-1)throw new InvalidDataException();
            }
            return ProtectedData.Unprotect(cipher,entropy,DataProtectionScope.CurrentUser);
        }finally{if(cipher!=null)Array.Clear(cipher,0,cipher.Length);}
    }
    ProfileGateRecord ReadProfileGate(){
        if(!File.Exists(ProfileGatePath))return null;
        byte[] clear=ReadLocalProtected(ProfileGatePath,ProfileGateEntropy,8192);
        try{
            var value=new JavaScriptSerializer().Deserialize<ProfileGateRecord>(Encoding.UTF8.GetString(clear));Guid generation;
            if(value==null||value.Version!=1||!Guid.TryParseExact(value.Generation,"N",out generation)||
               Convert.FromBase64String(value.Salt).Length!=32||Convert.FromBase64String(value.Verifier).Length!=32||
               value.Attempts<0||value.Attempts>100||value.RetryTicks<0||value.RetryTicks>DateTime.MaxValue.Ticks)throw new InvalidDataException();
            return value;
        }finally{Array.Clear(clear,0,clear.Length);}
    }
    void WriteProfileGate(ProfileGateRecord value){
        byte[] clear=Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(value));
        try{WriteLocalProtected(ProfileGatePath,clear,ProfileGateEntropy);}
        finally{Array.Clear(clear,0,clear.Length);}
    }
    PinReply CreateProfilePin(string pin){
        if(!ValidProfilePin(pin))return new PinReply{Message="Укажите 8–12 цифр, не подряд и не одинаковых."};
        return WithLocalSecurity("gate",()=>{
            if(ReadProfileGate()!=null)return new PinReply{Message="Код уже настроен. Откройте настройки снова."};
            var salt=new byte[32];using(var rng=RandomNumberGenerator.Create())rng.GetBytes(salt);byte[] hash=null;
            try{
                hash=ProfilePinHash(pin,salt);
                var value=new ProfileGateRecord{Version=1,Generation=Guid.NewGuid().ToString("N"),Salt=Convert.ToBase64String(salt),Verifier=Convert.ToBase64String(hash)};
                WriteProfileGate(value);return new PinReply{Success=true,Generation=value.Generation};
            }finally{Array.Clear(salt,0,salt.Length);if(hash!=null)Array.Clear(hash,0,hash.Length);}
        });
    }
    PinReply VerifyProfilePin(string pin){
        if(pin==null||pin.Length<8||pin.Length>12)return new PinReply{Message="Введите код из 8–12 цифр."};
        return WithLocalSecurity("gate",()=>{
            var value=ReadProfileGate();
            if(value==null)return new PinReply{Message="Код больше не настроен. Откройте Glass снова."};
            long now=DateTime.UtcNow.Ticks;
            if(value.RetryTicks>now)return new PinReply{Message="Повторите через "+Math.Min(120,Math.Ceiling(TimeSpan.FromTicks(value.RetryTicks-now).TotalSeconds))+" сек."};
            byte[] salt=Convert.FromBase64String(value.Salt),expected=Convert.FromBase64String(value.Verifier),actual=null;
            try{
                actual=ProfilePinHash(pin,salt);
                if(ConstantProfileCompare(expected,actual)){
                    if(value.Attempts!=0||value.RetryTicks!=0){value.Attempts=0;value.RetryTicks=0;WriteProfileGate(value);}
                    return new PinReply{Success=true,Generation=value.Generation};
                }
                value.Attempts=Math.Min(100,value.Attempts+1);
                int delay=value.Attempts<3?1:Math.Min(120,1<<Math.Min(7,value.Attempts-2));
                value.RetryTicks=DateTime.UtcNow.AddSeconds(delay).Ticks;WriteProfileGate(value);
                return new PinReply{Message="Неверный код. Повторите через "+delay+" сек."};
            }finally{Array.Clear(salt,0,salt.Length);Array.Clear(expected,0,expected.Length);if(actual!=null)Array.Clear(actual,0,actual.Length);}
        });
    }
    PinReply AskProfilePin(string title,bool setup,bool startup=false){
        var frame=Frame;if(frame.profilePromptOpen)return new PinReply{Message="Подтверждение уже открыто."};
        frame.profilePromptOpen=true;var reply=new PinReply();
        try{
            using(var dlg=new Form{Text=title,ClientSize=new Size(460,setup?303:260),StartPosition=startup||!frame.Visible?FormStartPosition.CenterScreen:FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,ShowInTaskbar=startup||!frame.Visible,BackColor=Color.FromArgb(25,21,36),ForeColor=Color.White,Font=new Font("Segoe UI",10f)}){
                var intro=new Label{Left=24,Top=18,Width=412,Height=68,Text=setup?"Создайте PIN из 8–12 цифр. Код защищает интерфейс Glass от случайного доступа, но не шифрует файлы профиля и не заменяет блокировку Windows.":"Введите PIN. Это блокировка интерфейса Glass, а не шифрование профиля.",ForeColor=Color.White};
                var pin=new TextBox{Left=24,Top=91,Width=412,UseSystemPasswordChar=true,MaxLength=12,ShortcutsEnabled=false};
                var again=new TextBox{Left=24,Top=131,Width=412,UseSystemPasswordChar=true,MaxLength=12,ShortcutsEnabled=false,Visible=setup};
                var status=new Label{Left=24,Top=setup?169:132,Width=412,Height=48,ForeColor=Color.FromArgb(240,190,126),Text=setup?"Повторите PIN во втором поле.":""};
                var ok=new Button{Left=234,Top=setup?238:195,Width=202,Height=36,Text=setup?"Включить блокировку":"Подтвердить"};
                var cancel=new Button{Left=24,Top=ok.Top,Width=186,Height=36,Text=startup?"Закрыть Glass":"Отмена",DialogResult=DialogResult.Cancel};
                dlg.Controls.AddRange(new Control[]{intro,pin,again,status,ok,cancel});dlg.AcceptButton=ok;dlg.CancelButton=cancel;
                bool busy=false;dlg.FormClosing+=delegate(object sender,FormClosingEventArgs e){if(busy)e.Cancel=true;};
                ok.Click+=async delegate{
                    if(busy)return;string entered=pin.Text,second=again.Text;
                    if(setup&&entered!=second){status.Text="Коды не совпадают.";pin.Clear();again.Clear();pin.Focus();return;}
                    pin.Clear();again.Clear();busy=true;ok.Enabled=false;cancel.Enabled=false;pin.Enabled=false;again.Enabled=false;status.Text="Проверка…";
                    PinReply result;
                    try{result=await Task.Run(()=>setup?CreateProfilePin(entered):VerifyProfilePin(entered));}
                    catch(Exception){result=new PinReply{Message="Локальное хранилище блокировки недоступно."};}
                    entered=null;second=null;
                    busy=false;ok.Enabled=true;cancel.Enabled=true;pin.Enabled=true;again.Enabled=true;
                    if(result.Success){reply=result;dlg.DialogResult=DialogResult.OK;dlg.Close();}
                    else{status.Text=result.Message;pin.Focus();}
                };
#if TEST
                string testPin=Frame.profileFixturePin;
                if(testPin!=null)dlg.Shown+=delegate{if(Frame.profileBlocked&&!Frame.surface.Visible)Frame.profileFixtureBlockedObserved=true;var qt=new System.Windows.Forms.Timer{Interval=140};qt.Tick+=delegate{qt.Stop();qt.Dispose();pin.Text=testPin;again.Text=testPin;ok.PerformClick();};qt.Start();};
#endif
                if(frame.Visible&&!startup)dlg.ShowDialog(frame);else dlg.ShowDialog();
                pin.Clear();again.Clear();
            }
            return reply;
        }finally{frame.profilePromptOpen=false;}
    }
    bool BootProfileAccess(){
        try{
            var state=ReadProfileGate();
            if(state!=null){
                profileBlocked=true;var reply=AskProfilePin("GLASS — доступ к интерфейсу",false,true);
                if(!reply.Success)return false;
                profileApprovedGeneration=reply.Generation;profileBlocked=false;
            }
            profileGateWriteTime=File.Exists(ProfileGatePath)?File.GetLastWriteTimeUtc(ProfileGatePath):DateTime.MinValue;return true;
        }catch(Exception){
            MessageBox.Show("Не удалось открыть локальную блокировку Glass. Файлы профиля не изменены. Восстановите файл блокировки из резервной копии или обратитесь в поддержку.","GLASS",MessageBoxButtons.OK,MessageBoxIcon.Error);return false;
        }
    }
    void BeginProfileGateWatch(){
        if(modeHost!=null||profileGateWatch!=null)return;
        profileGateWatch=new System.Windows.Forms.Timer{Interval=650};profileGateWatch.Tick+=delegate{PollProfileAccess();};profileGateWatch.Start();
        FormClosed+=delegate{if(profileGateWatch!=null){profileGateWatch.Stop();profileGateWatch.Dispose();profileGateWatch=null;}};
    }
    void PollProfileAccess(){
        if(modeHost!=null||profileChecking||profilePromptOpen||IsDisposed||Disposing)return;
        try{
            var stamp=File.Exists(ProfileGatePath)?File.GetLastWriteTimeUtc(ProfileGatePath):DateTime.MinValue;
            if(stamp==profileGateWriteTime)return;
            var state=ReadProfileGate();profileGateWriteTime=stamp;
            if(state==null){profileApprovedGeneration="";ReportProfileLock();return;}
            if(state.Generation!=profileApprovedGeneration)BlockProfileAndPrompt();
        }catch(Exception){profileBlocked=true;surface.Hide();if(alternate!=null)alternate.Hide();Close();}
    }
    void BlockProfileAndPrompt(){
        if(modeHost!=null){Frame.BlockProfileAndPrompt();return;}
        if(profileChecking||profilePromptOpen||IsDisposed||Disposing)return;
        profileChecking=true;profileBlocked=true;bool oldAlternate=alternateOn;
        try{
            ClearSiteNotices();if(alternate!=null)alternate.ClearSiteNotices();HidePeek();CancelExternalApp(false);CancelGoogleIdentity();CancelPasskey();CancelAccountRequest();CancelSyncWatch();if(alternate!=null){alternate.CancelAccountRequest();alternate.CancelSyncWatch();}CancelCardDialogs();
            StopBumperSpeech(false);StopVideoAll();if(bumperGatewayPending!=null)bumperGatewayPending.Cancel();if(arcCancel!=null)arcCancel.Cancel();if(bumperCancel!=null)bumperCancel.Cancel();GeminiClearSession();
            surface.Hide();if(alternate!=null)alternate.Hide();
            var reply=AskProfilePin("GLASS — интерфейс заблокирован",false);
            if(!reply.Success){Close();return;}
            profileApprovedGeneration=reply.Generation;profileGateWriteTime=File.GetLastWriteTimeUtc(ProfileGatePath);profileBlocked=false;
            if(ready)ShowMode(oldAlternate);else surface.Visible=!oldAlternate;
            ReportProfileLock();
        }catch(Exception){Close();}
        finally{profileChecking=false;}
    }
    bool ProfileSecurityAvailable(){return !incognito&&ModeActive&&!Frame.profileBlocked&&!Frame.profilePromptOpen&&!IsDisposed&&!Disposing;}
    void ReportProfileLock(){if(!incognito&&ready)Send("profileLockState",new{configured=File.Exists(ProfileGatePath)});}
    bool ReauthenticateProfile(string title){
        if(!ProfileSecurityAvailable())return false;
        if(!File.Exists(ProfileGatePath)){Note("Сначала настройте блокировку интерфейса PIN в настройках Glass.");return false;}
        var answer=AskProfilePin(title,false);
        if(!answer.Success)return false;
        try{var current=ReadProfileGate();return current!=null&&current.Generation==answer.Generation&&current.Generation==Frame.profileApprovedGeneration&&!Frame.profileBlocked;}catch(Exception){return false;}
    }
    void AuthorizeVaultEdit(System.Collections.Generic.Dictionary<string,object> a){
        int ticket=Number(a,"ticket");if(ticket<=0)return;
        bool ok=ProfileSecurityAvailable()&&(!File.Exists(ProfileGatePath)||ReauthenticateProfile("GLASS — подтвердить изменение пароля"));
        Send("vaultEditAuthorized",new{ticket,ok});
    }
    void ProfileLockCommand(string command){
        if(command=="profileLockStatus"){ReportProfileLock();return;}
        if(!ProfileSecurityAvailable())return;
        if(command=="profileLockEnable"){
            if(File.Exists(ProfileGatePath)){ReportProfileLock();return;}
            var reply=AskProfilePin("GLASS — настроить код доступа",true);
            if(reply.Success){Frame.profileApprovedGeneration=reply.Generation;Frame.profileGateWriteTime=File.GetLastWriteTimeUtc(ProfileGatePath);Note("Блокировка интерфейса включена.");ReportProfileLock();}
        }else if(command=="profileLockDisable"){
            if(!File.Exists(ProfileGatePath)||!ReauthenticateProfile("GLASS — отключить блокировку"))return;
            try{if(WithLocalSecurity("gate",()=>{var current=ReadProfileGate();if(current==null||current.Generation!=Frame.profileApprovedGeneration)return false;File.Delete(ProfileGatePath);return true;})){
                Frame.profileApprovedGeneration="";Frame.profileGateWriteTime=DateTime.MinValue;Note("Блокировка интерфейса отключена.");ReportProfileLock();}}
            catch(Exception){Note("Не удалось отключить блокировку.");}
        }else if(command=="profileLockNow"){
            if(!File.Exists(ProfileGatePath)){Note("Сначала настройте PIN.");return;}
            try{if(WithLocalSecurity("gate",()=>{var state=ReadProfileGate();if(state==null||state.Generation!=Frame.profileApprovedGeneration)return false;state.Generation=Guid.NewGuid().ToString("N");WriteProfileGate(state);return true;}))Frame.BlockProfileAndPrompt();}
            catch(Exception){Note("Не удалось заблокировать интерфейс.");}
        }
    }
#if TEST
    string profileFixturePin;
    bool profileFixtureBlockedObserved;
#endif
}
