# Local AI Agent Windows 客户端

首版面向 Windows 10、11 x64，使用 .NET Framework 4.8、WPF 和系统 Evergreen WebView2。工作台页面、脚本和样式由连接的后台提供。0.1.1 为未签名试用版，Windows SmartScreen 可能提示。

## 使用试用包

- 双击 `LocalAIAgentClient-0.1.1-windows-x64-setup.exe`，按当前用户安装到 `%LOCALAPPDATA%\Programs\LocalAIAgentClient`。安装器创建开始菜单入口并注册 `localaiagent://`。升级时重复运行安装器。
- 客户端需要 .NET Framework 4.8 或兼容就地更新，以及系统 Evergreen WebView2。试用包的 WebView2 版本检查设为 `141.0.3537.50`。安装器提供微软下载入口。[.NET Framework](https://dotnet.microsoft.com/download/dotnet-framework/net48) · [WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/)
- 首次打开选择「本机工作台」或「登录远程 Relay」。本机已有运行中的后台时直接连接，已安装时可点击启动，缺少后台时自动下载一次。独立后台默认安装到 `%LOCALAPPDATA%\Programs\LocalAIAgent`。
- 在远程模式中，点「＋」选择账号和节点。在同一窗口切换页面会保留草稿。点「⋯」可以新建窗口、刷新、页内查找或进入全屏。
- 桌面壳隐藏 PWA 安装及 Web Push 入口的改动在后台网页中，需连接包含本次网页改动的后台。

## Windows 桌面验收

在隔离的 Windows 10 / 11 x64 测试用户中分别记录系统构建号、Framework Release 和 WebView2 版本。先关闭该用户已有的客户端。在同一 PowerShell 窗口设置本次验收的目录，再启动客户端。账号、模式偏好和 WebView2 Profile 写入 `client`。后台只在 `backend` 探测和安装。计划任务和协议注册仍属于当前测试用户。

```powershell
$work = Join-Path $env:TEMP ([guid]::NewGuid().ToString('N'))
$env:LOCAL_AI_CLIENT_DATA_DIR = Join-Path $work 'client'
$env:LOCAL_AI_CLIENT_BACKEND_PREFIX = Join-Path $work 'backend'
$env:IDE_AGENT_REMOTE_HOST_DIR = Join-Path $work 'remote'
$env:IDE_AGENT_DATA_DIR = Join-Path $work 'data'
$env:MINDFS_AGENTS_CONFIG = Join-Path $work 'agents.json'
```

| 操作 | 核对结果 |
| --- | --- |
| 标准用户新装、覆盖、卸载 | 开始菜单、HKCU 协议注册和卸载项正确，原后台继续运行。便携 ZIP 独立启动。 |
| 先进入远程，再进入本机 | 远程可先登录。本机按后台运行、已装停机、未装三种状态给出相应入口。 |
| 窗口操作失败后继续使用 | 在本机模式将测试目录 `client\last-mode` 设为只读，再点「远程」。应显示包含文件路径的原始写入错误，并留在本机。取消只读后再次切换应成功。 |
| 从壳触发安装并观察日志 | Windows PowerShell 5.1 从官方地址下载、验 SHA-256，首次安装后启动一次。下载中取消可直接重试，注册开始后选择暂缓启动会完成注册。核对 exe、installation.json 和计划任务。 |
| 安装临时目录不可用后重试 | 在后台尚未安装的测试用户中，将客户端进程的 `TEMP` 和 `TMP` 指向同一个临时普通文件。进入本机模式后应看到包含失败路径的错误和「重试安装」，此时可正常关闭窗口。再启动复现该错误，将临时文件替换为同名目录，在原窗口点击「重试安装」，应开始下载。 |
| 在本机会话打开附件并轮换令牌、端口 | 先用有效会话下载，再令附件返回一次 401 后下载。两次都应保留发起页的草稿、路径、查询和锚点，保存框回到发起窗口，保存文件与源文件 SHA-256 相同。连续两次 401 显示认证失败。 |
| 账号文件损坏后启动 | 在测试目录写入损坏的 `relay.accounts`。本机可连接，首次打开远程显示读取错误。重新登录后比较 `relay.accounts.*.bak` 与原文件的 SHA-256，重启后可读取新账号。 |
| 网页内快捷键 | 点击工作台编辑框，依次核对 Ctrl+N、Ctrl+W、Ctrl+F、F5、Ctrl+R、F11、Ctrl+1、Ctrl+2。每次按键只执行一次，再把焦点移到标题栏重复检查。 |
| 两账号各选五个节点 | 检查同名及跨账号重复 ID 的节点，写入同名存储键、编辑草稿，切换和关闭后重新添加。重启客户端检查登录，同时检查旧响应到达后的续期归属。 |
| 标题栏、键盘和系统集成 | 在 520 宽度切换本机、远程和溢出节点。用 Tab、读屏、中文输入法、文件拖放、多个显示器、系统明暗与休眠恢复，从子窗口打开深链。 |

从仓库用 **64 位 Windows PowerShell 5.1** 运行以下命令，可用便携包中的 SDK 库和系统 WebView2 检查一个 Environment 下的本机页、私密选择页及十个节点 Profile。测试存储写入临时目录，脚本输出系统和运行时版本。

```powershell
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File scripts/windows-client/verify-webview.ps1 -PortableZip .\build\windows-client\dist\LocalAIAgentClient-0.1.1-windows-x64-portable.zip
```

在带 Python 3 的隔离 Windows 桌面中，解压最终便携包，从仓库根目录执行下面的命令，将客户端路径换成解压后的实际路径。脚本启动临时回环后台和真实客户端。它确认损坏账号文件时本机仍能连接，将焦点放进网页输入框并按 F11 进入、退出全屏，再核对附件连续两次 401 只触发一次续签及最终错误提示。运行时请让客户端保持前台。

```powershell
py -3 scripts/windows-client/verify-local-session.py .\windows\LocalAIAgentClient\bin\Release\net48\LocalAIAgentClient.exe
```

## 界面截图验收

分支 `verify-windows-client-*` 的推送会运行 `.github/workflows/windows-client-visual.yml`。它在 Windows 运行器上编译客户端，用隔离目录启动真实窗口，保存首屏（浅色、深色、窄窗、最大化）、后台未运行、安装失败、下载中、远程登录页、已连接和窗口菜单的整屏 PNG，作为 `client-screens` 产物上传。发布前逐张查看。脚本 `scripts/windows-client/capture-screens.ps1` 也可在带桌面的 Windows PowerShell 5.1 中单独运行。

## 构建和验证

仓库根目录运行以下命令。打包使用 .NET SDK、Python 3、Go（含 race 构建工具链）和 Inno Setup 7。将 `ISCC.exe` 加入 PATH，或通过 `ISCC` 指定其路径。构建器在生成最终包前运行两项旧库迁移测试，并检查 x64 PE 和便携包内容。

```sh
dotnet run --project windows/tests
python3 scripts/windows-client/package.py
```

对用户提供 `build/windows-client/dist` 下的 `-setup.exe` 安装器。该目录中的 ZIP 用于比对安装内容和运行 WebView2 验收。Windows 与 Mac 共用的连接样本位于 `tests/desktop-client/contract.json`。
