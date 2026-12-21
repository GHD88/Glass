import UIKit
import WebKit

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
    private let index = Bundle.main.url(forResource: "index", withExtension: "html", subdirectory: "ui")!
    private let shell = WKWebView(frame: .zero)
    private var pages: [Int: WKWebView] = [:]
    private var observations: [Int: [NSKeyValueObservation]] = [:]
    private var records: [Int: Int] = [:]
    private var frames: [[String: Int]] = []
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
        shell.frame = view.safeAreaLayoutGuide.layoutFrame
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
        return w
    }
    private func layout() {
        let scale = view.window?.screen.scale ?? UIScreen.main.scale
        for (id,page) in pages {
            guard let r = frames.first(where: { $0["id"] == id }) else {
                page.isHidden = true
                continue
            }
            func pts(_ name: String) -> CGFloat { CGFloat(r[name] ?? 0) / scale }
            page.frame = CGRect(x:shell.frame.minX + pts("x"), y:shell.frame.minY + pts("y"),
                                width:pts("w"), height:pts("h")).intersection(shell.frame)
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
        update(webView,5)
    }
    func webView(_ webView: WKWebView, decidePolicyFor response: WKNavigationResponse,
                 decisionHandler: @escaping (WKNavigationResponsePolicy) -> Void) {
        if response.isForMainFrame, let id = pages.first(where: { $0.value === webView })?.key {
            records[id] = (response.response as? HTTPURLResponse)?.statusCode ?? 0
        }
        decisionHandler(.allow)
    }
    func webView(_ webView: WKWebView, didFinish navigation: WKNavigation!) { update(webView,6) }
    private func failed(_ page: WKWebView, _ error: Error) {
        guard (error as NSError).code != NSURLErrorCancelled else { return }
        update(page,6)
        send("error",["detail":error.localizedDescription])
    }
    func webView(_ webView: WKWebView, didFail navigation: WKNavigation!, withError error: Error) {
        failed(webView,error)
    }
    func webView(_ webView: WKWebView, didFailProvisionalNavigation navigation: WKNavigation!, withError error: Error) {
        failed(webView,error)
    }
    func webViewWebContentProcessDidTerminate(_ webView: WKWebView) { webView.reload() }
}
