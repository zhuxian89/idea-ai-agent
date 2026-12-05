# Local AI Agent

[中文](#中文) · [English](#english)

## 中文

**把本机 Codex CLI、Claude Code 与 ACP Agent 组织成一个本地 AI 编码工作台：零配置接入、多 Agent 协作审核，并能用浏览器、手机或 IDEA、macOS、Windows 客户端继续同一个项目。**

> **零配置、高保真还原原生 Agent。** 只要 Codex CLI 或 Claude Code 已经在你的终端里可用，安装后即可直接开工——不重写模型工具循环，无需复制 API Key、重复登录或重新配置模型与 MCP。

### 三大核心能力

| 核心能力 | 解决什么问题 |
| --- | --- |
| **多 Agent 协作模式** | 解决单模型盲点与多模型“和稀泥”：**快速模式（一写一审）**与**开大会（盲评群组讨论）**，通过只读门禁、文件与行号自动核验、结构化分歧与作者逐条拍板，把质量把关落在确定性规则上。 |
| **全天候远程工作台** | 通过可选[独立后台](docs/standalone.md)与 Relay，关闭 IDEA 后也能用电脑浏览器或手机继续管理所有项目——不只是聊天审批，还能看代码/Diff/文档/原型、编辑文件与跑 Cron 定时任务。 |
| **IDEA 客户端（深度集成）** | 不必离开熟悉的 JetBrains 工作流：选区/报错一键带入对话、改动自动刷新编辑器、一键打开 IDEA 原生 Diff 窗口、会话与项目一一绑定。 |

---

### 一、多 Agent 协作模式（快速模式 + 开大会）

单模型容易有盲区；直接让多个模型自由讨论，又很容易后发言的附和先发言的、或者主模型悄悄跳过审核意见。Local AI Agent 的**多 Agent 模式**不追求盲目并行改代码，而是把不同厂家、不同模型拉到同一套可核查的工程流程里，**把最终决定权留在人手里**。

#### 1. 快速模式（一写一审，高频日常）

针对日常开发任务，由一个主模型负责实现，另一个审核模型以**严格只读**权限把关，按项目内文件完成五步闭环：

1. **主模型实现**：按任务说明完成改动与自测，交付实现说明。
2. **只读审核**：审核模型读取改动清单、源码与项目规范（`AGENTS.md` / Skill），输出带编号、文件与行号的审核意见；**只给意见，不改代码**。
3. **主模型逐条回应**：对每一条审核意见逐条回应（“认同并已改”或“有疑问并附理由”）。后台机械校验条数，**缺一条即拦截，解析失败按分歧兜底，主模型不能私自忽略或驳回任何意见**。
4. **作者分歧裁决**：存在未达成一致的条目时，双方观点与依据并排展示，由作者逐条拍板。
5. **最终修改与测试**：按裁决落地修改并如实汇报测试结果；测试失败不自动死循环返工，支持按需补充意见或附件「再审一轮」。

#### 2. 开大会（多模型群组讨论，方案收敛）

面对复杂需求或架构决策，把 Claude、Codex、Gemini 等不同模型拉进一场会议，从讨论到落地走同一条线：

- **首轮盲评与越界标记**：所有成员并行独立读代码、各自出草案，互不告知草案路径；后台依据工具调用记录检查是否存在越界读取并在卡片标出。
- **防盲从互评**：多轮互评要求“同意”必须写明核查内容与剩余风险，只说“我同意”不计为有效表态；立场变化可追溯。
- **出处自动核验**：后台自动检查结论与意见引用的**文件和行号**是否存在，不存在直接标注“查无此处”。
- **机械合并与人工裁决**：后台按条目自动汇总共识与分歧，不让某一个模型转述写偏；一轮一停，僵持或到达轮次上限后由作者逐条裁决。
- **一键转入实现**：对齐后由指定主笔生成正式计划文档（经其余成员确认），作者审阅后可在同一页面直接转入**快速模式**执行实现。

#### 3. 协作底座特性

- **项目内文件交接**：每轮草案、审核意见、分歧合并与正式计划均落地在 `.mindfs/runs/<运行ID>/` 下，下游按路径读取、不依赖冗长聊天上下文，任务结束后支持一键清理过程文档。
- **全局模型模板**：跨项目保存常用的模型组合、思考强度、权限档位与会议设置，选模板即可直接发任务。
- **随时展开原生会话干预**：任意阶段或成员卡片均可实时查看工具活动并直接复用单聊组件人工插话或接管。

---

### 二、独立后台与全天候远程工作台

既可以在未安装独立后台时直接使用**插件内置多项目统一入口**，也可以安装可选的**[独立后端](docs/standalone.md)**，将本地数据服务与远程入口从 IDEA 生命周期中解耦：

- **关掉 IDEA 也能继续**：独立后台管理本机所有已添加项目，macOS（LaunchAgent）、Windows（计划任务）与 Linux（systemd）支持登录自启与异常退出恢复；桌面浏览器和手机端可随时切换项目。
- **扫码或链接即用，无需额外装 App**：在 IDEA 远程面板扫码或点击“打开浏览器”，或登录 Relay 首页选择节点进入；桌面与手机端自适应布局，并适配移动端安全区。
- **独立与内置平滑切换**：远程服务启停或断连不阻断本地聊天；在 IDEA 远程面板内可一键安装独立后台、检测新版本并执行“更新并重启”。
- **不只是远程聊天**：
  - 实时查看会话、工具活动与原生审批，处理多 Agent 快速模式与开大会的分歧裁决。
  - 浏览代码、Markdown、图片、PDF、DOCX、XLSX、PPTX、HTML 交互原型与 Git 差异；在线编辑 UTF-8 文本文件（保存时检测版本冲突）。
  - 支持项目自定义文件视图插件（首次或变更加载前需确认信任）。
  - 支持项目级 **Cron 定时任务**：按规则定时触发指定 Agent 和提示词（可配置定期新建会话），随时启停或立即执行。

> **远程访问与隐私说明**：默认远程服务为 [relay.20260310.best](https://relay.20260310.best)（由 `runtime/agents.json` 中的 `relayBaseURL` 配置）。HTTP 与 WebSocket 经现有 Relay 转发，当前 Relay 登录保护节点列表与绑定，节点地址可直接访问已开放项目，Relay 可读取转发的业务内容。电脑身份独立保存在用户应用目录，不随项目或 IDEA 版本目录搬动。详见 [隐私说明](PRIVACY.md) 与 [独立服务文档](docs/standalone.md)。

---

### 三、IDEA 深度绑定与原生零配置

#### 为 IntelliJ IDEA 工作流深度定制

- **代码与报错一键送入**：编辑器右键或 `Ctrl+Alt+A` 将选中代码（无选区时为当前文件含未保存编辑）加入草稿；在 Run/Debug 控制台选中报错可直接右键“交给当前会话分析”或“在新会话中分析”（自动遮盖常见凭证）。
- **文件与目录联动**：从输入区加入当前文件路径，或从项目文件树、编辑器标签页右键加入绝对路径；回复中的项目文件链接支持行号跳转。
- **改动即时可见**：Agent 修改文件后自动刷新 IDEA；每轮汇总增删改文件与行数，支持展开补丁、左右分栏对比，有前后快照的记录可直接点击**“在 IDEA 中对比”**打开原生 Diff 窗口。
- **项目级隔离与侧边栏整合**：每个工具窗口绑定当前 IDEA 项目并按项目持久化历史；在一个侧边栏内完成聊天、审批、Agent/模型/权限切换、多 Agent 模式入口与 CLI 管理，主题自动跟随 IDEA 深浅色。

#### 最大限度还原原生 Agent

插件不会重写模型的工具循环。代码读写、命令执行、推理、上下文压缩、项目指令和原生子 Agent 仍由本机 CLI 完成：

| 原生能力 | 插件中的表现 |
| --- | --- |
| 原生会话 | 恢复和延续 CLI 会话，而不是把每条消息当成独立请求 |
| 模型与推理 | 默认跟随 CLI 配置，也可以按会话选择模型、思考强度和 Fast 模式 |
| 权限与计划模式 | 保留原生权限请求、只读/普通/最高权限选择以及 Plan Mode |
| 工具调用 | 实时显示读文件、改代码、执行命令、MCP 和原生子 Agent 等过程 |
| 原生交互 | 支持方案选择、异步提问、MCP 表单、URL 确认和额外权限申请 |
| 上下文 | 展示 CLI 上报的每轮 Context 占用、上下文压缩事件和已保存的历史快照 |
| 项目规则 | 继续使用 CLI 自己的项目指令、配置、登录状态和 MCP 配置 |

Codex 通过原生 `app-server` 协议运行，Claude Code 通过原生 `stream-json` 协议运行；其他 Agent 可通过 ACP 接入。早期原生协议修复记录见[兼容性说明](docs/native-agent-compatibility.md)。

#### 零配置接入与本机运行

- 自动检测本机 Codex、Claude Code 和其他已配置 Agent，自动复用登录状态、默认模型、项目规则与 MCP 配置。
- 自动继承终端 `PATH`；从 macOS Dock 或 Finder 启动 IDEA 时也能识别常见 CLI 安装目录。
- 尚未安装 CLI 时，可在插件的 Agent 配置页执行安装或更新；插件本身不提供模型账户或额度。
- 内置后端仅监听本机随机 `127.0.0.1` 端口并使用临时令牌保护，会话与插件设置保存在本机。

---

### 安装

#### 1. 安装 IDEA 插件

前往 [GitHub Releases](https://github.com/zhuxian89/local-ai-agent/releases) 下载对应系统与 CPU 的插件 ZIP（不要解压）：

1. 在 IDEA 中打开 **Settings → Plugins → 齿轮 → Install Plugin from Disk**，选择 ZIP 并重启 IDEA。
2. 打开项目，点击右侧 **AI Agent** 工具窗口，插件会自动检测本机已有 CLI 与配置。

最低支持 **IntelliJ IDEA 2024.1**（不设最高版本限制），需使用 IDEA 自带含 JCEF 的运行环境；macOS 要求 macOS 12 及以上。业务项目可继续使用 JDK 8，无需为插件额外安装 JDK、Go、Gradle 或 Node.js。

#### 2. 安装独立后台（可选，推荐用于全天候远程访问）

在 IDEA 插件右上角打开 **远程访问**，选择独立服务后可直接点击 **安装并继续** 自动完成下载、校验与安装；也可以通过固定在线入口在终端安装或升级（自动读取最新正式版）：

macOS / Linux：

```sh
curl -fsSL https://raw.githubusercontent.com/zhuxian89/local-ai-agent/main/scripts/install.sh | sh
```

Windows（PowerShell）：

```powershell
irm https://raw.githubusercontent.com/zhuxian89/local-ai-agent/main/scripts/install.ps1 | iex
```

完整说明（离线安装包、自启机制、升级与切换方式）见 [独立服务文档](docs/standalone.md)。

---

### 日常使用指南

#### 开始对话与执行模式

1. 点击工具窗口顶部的新建会话按钮，在输入区选择 Agent、模型、思考强度、Fast 模式和执行权限。
2. 输入任务，`Enter` 发送，`Shift+Enter` 换行（中文输入法选词确认不会误发送）。
3. 输入 `/plan` 开启原生计划模式；通过输入区模式按钮还可切换到**命令模式**（在本机 Shell 中直接执行命令并留存为命令会话）或**插件模式**（让 Agent 生成远程文件视图插件）。
4. 通过顶部「**多Agent模式**」入口进入快速模式或开大会。

#### 加入代码、文件与快捷触发

- **编辑器 / 控制台**：右键或 `Ctrl+Alt+A` 发送选区或当前文件；Run/Debug 控制台右键直接分析报错。
- **图片与附件**：点击附件按钮或直接粘贴剪贴板图片/文件，支持预览与上传取消。
- **快捷补全**：`@` 搜索并插入项目文件引用；`/` 搜索技能与斜杠命令（Codex 支持 `/status`、`/login`）；`#` 搜索、插入或管理常用提示词。

#### 会话管理与执行检视

- **多会话工作集**：顶部会话标签带运行指示，关闭标签不中断后台任务；历史页支持搜索、置顶、重命名、删除、批量导入本项目外部 CLI 会话，以及在任意回复下点击 **“从此消息 fork”** 创建分支会话。
- **草稿与消息队列**：切换会话或页面时自动保留文字与附件草稿；Agent 运行期间可继续提交排队消息，随时编辑、插队发送或 `Esc` 停止当前回合。
- **活动区与渲染**：两行活动区实时显示当前工具、步骤与耗时；回复支持 Markdown、代码高亮与复制、表格、数学公式、Mermaid 图及本轮文件差异补丁。
- **Agent 管理与测试连接**：设置页支持安装、检测、检查更新、重启 Agent、刷新模型列表，以及在不污染聊天历史的临时会话中直接“测试连接”。

#### 语音输入

点击输入区麦克风即可录音转文字并插入草稿光标位置（不自动发送），`Esc` 或切换会话取消本次录音。在 **设置 → 语音输入 → 配置与测试** 中配置供应商，凭据保存在 IDEA 密码保险箱，录音仅在内存中暂存并直接发送至所选服务：

| 供应商 | 配置 | 单次录音上限 |
| --- | --- | --- |
| 腾讯云 | `SecretId`、`SecretKey`；自动填写服务地址和 `16k_zh` 模型 | 60 秒 |
| 硅基流动 | API Key；自动填写服务地址和 `FunAudioLLM/SenseVoiceSmall` 模型 | 120 秒 |
| 自定义服务 | 兼容 `/audio/transcriptions` 的地址、模型和 API Key | 120 秒 |

---

### 支持范围

- 原生重点支持 **Codex CLI** 和 **Claude Code**，同时支持已配置的 **ACP Agent**（实际能力取决于各 Agent 暴露的协议功能）。
- 插件最低平台 build 为 `241`，无 `until-build` 上限，IntelliJ IDEA 2024.1 及更高版本均可安装；社区版与旗舰版 2024.1 / 2024.2 / 2024.3 已通过 JetBrains Plugin Verifier。
- 插件支持 Windows x64/ARM64 与 macOS Apple Silicon/Intel；独立后台额外支持 Linux x64/ARM64。
- GitHub Releases 提供单平台包，Marketplace 使用包含四平台运行程序的通用 ZIP。

### 开发与验证

开发和打包需要 JDK 21、Go 1.25+、Node.js 20+ 和 pnpm 12.4.1。插件以 IDEA 2024.1 SDK 编译，生成 Java 17 字节码。

```bash
cd runtime/web
pnpm install --reporter=append-only
cd ../..
./gradlew buildPlugin
```

生成的插件位于 `build/distributions/`。完整验证命令：

```bash
./gradlew test verifyPluginProjectConfiguration verifyPlugin
cd runtime/web
pnpm run typecheck
node --test --test-concurrency=1 tests/*.test.mjs
cd ../..
node scripts/test-runtime.mjs
```

每次打包前，还需在 `runtime/` 中确认旧库迁移回归通过：

```bash
cd runtime
go test ./server/internal/kanban -count=1
go test -race ./server/internal/kanban -run TestTaskStoreSnapshotMigration -count=1
cd ..
```

统一打包脚本自动选择 JDK 21，构建前端与运行程序并校验 ZIP。`--verify` 为本地包增加 Gradle 测试和插件配置检查；正式包默认执行这两项检查：

```bash
node scripts/package-plugin.mjs local mac --verify
node scripts/package-plugin.mjs local mac-intel --verify
node scripts/package-plugin.mjs local win --verify
node scripts/package-plugin.mjs local win-arm --verify
node scripts/package-plugin.mjs release
```

本地包输出至 `build/local-packages/`；正式包输出至 `build/releases/<版本>/`，包含四个单平台包和一个 Marketplace 通用包。打包脚本的检查不替代上述前端、运行时和旧库迁移测试。构建与兼容性验证记录见 [validation.md](docs/validation.md)。

本项目按 GNU AGPL v3 分发。第三方来源和修改范围见 [NOTICE.md](NOTICE.md)，许可证见 [LICENSE](LICENSE)，隐私说明见 [PRIVACY.md](PRIVACY.md)。

### 社区

本项目认可并支持 [LINUX DO](https://linux.do/) 社区。

---

## English

**Turn your local Codex CLI, Claude Code, and ACP Agents into one local AI coding workbench: zero-config access, multi-Agent review, and the same projects from a browser, a phone, or IDEA, macOS, and Windows clients.**

> **Maximum native Agent fidelity with zero-configuration setup.** If Codex CLI or Claude Code already works in your terminal, install and start working right away—no reimplemented tool loops, no API keys to duplicate, and no second login or MCP setup.

### Three Core Pillars

| Pillar | What it solves |
| --- | --- |
| **Multi-Agent Collaboration** | Beat single-model blind spots and AI sycophancy: **Quick Mode (Write + Read-Only Review)** and **Group Meeting (Blind Proposal & Peer Review)** enforce read-only guardrails, automated file/line citation checks, structured disagreement tracking, and human-in-the-loop decisions. |
| **Always-On Remote Workspace** | Pair with the optional [standalone backend](docs/standalone.md) and Relay to manage all projects from desktop browsers or phones even after IDEA closes—including approvals, file/diff/doc/HTML prototype browsing, file editing, view plugins, and Cron scheduled tasks. |
| **IDEA Client (Deep Integration)** | Stay inside your JetBrains workflow: send editor selections and console errors in one click, auto-refresh edited files, open IDEA's native diff window, and keep sessions bound per project. |

---

### 1. Multi-Agent Collaboration (Quick Mode + Group Meeting)

A single model has blind spots, while unstructured multi-model chats quickly devolve into models agreeing with each other or quietly skipping review feedback. Local AI Agent's **Multi-Agent Mode** brings heterogeneous models into a verifiable, file-backed workflow where **the developer stays the final decision-maker**.

#### Quick Mode (Write + Read-Only Review)

For everyday engineering tasks, one primary model implements while a second reviewer inspects under **strict read-only** rules across five file-backed stages:

1. **Primary Implementation**: Implements the task, runs self-checks, and delivers an implementation note.
2. **Read-Only Review**: Inspects the diff list, source files, and project rules (`AGENTS.md` / skills) to emit numbered review items with file and line references—**advice only, no code edits**.
3. **Item-by-Item Response**: The primary model must respond to every review item (“agreed and fixed” or “disagreed with rationale”). The backend mechanically checks item coverage—**missing items block progression, unparseable outputs fall back to disagreements, and the primary model cannot silently drop or override any feedback**.
4. **Human Ruling**: Remaining disagreements are presented side-by-side for you to rule on item by item.
5. **Final Edits & Verification**: Applies your rulings and reports test outcomes honestly (failed tests never trigger blind infinite retry loops); supports starting another review round with extra comments or attachments.

#### Group Meeting (Multi-Model Discussion to Plan)

For architecture choices and complex requirements, bring Claude, Codex, Gemini, and other models into one structured meeting that flows directly into implementation:

- **Blind First Round & Leak Detection**: Members read the codebase and draft proposals in parallel without knowing each other's draft paths; the backend checks tool events and flags any cross-draft reads on the card.
- **Anti-Sycophancy Peer Review**: “Agree” votes must explain what was verified and what risks remain—bare agreement does not count, and stance changes are tracked across versions.
- **Automated Citation Verification**: File and line references in arguments and reviews are checked against the workspace automatically; invalid citations are flagged explicitly.
- **Mechanical Consensus Merging & Human Ruling**: The backend merges agreements and disagreements by item rather than letting one model rewrite others' points; pauses after every round and hands unresolved or deadlocked items to you for item-by-item ruling.
- **One-Click Handoff to Implementation**: Once aligned, the designated author produces a formal plan confirmed by all members, which you can hand straight into **Quick Mode** on the same page.

#### Shared Collaboration Foundation

- **File-Backed Handoffs**: Drafts, reviews, merged disagreements, and final plans live under `.mindfs/runs/<run-id>/` so downstream models read paths directly instead of bloated chat transcripts, with one-click cleanup when finished.
- **Global Templates**: Save reusable model lineups, reasoning levels, permissions, and meeting settings across all projects.
- **Live Native Session Intervention**: Expand any stage or member card to inspect live tool activity or step into the native conversation directly.

---

### 2. Standalone Backend & Remote Workspace

Use either the **built-in multi-project remote entry** inside the plugin, or install the optional **[standalone backend](docs/standalone.md)** to decouple local services and remote access from IDEA's lifecycle:

- **Keep Working After IDEA Closes**: One standalone service manages all registered projects, with automatic sign-in startup and crash recovery on macOS (LaunchAgent), Windows (Scheduled Task), and Linux (systemd).
- **QR Code & Link Access—No Native App Required**: Scan the QR code, click **Open browser**, or pick your node on Relay's home page; responsive UI for desktop browsers and phones.
- **Seamless Setup & Updates**: Remote failures never block local chats. Install the standalone service, check for new releases, and run **Update and restart** directly from IDEA's Remote access settings.
- **Full Remote Workspace**:
  - View sessions, live tool activity, native approvals, and Multi-Agent disagreement rulings.
  - Browse code, Markdown, images, PDF, DOCX, XLSX, PPTX, interactive HTML prototypes, and Git diffs; edit UTF-8 text files with revision-conflict detection.
  - Render files with project-defined custom view plugins (with explicit trust confirmation on new or changed plugins).
  - Configure project-level **Cron scheduled tasks** to run an Agent with a prompt on a schedule (with optional fresh sessions per run).

> **Remote Access & Privacy**: The default Relay is [relay.20260310.best](https://relay.20260310.best) (configured via `relayBaseURL` in `runtime/agents.json`). HTTP and WebSocket traffic forwards through Relay; Relay login protects node listing and binding, while node URLs directly access shared projects and Relay can read forwarded content. Computer identity is stored independently of project and IDE directories. See the [Privacy Notice](PRIVACY.md) and [standalone backend guide](docs/standalone.md).

---

### 3. Deep IntelliJ IDEA Binding & Native Fidelity

#### Built for the IntelliJ IDEA Workflow

- **One-Click Code & Console Context**: Send editor selections (or the full unsaved file) with right-click or `Ctrl+Alt+A`; select Run/Debug console errors and choose **Analyze in Current/New Agent Session** (with common credential redaction).
- **Direct File Navigation**: Add file paths from the composer, project tree, or editor tabs; jump straight to file and line numbers from reply links.
- **Instant Diffs & Refresh**: Automatically refreshes IDEA after Agent edits; inspect per-turn file stats, inline or side-by-side patches, and open **IDEA's native diff window** for saved snapshots.
- **Per-Project Sidebar**: Every tool window binds to its IDEA project with persistent history, unified chat/approval/model/permission/CLI controls, and automatic light/dark theme sync.

#### Faithful Native Agent Behavior

The plugin never reimplements the model's tool loop. Reading and editing files, running commands, reasoning, compacting context, project rules, and native subagents remain handled by the local CLI:

| Native capability | Behavior in the plugin |
| --- | --- |
| Native sessions | Resumes CLI sessions instead of treating every message as an isolated request |
| Models and reasoning | Follows CLI defaults or lets each session select a model, reasoning effort, and Fast mode |
| Permissions and planning | Preserves native permission requests, access levels, and Plan Mode |
| Tool calls | Streams file reads, code changes, commands, MCP calls, and native subagent activity |
| Native interactions | Supports choices, asynchronous questions, MCP forms, URL confirmation, and additional permission requests |
| Context | Shows context usage reported by the CLI, compaction events, and saved historical snapshots |
| Project rules | Uses the CLI's existing project instructions, configuration, authentication, and MCP setup |

Codex runs through its native `app-server` protocol, Claude Code runs through native `stream-json`, and other Agents connect via ACP. See [compatibility notes](docs/native-agent-compatibility.md).

#### Zero-Configuration & Local Runtime

- Automatically detects installed Codex, Claude Code, and configured ACP Agents, reusing CLI auth, models, instructions, and MCP servers.
- Inherits terminal `PATH`, including common CLI paths when IDEA launches from the macOS Dock or Finder.
- Install or update missing CLIs from the Agent settings page (the plugin does not sell accounts or credits).
- The bundled backend listens only on a random `127.0.0.1` port protected by an ephemeral token; conversations and settings remain local.

---

### Installation

#### 1. Install the IntelliJ IDEA Plugin

Download the ZIP for your OS and CPU from [GitHub Releases](https://github.com/zhuxian89/local-ai-agent/releases) (do not extract it):

1. In IDEA, open **Settings → Plugins → gear icon → Install Plugin from Disk**, choose the ZIP, and restart IDEA.
2. Open a project and open the **AI Agent** tool window on the right. Installed CLIs are detected automatically.

Requires **IntelliJ IDEA 2024.1 or later** (no upper limit) with a JCEF-enabled bundled runtime (macOS 12+ on macOS). Projects can keep using JDK 8; no extra JDK, Go, Gradle, or Node.js installation is needed.

#### 2. Install the Standalone Backend (Optional, Recommended for Always-On Remote Access)

Open **Remote access** in the IDEA plugin toolbar, select Standalone service, and click **Install and continue**—or install/upgrade directly from your terminal using the fixed online entry (always fetches the latest stable release):

macOS / Linux:

```sh
curl -fsSL https://raw.githubusercontent.com/zhuxian89/local-ai-agent/main/scripts/install.sh | sh
```

Windows (PowerShell):

```powershell
irm https://raw.githubusercontent.com/zhuxian89/local-ai-agent/main/scripts/install.ps1 | iex
```

See [docs/standalone.md](docs/standalone.md) for offline installers, auto-start setup, upgrades, and switching between embedded and standalone modes.

---

### Daily Usage

#### Conversations & Execution Modes

1. Start a new conversation and choose your Agent, model, reasoning effort, Fast mode, and permission level.
2. Press `Enter` to send and `Shift+Enter` for a newline (IME composition confirmation does not send).
3. Type `/plan` for native Plan Mode; switch to **Command mode** to run local shell commands as saved command sessions, or **Plugin mode** to let an Agent generate remote file-view plugins.
4. Open **Multi-Agent Mode** from the top bar to start Quick Mode or a Group Meeting.

#### Context, Attachments & Shortcuts

- **Editor & Console**: Right-click or `Ctrl+Alt+A` for code; right-click Run/Debug console selections to analyze errors.
- **Attachments**: Pick files or paste clipboard images/files with preview and cancelable uploads.
- **Shortcuts**: `@` for project files, `/` for skills and slash commands (`/status` and `/login` for Codex), `#` for saved prompts.

#### Session Management & Inspection

- **Tabs, History & Forks**: Manage active tasks in tabs with running indicators; search, pin, rename, delete, batch-import external CLI sessions, or fork from any reply.
- **Drafts & Queues**: Text and attachment drafts persist while switching views; queue follow-up messages while the Agent runs, or cancel with `Esc`.
- **Execution Visibility & Agent Management**: Live two-line activity bar, full Markdown/code/table/math/Mermaid rendering, per-turn diffs, plus in-place CLI updates, model refresh, and isolated **Test connection** checks.

#### Voice Input

Click the microphone icon to record and insert transcribed text at your cursor (`Esc` or leaving cancels). Configure providers under **Settings → Voice input → Configure and test**; credentials stay in IDEA Password Safe and audio is kept in memory until sent directly to your chosen provider:

| Provider | Configuration | Recording limit |
| --- | --- | --- |
| Tencent Cloud | `SecretId` and `SecretKey`; endpoint and `16k_zh` model filled automatically | 60 seconds |
| SiliconFlow | API Key; endpoint and `FunAudioLLM/SenseVoiceSmall` model filled automatically | 120 seconds |
| Custom service | A compatible `/audio/transcriptions` endpoint, model, and API Key | 120 seconds |

---

### Support Matrix

- Deepest native integration for **Codex CLI** and **Claude Code**, plus configured **ACP Agents** according to exposed capabilities.
- Minimum platform build `241` with no `until-build` ceiling (IntelliJ IDEA 2024.1+); Community and Ultimate 2024.1, 2024.2, and 2024.3 pass JetBrains Plugin Verifier.
- Plugin supports Windows x64/ARM64 and macOS Apple Silicon/Intel; standalone backend additionally supports Linux x64/ARM64.
- GitHub Releases provide per-platform ZIPs; Marketplace uses one universal ZIP containing all four runtimes.

### Development and Verification

Building requires JDK 21, Go 1.25+, Node.js 20+, and pnpm 12.4.1. The plugin targets the IDEA 2024.1 SDK and emits Java 17 bytecode.

```bash
cd runtime/web
pnpm install --reporter=append-only
cd ../..
./gradlew buildPlugin
```

The plugin ZIP is written to `build/distributions/`. Run the complete verification suite with:

```bash
./gradlew test verifyPluginProjectConfiguration verifyPlugin
cd runtime/web
pnpm run typecheck
node --test --test-concurrency=1 tests/*.test.mjs
cd ../..
node scripts/test-runtime.mjs
```

Before every package build, also run the existing-database migration regressions from `runtime/`:

```bash
cd runtime
go test ./server/internal/kanban -count=1
go test -race ./server/internal/kanban -run TestTaskStoreSnapshotMigration -count=1
cd ..
```

The packaging script selects JDK 21, builds the frontend and runtimes, and validates ZIP contents. `--verify` adds Gradle tests and plugin configuration checks for local packages; release builds enable those checks by default:

```bash
node scripts/package-plugin.mjs local mac --verify
node scripts/package-plugin.mjs local mac-intel --verify
node scripts/package-plugin.mjs local win --verify
node scripts/package-plugin.mjs local win-arm --verify
node scripts/package-plugin.mjs release
```

Local packages go to `build/local-packages/`. Release artifacts go to `build/releases/<version>/` and include four platform packages and one Marketplace universal package. Packaging checks supplement the frontend, runtime, and migration tests above. See [validation.md](docs/validation.md) for build and compatibility verification records.

This project is distributed under GNU AGPL v3. See [NOTICE.md](NOTICE.md) for third-party sources and modifications, [LICENSE](LICENSE) for license terms, and [PRIVACY.md](PRIVACY.md) for privacy details.

### Community

This project recognizes and supports the [LINUX DO](https://linux.do/) community.
