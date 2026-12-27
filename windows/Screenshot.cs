using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Args=System.Collections.Generic.Dictionary<string,object>;

sealed partial class Glass {
    sealed class Shot {
        public int Request; public ulong Navigation;
        public Page Page;
        public string Uri;
        public Bitmap Image;
    }
    Shot quickShot;
    int shotRequest;
    bool shotBusy,shotExport;
    Timer shotExpiry;

    void ClearQuickShot(){
        if(shotExpiry!=null){shotExpiry.Dispose();shotExpiry=null;}
        if(quickShot!=null){quickShot.Image.Dispose();quickShot=null;}
    }
    bool ShotCurrent(Page p,ulong navigation,string uri){
        Page live;
        return ready&&!resetting&&ModeActive&&!IsDisposed&&p!=null&&p.id>0&&p.loaded&&!p.loading&&
            pages.TryGetValue(p.id,out live)&&ReferenceEquals(p,live)&&!p.view.IsDisposed&&p.navigation==navigation&&
            IsWeb(uri)&&p.view.CoreWebView2!=null&&String.Equals(p.view.CoreWebView2.Source,uri,StringComparison.Ordinal);
    }
    async void CaptureQuickShot(Page p,int request){
        if(request<=0)return;
        if(shotBusy||shotExport){Send("screenshotResult",new{request,error="Дождитесь окончания предыдущего действия."});return;}
        shotRequest=request;
        ClearQuickShot();
        if(p==null||p.id<=0||!p.loaded||p.loading||p.view.IsDisposed||!p.view.Visible||!layout.ContainsKey(p.id)||
            !foreground.Contains(p.id)||Frame.WindowState==FormWindowState.Minimized||p.view.Width<2||p.view.Height<2||
            (long)p.view.Width*p.view.Height>22000000){
            Send("screenshotResult",new{request,error="Откройте страницу и дождитесь её загрузки. Снимок делается только с видимой области вкладки."});
            return;
        }
        var c=p.view.CoreWebView2;
        if(c==null)return;
        ulong navigation=p.navigation;
        string uri=c.Source;
        if(!ShotCurrent(p,navigation,uri)){
            Send("screenshotResult",new{request,error="Из этой вкладки нельзя сделать снимок."});return;
        }
        shotBusy=true;
        try{
            using(var data=new MemoryStream()){
                await c.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,data);
                if(shotRequest!=request)return;
                if(!ShotCurrent(p,navigation,uri))throw new InvalidOperationException();
                if(data.Length==0||data.Length>96L*1024*1024)throw new InvalidOperationException();
                data.Position=0;
                using(var bitmap=Image.FromStream(data,false,true)){
                    if(bitmap.Width<2||bitmap.Height<2||(long)bitmap.Width*bitmap.Height>22000000)throw new InvalidOperationException();
                    var preview=ScreenshotPreview(bitmap);
                    quickShot=new Shot{Request=request,Navigation=navigation,Page=p,Uri=uri,Image=new Bitmap(bitmap)};
                    shotExpiry=new Timer{Interval=120000};
                    shotExpiry.Tick+=delegate{
                        ClearQuickShot();shotRequest=0;
                        if(ready)Send("screenshotResult",new{request,error="Предпросмотр истёк. Сделайте новый снимок."});
                    };
                    shotExpiry.Start();
                    Send("screenshotResult",new{request,preview,width=bitmap.Width,height=bitmap.Height});
                }
            }
        }catch(Exception){
            if(shotRequest==request){ClearQuickShot();Send("screenshotResult",new{request,error="Не удалось сделать снимок. Возможно, вкладка успела измениться."});}
        }finally{shotBusy=false;}
    }
    static string ScreenshotPreview(Image source){
        double scale=Math.Min(1,Math.Min(1200.0/source.Width,900.0/source.Height));
        int w=Math.Max(1,(int)Math.Round(source.Width*scale)),h=Math.Max(1,(int)Math.Round(source.Height*scale));
        using(var image=new Bitmap(w,h,PixelFormat.Format24bppRgb))
        using(var g=Graphics.FromImage(image))
        using(var stream=new MemoryStream()){
            g.Clear(Color.White);
            g.InterpolationMode=InterpolationMode.HighQualityBicubic;
            g.DrawImage(source,0,0,w,h);
            image.Save(stream,ImageFormat.Jpeg);
            return "data:image/jpeg;base64,"+Convert.ToBase64String(stream.ToArray());
        }
    }
    static Rectangle ScreenshotCrop(int width,int height,int l,int t,int r,int b){
        if(l<0||t<0||r>10000||b>10000||r<=l||b<=t)throw new ArgumentOutOfRangeException();
        int x=(int)((long)l*width/10000),y=(int)((long)t*height/10000);
        int right=(int)Math.Min(width,((long)r*width+9999)/10000);
        int bottom=(int)Math.Min(height,((long)b*height+9999)/10000);
        return new Rectangle(x,y,right-x,bottom-y);
    }
    bool ShotUsable(Shot s,int request){
        return s!=null&&ReferenceEquals(s,quickShot)&&s.Request==request&&
            ShotCurrent(s.Page,s.Navigation,s.Uri)&&foreground.Contains(s.Page.id);
    }
    void ExportQuickShot(bool save,int request,Args args){
        var s=quickShot;
        if(shotExport||!ShotUsable(s,request)){
            Send("screenshotExported",new{request,error="Снимок недоступен. Закройте окно и сделайте новый."});return;
        }
        shotExport=true;
        try{
            var crop=ScreenshotCrop(s.Image.Width,s.Image.Height,Number(args,"left"),Number(args,"top"),Number(args,"right"),Number(args,"bottom"));
            using(var cropped=s.Image.Clone(crop,PixelFormat.Format32bppArgb)){
                if(save){
                    using(var picker=new SaveFileDialog {FileName="Glass-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".png",Filter="Изображение PNG|*.png",DefaultExt="png",AddExtension=true,OverwritePrompt=true,CheckPathExists=true,RestoreDirectory=true}){
                        if(picker.ShowDialog(Frame)!=DialogResult.OK){Send("screenshotExported",new{request,cancelled=true});return;}
                        if(!ShotUsable(s,request)){Send("screenshotExported",new{request,error="Вкладка изменилась. Сделайте новый снимок."});return;}
                        // The only write destination is the path explicitly picked in Windows.
                        using(var png=new MemoryStream()){
                            cropped.Save(png,ImageFormat.Png);
                            File.WriteAllBytes(picker.FileName,png.ToArray());
                        }
                    }
                }else{
                    using(var png=new MemoryStream()){
                        cropped.Save(png,ImageFormat.Png);png.Position=0;
                        var clip=new DataObject();
                        clip.SetData("PNG",false,png);
                        clip.SetImage(cropped);
                        Clipboard.SetDataObject(clip,true,3,100);
                    }
                }
            }
            Send("screenshotExported",new{request,text=save?"PNG сохранён.":"PNG скопирован."});
        }catch(Exception){
            Send("screenshotExported",new{request,error=save?"Не удалось сохранить PNG.":"Не удалось записать PNG в буфер обмена."});
        }finally{shotExport=false;}
    }
}
