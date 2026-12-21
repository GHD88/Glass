package app.glass.browser;

import android.app.Activity;
import android.content.*;
import android.graphics.*;
import android.net.Uri;
import android.os.*;
import android.view.*;
import android.webkit.*;
import android.widget.*;
import org.json.*;
import java.util.*;

public final class MainActivity extends Activity {
    private static final String SHELL="https://glass.invalid/ui/index.html";
    private FrameLayout stage;
    private WebView ui;
    private final Map<Integer, WebView> pages=new HashMap<>();
    private final Map<Integer,Integer> statuses=new HashMap<>();
    private ValueCallback<Uri[]> chooser;
    private static boolean web(String uri) {
        if(uri==null)return false;
        Uri u=Uri.parse(uri);
        return ("https".equals(u.getScheme())||"http".equals(u.getScheme())) &&
            u.getHost()!=null && u.getUserInfo()==null;
    }
    private static String assistant(int id){
        return id==-1?"https://chatgpt.com/":"https://gemini.google.com/app";
    }
    @Override public void onCreate(Bundle state){
        super.onCreate(state);
        FrameLayout root=new FrameLayout(this);
        root.setBackgroundColor(Color.rgb(12,9,24));
        stage=new FrameLayout(this);
        root.addView(stage,new FrameLayout.LayoutParams(-1,-1));
        if(Build.VERSION.SDK_INT>=30){
            getWindow().setDecorFitsSystemWindows(false);
            root.setOnApplyWindowInsetsListener((v,ins)->{
                Insets i=ins.getInsets(WindowInsets.Type.systemBars()|WindowInsets.Type.ime()|WindowInsets.Type.displayCutout());
                v.setPadding(i.left,i.top,i.right,i.bottom);
                return WindowInsets.CONSUMED;
            });
        }
        setContentView(root);
        ui=make(true);
        ui.setOverScrollMode(View.OVER_SCROLL_NEVER);
        ui.setWebViewClient(new WebViewClient(){
            @Override public boolean shouldOverrideUrlLoading(WebView w,WebResourceRequest r){ return true; }
            @Override public WebResourceResponse shouldInterceptRequest(WebView w,WebResourceRequest request){
                Uri u=request.getUrl(); String path=u.getPath();
                if ("https".equals(u.getScheme())&&"glass.invalid".equals(u.getHost())&&path!=null&&
                    path.matches("/ui/(wall/)?[a-zA-Z0-9_-]+\\.(js|css|html|png|svg)")){
                    String mime=path.endsWith(".js")?"application/javascript":path.endsWith(".css")?"text/css":
                        path.endsWith(".html")?"text/html":path.endsWith(".svg")?"image/svg+xml":"image/png";
                    try{return new WebResourceResponse(mime,"UTF-8",getAssets().open(path.substring(1)));}
                    catch(Exception ignored){}
                }
                return new WebResourceResponse("text/plain","UTF-8",null);
            }
        });
        ui.addJavascriptInterface(new ShellBridge(),"GlassAndroid");
        stage.addView(ui,new FrameLayout.LayoutParams(-1,-1));
        ui.loadUrl(SHELL);
    }
    private WebView make(boolean shell){
        WebView w=new WebView(this);
        w.setBackgroundColor(Color.rgb(12,9,24));
        WebSettings settings=w.getSettings();
        settings.setJavaScriptEnabled(true);
        settings.setDomStorageEnabled(true);
        settings.setAllowFileAccess(false);
        settings.setAllowContentAccess(false);
        settings.setSupportZoom(!shell);
        settings.setBuiltInZoomControls(!shell);
        settings.setDisplayZoomControls(false);
        settings.setUseWideViewPort(true);
        settings.setLoadWithOverviewMode(!shell);
        settings.setMixedContentMode(WebSettings.MIXED_CONTENT_NEVER_ALLOW);
        if(shell) settings.setTextZoom(100);
        w.setWebChromeClient(new WebChromeClient(){
            @Override public void onReceivedTitle(WebView v,String title){
                for(Map.Entry<Integer,WebView> e:pages.entrySet())
                    if(e.getValue()==v) notifyPage(e.getKey(),11,v,v.getProgress()<100);
            }
            @Override public boolean onShowFileChooser(WebView view,ValueCallback<Uri[]> result,FileChooserParams config){
                if(chooser!=null)chooser.onReceiveValue(null);
                chooser=result;
                try{startActivityForResult(config.createIntent(),32);return true;}
                catch(ActivityNotFoundException ex){chooser=null;return false;}
            }
        });
        return w;
    }
    @Override protected void onActivityResult(int requestCode,int resultCode,Intent data){
        super.onActivityResult(requestCode,resultCode,data);
        if(requestCode==32 && chooser!=null){
            Uri[] files=WebChromeClient.FileChooserParams.parseResult(resultCode,data);
            if(files!=null)for(Uri f:files)if(!"content".equals(f.getScheme())){files=null;break;}
            chooser.onReceiveValue(files);chooser=null;
        }
    }
    private final class ShellBridge {
        @JavascriptInterface public void postMessage(String raw) {
            runOnUiThread(()->{
                if(ui==null||!SHELL.equals(ui.getUrl()))return;
                try{dispatch(new JSONObject(raw));}
                catch(Exception ex){Toast.makeText(MainActivity.this,"Не удалось выполнить действие",Toast.LENGTH_SHORT).show();}
            });
        }
    }
    private void send(Object message,JSONObject args){
        if(ui==null||!SHELL.equals(ui.getUrl()))return;
        try{
            JSONObject packet=new JSONObject().put("message",message).put("args",args);
            ui.evaluateJavascript("window.receive && window.receive("+packet.toString()+")",null);
        }catch(JSONException ignored){}
    }
    private void notifyPage(int id,int event,WebView w,boolean loading){
        if(!web(w.getUrl())||pages.get(id)!=w)return;
        try{
            send(event,new JSONObject().put("tabId",id).put("uri",w.getUrl()).put("title",w.getTitle())
                .put("canGoBack",w.canGoBack()).put("canGoForward",w.canGoForward()).put("isLoading",loading)
                .put("status",statuses.getOrDefault(id,0)));
        }catch(JSONException ignored){}
    }
    private WebView createPage(final int id){
        WebView w=make(false);
        w.setVisibility(View.GONE);
        pages.put(id,w);stage.addView(w,new FrameLayout.LayoutParams(1,1));
        w.setWebViewClient(new WebViewClient(){
            @Override public boolean shouldOverrideUrlLoading(WebView v,WebResourceRequest r){return !web(r.getUrl().toString());}
            @Override public void onPageStarted(WebView v,String url,Bitmap icon){
                statuses.put(id,200);notifyPage(id,5,v,true);
            }
            @Override public void onReceivedError(WebView v,WebResourceRequest r,WebResourceError e){
                if(r.isForMainFrame())statuses.put(id,0);
            }
            @Override public void doUpdateVisitedHistory(WebView v,String uri,boolean reload){
                notifyPage(id,2,v,v.getProgress()<100);
            }
            @Override public void onPageFinished(WebView v,String url){notifyPage(id,6,v,false);}
        });
        return w;
    }
    private void dispatch(JSONObject m)throws Exception {
        JSONObject a=m.getJSONObject("args");
        int id=a.optInt("tabId");
        WebView w=pages.get(id);
        switch(m.getString("message")){
            case "1": case "10":
                String uri=id<0?assistant(id):a.optString("uri");
                if(id==0||id<-2||!web(uri))break;
                if(w==null)w=createPage(id);
                w.loadUrl(uri);break;
            case "3": if(w!=null&&w.canGoForward())w.goForward();break;
            case "4": if(w!=null&&w.canGoBack())w.goBack();break;
            case "7": if(w!=null)w.reload();break;
            case "8": if(w!=null){w.stopLoading();notifyPage(id,6,w,false);}break;
            case "13": if(w!=null){pages.remove(id);statuses.remove(id);stage.removeView(w);w.destroy();}break;
            case "14":finish();break;
            case "focus": ui.requestFocus();break;
            case "copy":
                ClipboardManager cm=(ClipboardManager)getSystemService(CLIPBOARD_SERVICE);
                cm.setPrimaryClip(ClipData.newPlainText("GLASS",a.getString("text")));break;
            case "external":
                if(id==-1||id==-2)startActivity(new Intent(Intent.ACTION_VIEW,Uri.parse(assistant(id))));break;
            case "layout":
                JSONArray rects=a.getJSONArray("rects");
                Set<Integer> shown=new HashSet<>();
                for(int i=0;i<rects.length();i++){
                    JSONObject r=rects.getJSONObject(i);
                    int key=r.getInt("id");WebView v=pages.get(key);
                    if(v==null)continue;
                    FrameLayout.LayoutParams p=new FrameLayout.LayoutParams(r.getInt("w"),r.getInt("h"));
                    p.leftMargin=r.getInt("x");p.topMargin=r.getInt("y");
                    v.setLayoutParams(p);v.setVisibility(View.VISIBLE);shown.add(key);
                }
                for(Map.Entry<Integer,WebView> entry:pages.entrySet())if(!shown.contains(entry.getKey()))entry.getValue().setVisibility(View.GONE);
                break;
        }
    }
    @Override public void onBackPressed(){send("systemBack",new JSONObject());}
    @Override protected void onDestroy(){
        stage.removeAllViews();
        for(WebView w:pages.values())w.destroy();
        pages.clear();
        ui.removeJavascriptInterface("GlassAndroid");ui.destroy();ui=null;
        super.onDestroy();
    }
}
