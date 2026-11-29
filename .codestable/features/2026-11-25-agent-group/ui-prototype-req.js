/* ===== 需求理解：快速模式 / 开大会 之前的可选对话 =====
 * 设计见 ui-design.md 5.7。这里只做原型：AI 的回复是按剧本写的，
 * 但问题没有固定选项，作者每一句都是自由输入。
 */
const REQ_SAMPLE = "大仓库里打开项目很慢，文件树半天出不来，想优化一下。";
const REQ_DEMO = [
  "大概 4 万多个文件，前端加后端的单仓库。刚打开项目就要等十几秒才出来。",
  "现在的展示顺序和接口返回的格式不能变，别的你看着改。",
  "在我常用的那个仓库里实际打开一次，三秒内能用就行，我自己用手感判断。",
];
const REQ_SECTIONS = [
  { key: "goal", title: "目标" },
  { key: "symptom", title: "现象与规模" },
  { key: "limits", title: "不能动的部分 / 约束" },
  { key: "done", title: "完成标准" },
];
/* 需求理解的对话模型不在新建页选择，用对话框自带的模型选择（和所有对话框一致） */
const reqSetup = {
  member: { agent: "claude", model: "claude-opus-4-6", effort: "high" },
};
const REQ_TARGETS = { quick: "快速模式", group: "开大会" };
let reqRun = null;
let reqTimer = null;
let reqDemoTimer = null;
let reqSeq = 0;

function reqAgentName(agent) {
  return { codex: "Codex", claude: "Claude", gemini: "Gemini" }[agent] || agent;
}

function reqAvatar() {
  return '<span class="g-avatar" data-agent="' + reqRun.member.agent + '" aria-hidden="true">' +
    escapeHtml(reqAgentName(reqRun.member.agent).slice(0, 2)) + '</span>';
}

function reqText(text) {
  return escapeHtml(text).replace(/\*\*(.+?)\*\*/g, "<strong>$1</strong>").replace(/\n/g, "<br>");
}

function reqQuote(text) {
  const t = text.replace(/\s+/g, " ").trim();
  return t.length > 34 ? t.slice(0, 34) + "…" : t;
}

function reqTitle(text) {
  const t = text.replace(/\s+/g, " ").replace(/[。.!！？?]+$/, "").trim();
  return t.length > 20 ? t.slice(0, 20) + "…" : t;
}

function reqUsers() {
  return reqRun.msgs.filter(m => m.kind === "user");
}

function reqLatestDoc() {
  return reqRun.docs[reqRun.docs.length - 1] || null;
}

function reqClearTimers() {
  clearTimeout(reqTimer);
  reqTimer = null;
  clearInterval(reqDemoTimer);
  reqDemoTimer = null;
}

/* ---- 新建：需求理解是快速模式和开大会的可选前置 ---- */
const REQ_HELP = "你直接写的话不一定够清楚，AI 也可能理解偏。选上后，开始前 AI 会先读项目、向你提问并复述它的理解，聊清楚、你确认后才生成一份「需求确认文档」，再用它开始。需求已经很具体时可以不选。";

function renderReqPrep(target) {
  const on = !!state.newRun.prep[target];
  return '<div class="req-opt' + (on ? " is-on" : "") + '">' +
    '<label class="req-opt-main" for="reqPrep-' + target + '">' +
    '<input type="checkbox" id="reqPrep-' + target + '" ' + (on ? "checked" : "") + ' onchange="setReqPrep(\'' + target + '\', this.checked)">' +
    '<span><strong>先做需求理解</strong>' +
    '<small>' + (on ? "开始前先和 AI 聊清楚要做什么，确认后再开始" + REQ_TARGETS[target] : "不选则直接开始" + REQ_TARGETS[target]) + '</small></span></label>' +
    '<details class="req-opt-help"><summary>这是什么？</summary><p>' + REQ_HELP + '</p></details></div>';
}

function setReqPrep(target, on) {
  state.newRun.prep[target] = on;
  render();
}

function startReqPrototype(text, target) {
  text = String(text || "").trim();
  if (!text) return;
  reqClearTimers();
  reqRun = {
    id: "req-" + String(++reqSeq).padStart(3, "0"),
    title: reqTitle(text),
    target,
    member: { ...reqSetup.member },
    msgs: [], docs: [], draft: "",
    busy: false, busyText: "", ready: false, asking: null, handed: [],
  };
  switchScene("req-chat");
  reqSend(text);
}

/* ---- 对话 ---- */
function reqSendDraft() {
  if (!reqRun) return;
  reqSend(reqRun.draft);
}

function reqSend(text) {
  text = String(text || "").trim();
  if (!reqRun || reqRun.busy) return;
  if (!text) { $("abInput")?.focus(); return; }
  const first = reqRun.msgs.length === 0;
  const topic = first ? "goal" : (reqRun.asking || "extra");
  reqRun.asking = null;
  reqRun.msgs.push({ kind: "user", text, topic });
  reqRun.draft = "";
  reqRun.files = [];
  const doc = reqLatestDoc();
  if (doc) doc.stale = true;
  reqReply(reqUsers().length, text, !!doc);
  render();
}

function reqScript(n, text, afterDoc) {
  const q = reqQuote(text);
  if (afterDoc) {
    return { tools: [], ready: true, text: "收到，「" + q + "」我记下了。上一版文档里还没有这一句，点下面的「重新整理文档」，我会把它放进去。你也可以继续补充，攒几句再整理。" };
  }
  if (n === 1) return {
    asks: "symptom", tools: [
      { name: "read_file · AGENTS.md", out: "核对项目约束和与这件事相关的规范。" },
      { name: "search_code · 与需求相关的代码", out: "定位到相关的模块和调用位置，只读，不改任何文件。" },
    ],
    text: "我先读了 AGENTS.md，又找了和这件事相关的代码。你的描述我这样理解：**「" + q + "」**。\n\n有几处我拿不准，先问最关键的一件，免得猜错方向：现在实际是什么情况？比如影响多大、什么时候出现、你是怎么发现的。按你看到的说就行。",
  };
  if (n === 2) return {
    asks: "limits", tools: [
      { name: "read_file · 相关模块", out: "确认现有行为和已有测试覆盖到哪里。" },
    ],
    text: "记下了：「" + q + "」。\n\n我对照了一下现有代码，这个现象和现有实现有关，但我还没动手，也不确定这就是全部原因。\n\n再问一件和方案有关的事：**现在有哪些行为是你不希望因为这次改动而变的？** 比如对外的格式、展示方式、已有的操作习惯。没有也可以直接说没有。",
  };
  if (n === 3) return {
    asks: "done", tools: [],
    text: "明白，「" + q + "」我会当作不能动的约束写进去。\n\n最后一件：**怎么算做完了？** 你准备怎么验收，是凭手感，还是有个能说出口的标准，比如哪个场景、达到什么程度。说不出标准也没关系，告诉我你会怎么判断就行。",
  };
  if (n === 4) return {
    tools: [], ready: true,
    text: "好，目标、现象、约束、验收四块，我手上都有你的原话了。我觉得可以整理成需求确认文档。\n\n你还有想补充或纠正的，直接说。没有的话点右下角的「确认需求」，我来整理。",
  };
  return { tools: [], ready: true, text: "收到，「" + q + "」会放进文档的「后来补充」。还有别的吗？没有就点「确认需求」。" };
}

function reqReply(n, text, afterDoc) {
  const run = reqRun;
  const reply = reqScript(n, text, afterDoc);
  run.busy = true;
  run.busyText = reply.tools.length ? "正在读项目文件…" : "正在想…";
  clearTimeout(reqTimer);
  reqTimer = setTimeout(() => {
    if (reqRun !== run) return;
    run.msgs.push({ kind: "ai", text: reply.text, tools: reply.tools });
    run.asking = reply.asks || null;
    if (reply.ready) run.ready = true;
    run.busy = false;
    render();
  }, reply.tools.length ? 1500 : 900);
}

/* ---- 生成需求确认文档 ---- */
function reqBuildDoc(ver) {
  const users = reqUsers();
  const usedFiles = reqRun.msgs.some(m => m.kind === "ai" && m.tools && m.tools.length);
  const cite = text => "（出处：你的第 " + (users.findIndex(u => u.text === text) + 1) + " 句）";
  const parts = [
    "# 需求确认文档 · 第 " + ver + " 版", "",
    "> 由你和 " + reqAgentName(reqRun.member.agent) + " 的需求理解对话整理，共你的 " + users.length + " 句话。每一项保留你的原话和出处；没谈到的不替你补，列在「还没定的事项」。", "",
  ];
  let decided = 0;
  const open = [];
  REQ_SECTIONS.forEach(sec => {
    const hits = users.filter(u => u.topic === sec.key);
    if (!hits.length) { open.push(sec.title); return; }
    decided++;
    parts.push("## " + sec.title, "");
    hits.forEach(u => parts.push(u.text + " " + cite(u.text)));
    parts.push("");
  });
  const extras = users.filter(u => u.topic === "extra");
  if (extras.length) {
    decided++;
    parts.push("## 后来补充", "");
    extras.forEach(u => parts.push("- " + u.text + " " + cite(u.text)));
    parts.push("");
  }
  parts.push("## 还没定的事项", "");
  if (open.length) open.forEach(t => parts.push("- " + t + "：对话里还没谈到，需要你补充，或在实现时再问你"));
  else parts.push("- 暂无");
  parts.push("");
  if (usedFiles) parts.push("## 我读过的相关文件（仅供参考，不是决定）", "", "- AGENTS.md（项目约束）", "");
  return { body: parts.join("\n"), decided, open: open.length };
}

function reqConfirm() {
  if (!reqRun || reqRun.busy || !reqUsers().length) return;
  const regen = reqRun.docs.length > 0;
  const run = reqRun;
  run.msgs.push({ kind: "marker", text: regen ? "你要求重新整理文档" : "你确认了需求，开始整理文档" });
  run.busy = true;
  run.busyText = "正在整理需求确认文档…";
  run.ready = false;
  clearTimeout(reqTimer);
  render();
  reqTimer = setTimeout(() => {
    if (reqRun !== run) return;
    const ver = run.docs.length + 1;
    const built = reqBuildDoc(ver);
    const key = "req-doc-" + run.id + "-v" + ver;
    DOCS[key] = {
      name: "需求确认文档-v" + ver + ".md",
      path: ".mindfs/requirements/" + run.id + "/需求确认文档-v" + ver + ".md",
      body: built.body,
    };
    run.docs.push({ key, ver, decided: built.decided, open: built.open, stale: false, edited: false });
    run.msgs.push({ kind: "doc", ver });
    run.busy = false;
    render();
  }, 1500);
}

function reqEditDoc(value) {
  const doc = reqLatestDoc();
  if (!doc) return;
  DOCS[doc.key].body = value;
  doc.edited = true;
  const chip = $("reqEdited");
  if (chip) chip.hidden = false;
}

function reqKeepTalking() {
  const input = $("abInput");
  if (input) { input.focus(); input.scrollIntoView({ block: "nearest" }); }
}

/* ---- 交接 ---- */
/* 确认文档后直接用新建页上已配置好的模板开始，不再回到新建页 */
function reqHandoff(target) {
  const doc = reqLatestDoc();
  if (!doc) return;
  const body = DOCS[doc.key].body;
  const handoff = { key: doc.key, title: reqRun.title, from: "需求理解" };
  reqRun.target = target;
  if (target === "quick") {
    state.newRun.handoff = handoff;
    state.newRun.task = body;
    startQuickPrototype();
  } else {
    state.newRun.groupHandoff = handoff;
    groupSetup.topic = reqRun.title + "\n\n" + body;
    startGroupPrototype();
  }
}

function reqMarkHanded(label, scene) {
  if (!reqRun) return;
  reqRun.handed.push(label);
  reqRun.handedScene = scene;
  reqRun.handedTarget = scene === "group-chat" ? group : state.handoffQuickRun;
  reqRun.msgs.push({ kind: "marker", text: "已交给" + label + "开始运行，需求确认文档成为它的" + (label === "快速模式" ? "任务说明" : "会议议题"), go: scene });
}

/* ---- 渲染 ---- */
function reqStatus() {
  const run = reqRun;
  const doc = reqLatestDoc();
  if (run.busy) return { dot: "running", text: run.busyText };
  if (run.handed.length) return { dot: "", text: "已交给" + run.handed.join("、") };
  if (doc) return doc.stale ? { dot: "wait", text: "对话有新内容，文档还没更新" } : { dot: "wait", text: "需求确认文档已生成，等你确认后开始" + REQ_TARGETS[run.target] };
  if (run.ready) return { dot: "wait", text: "需求已基本清楚，你可以确认或继续补充" };
  return { dot: "wait", text: "等你回复" };
}

function renderReqFlow() {
  const run = reqRun;
  const names = ["聊需求", "确认需求", "开始" + REQ_TARGETS[run.target]];
  const current = run.handed.length ? 3 : run.docs.length ? 1 : 0;
  return '<ol class="g-flow" aria-label="需求理解进度">' + names.map((name, i) =>
    '<li class="' + (i < current ? "is-done" : i === current ? "is-now" : "") + '"' + (i === current ? ' aria-current="step"' : "") + '><i></i><span>' + name + '</span></li>').join("") + '</ol>';
}

function reqTargetScene() {
  if (!reqRun?.handedScene) return null;
  const target = reqRun.handedScene === "group-chat" ? group : state.handoffQuickRun;
  return reqRun.handedTarget === target ? reqRun.handedScene : null;
}

function reqHistoryButton(scene) {
  return reqTargetScene() === scene ? '<button type="button" class="btn-secondary" onclick="reqRun.historyTab=\'doc\';switchScene(\'req-chat\')">已确认需求</button>' : "";
}

function renderReqDocCard(doc) {
  if (reqRun.handed.length) {
    return '<section class="req-doc"><strong>需求确认文档 · 第 ' + doc.ver + ' 版</strong><textarea class="req-doc-body" aria-label="已确认需求正文" readonly>' + escapeHtml(DOCS[doc.key].body) + '</textarea></section>';
  }
  const stale = doc.stale;
  const body = DOCS[doc.key].body;
  return '<section class="req-doc' + (stale ? " is-stale" : "") + '" aria-label="需求确认文档">' +
    '<div class="req-doc-head"><strong>需求确认文档</strong><span class="group-muted">第 ' + doc.ver + ' 版 · 存于项目内</span>' +
    '<span class="g-chip g-ok">已谈定 ' + doc.decided + ' 项</span>' +
    (doc.open ? '<span class="g-chip g-warn">还没定 ' + doc.open + ' 项</span>' : "") +
    (stale ? '<span class="g-chip g-warn">对话里有新内容，文档还没更新</span>' : "") +
    '<span class="g-chip g-info" id="reqEdited"' + (doc.edited ? "" : " hidden") + '>你改过</span></div>' +
    '<textarea class="req-doc-body" id="reqDocBody" spellcheck="false" aria-label="需求确认文档正文，可直接修改" oninput="reqEditDoc(this.value)">' + escapeHtml(body) + '</textarea>' +
    '<div class="req-doc-foot"><span class="group-muted">' + (stale && doc.edited ? "你改过这一版。重新整理会生成新的一版，这一版仍可从对话里查看" : "可以直接改。交接出去的就是你现在看到的这一版") + '</span><span class="req-doc-links">' +
    '<button type="button" class="g-link" onclick="reqKeepTalking()">继续聊</button>' +
    '<button type="button" class="g-link' + (stale ? " is-strong" : "") + '" onclick="reqConfirm()">重新整理</button></span></div>' +
    '<div class="req-handoff"><span>用你在新建页配好的模板，文档成为' + (reqRun.target === "quick" ? "任务说明" : "会议议题") + '</span>' +
    '<button type="button" class="g-link" onclick="reqHandoff(\'' + (reqRun.target === "quick" ? "group" : "quick") + '\')">改为' + REQ_TARGETS[reqRun.target === "quick" ? "group" : "quick"] + '</button>' +
    '<button type="button" class="btn-primary" onclick="reqHandoff(\'' + reqRun.target + '\')">确认并开始' + REQ_TARGETS[reqRun.target] + '</button></div>' +
    '</section>';
}

function renderReqMessage(m) {
  if (m.kind === "user") {
    return '<article class="g-msg is-me"><div class="g-body"><div class="g-bubble">' + reqText(m.text) + '</div></div></article>';
  }
  if (m.kind === "ai") {
    const tools = (m.tools || []).map(t => '<details class="chat-tool"><summary><span>' + escapeHtml(t.name) + '</span><span>展开</span></summary><pre>' + escapeHtml(t.out) + '</pre></details>').join("");
    return '<article class="g-msg">' + reqAvatar() + '<div class="g-body"><div class="g-meta"><strong>' + escapeHtml(reqAgentName(reqRun.member.agent)) + '</strong><span>' + escapeHtml(reqRun.member.model) + ' · 只读</span></div>' +
      tools + '<div class="g-bubble">' + reqText(m.text) + '</div></div></article>';
  }
  if (m.kind === "marker") {
    return '<div class="g-marker"><span>' + escapeHtml(m.text) + '</span>' +
      (m.go ? '<div class="g-marker-files"><button type="button" class="g-link" onclick="switchScene(\'' + m.go + '\')">查看运行</button></div>' : "") + '</div>';
  }
  if (m.kind === "doc") {
    const doc = reqRun.docs.find(d => d.ver === m.ver);
    if (doc !== reqLatestDoc()) {
      return '<div class="g-marker"><span>需求确认文档 第 ' + doc.ver + ' 版（已被新版取代）</span><div class="g-marker-files"><button type="button" class="g-link" data-doc="' + escapeHtml(doc.key) + '" onclick="openDoc(this.dataset.doc)">查看</button></div></div>';
    }
    return '<div class="g-system">' + renderReqDocCard(doc) + '</div>';
  }
  return "";
}

function renderReqComposer() {
  const run = reqRun;
  const doc = reqLatestDoc();
  const noUser = !reqUsers().length;
  const confirmLabel = doc ? "重新整理文档" : "确认需求";
  const confirmOff = run.busy || noUser || (doc && !doc.stale);
  const confirmPrimary = !confirmOff && (doc ? doc.stale : run.ready) && !run.draft.trim();
  const placeholder = doc ? "想补充或纠正什么，直接说…" : "回答它的问题，或补充你的想法。Shift+Enter 换行…";
  return '<div class="actionbar"><div class="ab-box group-composer">' +
    '<textarea id="abInput" class="ab-input" aria-label="和需求理解模型对话" placeholder="' + placeholder + '" oninput="reqRun.draft=this.value; reqSyncButtons()" ' +
    'onkeydown="if(event.key===\'Enter\'&&!event.shiftKey&&!event.isComposing){event.preventDefault();reqSendDraft();}">' + escapeHtml(run.draft) + '</textarea>' +
    '<div class="ab-foot"><div class="ab-pills">' +
    '<label class="group-attachment-button" title="添加附件">' + groupIcon("clip", 17) + '<input type="file" id="reqAttachInput" multiple aria-label="添加附件" onchange="reqAttach(this)"></label>' +
    '<button type="button" class="pill-btn" onclick="openReqPicker()">' + escapeHtml(run.member.agent) + ' · ' + escapeHtml(run.member.model) + ' · ' + escapeHtml(run.member.effort) + ' ▾</button>' +
    '<span class="pill-btn" style="cursor:default;">只读</span>' +
    '<span class="group-muted" id="reqAttachNames">' + escapeHtml((run.files || []).join("、")) + '</span></div>' +
    '<div class="req-actions"><button type="button" id="reqConfirmBtn" class="' + (confirmPrimary ? "btn-primary" : "btn-secondary") + '" ' + (confirmOff ? "disabled" : "") + ' onclick="reqConfirm()">' + confirmLabel + '</button>' +
    '<button type="button" id="reqSendBtn" class="' + (confirmPrimary ? "btn-secondary" : "btn-primary") + '" ' + (run.busy ? "disabled" : "") + ' onclick="reqSendDraft()">发送</button></div></div></div></div>';
}

/* 输入时只切换按钮强调，不重绘整页，避免打断输入 */
function reqSyncButtons() {
  const run = reqRun, doc = reqLatestDoc();
  const c = $("reqConfirmBtn"), s = $("reqSendBtn");
  if (!c || !s) return;
  const off = c.disabled;
  const primary = !off && (doc ? doc.stale : run.ready) && !run.draft.trim();
  c.className = primary ? "btn-primary" : "btn-secondary";
  s.className = primary ? "btn-secondary" : "btn-primary";
}

function renderReqChat() {
  const run = reqRun;
  const hadFocus = document.activeElement && document.activeElement.id === "abInput";
  const status = reqStatus();
  const stream = run.msgs.map(renderReqMessage);
  if (run.busy) stream.push('<div class="g-typing"><span></span><span></span><span></span><em>' + escapeHtml(run.busyText) + '</em></div>');
  const lastKey = run.id + ":" + run.msgs.length + ":" + run.busy;
  const stick = run.lastKey !== lastKey;
  run.lastKey = lastKey;
  setTimeout(() => {
    if (stick) { const box = document.querySelector("#cardsPane .g-scroll"); if (box) box.scrollTop = box.scrollHeight; }
    if (hadFocus) { const input = $("abInput"); if (input) { input.focus(); input.setSelectionRange(input.value.length, input.value.length); } }
  }, 0);
  if (run.handed.length) {
    const docTab = run.historyTab !== "chat";
    const target = reqTargetScene();
    return `<header class="pane-head"><div class="pane-head-left"><button class="icon-btn hamburger" aria-label="运行列表" onclick="toggleSidebar(true)">${groupIcon("menu")}</button><strong>已确认需求</strong></div>
      ${target ? `<button class="btn-secondary" onclick="switchScene('${target}')">查看运行</button>` : ""}</header>
      <nav class="g-bar"><button class="btn-secondary" onclick="reqRun.historyTab='doc';render()">需求确认文档</button><button class="btn-secondary" onclick="reqRun.historyTab='chat';render()">对话</button></nav>
      <div class="g-scroll"><div class="g-stream">${docTab ? renderReqDocCard(reqLatestDoc()) : stream.join("")}</div></div>`;
  }
  return '<header class="pane-head group-pane-head"><div class="pane-head-left">' +
    '<button class="icon-btn hamburger" type="button" aria-label="运行列表" onclick="toggleSidebar(true)">' + groupIcon("menu") + '</button>' +
    '<div class="group-heading"><h1 class="pane-title" title="' + escapeHtml(run.title).replace(/"/g, "&quot;") + '">' + escapeHtml(run.title) + '</h1></div></div>' +
    '<span class="pane-sub">需求理解 · 之后开始' + REQ_TARGETS[run.target] + '</span></header>' +
    '<div class="g-bar"><div class="g-status" role="status"><span class="run-dot ' + status.dot + '"></span><strong>' + escapeHtml(status.text) + '</strong></div>' + renderReqFlow() + '</div>' +
    '<div class="g-scroll" id="reqScroll"><div class="g-stream">' + stream.join("") + '</div></div>' +
    renderReqComposer();
}

function updateReqSidebar() {
  const row = $("s-req-chat");
  if (!row) return;
  row.hidden = !reqRun || !!reqTargetScene();
  if (!reqRun) return;
  const status = reqStatus();
  $("reqRunDot").className = "run-dot" + (status.dot ? " " + status.dot : "");
  $("reqRunTitle").textContent = reqRun.title;
  $("reqRunStatus").textContent = "需求 · " + status.text;
}

/* ---- 原型控制：自动演示 ---- */
function reqToggleDemo() {
  if (reqDemoTimer) { clearInterval(reqDemoTimer); reqDemoTimer = null; render(); return; }
  if (!reqRun || state.scene !== "req-chat") startReqPrototype(REQ_SAMPLE, "group");
  reqDemoTimer = setInterval(() => {
    if (!reqRun || reqRun.busy) return;
    if (reqLatestDoc()) { clearInterval(reqDemoTimer); reqDemoTimer = null; render(); return; }
    const n = reqUsers().length;
    if (n - 1 < REQ_DEMO.length) reqSend(REQ_DEMO[n - 1]);
    else { reqConfirm(); clearInterval(reqDemoTimer); reqDemoTimer = null; }
  }, 1800);
  render();
}

/* ---- 对话框自带的模型选择和附件（与其他对话框一致） ---- */
function openReqPicker() {
  const m = reqRun.member;
  state.picker = { target: { kind: "req-run" }, agent: m.agent, model: m.model, effort: m.effort };
  $("slotModalTitle").textContent = "切换当前模型";
  renderPicker();
  $("slotModal").classList.add("open");
}

function reqAttach(input) {
  reqRun.files = Array.from(input.files).map(file => file.name);
  const names = $("reqAttachNames");
  if (names) names.textContent = reqRun.files.join("、");
}
