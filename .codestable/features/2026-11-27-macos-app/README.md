# Local AI Agent macOS 客户端

## 当前状态

| 项目 | 状态 |
| --- | --- |
| 源码 | 单行原生标题栏仅在远程模式挂载节点标签。每个账号下的每个节点保留独立页面和 WebKit 数据，登录支持 30 天续期 |
| 自动化验证 | macOS 34 项通过。已在隔离 Relay 的两个账号和 10 台节点上验证切换、草稿、登录重启及窄窗口。切回本机后，右侧标题栏区域与首次进入本机时逐像素一致。kanban 全量和旧库迁移竞态检查通过 |
| 本地安装包 | `0.1.4`（build `5`），Apple Silicon，最低 macOS 13。[DMG 安装包](../../../build/macos/LocalAIAgentMac-0.1.4-arm64.dmg) · [SHA-256](../../../build/macos/LocalAIAgentMac-0.1.4-arm64.dmg.sha256) |
| 公开试用版 | GitHub 标签 `macos-client-v0.1.4`。匿名下载的 DMG 与本地成品逐字节一致，并通过磁盘映像校验。[下载 DMG](https://github.com/zhuxian89/idea-ai-agent/releases/download/macos-client-v0.1.4/LocalAIAgentMac-0.1.4-arm64.dmg) |
| 本机安装 | 0.1.4 已装至 `/Applications/LocalAIAgentMac.app`，签名和 ZIP 内全部 6 个文件核验通过。升级时保留了运行中的 0.1.3，退出后重新打开将运行新版 |
| 网页部署 | 平台标识适配随下一次后台发版生效 |

动工前 1–2 天的桌面 PWA 试用尚无验收记录。通知沿用 Bark 或独立后台通知脚本，首版原生通知取舍待作者确认。

## 使用

双击 DMG，将 `LocalAIAgentMac` 拖到同一窗口的「应用程序」（Applications）文件夹，再从「应用程序」打开。当前试用版使用临时签名。

打开 Local AI Agent 后，客户端按上次选择进入本机或远程模式。首次使用本机模式且尚未安装独立后台时，客户端会自动下载安装，完成后打开本机页面。

使用 0.1.2 登录远程 Relay 后，会话自最近一次认证访问起有效 30 天。已有旧版登录的用户需重新登录一次才能使用这一有效期。

在顶部选择「远程 Relay」，点右端「＋」可以继续使用已登录账号或登录其他账号，再从列表点选节点。每个节点在同一行占一个标签。宽度不足时点「更多」可选择其余节点。点击已打开的节点直接回到原会话，切到本机再返回也保留草稿。点「×」关闭当前节点后会回到上一个访问的节点，关闭标签会保留账号登录。菜单「显示 → 添加 Relay 节点…」也可添加。

`⌘⇧1` 和 `⌘⇧2` 切换模式，`⌘N` 开新窗口，`⌘R` 刷新。`localaiagent://open?path=…` 打开指定 Relay 页面。通知沿用 Bark 或独立后台通知脚本。

## 构建与复测

运行 `scripts/macos/build-app.sh` 生成 DMG 和 SHA-256 文件。脚本只读挂载镜像，验证「应用程序」快捷方式、应用签名、文件内容和图标。0.1.4 已从成品镜像复制到临时目录并校验签名，应用内 6 个文件均与原版 ZIP 逐字节一致。

第 03 轮修订包（含应用图标）由 `scripts/macos/build-app.sh` 生成于 `build/macos/LocalAIAgentMac-0.1.0-arm64.zip`（SHA-256 以 `c50b73b3` 开头），同目录有校验文件，构建日志在 `build/macos/qa/round-03/icon/build-app.log`（加图标后的重新构建与 22 项测试日志也在同目录），修复前的构建日志在 `build/macos/qa/round-03/build-app.log`；测试日志在同目录的 `mac.log`、`ios-unit.log` 和回退验证的 `mac-reverted-fixes.log`。第 02 轮包留存为 `build/macos/qa/round-02/LocalAIAgentMac-0.1.0-arm64.round-02.zip`。第 01 轮包仍在 `build/macos/qa/final-review-01.pj5lFN/package/`。脚本会校验版本、架构、签名、URL Scheme，要求 `.app` 内只有 Info.plist、PkgInfo、签名资源、主程序和编译后的应用图标 `AppIcon.icns`、`Assets.car`（网页文件、网页图标、manifest、Service Worker 放在任何位置都会失败）。图标由 `scripts/macos/make-icon.swift` 从 iOS 的 1024px 图标生成到 `macos/LocalAIAgentMac/Assets.xcassets`，并检查主程序内的 `/mindfs-assets/` 引用。需要 Xcode、XcodeGen 和 Python 3。

```sh
xcodegen generate --spec macos/project.yml
xcodebuild test -project macos/LocalAIAgentMac.xcodeproj \
  -scheme LocalAIAgentMac -destination 'platform=macOS,arch=arm64' \
  -derivedDataPath build/macos/DerivedData
```

测试使用临时 `host.json` 和独立的 `WKWebsiteDataStore`。复测真实后台时，将 `IDE_AGENT_REMOTE_HOST_DIR`、`IDE_AGENT_DATA_DIR` 和 `MINDFS_AGENTS_CONFIG` 指向临时目录。

## 自测证据

- WKWebView 探针在 macOS 27.0.1 上成功激活回环 HTTP Service Worker。同源主框架能调用桥接，子框架和其他端口被拒绝。`HttpOnly; SameSite=Strict` 会话 Cookie 在进程内有效，重新启动后由壳重新换取。记录在 `build/macos/phase-0-probe/`。
- 最终 macOS 15 项测试覆盖本机登录只请求一次落地页、亮暗窗口外观、原生弹窗、附件完成时恢复隐藏窗口、多窗口桥接鉴权与 `401` 续签。下载清理测试使用独立临时目录，验证上次残留被删除且相邻文件保留。记录在 `build/macos/qa/final-review-01.pj5lFN/mac-final-retry.xcresult`。
- 网页类型检查及生产构建通过。Mac 壳设置菜单隐藏 Web Push 并保留 Bark，普通桌面浏览器继续显示 Web Push。网页全量 416 项中首跑 414 项通过，GitHub 导入和远程 diff 用例超时，两个文件串行复跑 8 项全通过。以本轮构建运行远程入口测试，4 项通过。记录在 `build/macos/qa/final-review-01.pj5lFN/` 的 `web-typecheck.log`、`web-build.log`、`web-tests.log`、`web-retry.log` 和 `remote-entry-dist.log`。
- 从本轮最终 ZIP 解出的 `.app` 通过签名、架构、元数据和 SHA-256 校验。在隔离副本植入 Service Worker 文件和 `/mindfs-assets/` 路径标记，静态门禁均拒绝。记录在 `build/macos/qa/final-review-01.pj5lFN/packaged-app.log`。
- 用最终源码复测了真实 Go 后台重启。隔离后台从 `dev` 切换到 `0.1.68` 后，WKWebView 使用新 Cookie 加载新版页面，保留查询参数与锚点。记录在 `build/macos/qa/final-review-01.pj5lFN/backend-restart.log`。
- 最终复测的 kanban 全量与 `TestTaskStoreSnapshotMigration` 竞态检查通过。用本轮网页产物在隔离的开发版和带版本号的真实 Go 后台上核验了 HTML、JS、CSS 和 Service Worker 的 HTTP 响应。记录在 `build/macos/qa/final-review-01.pj5lFN/` 的 `kanban.log`、`kanban-migration.log`、`backend-assets.log` 和 `backend-http.log`。
- 最终 iOS 43 项单测及 13 项界面测试通过。新建模拟器首次未弹出软件键盘，改用已有的 iPhone 18 Pro 模拟器后，界面套件完整通过。记录在 `build/macos/qa/final-review-01.pj5lFN/ios-final-unit.xcresult` 和 `build/macos/qa/final-review-01.pj5lFN/ios-final-ui.xcresult`。
- 初次实现包安装后核对了 `.app` 签名及可执行文件字节，并在隔离后台实测首次登录、`host.json` 原子替换和新 Cookie 再次登录。记录在 `build/macos/qa/installed-app-smoke.log` 与 `build/macos/qa/installed-app-http.log`。

## 第 02 轮修订

- 下载临时文件按 `LocalAIAgent-Downloads/<进程号>/<UUID>` 存放，启动只清理已退出进程和本进程号的残留，不影响另一个仍在运行的客户端。
- 附件响应转为下载时，若正在续签后恢复页面，立即显示页面并结束续签状态，不再留下空白窗口。
- 连接失败页的「重试」保留失败页面的路径、查询和锚点。
- WebView 单独跟随系统外观，窗口标题栏和保存面板继续跟随页面主题，「跟随系统」不再被窗口外观固定。
- `host.json` 必须带 `mode: "standalone"` 才作为本机后台使用。仅运行 IDEA 插件时直接显示启动独立后台或打开 Relay 的引导。
- 测试夹具在后台提前退出时报告退出状态，等待超时只记一次失败。

本机图形会话锁屏，中文输入法、实体快捷键、拖拽上传、人工确认下载落盘及休眠唤醒留待解锁后验收。Relay `/nodes` 的匿名跳转已验证，登录后打开远程会话待验收。真实换版本测试使用隔离后台重启，面板内下载安装升级待验收。

## 第 03 轮修订

- 下载临时文件根目录改为 `LocalAIAgent-Downloads-v2`，与初次实现包使用的 `LocalAIAgent-Downloads` 分开，新旧版本启动时互不清理对方仍待保存的附件。
- 重试时后台尚未重新发布 `host.json`，失败页面的路径、查询和锚点保留到连接恢复，不再登录到根页。
- 本机文件查看器的下载链接遇到 `401` 时，放弃拒绝页、续签后重新取附件，保存的是真实文件。修复前保存下来的是 `Local AI Agent session required`。
- 附件触发续签后，下载开始时回到发起下载的会话页，不再停在登录落地页。

验证：macOS 22 项、iOS 43 项单测通过。回退 R11、R15、R16 修复后三项新增测试均失败，已还原。第 03 轮包尚未安装，`/Applications` 里仍是初次实现包。人工验收项与第 02 轮相同，仍待桌面验收。

## 第 04 轮体验增强（自动安装 + 顶部模式切换工具栏）

- **常驻原生工具栏（`MacWindowController.swift`）**：主窗口启用 `.unifiedCompact` 工具栏，包含「本机 / 远程 Relay」分段切换（带图标，与 `⌘⇧1` / `⌘⇧2` 菜单同步）；连接状态不再占单独一块，而是选中项前面的状态点（选中项即「连接的是谁」，两种模式同一套颜色），悬停显示 `本机 · 已连接` / `本机 · 安装中` / `本机 · 启动中` / `本机 · 未安装` / `远程 · 已连接` 等说明，也写入辅助功能描述。
- **首次未安装自动安装独立后台（`StandaloneBackend.swift`、`MacWindowController.swift`、`MacAppDelegate.swift`）**：
  - `StandaloneBackendManager` 依据 `installation.json`（及默认目录 `~/Applications/LocalAIAgent/local-ai-agent`）检测安装状态；非默认目录（测试隔离 `IDE_AGENT_REMOTE_HOST_DIR`）不回退读取宿主机二进制。
  - 本机模式首次检测到未安装时自动拉取官方 HTTPS `install.sh` 执行安装并启动，界面展示实时滚动日志、「取消安装」和随时可用的「切换至远程 Relay」；每次启动仅自动尝试一次，失败或取消后保留日志并提供手动重试与复制命令，不死循环；若已安装但未运行，则直接引导点击「启动本机后台」（`local-ai-agent -no-browser`）而不误重装。
  - 子进程输出采用关闭父端写句柄 + 退出时非阻塞排空管道，避免后台守护进程继承描述符导致卡住。
- **空目录监听修复（`HostWatch.swift`）**：当 `~/Library/Application Support/LocalAIAgent/remote/` 尚未创建时，监听最近的已存在祖先目录，待目标目录创建后自动升级监听，安装完成后无需手动刷新即可自动连入。

验证：macOS 全部 28 项测试（新增 6 项：空目录监听、安装状态检测、工具栏模式切换与状态同步、未安装自动安装连入、安装失败不循环且可切 Relay、已安装未启动直接拉起）通过，0 编译警告；`scripts/macos/build-app.sh` 生成 `build/macos/LocalAIAgentMac-0.1.0-arm64.zip`（SHA-256 `46cf339ac96fdca8d17400b8c4148dcbe9144d12ee08b818d35ad45b60a2a6f1`）通过签名、架构、清单和校验和检查。干净 Mac 上真实拉取 GitHub 安装脚本与桌面视觉交互仍需人工实机验收。

## 第 05 轮：去掉状态胶囊，状态并入模式切换（2026-11-28）

- 作者指出工具栏右侧的「本机 · 已连接」胶囊与左边的「本机 / 远程 Relay」切换重复。已移除胶囊及其工具栏项，连接状态改为模式切换器里选中项前面的圆点；切到 Relay 时圆点跟到「远程 Relay」前面。Relay 已连接也用绿色（圆点落在选中项上，选中项自身可能是强调色，蓝点会看不见；选中项已经表明是 Relay）。
- 验证：macOS 28 项测试通过（工具栏测试改为断言只剩模式切换与刷新、选中项悬停说明与辅助功能描述、切换后跟随），iOS 单测 43 项通过；用真实控件离屏渲染亮色、暗色和 Relay 三种外观核对了外观（临时测试，未保留）。本机无屏幕录制权限，未截取真实窗口。
- 新包 `build/macos/LocalAIAgentMac-0.1.0-arm64.zip`（SHA-256 以 `a69f4bbe` 开头）通过校验和、签名、架构与白名单门禁，日志在 `build/macos/qa/round-04/`。**新包未安装**，`/Applications` 里仍是第 04 轮包。
- 同日追加：去掉工具栏右上角的刷新按钮（刷新仍可用菜单和 `⌘R`）；打包脚本新增对**最终 ZIP** 的图标检查：解开 ZIP，`.icns` 必须能解码并含 128 与 256 两档，`Assets.car` 必须含 16 到 1024 的全部 AppIcon 尺寸。该检查在正常包上通过，在缺图标、缺资源目录、图标文件为空三种坏包上都失败。注意 `actool` 生成的 `.icns` 只含 16、32、128、256 四档，完整尺寸在 `Assets.car` 里，这是正常的，检查按此设计（首版检查按「icns 含十个尺寸」写，在真实包上误报，已更正）。作者反馈「图标又没了」：已装应用、运行中的进程和新包用系统接口读到的图标都是正常的，本机无法复现，具体在哪里看到图标缺失待作者说明。新包 SHA-256 以 `a69f4bbe` 开头，**未安装**。

## 第 06 轮 · 从 Relay 登录页切回本机（2026-11-28）

本机首次打开成功。Relay 登录页加载后切回本机，WebKit 在本机会话建立后的重定向中省略了 `SameSite=Strict` Cookie，首次请求和重试均返回 401。客户端现在先载入一个隐藏的本机空白文档，再发起会话请求。用户直接回到本机页面，全程无需输入凭据。

WebKit 回归测试从工具栏切到模拟的 Relay 登录页，等页面显示后再点「本机」。修复前记录到两次 401，修复后本机页面正常显示且没有 401。使用真实 Relay 登录页和隔离启动的独立后台连续往返两次均成功。测试和打包日志在 `build/macos/qa/round-06/`。

用户反馈图标缺失的位置为 Dock。系统中 Dock 的最近使用项目指向 `/Applications/LocalAIAgentMac.app`。本轮安装包通过图标解码和尺寸检查，重新登记应用并启动后，系统能读取运行中应用的图标；Dock 上的实际显示待目视确认。

## 0.1.1 · 在 Relay 中切换节点（2026-11-28）

本机和 Relay 分别保留各自的 WebKit 页面。进入节点后，远程工具栏与「显示」菜单都可以在当前 Relay 会话中打开节点列表。选择新节点后，下一次从本机切回 Relay 会回到新节点。

使用测试账号在隔离的 Relay 服务上绑定两个独立运行的节点，登录一次，打开 A，点击原生「切换节点」按钮从列表选择 B。在 B 输入草稿，切到本机后再返回，核对 B 的地址、页面内容和草稿。再次点击按钮可从 B 切回 A，节点接口返回 200。测试及打包日志在 `build/macos/qa/relay-node-switch/`。上一版安装包保存在 `build/macos/LocalAIAgentMac-0.1.0-arm64.zip`。

### 0.1.1 节点切换补测

在隔离 Relay 和两个绑定节点上，从客户端工具栏和 Relay 网页操作，记录如下。日志在 `build/macos/qa/relay-usage-check/live.log`。

| 操作 | 实际结果 |
| --- | --- |
| 打开 B，临时输入文字，点「切换节点」后重新选择 B | 页面重新加载，测试输入框中的文字丢失。此项使用未持久化的输入框，业务聊天草稿需按其自身保存机制另行判断 |
| 停掉正在浏览的 B，再刷新 | Relay 返回 HTTP 503，工具栏仍显示「远程 · 已连接」 |
| 在列表中点击离线的 B，再选择在线的 A | 点击 B 后留在列表并显示离线原因，点击 A 后正常进入，需登录的节点接口返回 200 |

## 远程登录续期（2026-11-29）

Mac 0.1.2 使用与 iOS 相同的 WebKit 应用标识。测试账号在隔离 Relay 的登录页登录后，WebKit 存入有效期为 30 天的持久 Cookie。随后访问账号接口，到期时间向后延长。退出进程重新打开，节点列表直接加载，账号接口返回 200。Relay 的时钟测试还覆盖跨过首次登录后第 30 天仍可续期，以及连续 30 天未访问后到期。证据在 `build/macos/qa/relay-renewal-0.1.2/`。

## 0.1.3 · 单行多节点工具栏（2026-11-29）

每个窗口用账号 ID 和节点 ID 标识标签。切换会把对应的原页面带回前台；同名节点分别保存会话、网站数据及草稿。关闭标签后，同一窗口中编辑过的页面保留在内存，再次通过账号和节点校验后可恢复。窗口关闭时释放这些页面。macOS 14 及以上使用独立的持久 WebKit 数据存储。macOS 13 使用按节点分开的内存存储，账号登录凭据由钥匙串保存；本轮运行验证使用本机 macOS。

用两个测试账号和 10 台绑定节点实测了以下操作。验证页面在各节点返回不同标记，用输入框、会话地址和同名存储键核对页面身份。

- 同名的 A、B、C 分别输入草稿，多次切换及往返本机后核对草稿、会话参数、认证账号和节点 HTTP 响应。A 发起的延迟请求在切到 C 后仍取回 A 的响应；工作账号打开个人账号的节点被拒绝。
- 关闭 B 后回到最近访问的 C。重新添加 B 恢复原会话地址和草稿，重新选择已打开的 A 沿用同一页面。收窄到 520 点后通过「更多」能回到 C。
- 认证访问使工作账号的 30 天会话续期，新的到期日同步给该账号的其他节点；重启测试客户端后，两个账号分别进入自己的节点。另用原生 WebKit 回归验证了两个账号使用完全相同节点 ID 时的网站存储隔离。
- 日志和实测工具栏截图保存在 `build/macos/qa/relay-multi-0.1.3/`。最终源码的集成记录为 `live-verified.log`，34 项原生测试记录为 `mac-verified.log`，打包与本机安装记录为 `package.log` 和 `install.log`。

## 0.1.4 · 标题栏背景（2026-11-29）

0.1.3 切到本机时只隐藏了节点列表的视图，窗口工具栏仍然绘制外层底板。0.1.4 将节点组放在标题栏右侧，切回本机时移除整个节点组。远程模式沿用单行布局，当前节点有浅底色，关闭和添加使用系统符号。标题栏使用跟随窗口明暗外观的系统材质。

回归在原版本连续三次复现了残留的工具栏项，在新版验证节点容器已离开窗口，切回远程后会话及草稿仍可使用。分别检查了浅色、深色和 520 点宽的窗口。原生回归、隔离 Relay 实测及标题栏截图位于 `build/macos/qa/titlebar-0.1.4/`。
