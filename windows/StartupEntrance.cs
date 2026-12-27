using System.Windows.Forms;

sealed partial class Glass {
    // Animate the native cover and its independent handoff, never the main HWND.
    // WebView2 creates a DirectComposition surface under this HWND: changing its
    // WS_EX_LAYERED state around controller creation can leave a blank presentation.
    void PrepareStartupEntrance(){
        if(incognito||Shell.Contains("?")||!TopLevel||!ShowInTaskbar||
           WindowState==FormWindowState.Minimized||SystemInformation.HighContrast||
           !StartupCover.MotionAllowed())return;
        ShowStartupCover();
    }
}
