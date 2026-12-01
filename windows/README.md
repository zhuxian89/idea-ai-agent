# Local AI Agent Windows 客户端

首版面向 Windows 10、11 x64，使用 .NET Framework 4.8、WPF 和系统 Evergreen WebView2。工作台页面、脚本和样式由连接的后台提供。0.1.4 为未签名试用版，Windows SmartScreen 可能提示。

## 使用试用包

- 双击 `LocalAIAgentClient-0.1.4-windows-x64-setup.exe`，按当前用户安装到 `%LOCALAPPDATA%\Programs\LocalAIAgentClient`。安装器创建开始菜单入口并注册 `localaiagent://`。升级时重复运行安装器。
- 客户端需要 .NET Framework 4.8 或兼容就地更新，以及系统 Evergreen WebView2。试用包的 WebView2 版本检查设为 `141.0.3537.50`。安装器提供微软下载入口。[.NET Framework](https://dotnet.microsoft.com/download/dotnet-framework/net48) · [WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/)
- 首次打开选择「本机工作台」或「登录远程 Relay」。本机已有运行中的后台时直接连接，已安装时可点击启动，缺少后台时自动下载一次。独立后台默认安装到 `%LOCALAPPDATA%\Programs\LocalAIAgent`。
- 在远程模式中，点「＋」选择账号和节点。在同一窗口切换页面会保留草稿。点「⋯」可以新建窗口、刷新、页内查找或进入全屏。
- 桌面壳隐藏 PWA 安装及 Web Push 入口的改动在后台网页中，需连接包含本次网页改动的后台。

## 当前源码中的客户端行为

- 启动本机后台后最多等待 20 秒。超时或启动失败时可以在当前窗口重试。本机模式每 5 秒探测后台。已连接的地址和令牌保持不变时，一次探测失败会保留当前工作台和草稿，连续两轮失败并复核后才显示停机页。后台恢复响应后会自动重连。
- 每次启动的首个窗口保存和恢复自己的位置、尺寸和最大化状态。原显示器移除且标题栏不可达时，窗口居中打开。
- 首窗口还会记住各账号的节点、标签顺序和最近使用的节点。下次普通启动首次进入远程时，客户端用账号重新核对节点列表。上次选中的节点无法恢复时，显示选择页或登录页。新建窗口和深链可直接进入自己的选择流程。
- 切换到其他页面时，本机工作台和远程节点页会请求 WebView2 挂起。窗口连续最小化 30 秒后，当前工作台也会请求挂起。切回或还原时继续使用原页面，保留草稿。正在下载附件的页面继续运行，窗口底部显示文件名、进度和取消按钮，下载完成后选择保存位置。
- 启动时检查一次客户端更新，窗口菜单也提供「检查客户端更新」。发现有新版时，点击提示可打开 Windows 客户端的 GitHub 发布页。
- 诊断日志在客户端数据目录的 `client.log`，默认目录为 `%LOCALAPPDATA%\LocalAIAgentClient`。达到 512 KiB 后在下次写入时轮转，保留上一份 `client.log.1`。日志包含操作、异常类型、错误码和调用栈，窗口显示原始错误消息。

## Windows 桌面验收

在隔离的 Windows 10 / 11 x64 测试用户中分别记录系统构建号、Framework Release 和 WebView2 版本。先关闭该用户已有的客户端。在同一 PowerShell 窗口设置本次验收的目录，再启动客户端。账号、模式偏好和 WebView2 Profile 写入 `client`。后台只在 `backend` 探测和安装。计划任务和协议注册仍属于当前测试用户。

```powershell
$work = Join-Path $env:TEMP ([guid]::NewGuid().ToString('N'))
$env:LOCAL_AI_CLIENT_DATA_DIR = Join-Path $work 'client'
$env:LOCAL_AI_CLIENT_BACKEND_PREFIX = Join-Path $work 'backend'
$env:IDE_AGENT_REMOTE_HOST_DIR = Join-Path $work 'remote'
$env:IDE_AGENT_DATA_DIR = Join-Path $work 'data'
$env:MINDFS_AGENTS_CONFIG = Join-Path $work 'agents.json'
$env:LOCAL_AI_CLIENT_SKIP_UPDATE_CHECK = '1'  # 跳过启动自动检查，菜单仍可手动检查更新
```

| 操作 | 核对结果 |
| --- | --- |
| 标准用户新装、覆盖、卸载 | 开始菜单、HKCU 协议注册和卸载项正确，原后台继续运行。便携 ZIP 独立启动。 |
| 先进入远程，再进入本机 | 远程可先登录。本机按后台运行、已装停机、未装三种状态给出相应入口。 |
| 窗口操作失败后继续使用 | 在本机模式将测试目录 `client\last-mode` 设为只读，再点「远程」。应显示包含文件路径的原始写入错误，并留在本机。核对 `client.log` 中该次异常的类型和调用栈。取消只读后再次切换应成功。 |
| 连接、停机、超时和重试 | 保留测试后台的 `host.json` 并停止服务，窗口应回到「本机后台尚未运行」。让同一地址恢复响应，窗口应自动回到工作台。再让启动程序正常退出但不监听端口，等待失败提示后重试。 |
| 多窗口保存 | 在首窗口和新建窗口设置不同位置、打开不同节点。分别按两种顺序关闭，重开应恢复首窗口的位置和节点。将测试目录的 `window.json.new` 建成目录后再关闭首窗口，应能正常退出、日志记录保存失败、节点标签仍可保存。 |
| 窗口位置与 Win11 贴靠 | 调整窗口后最大化并关闭，重开应为最大化，还原后回到原尺寸和位置。退出全屏、移除第二块显示器后分别复测。在开启贴靠布局的 Win11 悬停最大化按钮，实际选择布局并确认窗口贴靠，再检查鼠标按下反馈及单击最大化、还原。 |
| 运行中切换节点 | 在节点 A 发起会分段输出数分钟的任务，记下最后一条输出，切到节点 B 停留至少一分钟。切回 A，无需刷新或重新登录，应自动补齐离开期间的输出并继续显示新输出。任务结束后与同一会话的历史记录核对顺序、缺失或重复及最终状态。 |
| 节点恢复与下载 | 两个账号打开同 ID 节点，切换后退出，重开时核对标签顺序和最近节点。删除上次节点或使账号过期后再启动。并行下载两个文件，在标签、弹窗切换后逐个核对进度、取消与另存为。 |
| 从壳触发安装并观察日志 | Windows PowerShell 5.1 从官方地址下载、验 SHA-256，首次安装后启动一次。下载中取消可直接重试，注册开始后选择暂缓启动会完成注册。核对 exe、installation.json 和计划任务。 |
| 安装临时目录不可用后重试 | 在后台尚未安装的测试用户中，将客户端进程的 `TEMP` 和 `TMP` 指向同一个临时普通文件。进入本机模式后应看到包含失败路径的错误和「重试安装」，此时可正常关闭窗口。再启动复现该错误，将临时文件替换为同名目录，在原窗口点击「重试安装」，应开始下载。 |
| 在本机会话打开附件并轮换令牌、端口 | 先用有效会话下载，再令附件返回一次 401 后下载。两次都应保留发起页的草稿、路径、查询和锚点，保存框回到发起窗口，保存文件与源文件 SHA-256 相同。连续两次 401 显示认证失败。 |
| 账号文件损坏后启动 | 在已保存节点标签的测试目录记下 `relay-tabs.json` 的 SHA-256，再写入损坏的 `relay.accounts`。本机可连接，首次打开远程应提示账号读取错误并进入选择页。直接关闭窗口，标签文件的 SHA-256 应保持一致。重新登录后比较 `relay.accounts.*.bak` 与损坏文件的 SHA-256，重启后可读取新账号。 |
| 网页内快捷键 | 点击工作台编辑框，依次核对 Ctrl+N、Ctrl+W、Ctrl+F、F5、Ctrl+R、F11、Ctrl+1、Ctrl+2。每次按键只执行一次，再把焦点移到标题栏重复检查。 |
| 两账号各选五个节点 | 检查同名及跨账号重复 ID 的节点，写入同名存储键、编辑草稿，切换和关闭后重新添加。重启客户端检查登录，同时检查旧响应到达后的续期归属。 |
| 标题栏、键盘和系统集成 | 在 520 宽度切换本机、远程和溢出节点。用 Tab、读屏、中文输入法、文件拖放、多个显示器、系统明暗与休眠恢复，从子窗口打开深链。 |

从仓库用 **64 位 Windows PowerShell 5.1** 运行以下命令，可用便携包中的 SDK 库和系统 WebView2 检查一个 Environment 下的本机页、私密选择页及十个节点 Profile，以及节点挂起后恢复内存中草稿。测试存储写入临时目录，脚本输出系统和运行时版本。

```powershell
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File scripts/windows-client/verify-webview.ps1 -PortableZip .\build\windows-client\dist\LocalAIAgentClient-0.1.4-windows-x64-portable.zip
```

在带 Python 3 的隔离 Windows 桌面中，解压最终便携包，从仓库根目录执行下面的命令，将客户端路径换成解压后的实际路径。脚本启动临时回环后台和真实客户端。它检查损坏账号文件时的本机连接、网页输入框中的 F11 全屏切换，以及探测连续 4 秒返回 503 后原草稿仍可读、登录次数仍为一次。随后检查附件连续两次 401 的续签及错误提示、后台停机、原地址恢复后的自动连接、启动超时和重试。运行时请让客户端保持前台。

```powershell
py -3 scripts/windows-client/verify-local-session.py .\windows\LocalAIAgentClient\bin\Release\net48\LocalAIAgentClient.exe
```

`windows-client-visual` 的 `screens` 作业对当前源码构建的 EXE 运行上述回归，`installer` 作业另行检查安装后的 EXE。

## 界面截图验收

分支 `verify-windows-client-*` 的推送会运行 `.github/workflows/windows-client-visual.yml`。它在 Windows 运行器上编译客户端，用隔离目录启动真实窗口，保存首屏（浅色、深色、窄窗、最大化）、后台未运行、安装失败、下载中、远程登录页、已连接、窗口菜单、恢复后的窗口和附件进度截图，作为 `client-screens` 产物上传。在系统构建号 22000 及以上还会保存最大化按钮悬停和按下截图，并用鼠标单击验证最大化及还原。贴靠浮层的显示与布局选择需在 Win11 桌面验收。脚本 `scripts/windows-client/capture-screens.ps1` 也可在带桌面的 Windows PowerShell 5.1 中单独运行。

对照 0.1.2 安装时关闭最后窗口的情况，可在隔离测试用户中给截图脚本加 `-InstallCloseOnly`。脚本在「正在下载本机后台…」或「正在安装本机后台…」出现时记录阶段并请求关闭窗口。两个阶段均未观察到、关闭请求未发出、发出请求后进程超过 30 秒仍在运行，各有单独的报错。

单独检查最大化按钮时，在开启贴靠布局的 Win11 桌面从仓库根目录运行以下命令，保持客户端在前台。`screen.txt` 记录系统类型、构建号、EXE 的 SHA-256，以及每次单击后读到的窗口状态和期望值。第一次单击应为 `IsZoomed=True`，第二次应为 `IsZoomed=False`。如果 5 秒后仍不符，脚本记录最后读到的值并报错。对照 `maximize-hover.png` 和 `maximize-pressed.png` 检查按下反馈。实际选择贴靠布局按上方桌面验收表操作。

```powershell
.\scripts\windows-client\capture-screens.ps1 -MaxButtonOnly -Exe .\windows\LocalAIAgentClient\bin\Release\net48\LocalAIAgentClient.exe -Out .\build\max-button
```

## 构建和验证

仓库根目录运行以下命令。打包使用 .NET SDK、Python 3、Go（含 race 构建工具链）和 Inno Setup 7。将 `ISCC.exe` 加入 PATH，或通过 `ISCC` 指定其路径。构建器在生成最终包前运行两项旧库迁移测试，并检查 x64 PE 和便携包内容。

```sh
dotnet run --project windows/tests
python3 scripts/windows-client/package.py
```

对用户提供 `build/windows-client/dist` 下的 `-setup.exe` 安装器。该目录中的 ZIP 用于比对安装内容和运行 WebView2 验收。Windows 与 Mac 共用的连接样本位于 `tests/desktop-client/contract.json`。
