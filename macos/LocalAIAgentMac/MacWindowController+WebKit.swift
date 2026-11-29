import AppKit
import WebKit

extension MacWindowController: WKUIDelegate {
    func webView(_ webView: WKWebView, createWebViewWith configuration: WKWebViewConfiguration,
                 for action: WKNavigationAction, windowFeatures: WKWindowFeatures) -> WKWebView? {
        let url = action.request.url ?? URL(string: "about:blank")!
        guard webView === self.webView, !page.interceptRelayURL(url) else { return nil }
        switch page.policy(url) {
        case .external: NSWorkspace.shared.open(url); return nil
        case .cancel: return nil
        case .allow:
            guard let appDelegate else { return nil }
            let child = MacWindowController(mode: mode, directory: descriptorDirectory,
                                            profiles: profiles, popupConfiguration: configuration, localDescriptor: local?.descriptor)
            child.page.node = page.node
            child.page.relayAccount = page.relayAccount
            child.relayParent = relayParent ?? self
            appDelegate.present(child)
            return child.webView
        }
    }

    func webViewDidClose(_ webView: WKWebView) { if isPopup { close() } }

    func webView(_ webView: WKWebView, runOpenPanelWith parameters: WKOpenPanelParameters,
                 initiatedByFrame frame: WKFrameInfo, completionHandler: @escaping ([URL]?) -> Void) {
        guard let window else { completionHandler(nil); return }
        let panel = NSOpenPanel()
        panel.allowsMultipleSelection = parameters.allowsMultipleSelection
        panel.canChooseDirectories = parameters.allowsDirectories
        panel.canChooseFiles = !parameters.allowsDirectories
        panel.beginSheetModal(for: window) { completionHandler($0 == .OK ? panel.urls : nil) }
    }

    func webView(_ webView: WKWebView, runJavaScriptAlertPanelWithMessage message: String,
                 initiatedByFrame frame: WKFrameInfo, completionHandler: @escaping () -> Void) {
        presentDialog(message, from: frame) { alert in
            alert.addButton(withTitle: "好")
        } completion: { _ in completionHandler() }
    }

    func webView(_ webView: WKWebView, runJavaScriptConfirmPanelWithMessage message: String,
                 initiatedByFrame frame: WKFrameInfo, completionHandler: @escaping (Bool) -> Void) {
        presentDialog(message, from: frame, configure: addConfirmButtons) { completionHandler($0 == .alertFirstButtonReturn) }
    }

    func webView(_ webView: WKWebView, runJavaScriptTextInputPanelWithPrompt prompt: String, defaultText: String?,
                 initiatedByFrame frame: WKFrameInfo, completionHandler: @escaping (String?) -> Void) {
        let input = NSTextField(string: defaultText ?? "")
        input.frame.size.width = 280
        presentDialog(prompt, from: frame) { alert in
            addConfirmButtons(alert)
            alert.accessoryView = input
            alert.window.initialFirstResponder = input
        } completion: { completionHandler($0 == .alertFirstButtonReturn ? input.stringValue : nil) }
    }

    private func addConfirmButtons(_ alert: NSAlert) {
        alert.addButton(withTitle: "确定")
        alert.addButton(withTitle: "取消")
    }

    private func presentDialog(_ message: String, from frame: WKFrameInfo, configure: (NSAlert) -> Void,
                               completion: @escaping (NSApplication.ModalResponse) -> Void) {
        guard let window else { completion(.abort); return }
        let alert = NSAlert()
        alert.messageText = frame.securityOrigin.host
        alert.informativeText = message
        configure(alert)
        alert.beginSheetModal(for: window, completionHandler: completion)
    }
}
