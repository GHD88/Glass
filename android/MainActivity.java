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
    private GlassAccount account;
    private final Map<Integer, WebView> pages=new HashMap<>();
    private final Map<Integer,Integer> statuses=new HashMap<>();
    private ValueCallback<Uri[]> chooser;
    private String pendingLink;
    private boolean shellReady;
    private boolean allowPage;
    private int accessEpoch;
    private final Map<Integer,Integer> navigation=new HashMap<>();
    private final java.util.concurrent.ExecutorService encoder=java.util.concurrent.Executors.newSingleThreadExecutor();
    private long frame;
    private void capture(int id,WebView w){
        if(id<=0||pages.get(id)!=w||!w.isShown()||w.getWidth()<8||w.getHeight()<8||
                w.getProgress()<100||statuses.getOrDefault(id,0)==0||encoder.isShutdown())return;
        final String uri=w.getUrl();
        if(!web(uri))return;
        final int nav=navigation.getOrDefault(id,0);
        final long number=++frame;
        int width=Math.min(420,w.getWidth());
        float factor=(float)width/w.getWidth();
        int height=Math.max(1,Math.min(530,Math.round(w.getHeight()*factor)));
        final Bitmap image=Bitmap.createBitmap(width,height,Bitmap.Config.ARGB_8888);
        Canvas canvas=new Canvas(image);
        canvas.scale(factor,factor);
        canvas.translate(-w.getScrollX(),-w.getScrollY());
        try{w.draw(canvas);}catch(RuntimeException ex){image.recycle();return;}
        encoder.execute(()->{
            java.io.ByteArrayOutputStream data=new java.io.ByteArrayOutputStream();
            try{
                if(!image.compress(Bitmap.CompressFormat.JPEG,72,data)||data.size()>190000)return;
            }finally{image.recycle();}
            String encoded=android.util.Base64.encodeToString(data.toByteArray(),android.util.Base64.NO_WRAP);
            runOnUiThread(()->{
                if(pages.get(id)!=w||navigation.getOrDefault(id,0)!=nav||!uri.equals(w.getUrl()))return;
                try{send("preview",new JSONObject().put("tabId",id).put("uri",uri)
                    .put("frame",number).put("image","data:image/jpeg;base64,"+encoded));}
                catch(JSONException ignored){}
            });
        });
    }
    @Override protected void onNewIntent(Intent incoming){
        super.onNewIntent(incoming);
        if(!Intent.ACTION_VIEW.equals(incoming.getAction())||!web(incoming.getDataString()))return;
        if(!shellReady)pendingLink=incoming.getDataString();
        else try{send("popup",new JSONObject().put("uri",incoming.getDataString()));}catch(JSONException ignored){}
    }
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
        if(state==null && Intent.ACTION_VIEW.equals(getIntent().getAction()) && web(getIntent().getDataString()))
            pendingLink=getIntent().getDataString();
        if(Build.VERSION.SDK_INT>=33)
            getOnBackInvokedDispatcher().registerOnBackInvokedCallback(
                android.window.OnBackInvokedDispatcher.PRIORITY_DEFAULT,this::handleBack);
        account=new GlassAccount(this);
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
                    path.matches("/ui/(wall/)?[a-zA-Z0-9_-]+\\.(js|css|html|png|svg|webp)")){
                    String mime=path.endsWith(".js")?"application/javascript":path.endsWith(".css")?"text/css":
                        path.endsWith(".html")?"text/html":path.endsWith(".svg")?"image/svg+xml":
                        path.endsWith(".webp")?"image/webp":"image/png";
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
        Runnable snapshot=()->capture(id,w);
        if(id>0)w.setOnScrollChangeListener((v,x,y,oldX,oldY)->{
            w.removeCallbacks(snapshot);w.postDelayed(snapshot,380);
        });
        w.setWebViewClient(new WebViewClient(){
            @Override public boolean shouldOverrideUrlLoading(WebView v,WebResourceRequest r){return !web(r.getUrl().toString());}
            @Override public void onPageStarted(WebView v,String url,Bitmap icon){
                navigation.put(id,navigation.getOrDefault(id,0)+1);
                statuses.put(id,200);notifyPage(id,5,v,true);
            }
            @Override public void onReceivedError(WebView v,WebResourceRequest r,WebResourceError e){
                if(r.isForMainFrame() && pages.get(id)==v){
                    statuses.put(id,0);
                    try{send("error",new JSONObject().put("tabId",id).put("uri",r.getUrl().toString()));}
                    catch(JSONException ignored){}
                }
            }
            @Override public boolean onRenderProcessGone(WebView v,RenderProcessGoneDetail detail){
                if(pages.get(id)==v){
                    pages.remove(id);statuses.remove(id);stage.removeView(v);v.destroy();
                    try{send("discard",new JSONObject().put("tabId",id));}catch(JSONException ignored){}
                }
                return true;
            }
            @Override public void doUpdateVisitedHistory(WebView v,String uri,boolean reload){
                notifyPage(id,2,v,v.getProgress()<100);
            }
            @Override public void onPageFinished(WebView v,String url){
                notifyPage(id,6,v,false);
                if(id>0){v.removeCallbacks(snapshot);v.postDelayed(snapshot,300);}
            }
        });
        return w;
    }
    private void dispatch(JSONObject m)throws Exception {
        JSONObject a=m.getJSONObject("args");
        int id=a.optInt("tabId");
        WebView w=pages.get(id);
        switch(m.getString("message")){
            case "account":
                account.submit(a,result->runOnUiThread(()->send("accountResult",result)));break;
            case "scheme":{
                boolean light=a.optBoolean("light");
                int base=light?Color.rgb(249,247,255):Color.rgb(12,9,24);
                ((View)stage.getParent()).setBackgroundColor(base);
                ui.setBackgroundColor(base);
                if(Build.VERSION.SDK_INT>=30){
                    WindowInsetsController c=getWindow().getInsetsController();
                    int mask=WindowInsetsController.APPEARANCE_LIGHT_STATUS_BARS|WindowInsetsController.APPEARANCE_LIGHT_NAVIGATION_BARS;
                    if(c!=null)c.setSystemBarsAppearance(light?mask:0,mask);
                }else{
                    View decor=getWindow().getDecorView();
                    int mask=View.SYSTEM_UI_FLAG_LIGHT_STATUS_BAR|View.SYSTEM_UI_FLAG_LIGHT_NAVIGATION_BAR;
                    decor.setSystemUiVisibility((decor.getSystemUiVisibility()&~mask)|(light?mask:0));
                    getWindow().setStatusBarColor(base);getWindow().setNavigationBarColor(base);
                }
                break;
            }
            case "aiAccess":
                allowPage=a.optBoolean("enabled",false);accessEpoch++;break;
            case "readPage":
                if(!allowPage||id<=0||w==null||!web(w.getUrl())||!w.getUrl().equals(a.optString("uri")))break;
                final int epoch=accessEpoch,nav=navigation.getOrDefault(id,0);
                final String source=w.getUrl();
                final WebView target=w;
                target.evaluateJavascript("(()=>{const n=document.querySelector('article,main,[role=main]')||document.body;return (n?.innerText||'').trim().slice(0,12000)})()",result->{
                    if(!allowPage||epoch!=accessEpoch||pages.get(id)!=target||nav!=navigation.getOrDefault(id,0)||!source.equals(target.getUrl()))return;
                    try{
                        Object value=new JSONTokener(result==null?"null":result).nextValue();
                        send("pageText",new JSONObject().put("tabId",id).put("uri",source).put("token",a.optInt("token"))
                             .put("text",value instanceof String?(String)value:""));
                    }catch(JSONException ignored){}
                });break;
            case "ready":
                allowPage=false;accessEpoch++;
                shellReady=true;
                if(pendingLink!=null){send("popup",new JSONObject().put("uri",pendingLink));pendingLink=null;}
                break;
            case "share":
                if(id>0&&w!=null&&web(w.getUrl()))startActivity(Intent.createChooser(
                    new Intent(Intent.ACTION_SEND).setType("text/plain").putExtra(Intent.EXTRA_TEXT,w.getUrl()),"Поделиться"));
                break;
            case "1": case "10":
                String uri=id<0?assistant(id):a.optString("uri");
                if(id==0||id<-2||!web(uri))break;
                if(w==null)w=createPage(id);
                w.loadUrl(uri);break;
            case "3": if(w!=null&&w.canGoForward())w.goForward();break;
            case "4": if(w!=null&&w.canGoBack())w.goBack();break;
            case "7": if(w!=null)w.reload();break;
            case "8": if(w!=null){w.stopLoading();notifyPage(id,6,w,false);}break;
            case "13": navigation.remove(id);if(w!=null){pages.remove(id);statuses.remove(id);stage.removeView(w);w.destroy();}break;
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
                    v.setLayoutParams(p);
                    if(v.getVisibility()!=View.VISIBLE){v.setVisibility(View.VISIBLE);v.onResume();}
                    shown.add(key);
                }
                for(Map.Entry<Integer,WebView> entry:pages.entrySet())if(!shown.contains(entry.getKey()) && entry.getValue().getVisibility()==View.VISIBLE){
                    capture(entry.getKey(),entry.getValue());
                    entry.getValue().setVisibility(View.GONE);entry.getValue().onPause();
                }
                break;
        }
    }
    private void handleBack(){if(shellReady)send("systemBack",new JSONObject());else finish();}
    @Override public void onBackPressed(){handleBack();}
    @Override protected void onPause(){
        super.onPause();
        if(ui!=null)ui.onPause();
        for(WebView w:pages.values())if(w.getVisibility()==View.VISIBLE)w.onPause();
    }
    @Override protected void onResume(){
        super.onResume();
        if(ui!=null)ui.onResume();
        for(WebView w:pages.values())if(w.getVisibility()==View.VISIBLE)w.onResume();
    }
    @Override protected void onDestroy(){
        encoder.shutdown();account.close();
        if(chooser!=null){chooser.onReceiveValue(null);chooser=null;}
        stage.removeAllViews();
        for(WebView w:pages.values())w.destroy();
        pages.clear();
        ui.removeJavascriptInterface("GlassAndroid");ui.destroy();ui=null;
        super.onDestroy();
    }
}
