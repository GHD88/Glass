using System;
using System.Drawing;
using System.Windows.Forms;
using Microsoft.Web.WebView2.WinForms;

sealed partial class Glass {
    // WinForms WebView2 tracks its containing Form.LocationChanged and calls the
    // documented controller notification. Restore can move the native top-level
    // window back from -32000/-32000 without a reliable managed event.
    // Re-raise the existing event AFTER actual bounds and visibility are settled.
    void NotifyWebViewParentPosition(){
        if(modeHost!=null||IsDisposed||Disposing||FrameUnavailable())return;
        OnLocationChanged(EventArgs.Empty);
        if(alternate!=null&&!alternate.IsDisposed)alternate.OnLocationChanged(EventArgs.Empty);
        RecordDockState("parent position notification");
    }
    // Existing WinForms WebView2.OnSizeChanged forwards Width/Height directly
    // to controller.Bounds; do not send a zero-sized viewport just because a
    // minimized top-level HWND has temporarily collapsed its client rectangle.
    sealed class StableViewport : WebView2 {
        readonly Glass host;
        public StableViewport(Glass owner){host=owner;}
        protected override void SetBoundsCore(int x,int y,int width,int height,BoundsSpecified specified){
            if(host!=null&&host.FrameIconic()&&Width>0&&Height>0&&(width<=0||height<=0)){
                width=Width;height=Height;x=Left;y=Top;
            }
            base.SetBoundsCore(x,y,width,height,specified);
        }
    }
}
