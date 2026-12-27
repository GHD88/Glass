using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

sealed partial class Glass {
    StartupCover startupCover;

    void ShowStartupCover(){
        if(startupCover!=null||incognito||modeHost!=null||Shell.Contains("?")||SystemInformation.HighContrast||IsDisposed)return;
        try{
            startupCover=new StartupCover(Path.Combine(Root,"ui","Glass.png"),Icon);
            startupCover.Dock=DockStyle.Fill;
            Controls.Add(startupCover);
            startupCover.BringToFront();
        }catch(Exception e){Debug.WriteLine(e);HideStartupCover();}
    }

    StartupHandoff startupHandoff;
    void RemoveStartupCover(){
        var cover=startupCover;
        startupCover=null;
        if(cover!=null){Controls.Remove(cover);cover.Dispose();}
    }
    void HideStartupCover(){
        CloseStartupHandoff();
        RemoveStartupCover();
    }
    void CloseStartupHandoff(){
        var veil=startupHandoff;
        startupHandoff=null;
        if(veil!=null)veil.Dispose();
    }
    void RevealStartupShell(){
        var source=startupCover;
        try{
            if(source==null||!Visible||FrameIconic()||IsDisposed||Disposing||SystemInformation.HighContrast)return;
            var bounds=source.RectangleToScreen(source.ClientRectangle);
            Bitmap image=source.MakeHandoffFrame();
            if(image==null)return;
            try{
                var veil=new StartupHandoff(this,image,bounds);
                image=null; // StartupHandoff owns it once construction succeeds.
                startupHandoff=veil;
                veil.FormClosed+=delegate{if(startupHandoff==veil)startupHandoff=null;veil.Dispose();};
                veil.Show(this);
            }finally{if(image!=null)image.Dispose();}
        }catch(Exception e){Debug.WriteLine(e);CloseStartupHandoff();}
        finally{RemoveStartupCover();}
    }

    // Only the last painted startup illustration is on this click-through window. The
    // real shell is already live underneath; this window never owns keyboard or mouse input.
    sealed class StartupHandoff:Form {
        const double FadeMs=146;
        readonly Stopwatch elapsed=new Stopwatch();
        readonly Timer ticker=new Timer{Interval=15};
        readonly Form shell;
        readonly Bitmap art;
        bool ended;
        internal StartupHandoff(Form shell,Bitmap art,Rectangle bounds){
            this.shell=shell;this.art=art;
            AutoScaleMode=AutoScaleMode.None;
            FormBorderStyle=FormBorderStyle.None;
            StartPosition=FormStartPosition.Manual;
            ShowInTaskbar=false;
            BackColor=Color.FromArgb(26,12,48);
            Bounds=bounds;
            Opacity=.97;
            if(shell.WindowState==FormWindowState.Normal&&bounds.Width>20&&bounds.Height>20){
                const int diameter=14;
                using(var stencil=new GraphicsPath()){
                    stencil.AddArc(0,0,diameter,diameter,180,90);
                    stencil.AddArc(bounds.Width-diameter,0,diameter,diameter,270,90);
                    stencil.AddArc(bounds.Width-diameter,bounds.Height-diameter,diameter,diameter,0,90);
                    stencil.AddArc(0,bounds.Height-diameter,diameter,diameter,90,90);
                    stencil.CloseFigure();Region=new Region(stencil);
                }
            }
            shell.LocationChanged+=Cancel;
            shell.SizeChanged+=Cancel;
            shell.VisibleChanged+=Cancel;
            shell.Deactivate+=Cancel;
            ticker.Tick+=delegate{
                double p=elapsed.Elapsed.TotalMilliseconds/FadeMs;
                if(p>=1){Close();return;}
                // Cubic-out reveals the live browser quickly, while the last faint blend settles naturally.
                double veil=1-p;
                Opacity=.97*veil*veil*veil;
            };
        }
        protected override bool ShowWithoutActivation {get{return true;}}
        protected override CreateParams CreateParams{
            get{var p=base.CreateParams;p.ExStyle|=0x08000000|0x00080000|0x00000080|0x00000020;return p;}
            // WS_EX_NOACTIVATE | WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_TRANSPARENT.
        }
        protected override void OnShown(EventArgs e){base.OnShown(e);elapsed.Restart();ticker.Start();}
        protected override void OnPaintBackground(PaintEventArgs e){
            e.Graphics.InterpolationMode=InterpolationMode.HighQualityBilinear;
            e.Graphics.DrawImage(art,ClientRectangle);
        }
        protected override void WndProc(ref Message m){
            if(m.Msg==0x84){m.Result=new IntPtr(-1);return;} // HTTRANSPARENT
            if(m.Msg==0x21){m.Result=new IntPtr(3);return;} // MA_NOACTIVATE
            base.WndProc(ref m);
        }
        void Cancel(object sender,EventArgs e){if(!IsDisposed&&!Disposing)Close();}
        protected override void Dispose(bool disposing){
            if(disposing&&!ended){
                ended=true;
                shell.LocationChanged-=Cancel;
                shell.SizeChanged-=Cancel;
                shell.VisibleChanged-=Cancel;
                shell.Deactivate-=Cancel;
                ticker.Stop();ticker.Dispose();
                art.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    sealed class StartupCover : Control {
        const double LifetimeMs=2200,MotionMs=620;
        readonly Stopwatch elapsed=Stopwatch.StartNew();
        readonly Timer clock=new Timer();
        readonly Bitmap logo;
        GraphicsPath logoMask;
        readonly bool motion=MotionAllowed();
        bool finalFrameRequested,hasPainted;
        float paintedProgress,paintedDpi;
        readonly Font lettering=new Font("Segoe UI Light",32,FontStyle.Regular,GraphicsUnit.Pixel);
        readonly Font caption=new Font("Segoe UI",13,FontStyle.Regular,GraphicsUnit.Pixel);

        [DllImport("user32.dll",SetLastError=true)]
        [return:MarshalAs(UnmanagedType.Bool)]
        static extern bool SystemParametersInfo(uint action,uint arg,out int result,uint flags);
        internal static bool MotionAllowed(){
            // SPI_GETCLIENTAREAANIMATION reads the Windows animation preference.
            int enabled;
            return SystemParametersInfo(0x1042,0,out enabled,0)&&enabled!=0;
        }
        public StartupCover(string path,Icon fallback){
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
            BackColor=Color.FromArgb(22,13,39);
            TabStop=false;
            AccessibleRole=AccessibleRole.StaticText;
            AccessibleName="Glass. Запуск браузера.";
            try {
                using(var bitmap=Image.FromFile(path))logo=BrandGlyph(bitmap);
            }catch(ArgumentException){
                if(fallback!=null)logo=fallback.ToBitmap();
            }catch(IOException){
                if(fallback!=null)logo=fallback.ToBitmap();
            }
            clock.Interval=motion?16:(int)LifetimeMs;
            clock.Tick+=delegate{
                if(elapsed.Elapsed.TotalMilliseconds>=LifetimeMs){
                    clock.Stop();Hide();
                } else if(motion&&!finalFrameRequested){finalFrameRequested=elapsed.Elapsed.TotalMilliseconds>=MotionMs;Invalidate();}
            };
            clock.Start();
        }
        protected override void OnPaintBackground(PaintEventArgs e){
            // The first pass of OnPaint fills the entire surface.
        }
        // A visual-only cover never takes focus or handles a mouse hit.
        protected override void WndProc(ref Message m){
            if(m.Msg==0x84){m.Result=new IntPtr(-1);return;} // HTTRANSPARENT
            base.WndProc(ref m);
        }

        static float Unit(float x){return Math.Max(0,Math.Min(1,x));}
        static float Smooth(float x){x=Unit(x);return x*x*(3-2*x);}
        static float Out(float x){float q=1-Unit(x);return 1-q*q*q;}
        static float Mix(float a,float b,float t){return a+(b-a)*t;}
        static void Glow(Graphics g,RectangleF bounds,Color center){
            using(var ellipse=new GraphicsPath()){
                ellipse.AddEllipse(bounds);
                using(var brush=new PathGradientBrush(ellipse)){
                    brush.CenterColor=center;
                    brush.SurroundColors=new[]{Color.FromArgb(0,center.R,center.G,center.B)};
                    g.FillPath(brush,ellipse);
                }
            }
        }
        // Slowly moving light through glass, not a loaded asset or a full-window image effect.
        static void PaintRibbons(Graphics g,Size view,float scale,float p){
            float w=view.Width/scale/2f,h=view.Height/scale/2f;
            float a=Smooth(p);
            Glow(g,new RectangleF(-w*.86f+42*a,-h*.83f,w*1.35f,h*1.2f),Color.FromArgb(112,91,36,206));
            Glow(g,new RectangleF(-w*.16f-25*a,-h*.45f+17*a,w*1.20f,h*1.46f),Color.FromArgb(94,103,34,220));
            Glow(g,new RectangleF(-w*.96f,-h*.05f-27*a,w*1.48f,h*.99f),Color.FromArgb(110,135,58,214));
            float drift=56*a;
            var shade=new RectangleF(-w-12,-h-12,2*w+24,2*h+24);
            for(int i=0;i<3;i++){
                float mid=(-.31f+.30f*i)*h;
                float arch=Math.Min(.38f*h,120f);
                using(var shape=new GraphicsPath()){
                    shape.AddBezier(-w-8,mid+15,w*(-.67f),mid-arch+drift,w*.02f,mid+arch*.83f-drift,w+8,mid-25);
                    shape.AddBezier(w+8,mid-25,w*.19f,mid+arch*.86f+43-drift,w*(-.56f),mid-arch+54+drift,-w-8,mid+15);
                    shape.CloseFigure();
                    using(var velvet=new LinearGradientBrush(shade,Color.Transparent,Color.Transparent,0f)){
                        var blend=new ColorBlend(5);
                        blend.Positions=new[]{0f,.23f,.51f,.79f,1f};
                        blend.Colors=new[]{Color.FromArgb(0,172,99,255),Color.FromArgb(12,169,112,250),Color.FromArgb(i==1?56:37,191,133,255),Color.FromArgb(20,136,82,246),Color.FromArgb(0,155,90,252)};
                        velvet.InterpolationColors=blend;
                        g.FillPath(velvet,shape);
                    }
                }
                using(var rim=new LinearGradientBrush(shade,Color.Transparent,Color.Transparent,0f)){
                    var blend=new ColorBlend(3);
                    blend.Positions=new[]{0f,.56f,1f};
                    blend.Colors=new[]{Color.FromArgb(0,201,156,255),Color.FromArgb(i==1?88:51,200,163,251),Color.FromArgb(0,201,156,255)};
                    rim.InterpolationColors=blend;
                    using(var pen=new Pen(rim,i==1?1.15f:.8f))
                        g.DrawBezier(pen,-w,mid+15,w*(-.67f),mid-arch+drift,w*.02f,mid+arch*.83f-drift,w,mid-25);
                }
            }
        }

        static int DeMatte(int color,int background,float alpha){
            return Math.Min(255,Math.Max(0,(int)Math.Round(background+(color-background)/alpha)));
        }
        static Bitmap BrandGlyph(Image source){
            var bitmap=new Bitmap(source);
            try{
                // The bundled app icon uses the solid #130D26 matte and violet strokes with a 255 blue
                // channel. Remove only this known matte for the full-window identity, not from disk.
                if(bitmap.Width!=256||bitmap.Height!=256||bitmap.GetPixel(128,128).ToArgb()!=Color.FromArgb(255,175,112,255).ToArgb()||
                   bitmap.GetPixel(42,42).ToArgb()!=Color.FromArgb(255,19,13,38).ToArgb())return bitmap;
                var p=new int[bitmap.Width];
                var bits=bitmap.LockBits(new Rectangle(0,0,bitmap.Width,bitmap.Height),ImageLockMode.ReadWrite,PixelFormat.Format32bppArgb);
                try{
                    for(int y=0;y<bitmap.Height;y++){
                        var row=IntPtr.Add(bits.Scan0,y*bits.Stride);
                        Marshal.Copy(row,p,0,p.Length);
                        for(int x=0;x<p.Length;x++){
                            int v=p[x],a=(int)((uint)v>>24);
                            float amount=Unit(((v&255)-38)/217f);
                            if(a==0||amount<.02f){p[x]=0;continue;}
                            int opacity=(int)Math.Round(a*amount);
                            int r=DeMatte((v>>16)&255,19,amount);
                            int g=DeMatte((v>>8)&255,13,amount);
                            p[x]=opacity<<24|r<<16|g<<8|255;
                        }
                        Marshal.Copy(p,0,row,p.Length);
                    }
                }finally{bitmap.UnlockBits(bits);}
                return bitmap;
            }catch{bitmap.Dispose();throw;}
        }

        GraphicsPath LogoMask(){
            if(logoMask!=null||logo==null)return logoMask;
            // Span mask built once from the bundled G's alpha. Specular light cannot paint outside the logo.
            const int size=96;
            using(var mask=new Bitmap(size,size,PixelFormat.Format32bppArgb)){
                using(var target=Graphics.FromImage(mask)){
                    target.InterpolationMode=InterpolationMode.HighQualityBicubic;
                    target.DrawImage(logo,new Rectangle(0,0,size,size));
                }
                var path=new GraphicsPath(FillMode.Winding);
                var pixels=new int[size];
                var bits=mask.LockBits(new Rectangle(0,0,size,size),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
                try{
                    const float step=144f/size;
                    for(int y=0;y<size;y++){
                        Marshal.Copy(IntPtr.Add(bits.Scan0,y*bits.Stride),pixels,0,size);
                        int left=-1;
                        for(int x=0;x<=size;x++){
                            bool inLogo=x<size&&((uint)pixels[x]>>24)>105;
                            if(inLogo&&left<0)left=x;
                            if(!inLogo&&left>=0){
                                path.AddRectangle(new RectangleF(-72+left*step,-72+y*step,(x-left)*step,step));
                                left=-1;
                            }
                        }
                    }
                }finally{mask.UnlockBits(bits);}
                logoMask=path;
            }
            return logoMask;
        }
        void PaintLogo(Graphics g,float p){
            float t=Unit(p/.72f);
            float scale=t<=.43f?Mix(.62f,1.065f,Out(t/.43f)):
                t<=.72f?Mix(1.065f,.989f,Smooth((t-.43f)/.29f)):Mix(.989f,1,Smooth((t-.72f)/.28f));
            float angle=t<=.48f?Mix(-12,2.2f,Out(t/.48f)):Mix(2.2f,0,Smooth((t-.48f)/.52f));
            float rise=Mix(13,0,Out(t));
            Glow(g,new RectangleF(-156,-205,312,258),Color.FromArgb((int)Mix(69,140,Smooth(t)),144,73,253));
            var frame=g.Save();
            g.TranslateTransform(0,-49+rise);
            g.RotateTransform(angle);
            g.ScaleTransform(scale,scale);
            if(logo!=null){
                float alpha=Mix(.57f,1,Out(t/.49f));
                if(alpha>=.999f)g.DrawImage(logo,new RectangleF(-72,-72,144,144));
                else using(var filter=new ImageAttributes()){
                    filter.SetColorMatrix(new ColorMatrix{Matrix33=alpha});
                    g.DrawImage(logo,new Rectangle(-72,-72,144,144),0,0,logo.Width,logo.Height,GraphicsUnit.Pixel,filter);
                }
                float shift=(p-.19f)/.74f;
                if(shift>0&&shift<1){
                    var mask=LogoMask();
                    if(mask!=null&&mask.PointCount>0){
                        var clipped=g.Save();
                        g.SetClip(mask,CombineMode.Intersect);
                        g.RotateTransform(-25);
                        float beamX=Mix(-127,117,shift);
                        var beamBounds=new RectangleF(beamX-20,-111,40,222);
                        using(var beam=new LinearGradientBrush(beamBounds,Color.Transparent,Color.Transparent,0f)){
                            int shine=(int)(166*Math.Sin(shift*Math.PI));
                            var blend=new ColorBlend(5);
                            blend.Positions=new[]{0f,.34f,.49f,.65f,1f};
                            blend.Colors=new[]{Color.FromArgb(0,202,162,255),Color.FromArgb(shine/5,224,193,255),Color.FromArgb(shine,254,247,255),Color.FromArgb(shine/6,194,163,255),Color.FromArgb(0,177,142,255)};
                            beam.InterpolationColors=blend;
                            g.FillRectangle(beam,beamBounds);
                        }
                        g.Restore(clipped);
                    }
                }
            }
            g.Restore(frame);
        }
        void PaintDesign(Graphics g,float p){
            PaintLogo(g,p);
            const string mark="GLASS";
            float title=Out((p-.11f)/.5f),sub=Out((p-.38f)/.49f);
            using(var white=new SolidBrush(Color.FromArgb((int)Mix(115,255,title),248,240,255)))
            using(var lilac=new SolidBrush(Color.FromArgb((int)(222*sub),222,198,248)))
            using(var center=new StringFormat{Alignment=StringAlignment.Center}){
                float tracking=Mix(31,27,title);
                for(int i=0;i<mark.Length;i++)
                    g.DrawString(mark.Substring(i,1),lettering,white,new PointF((i-2)*tracking,42+11*(1-title)),center);
                g.DrawString("\u0417\u0430\u043f\u0443\u0441\u043a\u0430\u0435\u043c \u0431\u0440\u0430\u0443\u0437\u0435\u0440",caption,lilac,new PointF(0,84+5*(1-sub)),center);
            }
        }

        internal Bitmap MakeHandoffFrame(){
            if(!motion||!hasPainted||!Visible||elapsed.Elapsed.TotalMilliseconds>=LifetimeMs||Width<2||Height<2)return null;
            float limit=Math.Min(1f,Math.Min(900f/Width,620f/Height));
            var image=new Bitmap(Math.Max(1,(int)Math.Round(Width*limit)),Math.Max(1,(int)Math.Round(Height*limit)),PixelFormat.Format32bppPArgb);
            try{
                using(var g=Graphics.FromImage(image)){
                    g.ScaleTransform((float)image.Width/Width,(float)image.Height/Height);
                    PaintScene(g,ClientSize,paintedProgress,paintedDpi);
                }
                return image;
            }catch{image.Dispose();throw;}
        }
        protected override void OnPaint(PaintEventArgs e){
            base.OnPaint(e);
            if(Width<=0||Height<=0)return;
            paintedProgress=motion?(float)Math.Min(1,elapsed.Elapsed.TotalMilliseconds/MotionMs):1;
            paintedDpi=e.Graphics.DpiX;
            PaintScene(e.Graphics,ClientSize,paintedProgress,paintedDpi);
            hasPainted=true;
        }
        void PaintScene(Graphics g,Size view,float p,float dpi){
            var bounds=new Rectangle(Point.Empty,view);
            using(var paper=new LinearGradientBrush(bounds,Color.FromArgb(12,7,23),Color.FromArgb(26,12,48),35f))
                g.FillRectangle(paper,bounds);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.InterpolationMode=InterpolationMode.HighQualityBicubic;
            float scale=Math.Min(dpi/96f,Math.Min(view.Width/405f,view.Height/300f));
            var frame=g.Save();
            g.TranslateTransform(view.Width/2f,view.Height/2f);
            g.ScaleTransform(scale,scale);
            PaintRibbons(g,view,scale,p);
            PaintDesign(g,p);
            g.Restore(frame);
        }

        protected override void Dispose(bool disposing){
            if(disposing){
                clock.Stop();
                clock.Dispose();
                if(logo!=null)logo.Dispose();
                if(logoMask!=null)logoMask.Dispose();
                lettering.Dispose();
                caption.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}