using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Diagnostics;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Collections.Generic;

sealed partial class Setup {
    [StructLayout(LayoutKind.Sequential)] struct MonitorPoint {
        public int X,Y;
        public MonitorPoint(Point p){ X=p.X;Y=p.Y; }
    }
    [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(MonitorPoint p,uint flags);
    [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr monitor,int type,out uint x,out uint y);
    static float MonitorScale(Point p){
        try {
            uint x,y;
            if(GetDpiForMonitor(MonitorFromPoint(new MonitorPoint(p),2),0,out x,out y)==0 && x>=72 && x<=768)
                return x/96f;
        }catch(DllNotFoundException){}catch(EntryPointNotFoundException){}
        return 1f;
    }
    static Point CenterIn(Rectangle area,Size window){
        return new Point(area.Left+Math.Max(0,(area.Width-window.Width)/2),
                         area.Top+Math.Max(0,(area.Height-window.Height)/2));
    }
    static float FitTo(Rectangle area,float dpiScale,int w,int h){
        return Math.Min(dpiScale,Math.Min(Math.Max(1f,area.Width-16f)/w,Math.Max(1f,area.Height-18f)/h));
    }
    static void CheckProfilePath(string profile){
        string path=Path.GetFullPath(profile);
        for(var d=new DirectoryInfo(path);d!=null;d=d.Parent){
            FileAttributes attr;
            try{attr=File.GetAttributes(d.FullName);}
            catch(FileNotFoundException){continue;}
            catch(DirectoryNotFoundException){continue;}
            if((attr&FileAttributes.ReparsePoint)!=0 || (attr&FileAttributes.Directory)==0)
                throw new IOException("Путь к профилю содержит ссылку или не является папкой.");
        }
    }
    static void CheckOrdinaryFile(string path){
        if((File.GetAttributes(path)&(FileAttributes.ReparsePoint|FileAttributes.Directory))!=0)
            throw new IOException("В профиле обнаружена ссылка или изменился тип файла.");
    }
    // This routine has no installer argument or environment override. Its production caller passes
    // LocalApplicationData; Verify uses an independently created fake parent directory.
    static void DeleteGlassProfile(string localData){
        var parent=Path.GetFullPath(localData);
        var original=Path.Combine(parent,"GlassBrowser");
        CheckProfilePath(original);
        if(!Directory.Exists(original))return;
        var scan=new Stack<string>();
        var directories=new List<string>();
        var files=new List<string>();
        scan.Push(original);
        while(scan.Count>0){
            string dir=scan.Pop();
            CheckProfilePath(dir);
            directories.Add(dir.Substring(original.Length));
            foreach(string item in Directory.EnumerateFileSystemEntries(dir)){
                var attr=File.GetAttributes(item);
                if((attr&FileAttributes.ReparsePoint)!=0)
                    throw new IOException("В профиле обнаружена ссылка. Ни один файл не удалён.");
                if((attr&FileAttributes.Directory)!=0)scan.Push(item);
                else{
                    CheckOrdinaryFile(item);
                    using(var check=File.Open(item,FileMode.Open,FileAccess.Read,FileShare.None)){}
                    files.Add(item.Substring(original.Length));
                }
            }
        }
        // Detach the approved tree atomically. Never delete a replacement profile created at the old name.
        var quarantined=Path.Combine(parent,"GlassBrowser.remove-"+Guid.NewGuid().ToString("N"));
        CheckProfilePath(original);
        Directory.Move(original,quarantined);
        try{
            foreach(string relative in files){
                string item=quarantined+relative;
                CheckProfilePath(Path.GetDirectoryName(item));
                CheckOrdinaryFile(item);
                File.Delete(item);
            }
            foreach(string relative in directories.OrderByDescending(x=>x.Length)){
                string path=quarantined+relative;
                CheckProfilePath(path);
                Directory.Delete(path,false);
            }
        }catch(Exception e){
            throw new IOException("Не удалось удалить все файлы профиля. Оставшиеся файлы находятся здесь: "+quarantined,e);
        }
    }
    static bool OtherGlassRunning(){
        var procs=Process.GetProcessesByName("Glass");
        try{return procs.Length!=0;}finally{foreach(var p in procs)p.Dispose();}
    }

    sealed class RemovalDialog:Form {
        const int BaseWidth=610,BaseHeight=600;
        readonly CheckBox keep=new CheckBox();
        readonly ComboBox reason=new ComboBox();
        readonly TextBox note=new TextBox();
        readonly PictureBox preview=new PictureBox();
        readonly ActionButton savePhoto,removePhoto,sendReason,choosePhoto,pastePhoto;
        readonly Func<string,string,CancellationToken,Task<FeedbackResult>> pushFeedback;
        readonly Func<string,bool> askFeedback;
        readonly Func<string,DialogResult> askRemoveDraft;
        bool feedbackSending,allowPendingExit;
        int feedbackRevision,acceptedRevision=-1;
        bool FeedbackChanged { get{return feedbackRevision!=acceptedRevision;} }
        bool HasFeedbackDraft { get{return preview.Image!=null||reason.SelectedIndex>0||!String.IsNullOrWhiteSpace(note.Text);} }
        void UpdateSendButton(){
            sendReason.Enabled=!feedbackSending&&FeedbackChanged&&(preview.Image!=null||reason.SelectedIndex>0||!String.IsNullOrWhiteSpace(note.Text));
            choosePhoto.Enabled=pastePhoto.Enabled=reason.Enabled=note.Enabled=!feedbackSending;
            removePhoto.Enabled=!feedbackSending&&preview.Image!=null;
            savePhoto.Enabled=!feedbackSending&&preview.Image!=null;
        }
        void FeedbackEdited(){
            if(!FeedbackChanged)feedbackStatus.Text="Отзыв изменён. Отправьте ещё раз, если нужно.";
            feedbackRevision++;UpdateSendButton();
        }
        readonly Label feedbackStatus=new Label();
        readonly Image logo=Asset("ui/Glass.png");
        readonly Image wall=Asset("ui/wall/Violet.png");
        readonly float zoom;
        public bool KeepData {get{return keep.Checked;}}
        public RemovalDialog(Func<string,string,CancellationToken,Task<FeedbackResult>> push=null,Func<string,bool> ask=null,Func<string,DialogResult> removeDraft=null){
            pushFeedback=push??PushFeedback;
            askRemoveDraft=removeDraft??(message=>MessageBox.Show(this,message,"Отзыв о Glass",MessageBoxButtons.YesNoCancel,MessageBoxIcon.Question,MessageBoxDefaultButton.Button1));
            askFeedback=ask??(message=>MessageBox.Show(this,message,"Обратная связь Glass",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes);
            Text="Удаление Glass";
            var origin=Cursor.Position;
            var area=Screen.FromPoint(origin).WorkingArea;
            zoom=FitTo(area,MonitorScale(origin),BaseWidth,BaseHeight);
            Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            StartPosition=FormStartPosition.Manual;
            FormBorderStyle=FormBorderStyle.FixedDialog;
            MaximizeBox=false;MinimizeBox=false;
            AutoScaleMode=AutoScaleMode.None;
            ClientSize=new Size(Px(BaseWidth),Px(BaseHeight));
            Location=CenterIn(area,Size);
            BackColor=Paper;ForeColor=Ink;DoubleBuffered=true;
            Font=new Font("Segoe UI",Math.Max(8,Px(15)),GraphicsUnit.Pixel);
            Add(new Label{Text="Удалить Glass 1.0?",Font=new Font("Segoe UI",Math.Max(12,Px(29)),GraphicsUnit.Pixel)},24,111,562,45);
            Add(new Label{Text="Закройте браузер. Будут удалены приложение, его ярлыки и регистрации.",ForeColor=Muted},24,159,563,47);
            keep.Text="Сохранить профиль, закладки и настройки";keep.Checked=true;
            Add(keep,24,214,562,30);

            Add(new Label{Text="Причина (необязательно)",ForeColor=Muted},24,248,556,22);
            reason.DropDownStyle=ComboBoxStyle.DropDownList;reason.AccessibleName="Причина удаления";
            reason.Items.AddRange(new object[]{"Не указывать","Проблемы с производительностью","Не хватило функций","Другая причина"});reason.SelectedIndex=0;
            Add(reason,24,272,562,30);
            note.Multiline=true;note.ScrollBars=ScrollBars.Vertical;note.MaxLength=1600;
            note.AccessibleName="Комментарий к причине удаления";
            Add(note,24,310,562,64);
            Add(new Label{Text="Снимок экрана или фото (необязательно)",ForeColor=Muted},24,388,556,22);
            preview.BackColor=Color.FromArgb(234,225,249);preview.SizeMode=PictureBoxSizeMode.Zoom;
            preview.AccessibleName="Предпросмотр вложения";
            Add(preview,24,416,107,63);
            choosePhoto=BuildButton("Выбрать файл…",false,143,416,155,30,ChoosePhoto);
            pastePhoto=BuildButton("Вставить снимок",false,306,416,156,30,PastePhoto);
            removePhoto=BuildButton("Убрать",false,470,416,116,30,delegate{SetPhoto(null);});
            savePhoto=BuildButton("Сохранить PNG…",false,143,451,155,30,SavePhoto);
            savePhoto.Enabled=removePhoto.Enabled=false;
            Add(new Label{Text="PNG / JPEG, до 8 МБ. Проверьте личные данные.",ForeColor=Muted},306,453,280,31);
            feedbackStatus.Text="Отзыв и снимок отправляются только с вашего согласия.";
            feedbackStatus.ForeColor=Muted;
            Add(feedbackStatus,24,493,563,36);
            sendReason=BuildButton("Отправить отзыв…",false,24,543,258,38,SendReason);
            UpdateSendButton();
            reason.SelectedIndexChanged+=delegate{FeedbackEdited();};
            note.TextChanged+=delegate{FeedbackEdited();};
            var cancel=BuildButton("Отмена",false,297,543,130,38,delegate{DialogResult=DialogResult.Cancel;Close();});
            BuildButton("Удалить Glass",true,437,543,149,38,ConfirmRemove);

            AcceptButton=cancel;CancelButton=cancel;
            Shown+=delegate{cancel.Focus();};
        }
        int Px(int units){return (int)Math.Round(units*zoom);}
        void Add(Control control,int x,int y,int w,int h){
            control.SetBounds(Px(x),Px(y),Px(w),Px(h));Controls.Add(control);
        }
        ActionButton BuildButton(string text,bool primary,int x,int y,int w,int h,EventHandler click){
            var b=new ActionButton{Text=text,primary=primary,unit=zoom,Cursor=Cursors.Hand,FlatStyle=FlatStyle.Flat};
            b.FlatAppearance.BorderSize=0;b.Click+=click;Add(b,x,y,w,h);return b;
        }

        const int MaxPhotoBytes=8*1024*1024;
        const int MaxPhotoEdge=4096, ExportEdge=1920;
        static Bitmap NormalizePhoto(Image source){
            int w=source.Width,h=source.Height;
            if(w<1||h<1||w>MaxPhotoEdge||h>MaxPhotoEdge)throw new InvalidDataException("Снимок превышает 4096 × 4096.");
            float scale=Math.Min(1f,(float)ExportEdge/Math.Max(w,h));
            var bitmap=new Bitmap(Math.Max(1,(int)Math.Round(w*scale)),Math.Max(1,(int)Math.Round(h*scale)),System.Drawing.Imaging.PixelFormat.Format24bppRgb);
            try{
                using(var draw=Graphics.FromImage(bitmap)){
                    draw.Clear(Color.White);
                    draw.InterpolationMode=InterpolationMode.HighQualityBicubic;
                    draw.DrawImage(source,new Rectangle(0,0,bitmap.Width,bitmap.Height),0,0,w,h,GraphicsUnit.Pixel);
                }
                return bitmap;
            }catch{bitmap.Dispose();throw;}
        }

        static int JpegByte(Stream stream){
            int value=stream.ReadByte();
            if(value<0)throw new InvalidDataException("Повреждённый JPEG.");
            return value;
        }
        static int JpegWord(Stream stream){return 256*JpegByte(stream)+JpegByte(stream);}
        static void ValidateJpegSize(Stream stream){
            stream.Position=2; // The SOI marker was checked by ReadPhoto.
            while(stream.Position<stream.Length){
                if(JpegByte(stream)!=255)break;
                int marker;do{marker=JpegByte(stream);}while(marker==255);
                if(marker==217||marker==218||marker==0)break;
                if(marker==1||(marker>=208&&marker<=215))continue;
                int length=JpegWord(stream);
                if(length<2||stream.Position+length-2>stream.Length)break;
                bool frame=marker>=192&&marker<=207&&marker!=196&&marker!=200&&marker!=204;
                if(frame&&length>=8){
                    JpegByte(stream);
                    int height=JpegWord(stream),width=JpegWord(stream);
                    if(width>0&&height>0&&width<=MaxPhotoEdge&&height<=MaxPhotoEdge)return;
                    throw new InvalidDataException("Снимок превышает 4096 × 4096.");
                }
                stream.Seek(length-2,SeekOrigin.Current);
            }
            throw new InvalidDataException("Не удалось прочитать размеры JPEG.");
        }

        static Bitmap ReadPhoto(string path){
            using(var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read)){
                if(f.Length<16||f.Length>MaxPhotoBytes)throw new InvalidDataException("Выберите PNG или JPEG размером до 8 МБ.");
                byte[] h=new byte[24];
                int n=f.Read(h,0,h.Length);f.Position=0;
                bool png=n==24&&h[0]==137&&h[1]==80&&h[2]==78&&h[3]==71&&h[4]==13&&h[5]==10&&h[6]==26&&h[7]==10&&h[12]==73&&h[13]==72&&h[14]==68&&h[15]==82;
                bool jpeg=h[0]==255&&h[1]==216&&h[2]==255;
                if(!png&&!jpeg)throw new InvalidDataException("Поддерживаются только файлы PNG и JPEG.");
                if(png&&((h[16]|h[17]|h[20]|h[21])!=0||256*h[18]+h[19]>MaxPhotoEdge||256*h[22]+h[23]>MaxPhotoEdge))
                    throw new InvalidDataException("Снимок превышает 4096 × 4096.");
                if(jpeg){ValidateJpegSize(f);f.Position=0;}
                using(var image=Image.FromStream(f,false,true)){
                    var format=png?System.Drawing.Imaging.ImageFormat.Png:System.Drawing.Imaging.ImageFormat.Jpeg;
                    if(image.RawFormat.Guid!=format.Guid)throw new InvalidDataException("Формат изображения не совпадает.");
                    return NormalizePhoto(image);
                }
            }
        }
        void SetPhoto(Bitmap bitmap){
            var old=preview.Image;
            preview.Image=bitmap;
            if(old!=null)old.Dispose();
            FeedbackEdited();
            feedbackStatus.Text=bitmap==null?"Снимок убран. Уже сохранённый PNG не удаляется.":"Снимок готов к отправке. Проверьте, нет ли на нём личных данных.";
        }
        void ChoosePhoto(object sender,EventArgs e){
            using(var dialog=new OpenFileDialog{Title="Выберите фото или снимок",Filter="Изображения PNG и JPEG|*.png;*.jpg;*.jpeg",CheckFileExists=true,RestoreDirectory=true}){
                if(dialog.ShowDialog(this)!=DialogResult.OK)return;
                try{SetPhoto(ReadPhoto(dialog.FileName));}
                catch(InvalidDataException ex){feedbackStatus.Text=ex.Message;}
                catch(IOException){feedbackStatus.Text="Не удалось прочитать файл. Удаление доступно без вложения.";}
                catch(UnauthorizedAccessException){feedbackStatus.Text="Нет доступа к файлу.";}
                catch(ArgumentException){feedbackStatus.Text="Не удалось открыть изображение.";}
                catch(OutOfMemoryException){feedbackStatus.Text="Не удалось открыть изображение.";}
            }
        }
        void PastePhoto(object sender,EventArgs e){
            try{
                using(var image=Clipboard.GetImage()){
                    if(image==null){feedbackStatus.Text="В буфере обмена нет снимка.";return;}
                    SetPhoto(NormalizePhoto(image));
                }
            }catch(ExternalException){feedbackStatus.Text="Буфер обмена недоступен.";}
            catch(InvalidDataException ex){feedbackStatus.Text=ex.Message;}
            catch(ArgumentException){feedbackStatus.Text="Не удалось открыть снимок из буфера.";}
            catch(OutOfMemoryException){feedbackStatus.Text="Не удалось открыть снимок из буфера.";}
        }
        protected override bool ProcessCmdKey(ref Message msg,Keys data){
            if(!feedbackSending&&data==(Keys.Control|Keys.V)){
                try{if(Clipboard.ContainsImage()){PastePhoto(null,EventArgs.Empty);return true;}}
                catch(ExternalException){}
            }
            return base.ProcessCmdKey(ref msg,data);
        }
        void SavePhoto(object sender,EventArgs e){
            if(preview.Image==null)return;
            using(var dialog=new SaveFileDialog{Title="Сохранить PNG для ручного вложения",Filter="Изображение PNG|*.png",FileName="Glass-feedback.png",DefaultExt="png",AddExtension=true,OverwritePrompt=true,RestoreDirectory=true}){
                if(dialog.ShowDialog(this)!=DialogResult.OK)return;
                if(!String.Equals(Path.GetExtension(dialog.FileName),".png",StringComparison.OrdinalIgnoreCase)){
                    feedbackStatus.Text="Выберите имя файла с расширением .png.";return;
                }
                try{
                    using(var buffer=new MemoryStream()){
                        preview.Image.Save(buffer,System.Drawing.Imaging.ImageFormat.Png);
                        if(buffer.Length>MaxPhotoBytes)throw new InvalidDataException();
                        File.WriteAllBytes(dialog.FileName,buffer.ToArray());
                    }
                    feedbackStatus.Text="PNG сохранён на диск. Ничего не отправлено.";
                }catch(IOException){feedbackStatus.Text="Не удалось сохранить PNG.";}
                catch(ExternalException){feedbackStatus.Text="Не удалось создать PNG.";}
                catch(UnauthorizedAccessException){feedbackStatus.Text="Нет доступа к папке сохранения.";}
            }
        }

        const int MaxFeedbackBytes=4*1024*1024;
        const string FeedbackEndpoint="https://glass-browser.host67.com/api/feedback";
        readonly CancellationTokenSource feedbackLifetime=new CancellationTokenSource();
        bool feedbackDisposed;
        static byte[] FeedbackPng(Image image){
            using(var buffer=new MemoryStream()){
                image.Save(buffer,System.Drawing.Imaging.ImageFormat.Png);
                if(buffer.Length>MaxFeedbackBytes)throw new InvalidDataException("Снимок слишком большой для отправки (максимум 4 МБ).");
                return buffer.ToArray();
            }
        }
        static string FeedbackAttachment(Image image){
            if(image==null)return "";
            try{return "data:image/png;base64,"+Convert.ToBase64String(FeedbackPng(image));}
            catch(InvalidDataException){
                using(var buffer=new MemoryStream()){
                    image.Save(buffer,System.Drawing.Imaging.ImageFormat.Jpeg);
                    if(buffer.Length>MaxFeedbackBytes)throw new InvalidDataException("Снимок слишком большой. Попробуйте сохранить меньший снимок.");
                    return "data:image/jpeg;base64,"+Convert.ToBase64String(buffer.ToArray());
                }
            }
        }
        internal enum FeedbackResult { Accepted, TooLarge, RateLimited, Rejected, Unconfirmed }
        internal static async Task<FeedbackResult> SendFeedback(HttpClient client,string endpoint,string text,string image,CancellationToken cancel){
            var json=new JavaScriptSerializer{MaxJsonLength=6000000};
            using(var body=new StringContent(json.Serialize(new{text,image}),Encoding.UTF8,"application/json"))
            using(var reply=await client.PostAsync(endpoint,body,cancel)){
                var status=(int)reply.StatusCode;
                if(status==413)return FeedbackResult.TooLarge;
                if(status==429)return FeedbackResult.RateLimited;
                if(status>=400&&status<500)return FeedbackResult.Rejected;
                if(!reply.IsSuccessStatusCode||reply.Content==null||reply.Content.Headers.ContentType==null||
                    !String.Equals(reply.Content.Headers.ContentType.MediaType,"application/json",StringComparison.OrdinalIgnoreCase))return FeedbackResult.Unconfirmed;
                Dictionary<string,object> result;
                try{result=json.Deserialize<Dictionary<string,object>>(await reply.Content.ReadAsStringAsync());}
                catch(ArgumentException){return FeedbackResult.Unconfirmed;}
                catch(InvalidOperationException){return FeedbackResult.Unconfirmed;}
                object ok;
                return result!=null&&result.TryGetValue("ok",out ok)&&ok is bool&&(bool)ok?FeedbackResult.Accepted:FeedbackResult.Unconfirmed;
            }
        }
        static async Task<FeedbackResult> PushFeedback(string text,string image,CancellationToken cancel){
            using(var client=new HttpClient(new HttpClientHandler{UseCookies=false,AllowAutoRedirect=false})){
                client.Timeout=TimeSpan.FromSeconds(75);
                client.MaxResponseContentBufferSize=65536;
                return await SendFeedback(client,FeedbackEndpoint,text,image,cancel);
            }
        }
        static string FeedbackMessage(FeedbackResult result){
            switch(result){
                case FeedbackResult.Accepted:return "Сервер принял отзыв. Спасибо!";
                case FeedbackResult.TooLarge:return "Снимок слишком большой. Уменьшите его или отправьте только текст.";
                case FeedbackResult.RateLimited:return "Слишком много попыток. Подождите немного или продолжите удаление.";
                case FeedbackResult.Rejected:return "Сервер не принял отзыв. Измените текст или уберите снимок и повторите.";
                default:return "Нет подтверждения от сервера. Можно повторить отправку или продолжить удаление.";
            }
        }
        async void SendReason(object sender,EventArgs e){await SendReasonCore(true);}
        async Task<bool> SendReasonCore(bool confirm){
            if(feedbackSending||!FeedbackChanged||!HasFeedbackDraft)return false;
            string prompt=preview.Image==null?"Отправить отзыв в Glass?":"Отправить отзыв и этот снимок в Glass? Проверьте, что на снимке нет личных данных.";
            if(confirm&&!askFeedback(prompt))return false;
            string attachment;
            try{attachment=FeedbackAttachment(preview.Image);}
            catch(InvalidDataException ex){feedbackStatus.Text=ex.Message;return false;}
            catch(ExternalException){feedbackStatus.Text="Не удалось подготовить снимок; отзыв не отправлен.";return false;}
            var text="Glass "+typeof(Setup).Assembly.GetName().Version+": отзыв об удалении.";
            if(reason.SelectedIndex>0)text+="\r\nПричина: "+reason.SelectedItem+".";
            if(!String.IsNullOrWhiteSpace(note.Text))text+="\r\n"+note.Text.Trim();
            feedbackSending=true;UpdateSendButton();
            feedbackStatus.Text="Отправляем отзыв. Ожидаем подтверждение сервера.";
            var result=FeedbackResult.Unconfirmed;
            try{
                result=await pushFeedback(text,attachment,feedbackLifetime.Token);
            }catch(HttpRequestException){}
            catch(OperationCanceledException){}
            catch(InvalidOperationException){}
            catch(ArgumentException){}
            catch(IOException){}
            finally{
                feedbackSending=false;
                if(!IsDisposed&&!Disposing){
                    if(result==FeedbackResult.Accepted)acceptedRevision=feedbackRevision;
                    feedbackStatus.Text=FeedbackMessage(result);UpdateSendButton();
                }
            }
            return result==FeedbackResult.Accepted;
        }
        bool CanLeaveDuringFeedback(){
            return !feedbackSending||allowPendingExit||askFeedback(
                "Сервер пока не подтвердил получение отзыва. Закрыть окно сейчас, не дожидаясь подтверждения?");
        }
        protected override void OnFormClosing(FormClosingEventArgs e){
            if(e.CloseReason==CloseReason.UserClosing&&!CanLeaveDuringFeedback()){
                e.Cancel=true;DialogResult=DialogResult.None;
            }
            base.OnFormClosing(e);
        }


        async void ConfirmRemove(object sender,EventArgs e){
            if(!KeepData&&MessageBox.Show(this,
                "Удалить профиль Glass с этого компьютера? Будут потеряны локальные закладки, история, файлы профиля и настройки. Это действие нельзя отменить.",
                "Подтвердите удаление данных Glass",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
            if(!feedbackSending&&FeedbackChanged&&HasFeedbackDraft){
                var decision=askRemoveDraft("Отзыв ещё не отправлен. Отправить его перед удалением? «Нет» — удалить без отправки, «Отмена» — вернуться к отзыву.");
                if(decision==DialogResult.Cancel)return;
                if(decision==DialogResult.Yes){
                    if(!await SendReasonCore(false)||IsDisposed||Disposing)return;
                }
            }
            if(!CanLeaveDuringFeedback())return;
            allowPendingExit=true;DialogResult=DialogResult.OK;Close();
        }
        protected override void OnPaint(PaintEventArgs e){
            base.OnPaint(e);
            var g=e.Graphics;g.ScaleTransform(zoom,zoom);g.SmoothingMode=SmoothingMode.AntiAlias;
            g.DrawImage(wall,new Rectangle(0,0,BaseWidth,98),new RectangleF(.025f*wall.Width,.16f*wall.Height,.65f*wall.Width,.25f*wall.Height),GraphicsUnit.Pixel);
            g.DrawImage(logo,24,22,48,48);
            LabelAt(g,"G  L  A  S  S",25,Color.White,84,21,304,33);
            LabelAt(g,"VIOLET EDITION  /  УДАЛЕНИЕ",13,Color.White,86,54,360,26,true);
        }
        public void RenderForVerify(string path){
            Location=new Point(-30000,-30000);ShowInTaskbar=false;
            Show();Application.DoEvents();
            using(var bitmap=new Bitmap(Width,Height)){DrawToBitmap(bitmap,ClientRectangle);bitmap.Save(path,System.Drawing.Imaging.ImageFormat.Png);}
            Hide();
        }
        protected override void Dispose(bool disposing){
            if(disposing&&!feedbackDisposed){feedbackDisposed=true;feedbackLifetime.Cancel();feedbackLifetime.Dispose();if(preview.Image!=null){preview.Image.Dispose();preview.Image=null;}logo.Dispose();wall.Dispose();}
            base.Dispose(disposing);
        }
    }
}
