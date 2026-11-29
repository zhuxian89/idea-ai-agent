import AppKit
import WebKit

/// Each window keeps the local and Relay documents alive independently.
@MainActor
final class MacModePage: NSObject, WKNavigationDelegate, WKHTTPCookieStoreObserver {
    let mode: ConnectionMode
    let webView: WKWebView
    weak var owner: MacWindowController?
    private var observesSession = false
    var node: RelayNode?
    var relayAccount: RelayAccount?
    var pendingRelayTarget: URL?
    var local: LocalConnection?
    var origin: BridgeOrigin { BridgeOrigin(mode: mode, local: local?.descriptor.origin) }
    var state: ConnectionState = .connecting
    var requestedURL: URL?
    var expectedNavigation: WKNavigation?
    var pendingUnauthorizedURL: URL?
    var navigationStatus: Int?
    var theme = ThemeColor.initial

    var visibleOwner: MacWindowController? { owner?.webView === webView ? owner : nil }

    init(mode: ConnectionMode, dataStore: WKWebsiteDataStore, popup: WKWebViewConfiguration? = nil) {
        self.mode = mode
        let configuration = popup ?? WKWebViewConfiguration()
        if mode == .relay {
            configuration.applicationNameForUserAgent = "LocalAIAgentApp/\(MacBridge.version)"
        }
        if popup == nil {
            configuration.websiteDataStore = dataStore
            configuration.userContentController.addScriptMessageHandler(MacBridge(), contentWorld: .page, name: MacBridge.name)
            configuration.userContentController.addUserScript(WKUserScript(source: MacBridge.script, injectionTime: .atDocumentStart, forMainFrameOnly: true))
        }
        webView = WKWebView(frame: .zero, configuration: configuration)
        super.init()
        webView.navigationDelegate = self
    }

    deinit {
        if observesSession {
            MainActor.assumeIsolated { webView.configuration.websiteDataStore.httpCookieStore.remove(self) }
        }
    }

    func bind(to node: RelayNode, account: RelayAccount) {
        self.node = node
        relayAccount = account
        let source = """
            for (const event of ['input', 'change', 'paste', 'drop']) {
                addEventListener(event, () => sessionStorage.setItem('mac.relay.edited', '1'), {capture:true, once:true});
            }
            """
        webView.configuration.userContentController.addUserScript(WKUserScript(source: source, injectionTime: .atDocumentStart,
                                                                               forMainFrameOnly: true, in: .defaultClient))
        observesSession = true
        webView.configuration.websiteDataStore.httpCookieStore.add(self)
    }

    func cookiesDidChange(in cookieStore: WKHTTPCookieStore) {
        guard let account = relayAccount, let profiles = owner?.profiles else { return }
        Task {
            if let cookie = await RelayProfiles.session(in: webView.configuration.websiteDataStore) {
                do { try await profiles.renew(cookie, for: account) }
                catch { NSLog("Relay session renewal: %@", error.localizedDescription) }
            }
        }
    }

    func interceptRelayURL(_ url: URL) -> Bool {
        guard mode == .relay, NavigationPolicy.sameOrigin(url) else { return false }
        let destination = RelayNode.id(in: url)
        guard node?.id != destination else { return false }
        if let owner = visibleOwner { owner.routeRelayURL(url, from: self) }
        else if node != nil && url.path == "/login" { state = .disconnected }
        return true
    }

    func policy(_ url: URL) -> NavigationDecision {
        guard let base = origin.url else { return .cancel }
        return NavigationPolicy.decide(url: url, mainFrame: true, linkActivated: true, relay: base)
    }

    func webView(_ webView: WKWebView, decidePolicyFor action: WKNavigationAction,
                 decisionHandler: @escaping (WKNavigationActionPolicy) -> Void) {
        guard action.targetFrame?.isMainFrame == true, let url = action.request.url else {
            decisionHandler(.allow)
            return
        }
        if interceptRelayURL(url) { decisionHandler(.cancel); return }
        switch policy(url) {
        case .allow:
            if action.shouldPerformDownload {
                decisionHandler(visibleOwner == nil ? .cancel : .download)
                visibleOwner?.navigationBecameDownload()
            } else {
                requestedURL = url
                decisionHandler(.allow)
            }
        case .external:
            decisionHandler(.cancel)
            if let owner = visibleOwner {
                NSWorkspace.shared.open(url)
                if owner.isPopup, webView.url == nil || webView.url?.scheme == "about" { owner.close() }
            }
        case .cancel: decisionHandler(.cancel)
        }
    }

    /// The URL a local backend refused with `401` because the session cookie is stale, if `response` is such a refusal.
    func rejectedURL(_ response: URLResponse?) -> URL? {
        guard mode == .local, let http = response as? HTTPURLResponse, http.statusCode == 401, let url = http.url,
              local?.descriptor.origin.contains(url) == true else { return nil }
        return url
    }

    func recoverSession(failedURL: URL) {
        state = .disconnected
        if let owner = visibleOwner {
            owner.recoverLocalSession(failedURL: failedURL)
        } else {
            pendingUnauthorizedURL = failedURL
        }
    }

    func webView(_ webView: WKWebView, decidePolicyFor response: WKNavigationResponse,
                 decisionHandler: @escaping (WKNavigationResponsePolicy) -> Void) {
        guard response.isForMainFrame else { decisionHandler(.allow); return }
        let http = response.response as? HTTPURLResponse
        navigationStatus = http?.statusCode
        if let url = rejectedURL(response.response) {
            expectedNavigation = nil
            decisionHandler(.cancel)
            recoverSession(failedURL: requestedURL ?? url)
            return
        }
        if let url = http?.url, interceptRelayURL(url) {
            decisionHandler(.cancel)
            return
        }
        let disposition = http?.value(forHTTPHeaderField: "Content-Disposition") ?? ""
        let attachment = disposition.split(separator: ";").first?.trimmingCharacters(in: .whitespaces).lowercased() == "attachment"
        if attachment || !response.canShowMIMEType {
            decisionHandler(visibleOwner == nil ? .cancel : .download)
            visibleOwner?.navigationBecameDownload()
        } else {
            decisionHandler(.allow)
        }
    }

    func webView(_ webView: WKWebView, didStartProvisionalNavigation navigation: WKNavigation!) {
        expectedNavigation = navigation
        navigationStatus = nil
        if state != .installing && state != .starting {
            state = .connecting
            visibleOwner?.updateModeAndStatusUI()
        }
    }

    var finishedState: ConnectionState {
        if mode == .relay, let status = navigationStatus, status >= 400 { return .disconnected }
        return .connected
    }

    func webView(_ webView: WKWebView, didFinish navigation: WKNavigation!) {
        guard navigation === expectedNavigation else { return }
        if let owner = visibleOwner {
            owner.navigationFinished(navigation)
        } else if mode == .relay || local?.step == .ready {
            state = finishedState
        }
    }

    func webView(_ webView: WKWebView, didFailProvisionalNavigation navigation: WKNavigation!, withError error: Error) {
        failed(navigation, error)
    }

    func webView(_ webView: WKWebView, didFail navigation: WKNavigation!, withError error: Error) {
        failed(navigation, error)
    }

    private func failed(_ navigation: WKNavigation?, _ error: Error) {
        guard navigation === expectedNavigation, (error as NSError).code != NSURLErrorCancelled else { return }
        state = .disconnected
        visibleOwner?.showNavigationFailure()
    }

    func webViewWebContentProcessDidTerminate(_ webView: WKWebView) {
        requestedURL = webView.backForwardList.currentItem?.url ?? requestedURL
        state = .disconnected
        visibleOwner?.showNavigationFailure()
    }

    func webView(_ webView: WKWebView, navigationAction: WKNavigationAction, didBecome download: WKDownload) { owner?.downloads.receive(download) }
    func webView(_ webView: WKWebView, navigationResponse: WKNavigationResponse, didBecome download: WKDownload) { owner?.downloads.receive(download) }
}
