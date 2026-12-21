using System;
using System.IO;
using System.Drawing;
using System.Windows.Forms;
using Args = System.Collections.Generic.Dictionary<string,object>;
sealed partial class Glass{
    PictureBox peek;
    void HidePeek(){
        if(peek==null)return;
        var old=peek.Image;
        peek.Dispose();
        if(old!=null)old.Dispose();
        peek=null;
    }
    void ShowPeek(Args a){
        HidePeek();
        int width=Math.Max(174,Math.Min(ClientSize.Width,Number(a,"w")));
        int gap=width/24;
        var value=Convert.ToString(a["image"]);
        const string prefix="data:image/jpeg;base64,";
        bool image=!incognito&&value.StartsWith(prefix,StringComparison.Ordinal)&&value.Length<200000;
        int ph=image?(width-2*gap)*9/16:0;
        int height=ph+gap*7;
        var bitmap=new Bitmap(width,height);
        using(var g=Graphics.FromImage(bitmap))
        using(var title=new Font("Segoe UI",width/18f,FontStyle.Bold,GraphicsUnit.Pixel))
        using(var host=new Font("Segoe UI",width/20f,FontStyle.Regular,GraphicsUnit.Pixel))
        using(var format=new StringFormat(StringFormatFlags.NoWrap){Trimming=StringTrimming.EllipsisCharacter}){
            g.Clear(Color.FromArgb(29,23,48));
            g.DrawRectangle(Pens.MediumPurple,0,0,width-1,height-1);
            if(image){
                using(var data=new MemoryStream(Convert.FromBase64String(value.Substring(prefix.Length))))
                using(var shot=Image.FromStream(data))
                    g.DrawImage(shot,gap,gap,width-2*gap,ph);
            }
            g.DrawString(Convert.ToString(a["title"]),title,Brushes.White,new RectangleF(gap,ph+gap*2,width-2*gap,gap*2),format);
            g.DrawString(Convert.ToString(a["url"]),host,Brushes.Thistle,new RectangleF(gap,ph+gap*4,width-2*gap,gap*2),format);
        }
        int x=Math.Max(0,Math.Min(ClientSize.Width-width,Number(a,"x")));
        int y=Math.Max(0,Math.Min(ClientSize.Height-height,Number(a,"y")));
        peek=new PictureBox{Bounds=new Rectangle(x,y,width,height),Image=bitmap,TabStop=false};
        surface.Controls.Add(peek);peek.BringToFront();
    }
}
