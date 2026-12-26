import UIKit
import WebKit
import Security

// Only the local, main-frame Glass shell can reach this transport.
private final class AccountRedirects: NSObject, URLSessionTaskDelegate {
    func urlSession(_ session: URLSession, task: URLSessionTask, willPerformHTTPRedirection response: HTTPURLResponse,
                    newRequest request: URLRequest, completionHandler: @escaping (URLRequest?) -> Void) {
        completionHandler(nil)
    }
}
private final class GlassAccount {
    private let network = URLSession(configuration: .ephemeral, delegate: AccountRedirects(), delegateQueue: nil)
    private let queue = DispatchQueue(label: "glass.account.store")
    private func local(_ action:String, _ args:[String:Any]) -> [String:Any]? {
        var query:[String:Any] = [kSecClass as String:kSecClassGenericPassword,
            kSecAttrService as String:"app.glass.browser", kSecAttrAccount as String:"glass.session.v1"]
        if action == "forget" {
            let code = SecItemDelete(query as CFDictionary)
            return code == errSecSuccess || code == errSecItemNotFound ? [:] : nil
        }
        if action == "remember" {
            guard let obj = args["session"] as? [String:Any], let bytes = try? JSONSerialization.data(withJSONObject: obj), bytes.count < 2048 else {return nil}
            let values:[String:Any] = [kSecValueData as String:bytes, kSecAttrAccessible as String:kSecAttrAccessibleWhenUnlockedThisDeviceOnly]
            let status = SecItemUpdate(query as CFDictionary, values as CFDictionary)
            if status != errSecItemNotFound {return status == errSecSuccess ? [:] : nil}
            query.merge(values) { _,new in new }
            return SecItemAdd(query as CFDictionary,nil) == errSecSuccess ? [:] : nil
        }
        query[kSecReturnData as String] = true
        var item:CFTypeRef?
        let status = SecItemCopyMatching(query as CFDictionary,&item)
        if status == errSecItemNotFound {return [:]}
        guard status == errSecSuccess, let bytes = item as? Data else {return nil}
        return (try? JSONSerialization.jsonObject(with: bytes)) as? [String:Any]
    }
    func submit(_ args:[String:Any], done:@escaping ([String:Any])->Void) {
        guard let action=args["action"] as? String,let ticket=args["ticket"] as? Int else {return}
        let finish:(Int,[String:Any])->Void = { status,data in
            DispatchQueue.main.async {done(["ticket":ticket,"data":data,"status":status])}
        }
        if ["remember","forget","restore"].contains(action) {
            queue.async {
                let item = self.local(action,args)
                finish(item == nil ? 0 : 200,item ?? [:])
            }
            return
        }
        let sync = ["pull","push","historyIndex"].contains(action)
        guard sync || ["register","login","logout"].contains(action),
              var body = args["body"] as? [String:Any] else {finish(400,[:]);return}
        body["action"]=action
        guard let payload=try? JSONSerialization.data(withJSONObject:body),payload.count<=4000000 else {finish(413,[:]);return}
        let path = sync ? "/api/sync" : "/api/account"
        var request = URLRequest(url:URL(string:"https://glass-browser.host67.com"+path)!,cachePolicy:.reloadIgnoringLocalCacheData,timeoutInterval:42)
        request.httpMethod="POST"
        request.httpBody=payload
        request.httpShouldHandleCookies=false
        request.setValue("application/json",forHTTPHeaderField:"Content-Type")
        if sync || action=="logout" {
            guard let token=args["token"] as? String else {finish(401,[:]);return}
            request.setValue("Bearer "+token,forHTTPHeaderField:"Authorization")
        }
        network.dataTask(with:request) { data,response,_ in
            let status=(response as? HTTPURLResponse)?.statusCode ?? 0
            guard status==200 else {finish(status,[:]);return}
            guard let bytes=data, bytes.count<=4194304,
                let parsed=(try? JSONSerialization.jsonObject(with:bytes)) as? [String:Any] else {finish(0,[:]);return}
            finish(200,parsed)
        }.resume()
    }
    deinit {network.invalidateAndCancel()}
}

@main
final class GlassApp: UIResponder, UIApplicationDelegate {
    var window: UIWindow?
    func application(_ application: UIApplication, didFinishLaunchingWithOptions options: [UIApplication.LaunchOptionsKey: Any]?) -> Bool {
        let w = UIWindow(frame: UIScreen.main.bounds)
        w.rootViewController = Browser()
        w.overrideUserInterfaceStyle = .dark
        w.makeKeyAndVisible()
        window = w
        return true
    }
}

final class Browser: UIViewController, WKNavigationDelegate, WKUIDelegate, WKScriptMessageHandler {
    private let index = Bundle.main.url(forResource: "index", withExtension: "html", subdirectory: "mobile")!
    private let shell = WKWebView(frame: .zero)
    private var pages: [Int: WKWebView] = [:]
    private var observations: [Int: [NSKeyValueObservation]] = [:]
    private var records: [Int: Int] = [:]
    private var allowPage = false
    private var accessEpoch = 0
    private var navigationID: [Int: Int] = [:]
    private var frameNumber = 0
    private var scheduled: [Int:DispatchWorkItem] = [:]
    private var frames: [[String: Int]] = []
    private let account = GlassAccount()
    private var daylight = false
    override var preferredStatusBarStyle:UIStatusBarStyle {daylight ? .darkContent : .lightContent}
    private let base = UIColor(red: 0.045, green: 0.033, blue: 0.093, alpha: 1)

    override func viewDidLoad() {
        super.viewDidLoad()
        view.backgroundColor = base
        shell.isOpaque = false
        shell.backgroundColor = base
        shell.scrollView.contentInsetAdjustmentBehavior = .never
        shell.scrollView.bounces = false
        shell.scrollView.isScrollEnabled = false
        shell.navigationDelegate = self
        shell.uiDelegate = self
        shell.configuration.userContentController.add(self, name: "glass")
        view.addSubview(shell)
        shell.loadFileURL(index, allowingReadAccessTo: index.deletingLastPathComponent())
    }

    override func viewDidLayoutSubviews() {
        super.viewDidLayoutSubviews()
        let safe = view.safeAreaLayoutGuide.layoutFrame
        let keyboard = view.keyboardLayoutGuide.layoutFrame
        shell.frame = CGRect(x: safe.minX, y: safe.minY, width: safe.width,
                             height: max(0, min(safe.maxY, keyboard.minY) - safe.minY))
        layout()
    }

    private func allowed(_ u: URL?) -> Bool {
        guard let u = u, let scheme = u.scheme?.lowercased() else { return false }
        return ["https","http"].contains(scheme) && u.host != nil && u.user == nil && u.password == nil
    }
    private func assistant(_ id: Int) -> URL {
        URL(string: id == -1 ? "https://chatgpt.com/" : "https://gemini.google.com/app")!
    }
    private func send(_ message: Any, _ args: [String: Any]) {
        guard shell.url?.standardizedFileURL == index.standardizedFileURL else { return }
        let packet: [String:Any] = ["message":message, "args":args]
        shell.callAsyncJavaScript("if(window.receive) window.receive(data)", arguments: ["data":packet],
                                  in: nil, in: .page, completionHandler: nil)
    }

    private func update(_ w: WKWebView, _ event: Int) {
        guard let id = pages.first(where: { $0.value === w })?.key,
              let url = w.url, allowed(url) else { return }
        send(event, ["tabId":id, "uri":url.absoluteString, "title":w.title ?? "",
                     "canGoBack":w.canGoBack, "canGoForward":w.canGoForward,
                     "isLoading":event == 6 ? false : w.isLoading, "status":records[id] ?? 0])
    }
    private func makePage(_ id: Int) -> WKWebView {
        let config = WKWebViewConfiguration()
        config.allowsInlineMediaPlayback = true
        let w = WKWebView(frame: .zero, configuration: config)
        w.isHidden = true
        w.navigationDelegate = self
        w.uiDelegate = self
        w.allowsBackForwardNavigationGestures = true
        w.scrollView.contentInsetAdjustmentBehavior = .never
        view.addSubview(w)
        pages[id] = w
        observations[id] = [
            w.observe(\.title, options: [.new]) { [weak self] page,_ in self?.update(page,11) },
            w.observe(\.url, options: [.new]) { [weak self] page,_ in self?.update(page,2) }
        ]
        if id > 0 {
            observations[id]?.append(w.scrollView.observe(\.contentOffset, options: [.new]) { [weak self,weak w] _,_ in
                if let w = w { self?.schedulePreview(id,w) }
            })
        }
        return w
    }
    private func schedulePreview(_ id: Int, _ page: WKWebView) {
        guard id > 0, !page.isHidden, !page.isLoading else { return }
        scheduled[id]?.cancel()
        let task = DispatchWorkItem { [weak self,weak page] in
            guard let self = self, let page = page, self.pages[id] === page else {return}
            self.capture(id,page)
        }
        scheduled[id] = task
        DispatchQueue.main.asyncAfter(deadline:.now()+0.35,execute:task)
    }
    private func capture(_ id: Int, _ page: WKWebView) {
        scheduled.removeValue(forKey:id)?.cancel()
        guard id > 0, !page.isHidden, !page.isLoading, page.bounds.width > 8, page.bounds.height > 8,
              let url = page.url, allowed(url), (records[id] ?? 0) > 0 else { return }
        let config = WKSnapshotConfiguration()
        config.afterScreenUpdates = false
        config.rect = CGRect(x:0,y:0,width:page.bounds.width,height:min(page.bounds.height,page.bounds.width*1.26))
        let scale = view.window?.screen.scale ?? UIScreen.main.scale
        config.snapshotWidth = NSNumber(value:Double(min(page.bounds.width,420 / scale)))
        frameNumber += 1
        let number = frameNumber, epoch = navigationID[id]
        page.takeSnapshot(with:config) { [weak self,weak page] image,_ in
            guard let self = self, let page = page, self.pages[id] === page,
                  self.navigationID[id] == epoch, page.url == url,
                  let data = image?.jpegData(compressionQuality:0.72), data.count <= 190000 else { return }
            self.send("preview",["tabId":id,"uri":url.absoluteString,"frame":number,
                                 "image":"data:image/jpeg;base64,"+data.base64EncodedString()])
        }
    }
    private func layout() {
        let scale = view.window?.screen.scale ?? UIScreen.main.scale
        for (id,page) in pages {
            guard let r = frames.first(where: { $0["id"] == id }) else {
                if !page.isHidden { capture(id,page) }
                page.isHidden = true
                continue
            }
            func pts(_ name: String) -> CGFloat { CGFloat(r[name] ?? 0) / scale }
            let rect = CGRect(x:shell.frame.minX + pts("x"), y:shell.frame.minY + pts("y"),
                              width:pts("w"), height:pts("h")).intersection(shell.frame)
            guard !rect.isNull, !rect.isEmpty else {page.isHidden = true; continue}
            page.frame = rect
            page.isHidden = false
        }
    }

    func userContentController(_ userContentController: WKUserContentController, didReceive message: WKScriptMessage) {
        guard message.webView === shell, message.frameInfo.isMainFrame,
              shell.url?.standardizedFileURL == index.standardizedFileURL,
              let packet = message.body as? [String:Any], let command = packet["message"],
              let a = packet["args"] as? [String:Any] else { return }
        let id = a["tabId"] as? Int ?? 0
        let current = pages[id]
        switch String(describing:command) {
        case "account":
            account.submit(a) { [weak self] result in self?.send("accountResult",result) }
        case "scheme":
            daylight = (a["light"] as? Bool == true)
            view.window?.overrideUserInterfaceStyle = daylight ? .light : .dark
            let paper = UIColor(red:0.98,green:0.97,blue:1,alpha:1)
            view.backgroundColor = daylight ? paper : base
            shell.backgroundColor = view.backgroundColor
            setNeedsStatusBarAppearanceUpdate()
        case "aiAccess":
            allowPage = a["enabled"] as? Bool == true
            accessEpoch += 1
        case "readPage":
            guard allowPage, id > 0, let web = current, let source = a["uri"] as? String,
                  let token = a["token"] as? Int, allowed(web.url), web.url?.absoluteString == source else { return }
            let epoch = accessEpoch, nav = navigationID[id]
            let script = "(()=>{const n=document.querySelector('article,main,[role=main]')||document.body;return (n?.innerText||'').trim().slice(0,12000)})()"
            web.evaluateJavaScript(script, in: nil, in: .defaultClient) { [weak self,weak web] result in
                guard let self = self, let web = web, self.allowPage, self.accessEpoch == epoch,
                      self.navigationID[id] == nav, self.pages[id] === web, web.url?.absoluteString == source else {return}
                let text = (try? result.get()) as? String ?? ""
                self.send("pageText",["tabId":id, "uri":source, "token":token, "text":text])
            }
        case "10", "1":
            guard id != 0 && id >= -2 else { return }
            let target: URL? = id < 0 ? assistant(id) : URL(string: (a["uri"] as? String) ?? "")
            guard let target = target, allowed(target) else { return }
            let page = current ?? makePage(id)
            page.load(URLRequest(url:target))
        case "3": current?.goForward()
        case "4": current?.goBack()
        case "7": current?.reload()
        case "8": current?.stopLoading(); if let w = current { update(w,6) }
        case "13":
            scheduled.removeValue(forKey:id)?.cancel()
            navigationID[id] = nil
            observations[id] = nil
            current?.stopLoading()
            current?.removeFromSuperview()
            pages[id] = nil
            records[id] = nil
        case "layout":
            frames = a["rects"] as? [[String:Int]] ?? []
            layout()
        case "copy":
            if let text = a["text"] as? String { UIPasteboard.general.string = text }
        case "share":
            guard id > 0, let url = current?.url, allowed(url), presentedViewController == nil else { return }
            let share = UIActivityViewController(activityItems: [url], applicationActivities: nil)
            share.popoverPresentationController?.sourceView = shell
            share.popoverPresentationController?.sourceRect = CGRect(x:shell.bounds.midX, y:shell.bounds.maxY, width:1, height:1)
            present(share, animated:true)
        case "external":
            if [-1,-2].contains(id) { UIApplication.shared.open(assistant(id)) }
        default: break
        }
    }

    func webView(_ webView: WKWebView, decidePolicyFor action: WKNavigationAction,
                 decisionHandler: @escaping (WKNavigationActionPolicy) -> Void) {
        let url = action.request.url
        if webView === shell {
            decisionHandler(url?.standardizedFileURL == index.standardizedFileURL ? .allow : .cancel)
        } else if action.targetFrame == nil {
            if action.navigationType == .linkActivated, let url = url, allowed(url) {
                send("popup",["uri":url.absoluteString])
            }
            decisionHandler(.cancel)
        } else {
            decisionHandler(action.targetFrame?.isMainFrame == false || allowed(url) ? .allow : .cancel)
        }
    }
    func webView(_ webView: WKWebView, didStartProvisionalNavigation navigation: WKNavigation!) {
        if let id = pages.first(where: { $0.value === webView })?.key { navigationID[id,default:0] += 1 }
        update(webView,5)
    }
    func webView(_ webView: WKWebView, decidePolicyFor response: WKNavigationResponse,
                 decisionHandler: @escaping (WKNavigationResponsePolicy) -> Void) {
        if response.isForMainFrame, let id = pages.first(where: { $0.value === webView })?.key {
            records[id] = (response.response as? HTTPURLResponse)?.statusCode ?? 0
        }
        decisionHandler(.allow)
    }
    func webView(_ webView: WKWebView, didFinish navigation: WKNavigation!) {
        update(webView,6)
        if let id = pages.first(where: { $0.value === webView })?.key { schedulePreview(id,webView) }
    }
    private func failed(_ page: WKWebView, _ error: Error) {
        guard (error as NSError).code != NSURLErrorCancelled else { return }
        guard let id = pages.first(where: { $0.value === page })?.key else { return }
        records[id] = 0
        send("error",["tabId":id, "detail":error.localizedDescription])
    }
    func webView(_ webView: WKWebView, didFail navigation: WKNavigation!, withError error: Error) {
        failed(webView,error)
    }
    func webView(_ webView: WKWebView, didFailProvisionalNavigation navigation: WKNavigation!, withError error: Error) {
        failed(webView,error)
    }
    func webViewWebContentProcessDidTerminate(_ webView: WKWebView) {
        if webView === shell {
            allowPage = false
            accessEpoch += 1
            navigationID.removeAll()
            scheduled.values.forEach { $0.cancel() }
            scheduled.removeAll()
            for page in pages.values { page.removeFromSuperview() }
            observations.removeAll()
            pages.removeAll()
            frames.removeAll()
            records.removeAll()
            shell.loadFileURL(index, allowingReadAccessTo:index.deletingLastPathComponent())
        } else if let id = pages.first(where: { $0.value === webView })?.key {
            scheduled.removeValue(forKey:id)?.cancel()
            observations[id] = nil
            pages[id] = nil
            records[id] = nil
            webView.removeFromSuperview()
            send("discard",["tabId":id])
        }
    }
}
