(() => {
  if (window !== window.top || location.origin !== __ORIGIN__) return;
  const port = window.chrome.webview;
  const pending = new Map();
  const documentId = Array.from(crypto.getRandomValues(new Uint32Array(4))).join('-');
  let next = 0;
  function call(method, params = {}) {
    return new Promise((resolve, reject) => {
      const id = ++next;
      pending.set(id, {resolve, reject});
      port.postMessage({ documentId, id, method, params });
    });
  }
  port.addEventListener('message', ({data}) => {
    if (data.documentId !== documentId || !pending.has(data.id)) return;
    const {resolve, reject} = pending.get(data.id);
    pending.delete(data.id);
    if (data.error) reject(new Error(data.error)); else resolve(data.result);
  });
  const bridge = { platform: 'windows', call };
  for (const name of ['getAppInfo', 'openExternalURL', 'copyText', 'saveBase64', 'setChrome'])
    bridge[name] = params => call(name, params);
  Object.defineProperty(window, 'MindFSDesktopApp', {value: Object.freeze(bridge)});
  // The backend supplies Content-Disposition. A normal navigation exposes a 401
  // to the local session handler before WebView2 starts saving the attachment.
  if (location.protocol === 'http:') {
    document.addEventListener('click', event => {
      const link = event.target.closest?.('a[download][href]');
      if (!link) return;
      const url = new URL(link.href);
      if (url.origin === location.origin && url.pathname.endsWith('/api/file') && url.searchParams.get('download') === '1') {
        link.removeAttribute('download');
        link.target = '_self';
      }
    }, true);
  }
  document.addEventListener('DOMContentLoaded', () => {
    let last;
    const report = () => {
      const color = document.querySelector('meta[name="theme-color"]')?.content;
      if (color && color !== last) { last = color; call('setChrome', {color}).catch(() => {}); }
    };
    report();
    new MutationObserver(report).observe(document.head, {childList:true, subtree:true, attributes:true, attributeFilter:['content','name']});
  });
})();
