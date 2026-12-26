package app.glass.browser;

import android.content.Context;
import android.content.SharedPreferences;
import android.security.keystore.KeyGenParameterSpec;
import android.security.keystore.KeyProperties;
import android.util.Base64;
import java.io.ByteArrayOutputStream;
import java.io.InputStream;
import java.io.OutputStream;
import java.net.URL;
import java.nio.charset.StandardCharsets;
import java.security.KeyStore;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import javax.crypto.Cipher;
import javax.crypto.KeyGenerator;
import javax.crypto.SecretKey;
import javax.crypto.spec.GCMParameterSpec;
import javax.net.ssl.HttpsURLConnection;
import org.json.JSONObject;

// Used only by the local shell. Never registered on a browsing WebView.
final class GlassAccount {
    private static final String ORIGIN="https://glass-browser.host67.com";
    private static final String ALIAS="glass.account.v1";
    private final ExecutorService queue=Executors.newSingleThreadExecutor();
    private final SharedPreferences store;
    interface Callback {void done(JSONObject result);}
    GlassAccount(Context ctx){store=ctx.getSharedPreferences("glass_session",Context.MODE_PRIVATE);}
    private SecretKey deviceKey() throws Exception {
        KeyStore ks=KeyStore.getInstance("AndroidKeyStore");ks.load(null);
        if(ks.containsAlias(ALIAS))return (SecretKey)ks.getKey(ALIAS,null);
        KeyGenerator g=KeyGenerator.getInstance(KeyProperties.KEY_ALGORITHM_AES,"AndroidKeyStore");
        g.init(new KeyGenParameterSpec.Builder(ALIAS,KeyProperties.PURPOSE_ENCRYPT|KeyProperties.PURPOSE_DECRYPT)
            .setKeySize(256).setBlockModes(KeyProperties.BLOCK_MODE_GCM)
            .setEncryptionPaddings(KeyProperties.ENCRYPTION_PADDING_NONE).build());
        return g.generateKey();
    }
    private JSONObject local(String action,JSONObject args)throws Exception{
        if(action.equals("forget")){
            if(!store.edit().clear().commit())throw new java.io.IOException();
            return new JSONObject();
        }
        Cipher c=Cipher.getInstance("AES/GCM/NoPadding");
        if(action.equals("remember")){
            byte[] data=args.getJSONObject("session").toString().getBytes(StandardCharsets.UTF_8);
            if(data.length>2048)throw new IllegalArgumentException();
            c.init(Cipher.ENCRYPT_MODE,deviceKey());
            if(!store.edit().putString("iv",Base64.encodeToString(c.getIV(),Base64.NO_WRAP))
               .putString("blob",Base64.encodeToString(c.doFinal(data),Base64.NO_WRAP)).commit())throw new java.io.IOException();
            return new JSONObject();
        }
        if(!store.contains("blob"))return new JSONObject();
        byte[] iv=Base64.decode(store.getString("iv",""),Base64.NO_WRAP);
        c.init(Cipher.DECRYPT_MODE,deviceKey(),new GCMParameterSpec(128,iv));
        return new JSONObject(new String(c.doFinal(Base64.decode(store.getString("blob",""),Base64.NO_WRAP)),StandardCharsets.UTF_8));
    }
    void submit(JSONObject a,Callback callback) {
        queue.execute(()->{
            JSONObject result=new JSONObject();HttpsURLConnection c=null;
            try{
                result.put("ticket",a.getInt("ticket"));
                String action=a.getString("action");
                if(action.equals("restore")||action.equals("remember")||action.equals("forget")){
                    result.put("data",local(action,a)).put("status",200);
                }else{
                    boolean sync=action.equals("pull")||action.equals("push")||action.equals("historyIndex");
                    if(!sync&&!action.equals("register")&&!action.equals("login")&&!action.equals("logout"))throw new IllegalArgumentException();
                    JSONObject body=a.getJSONObject("body");body.put("action",action);
                    byte[] data=body.toString().getBytes(StandardCharsets.UTF_8);
                    if(data.length>4000000)throw new IllegalArgumentException();
                    c=(HttpsURLConnection)new URL(ORIGIN+(sync?"/api/sync":"/api/account")).openConnection();
                    c.setRequestMethod("POST");c.setDoOutput(true);c.setInstanceFollowRedirects(false);
                    c.setUseCaches(false);c.setConnectTimeout(12000);c.setReadTimeout(30000);
                    c.setRequestProperty("Content-Type","application/json");
                    if(sync||action.equals("logout"))c.setRequestProperty("Authorization","Bearer "+a.getString("token"));
                    c.setFixedLengthStreamingMode(data.length);
                    try(OutputStream stream=c.getOutputStream()){stream.write(data);}
                    int status=c.getResponseCode();
                    if(status==200){
                        try(InputStream in=c.getInputStream();ByteArrayOutputStream out=new ByteArrayOutputStream()){
                            byte[] buf=new byte[16384];int n;
                            while((n=in.read(buf))!=-1){if(out.size()+n>4194304)throw new java.io.IOException();out.write(buf,0,n);}
                            result.put("data",new JSONObject(out.toString("UTF-8")));
                        }
                    }
                    result.put("status",status);
                }
            }catch(Exception e){try{result.put("status",0);}catch(Exception ignored){}}
            finally{if(c!=null)c.disconnect();}
            callback.done(result);
        });
    }
    void close(){queue.shutdown();}
}

