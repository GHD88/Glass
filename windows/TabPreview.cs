using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using Args = System.Collections.Generic.Dictionary<string,object>;
sealed partial class Glass{
    PictureBox peek;
    Timer peekMotion;
    int peekTabId=-1;
    Glass peekFrame;
    EventHandler peekFrameLost;
    sealed class PassivePeek:PictureBox{
        protected override CreateParams CreateParams{
            get{var p=base.CreateParams;p.ExStyle|=0x20;return p;}
        }
        protected override void WndProc(ref Message m){
            if(m.Msg==0x0084){m.Result=new IntPtr(-1);return;} // HTTRANSPARENT
            base.WndProc(ref m);
        }
    }
    void HidePeek(){
        if(peekMotion!=null){peekMotion.Stop();peekMotion.Dispose();peekMotion=null;}
        if(peekFrame!=null&&peekFrameLost!=null){peekFrame.Deactivate-=peekFrameLost;peekFrame.Resize-=peekFrameLost;}
        peekFrame=null;peekFrameLost=null;peekTabId=-1;
        if(peek==null)return;
        var old=peek.Image;peek.Image=null;peek.Dispose();
        if(old!=null)old.Dispose();
        peek=null;
    }
    static string PeekText(Args a,string key,int max){
        object raw;if(!a.TryGetValue(key,out raw)||raw==null)return "";
        var text=Convert.ToString(raw).Replace('\r',' ').Replace('\n',' ').Trim();
        return text.Length>max?text.Substring(0,max):text;
    }
    static int PeekNumber(Args a,string field,int fallback){
        object raw;int result;return a.TryGetValue(field,out raw)&&Int32.TryParse(Convert.ToString(raw),out result)?result:fallback;
    }
    static Color PeekAccent(Args a){
        var hex=PeekText(a,"accent",12);
        if(System.Text.RegularExpressions.Regex.IsMatch(hex,@"^#[0-9a-fA-F]{6}$"))
            try{return ColorTranslator.FromHtml(hex);}catch{}
        return Color.FromArgb(164,88,255);
    }
    static Color BlendPeek(Color a,Color b,int amount){
        return Color.FromArgb((a.R*(100-amount)+b.R*amount)/100,(a.G*(100-amount)+b.G*amount)/100,(a.B*(100-amount)+b.B*amount)/100);
    }
    static GraphicsPath PeekRound(RectangleF r,float d){
        var path=new GraphicsPath();
        d=Math.Min(d,Math.Min(r.Width,r.Height));if(d<1){path.AddRectangle(r);return path;}
        path.AddArc(r.X,r.Y,d,d,180,90);path.AddArc(r.Right-d,r.Y,d,d,270,90);
        path.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);path.AddArc(r.X,r.Bottom-d,d,d,90,90);path.CloseFigure();
        return path;
    }
    static Bitmap DecodePeek(string value,string prefix,int limit){
        if(!value.StartsWith(prefix,StringComparison.Ordinal)||value.Length>limit)return null;
        try{
            using(var data=new MemoryStream(Convert.FromBase64String(value.Substring(prefix.Length))))
            using(var shot=Image.FromStream(data,false,true)){
                if(shot.Width<1||shot.Height<1||shot.Width>4096||shot.Height>4096)return null;
                return new Bitmap(shot);
            }
        }catch(ArgumentException){return null;}catch(FormatException){return null;}catch(OutOfMemoryException){return null;}catch(System.Runtime.InteropServices.ExternalException){return null;}
    }
    static void DrawPeekImage(Graphics g,Image image,Rectangle rect){
        float factor=Math.Min(rect.Width/(float)image.Width,rect.Height/(float)image.Height);
        int w=Math.Max(1,(int)Math.Round(image.Width*factor)),h=Math.Max(1,(int)Math.Round(image.Height*factor));
        g.DrawImage(image,new Rectangle(rect.X+(rect.Width-w)/2,rect.Y+(rect.Height-h)/2,w,h));
    }
    void ShowPeek(Args a){
        if(IsDisposed||Disposing||FrameIconic()||!ModeActive||!surface.Visible){HidePeek();return;}
        int id=PeekNumber(a,"tabId",-1);
        bool same=peek!=null&&!peek.IsDisposed&&peekTabId==id;
        bool compact=incognito||PeekText(a,"compact",8).Equals("true",StringComparison.OrdinalIgnoreCase);
        bool home=PeekText(a,"home",8).Equals("true",StringComparison.OrdinalIgnoreCase);
        bool vertical=PeekText(a,"vertical",8).Equals("true",StringComparison.OrdinalIgnoreCase);
        bool animate=!PeekText(a,"still",8).Equals("true",StringComparison.OrdinalIgnoreCase)&&StartupCover.MotionAllowed();
        var accent=PeekAccent(a);
        bool clay=!incognito&&PeekText(a,"theme",16)=="Clay";
        bool light=!incognito&&PeekText(a,"light",8).Equals("true",StringComparison.OrdinalIgnoreCase);
        Color baseColor=light?(clay?Color.FromArgb(251,246,238):Color.FromArgb(248,246,251)):(clay?Color.FromArgb(42,33,28):Color.FromArgb(20,15,37));
        Color ink=light?(clay?Color.FromArgb(48,37,31):Color.FromArgb(34,30,50)):Color.FromArgb(245,244,251);
        Color muted=light?(clay?Color.FromArgb(101,80,68):Color.FromArgb(82,79,102)):Color.FromArgb(191,185,211);
        string font;
        switch(PeekText(a,"font",20)){
            case "clean":font="Arial";break;case "humanist":font="Calibri";break;
            case "wide":font="Verdana";break;case "book":font="Georgia";break;
            case "literary":font="Cambria";break;case "mono":font="Consolas";break;
            default:font="Segoe UI";break;
        }
        float scale=Math.Max(.75f,DeviceDpi/96f);
        int width=Math.Max(150,Math.Min(surface.ClientSize.Width-10,PeekNumber(a,"w",(int)(280*scale))));
        int pad=Math.Max(8,(int)(11*scale)), iconSize=(int)(25*scale);
        int imageHeight=compact?0:Math.Min((width-2*pad)*9/16,Math.Max(48,surface.ClientSize.Height-(int)(130*scale)));
        int metaHeight=(int)(77*scale);
        int height=imageHeight+2*pad+metaHeight;
        if(height>surface.ClientSize.Height-8){imageHeight=0;height=Math.Min(surface.ClientSize.Height-8,2*pad+metaHeight);}
        if(height<=0||width>surface.ClientSize.Width){HidePeek();return;}
        var title=PeekText(a,"title",180);var domain=PeekText(a,"url",160);var status=PeekText(a,"status",100);
        if(title=="")title="Вкладка";if(domain=="")domain="GLASS";
        if(status=="")status=home?"Стартовая страница":"Предпросмотр вкладки";
        using(var screenshot=incognito?null:DecodePeek(PeekText(a,"image",200001),"data:image/jpeg;base64,",200000))
        using(var favicon=DecodePeek(PeekText(a,"favicon",16385),"data:image/png;base64,",16384)){
            var bitmap=new Bitmap(width,height);
            using(var g=Graphics.FromImage(bitmap))
            using(var bg=new LinearGradientBrush(new Rectangle(0,0,width,height),BlendPeek(baseColor,accent,light?8:17),BlendPeek(baseColor,accent,5),LinearGradientMode.ForwardDiagonal))
            using(var line=new Pen(Color.FromArgb(175,BlendPeek(Color.White,accent,48)),Math.Max(1,scale)))
            using(var titleFont=new Font(font,13f*scale,FontStyle.Bold,GraphicsUnit.Pixel))
            using(var hostFont=new Font(font,11f*scale,FontStyle.Regular,GraphicsUnit.Pixel))
            using(var statusFont=new Font(font,10.5f*scale,FontStyle.Regular,GraphicsUnit.Pixel))
            using(var oneLine=new StringFormat(StringFormatFlags.NoWrap){Trimming=StringTrimming.EllipsisCharacter})
            using(var twoLines=new StringFormat{Trimming=StringTrimming.EllipsisCharacter,FormatFlags=StringFormatFlags.LineLimit}){
                g.SmoothingMode=SmoothingMode.AntiAlias;g.InterpolationMode=InterpolationMode.HighQualityBicubic;g.PixelOffsetMode=PixelOffsetMode.HighQuality;
                g.FillRectangle(bg,0,0,width,height);
                using(var outline=PeekRound(new RectangleF(1,1,width-2,height-2),19*scale))g.DrawPath(line,outline);
                var shotRect=new Rectangle(pad,pad,width-2*pad,imageHeight);
                if(imageHeight>0){
                    var restore=g.Save();
                    using(var clip=PeekRound(shotRect,13*scale)){
                        g.SetClip(clip);
                        using(var imageBg=new LinearGradientBrush(shotRect,BlendPeek(baseColor,accent,27),baseColor,LinearGradientMode.ForwardDiagonal))g.FillRectangle(imageBg,shotRect);
                        if(screenshot!=null)DrawPeekImage(g,screenshot,shotRect);
                        else{
                            using(var glow=new SolidBrush(Color.FromArgb(38,accent)))g.FillEllipse(glow,shotRect.X+shotRect.Width/4,shotRect.Y-imageHeight/4,shotRect.Width,imageHeight*2);
                            using(var textFont=new Font("Segoe UI Light",home?24*scale:20*scale,FontStyle.Regular,GraphicsUnit.Pixel))
                            using(var fg=new SolidBrush(ink))
                            using(var center=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center}){
                                if(home)g.DrawString("G L A S S",textFont,fg,shotRect,center);
                                else if(favicon!=null){
                                    int s=Math.Max(20,(int)(39*scale));DrawPeekImage(g,favicon,new Rectangle(shotRect.X+(shotRect.Width-s)/2,shotRect.Y+(shotRect.Height-s)/2,s,s));
                                }else g.DrawString("◇",textFont,fg,shotRect,center);
                            }
                        }
                    }
                    g.Restore(restore);
                    using(var outline=PeekRound(shotRect,13*scale))g.DrawPath(Pens.DimGray,outline);
                }
                int top=pad+imageHeight+(imageHeight>0?(int)(9*scale):0);
                var iconRect=new Rectangle(pad,top+(int)(3*scale),iconSize,iconSize);
                using(var soft=new SolidBrush(Color.FromArgb(65,accent)))
                using(var clip=PeekRound(iconRect,10*scale))g.FillPath(soft,clip);
                if(favicon!=null)DrawPeekImage(g,favicon,new Rectangle(iconRect.X+3,iconRect.Y+3,Math.Max(1,iconSize-6),Math.Max(1,iconSize-6)));
                else using(var center=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center})
                    g.DrawString(home?"G":incognito?"◈":"◇",titleFont,Brushes.White,iconRect,center);
                int textX=pad+iconSize+(int)(8*scale), textW=width-pad-textX;
                using(var titleBrush=new SolidBrush(ink))g.DrawString(title,titleFont,titleBrush,new RectangleF(textX,top,textW,30*scale),twoLines);
                using(var hostBrush=new SolidBrush(muted))g.DrawString(domain,hostFont,hostBrush,new RectangleF(textX,top+32*scale,textW,15*scale),oneLine);
                using(var statusBrush=new SolidBrush(light?muted:BlendPeek(Color.White,accent,38)))g.DrawString(status,statusFont,statusBrush,new RectangleF(pad,top+49*scale,width-2*pad,15*scale),oneLine);
            }
            int gap=Math.Max(4,(int)(7*scale));
            int ax=PeekNumber(a,"ax",PeekNumber(a,"x",0)),ay=PeekNumber(a,"ay",PeekNumber(a,"y",0));
            int aw=PeekNumber(a,"aw",0),ah=PeekNumber(a,"ah",0);
            int x=vertical?ax+aw+gap:ax;
            if(vertical&&x+width>surface.ClientSize.Width-gap)x=ax-width-gap;
            int y=vertical?ay:ay+ah+gap;
            if(!vertical&&y+height>surface.ClientSize.Height-gap&&ay-height-gap>=gap)y=ay-height-gap;
            x=Math.Max(4,Math.Min(surface.ClientSize.Width-width-4,x));
            y=Math.Max(4,Math.Min(surface.ClientSize.Height-height-4,y));
            if(!same){
                HidePeek();
                peek=new PassivePeek{Image=bitmap,TabStop=false,Size=new Size(width,height)};
                peekTabId=id;surface.Controls.Add(peek);peek.BringToFront();
                peekFrame=Frame;peekFrameLost=delegate{HidePeek();};
                peekFrame.Deactivate+=peekFrameLost;peekFrame.Resize+=peekFrameLost;
            }else{
                var old=peek.Image;peek.Image=bitmap;if(old!=null)old.Dispose();
            }
            peek.Size=new Size(width,height);
            var prior=peek.Region;using(var shape=PeekRound(new Rectangle(0,0,width,height),20*scale))peek.Region=new Region(shape);
            if(prior!=null)prior.Dispose();
            var target=new Point(x,y);peek.Location=target;peek.BringToFront();
            if(!same&&animate){
                int distance=Math.Max(2,(int)(5*scale)),step=0;
                var start=new Point(x,y-distance);peek.Location=start;
                peekMotion=new Timer{Interval=16};
                peekMotion.Tick+=delegate{
                    if(peek==null||peek.IsDisposed||FrameIconic()){HidePeek();return;}
                    step++;float t=Math.Min(1,step/7f);float e=1-(1-t)*(1-t)*(1-t);
                    peek.Location=new Point(x,start.Y+(int)Math.Round(distance*e));
                    if(t>=1){peekMotion.Stop();peekMotion.Dispose();peekMotion=null;}
                };
                peekMotion.Start();
            }
        }
        // Capture only an already-visible, healthy regular page. The preview
        // never opens a tab, resumes a sleeping renderer, or makes a network request.
        Page p;
        if(!same&&!incognito&&!compact&&!home&&pages.TryGetValue(id,out p)&&p.loaded&&!p.view.IsDisposed&&p.view.Visible&&!p.suspending&&!p.capturing)
            ScheduleImage(p);
    }
}
