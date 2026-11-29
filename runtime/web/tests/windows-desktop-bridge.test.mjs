import assert from "node:assert/strict";
import test from "node:test";
import { readFile } from "node:fs/promises";
import { chromium } from "@playwright/test";

test("Windows bridge binds replies to the document, excludes frames and routes local attachments through navigation", async t => {
  const browser = await chromium.launch();
  t.after(() => browser.close());
  const context = await browser.newContext();
  const origin = "http://127.0.0.1:7111";
  const bridge = await readFile(new URL("../../../windows/LocalAIAgentClient/DesktopBridge.js", import.meta.url), "utf8");
  await context.addInitScript({content: `
    const channel = new EventTarget();
    window.chrome ??= {};
    window.chrome.webview = channel;
    window.sent = [];
    channel.postMessage = msg => {
      window.sent.push(msg);
      channel.dispatchEvent(new MessageEvent('message', {data:{...msg, documentId:'old', result:'wrong'}}));
      queueMicrotask(() => channel.dispatchEvent(new MessageEvent('message', {data:{...msg, result:'ok'}})));
    };
    ${bridge.replace("__ORIGIN__", JSON.stringify(origin))}
  `});
  await context.route("**/*", route => route.fulfill({contentType: "text/html", body:
    '<meta name="theme-color" content="#303030"><iframe src="/frame"></iframe><a download href="/api/file?download=1">file</a>'}));
  // Omit nested iframes in the child fixture.
  await context.route("**/frame", route => route.fulfill({contentType: "text/html", body:"<p>frame</p>"}));
  const page = await context.newPage();
  const errors = [];
  page.on("pageerror", error => errors.push(error.message));
  await page.goto(origin);
  assert.deepEqual(errors, []);
  assert.deepEqual(await page.evaluate(async () => {
    const api = window.MindFSDesktopApp;
    return [Object.isFrozen(api), api.platform, await api.copyText({text:"hello"}), typeof frames[0].MindFSDesktopApp,
      typeof api.getAppInfo, typeof api.openExternalURL, typeof api.saveBase64, typeof api.setChrome];
  }), [true, "windows", "ok", "undefined", "function", "function", "function", "function"]);
  assert.deepEqual(await page.evaluate(() => window.sent.map(m => [m.method, m.params])), [
    ["setChrome", {color:"#303030"}], ["copyText", {text:"hello"}],
  ]);
  assert.deepEqual(await page.evaluate(() => {
    const link = document.querySelector("a");
    link.addEventListener("click", e => e.preventDefault());
    link.click();
    return [link.hasAttribute("download"), link.target];
  }), [false, "_self"]);
  await page.goto("http://127.0.0.1:7112/");
  assert.equal(await page.evaluate(() => typeof window.MindFSDesktopApp), "undefined");
});
