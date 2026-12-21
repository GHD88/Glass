using System;
using System.IO;
using System.IO.Compression;
using System.Windows.Forms;
using System.Reflection;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Linq;

sealed partial class Setup {
    const int W=964,H=622;
    static readonly Color Ink=Color.FromArgb(38,23,56),Muted=Color.FromArgb(97,79,119),
        Violet=Color.FromArgb(91,51,193),Paper=Color.FromArgb(255,251,255),Line=Color.FromArgb(224,211,247);
    readonly Image art=Asset("ui/wall/Violet.png"), logo=Asset("ui/Glass.png");
    readonly TextBox folder=new TextBox();
    readonly Option desktop=new Option(),start=new Option(),run=new Option();
    readonly ActionButton browse=new ActionButton(),cancel=new ActionButton(),install=new ActionButton(),close=new ActionButton();
    float scale;
    bool working,finished;
    readonly bool automatic;
    int progress;
    static bool RuntimeReady(){
        foreach(var hive in new[]{Microsoft.Win32.Registry.LocalMachine,Microsoft.Win32.Registry.CurrentUser})
            foreach(var key in new[]{@"SOFTWARE\WOW6432Node",@"SOFTWARE"})
                using(var k=hive.OpenSubKey(key+@"\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}")){
                    Version v;
                    if(k!=null&&Version.TryParse(k.GetValue("pv") as string,out v)&&v.Major>0)return true;
                }
        return false;
    }
    static void EnsureRuntime(){
        if(RuntimeReady())return;
        var path=Path.Combine(Path.GetTempPath(),"GlassWebView-"+Guid.NewGuid().ToString("N")+".exe");
        try{
            using(var src=Assembly.GetExecutingAssembly().GetManifestResourceStream("WebView2.exe"))
            using(var dst=new FileStream(path,FileMode.CreateNew,FileAccess.Write))src.CopyTo(dst);
            using(var p=Process.Start(new ProcessStartInfo(path,"/silent /install"){UseShellExecute=false}))p.WaitForExit();
            if(!RuntimeReady())throw new IOException("Не удалось загрузить Microsoft WebView2. Проверьте подключение к интернету.");
        }finally{try{File.Delete(path);}catch(IOException){}}
    }
    readonly bool needsRuntime=!RuntimeReady();
    Point? drag;
    static Bitmap Asset(string name){
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Glass.zip"))
        using(var zip=new ZipArchive(stream,ZipArchiveMode.Read))
        foreach(var entry in zip.Entries)if(entry.FullName.Replace('\\','/')==name)
            using(var src=entry.Open())using(var bmp=new Bitmap(src))return new Bitmap(bmp);
        throw new FileNotFoundException(name);
    }
    static GraphicsPath Box(float x,float y,float w,float h,float r){
        var b=new GraphicsPath();
        b.AddArc(x,y,2*r,2*r,180,90);b.AddArc(x+w-2*r,y,2*r,2*r,270,90);
        b.AddArc(x+w-2*r,y+h-2*r,2*r,2*r,0,90);b.AddArc(x,y+h-2*r,2*r,2*r,90,90);
        b.CloseFigure();
        return b;
    }
    static void Card(Graphics g,Color fill,Color edge,float x,float y,float w,float h,float r){
        using(var box=Box(x,y,w,h,r))using(var b=new SolidBrush(fill))using(var pen=new Pen(edge)){
            g.FillPath(b,box);g.DrawPath(pen,box);
        }
    }
    static void LabelAt(Graphics g,string value,int size,Color color,int x,int y,int w,int h,bool bold=false,bool center=false){
        g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        using(var f=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel))
        using(var b=new SolidBrush(color))
        using(var fmt=new StringFormat{Alignment=center?StringAlignment.Center:StringAlignment.Near,LineAlignment=StringAlignment.Center,
            Trimming=StringTrimming.EllipsisCharacter,FormatFlags=StringFormatFlags.NoWrap}){
            g.DrawString(value,f,b,new Rectangle(x,y,w,h),fmt);
        }
    }
    class ActionButton:Button{
        public bool primary,caption;
        public float unit;
        bool hover,down;
        protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hover=true;Invalidate();}
        protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hover=down=false;Invalidate();}
        protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);down=true;Invalidate();}
        protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);down=false;Invalidate();}
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.Clear(Paper);g.ScaleTransform(unit,unit);g.SmoothingMode=SmoothingMode.AntiAlias;
            int w=(int)Math.Round(Width/unit),h=(int)Math.Round(Height/unit);
            var fill=primary?(down?Color.Indigo:hover?Color.FromArgb(111,63,224):Violet):
                (down?Line:hover?Color.FromArgb(240,232,255):Paper);
            Card(g,fill,Focused&&ShowFocusCues?Ink:primary||caption?fill:Line,1,1,w-2,h-2,caption?7:10);
            LabelAt(g,Text,caption?22:15,primary?Color.White:Enabled?Muted:Color.Gray,0,0,w,h,primary,true);
        }
    }
    class Option:CheckBox{
        public float unit;
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.Clear(Paper);g.ScaleTransform(unit,unit);g.SmoothingMode=SmoothingMode.AntiAlias;
            Card(g,Checked?Violet:Color.White,Checked?Violet:Color.FromArgb(153,129,190),1,7,17,17,4);
            if(Checked)using(var pen=new Pen(Color.White,2))g.DrawLines(pen,new[]{new Point(5,15),new Point(8,18),new Point(14,12)});
            LabelAt(g,Text,15,Enabled?Muted:Color.Gray,25,0,(int)(Width/unit)-25,30);
            if(Focused&&ShowFocusCues)g.DrawRectangle(Pens.MediumPurple,0,1,(int)(Width/unit)-2,28);
        }
    }
    int Px(int v){return (int)Math.Round(v*scale);}
    void Place(Control c,int x,int y,int w,int h){
        c.SetBounds(Px(x),Px(y),Px(w),Px(h));Controls.Add(c);
    }
    void ButtonAt(ActionButton b,string label,int x,int y,int w,int h,EventHandler click,bool caption=false){
        b.Text=label;b.unit=scale;b.caption=caption;b.Cursor=Cursors.Hand;b.FlatStyle=FlatStyle.Flat;b.FlatAppearance.BorderSize=0;
        b.Click+=click;Place(b,x,y,w,h);
    }
    void Choice(Option c,string label,bool chosen,int x,int y,int width){
        c.Text=label;c.Checked=chosen;c.unit=scale;c.Cursor=Cursors.Hand;Place(c,x,y,width,31);
    }
    Setup(bool automaticUpdate=false){
        automatic=automaticUpdate;
        Text="Установщик Glass";
        Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        FormBorderStyle=FormBorderStyle.None;AutoScaleMode=AutoScaleMode.None;
        MaximizeBox=false;StartPosition=FormStartPosition.CenterScreen;
        BackColor=Paper;DoubleBuffered=true;
        var area=Screen.FromPoint(Cursor.Position).WorkingArea;
        using(var g=CreateGraphics())scale=Math.Min(g.DpiX/96f,Math.Min((area.Width-16f)/W,(area.Height-18f)/H));
        ClientSize=new Size(Px(W),Px(H));
        using(var r=Box(0,0,Width,Height,Px(20)))Region=new Region(r);
        folder.Text=target;folder.AccessibleName="Папка установки";folder.ReadOnly=prior!=null;folder.BorderStyle=BorderStyle.None;
        folder.Font=new Font("Segoe UI",Px(15),GraphicsUnit.Pixel);folder.ForeColor=Ink;folder.BackColor=Color.White;
        Place(folder,419,341,369,24);
        folder.GotFocus+=delegate{Invalidate();};folder.LostFocus+=delegate{Invalidate();};
        ButtonAt(browse,"Обзор…",807,329,109,43,ChooseFolder);
        if(prior!=null){browse.Enabled=false;browse.Text="Текущая";}
        Choice(desktop,"Ярлык на рабочем столе",!automatic&&prior!=null&&HasLink(false),405,396,237);
        Choice(start,"Ярлык в меню «Пуск»",!automatic&&(prior==null||HasLink(true)),654,396,249);
        Choice(run,"Запустить Glass после установки",true,405,435,388);
        ButtonAt(cancel,"Отмена",643,514,116,46,delegate{Close();});
        install.primary=true;
        ButtonAt(install,prior==null?"Установить":"Обновить",769,514,147,46,Apply);
        AcceptButton=install;CancelButton=cancel;
        var minimize=new ActionButton{AccessibleName="Свернуть"};
        ButtonAt(minimize,"−",861,7,40,34,delegate{WindowState=FormWindowState.Minimized;},true);
        close.AccessibleName="Закрыть";
        ButtonAt(close,"×",907,7,40,34,delegate{Close();},true);
        FormClosing+=delegate(object o,FormClosingEventArgs e){if(working)e.Cancel=true;};
        MouseDown+=delegate(object o,MouseEventArgs e){if(e.Y<Px(48)&&e.Button==MouseButtons.Left)drag=e.Location;};
        MouseMove+=delegate{if(drag.HasValue)Location=Point.Subtract(Cursor.Position,new Size(drag.Value));};
        MouseUp+=delegate{drag=null;};
        Shown+=delegate{install.Focus();if(automatic)Apply(install,EventArgs.Empty);};
    }
    void ChooseFolder(object sender,EventArgs e){
        using(var dlg=new FolderBrowserDialog{Description="Выберите пустую папку. В непустой папке будет создана подпапка Glass.",ShowNewFolderButton=true}){
            if(dlg.ShowDialog(this)!=DialogResult.OK)return;
            try{
                var dir=dlg.SelectedPath;
                folder.Text=Directory.EnumerateFileSystemEntries(dir).Any()?Path.Combine(dir,"Glass"):dir;
            }catch(Exception ex){MessageBox.Show(this,ex.Message,Text);}
        }
    }
    async void Apply(object sender,EventArgs args){
        if(finished){
            if(run.Checked)try{Process.Start(new ProcessStartInfo(Path.Combine(target,"Glass.exe")){WorkingDirectory=target});}
            catch(Exception err){MessageBox.Show(this,err.Message,Text);return;}
            Close();return;
        }
        if(working)return;
        try{
            target=Validate(folder.Text);
            working=true;install.Text="Установка…";
            foreach(Control c in new Control[]{folder,browse,desktop,start,run,close,cancel,install})c.Enabled=false;
            progress=5;Invalidate();
            await Task.Run((Action)EnsureRuntime);
            progress=20;Invalidate();
            IProgress<int> meter=new Progress<int>(v=>{if(working){progress=v;Invalidate();}});
            await Task.Run(()=>Stage(target,meter));
            Register();
            finished=true;
            if(!automatic)foreach(bool isStart in new[]{true,false}){
                try{Shortcut(isStart,isStart?start.Checked:desktop.Checked);}
                catch(Exception ex){MessageBox.Show(this,"Glass установлен. Не удалось изменить ярлык.\n"+ex.Message,Text);}
            }
            progress=100;
        }catch(Exception ex){
            MessageBox.Show(this,(finished?"Glass установлен. Не удалось запустить браузер.":"Не удалось установить Glass. Если браузер открыт, закройте его и повторите попытку.")+"\n\n"+ex.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);
        }finally{
            working=false;
            if(!IsDisposed){
                foreach(Control c in Controls)c.Enabled=true;
                browse.Enabled=prior==null;
                install.Text=finished?"Готово":prior==null?"Установить":"Обновить";
                if(finished)foreach(Control c in new Control[]{folder,browse,desktop,start,cancel})c.Visible=false;
                Invalidate();install.Focus();
            }
        }
        if(automatic&&finished&&!IsDisposed){
            await Task.Delay(500);
            Apply(install,EventArgs.Empty);
        }
    }
    static void Word(Graphics g){
        var state=g.Save();
        g.TranslateTransform(24,287);g.ScaleTransform(.86f,.86f);
        using(var p=new GraphicsPath())
        using(var fill=new LinearGradientBrush(new Point(0,0),new Point(0,56),Color.White,Color.FromArgb(106,98,120)))
        using(var pen=new Pen(fill,3.2f)){
            p.AddArc(2,3,50,50,-40,-320);p.AddLine(52,28,28,28);p.StartFigure();
            p.AddLines(new[]{new Point(96,3),new Point(96,52),new Point(129,52)});p.StartFigure();
            p.AddLines(new[]{new Point(166,53),new Point(190,3),new Point(214,53)});
            for(int i=0;i<71;i+=70){
                p.StartFigure();p.AddBezier(285+i,11,276+i,-2,251+i,1,252+i,16);
                p.AddBezier(252+i,16,253+i,32,285+i,22,285+i,40);
                p.AddBezier(285+i,40,285+i,55,261+i,58,250+i,44);
            }
            g.DrawPath(pen,p);
        }
        g.Restore(state);
    }
    protected override void OnPaint(PaintEventArgs e){
        base.OnPaint(e);
        var g=e.Graphics;g.ScaleTransform(scale,scale);g.SmoothingMode=SmoothingMode.AntiAlias;
        g.InterpolationMode=InterpolationMode.HighQualityBicubic;
        g.DrawImage(logo,20,14,20,20);
        LabelAt(g,Text,15,Muted,47,0,350,48);
        using(var pen=new Pen(Line))g.DrawLine(pen,0,47,964,47);
        g.DrawImage(art,new Rectangle(0,48,358,574),new RectangleF(.611f*art.Width,0,.371f*art.Width,art.Height),GraphicsUnit.Pixel);
        g.DrawImage(logo,25,73,39,39);
        Word(g);
        LabelAt(g,"VIOLET EDITION   /   1.0",14,Color.White,24,564,295,36,true);
        LabelAt(g,finished?"02   /   Г О Т О В О":"01   /   У С Т А Н О В К А",14,Violet,403,74,500,24,true);
        LabelAt(g,finished?"Glass 1.0 установлен":prior==null?"Установить Glass 1.0":"Обновить Glass 1.0",46,Ink,398,107,544,65);
        LabelAt(g,"Только для этой учётной записи Windows.",17,Muted,402,175,520,26);
        Card(g,Color.FromArgb(246,240,255),Line,405,217,510,72,13);
        LabelAt(g,finished?"Спасибо, что скачали Glass!":working?(progress<20?"Загружаем Microsoft WebView2…":"Устанавливаем Glass · "+progress+"%"):prior==null?"Новая установка":previousTitle=="Glass 1.0"?"Повторная установка":"Обновление с "+previousTitle,16,Ink,419,225,475,25,true);
        if(working&&!finished){
            Card(g,Line,Line,420,261,477,8,4);Card(g,Violet,Violet,420,261,Math.Max(9,477*progress/100),8,4);
        }else LabelAt(g,finished?"Настройки доступны в меню Glass.":needsRuntime?"Для сайтов автоматически загрузится Microsoft WebView2.":prior==null?"Выберите папку и места для ярлыков.":"Профиль, закладки и настройки останутся на месте.",15,Muted,419,252,486,24);
        if(finished){
            Card(g,Violet,Violet,405,383,510,8,4);
            LabelAt(g,"Папка установки",15,Ink,403,316,510,28,true);
            LabelAt(g,target,15,Muted,403,349,510,30);
        }else{
            LabelAt(g,"Папка установки",14,Ink,403,299,510,26,true);
            Card(g,Color.White,folder.Focused?Violet:Line,405,330,392,41,9);
        }
        using(var pen=new Pen(Line))g.DrawLine(pen,405,487,915,487);
        LabelAt(g,"Браузер по умолчанию не изменится.",13,Muted,683,568,257,27);
        using(var box=Box(.5f,.5f,W-1,H-1,20))using(var pen=new Pen(Line))g.DrawPath(pen,box);
    }
    void Render(string file){
        StartPosition=FormStartPosition.Manual;
        Location=new Point(-30000,-30000);ShowInTaskbar=false;
        Show();Application.DoEvents();
        using(var b=new Bitmap(Width,Height)){DrawToBitmap(b,ClientRectangle);b.Save(file,System.Drawing.Imaging.ImageFormat.Png);}
        Hide();
    }
    protected override void Dispose(bool disposing){
        if(disposing){art.Dispose();logo.Dispose();}
        base.Dispose(disposing);
    }
}
