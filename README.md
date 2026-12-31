# MeteorFlash

简体中文 | [English](README.en.md)

Windows 专用的轻量翻译工具：**pot 风格的翻译面板** + **Manggo 式划词助手**，内置离线词典与离线神经机器翻译。

<p align="center">
  <img src="docs/images/panel-dark.png" width="330" alt="MeteorFlash 深色翻译面板">
  <img src="docs/images/panel-light.png" width="330" alt="MeteorFlash 浅色翻译面板">
</p>

- 技术栈：.NET 10 + WinForms 自绘（无 WebView；仅引用 UIAutomation 组件读取选区，不使用 WPF 窗口），净室重写，MIT。
- 常驻主进程只做托盘 / 热键 / 鼠标钩子 / 自绘面板 / 在线服务；离线 ONNX 推理放在按需启动、空闲自动退出的独立工作进程 `MeteorFlash.OfflineHost`。
- 轻量常驻：主进程后台常驻时私有内存约 15–25 MB（空闲实测约 15 MB）；离线 ONNX 模型只在按需启动的独立工作进程中加载、空闲自动退出，不占用主进程常驻内存。
- 界面观感与交互致敬 [pot-app/pot-desktop](https://github.com/pot-app/pot-desktop)。

## 功能

| 模块 | 说明 |
|---|---|
| 翻译面板 | 350px 宽 pot 风格面板：源文本输入、源/目标语言选择、多服务并列结果卡、词典卡、复制/重试/折叠/置顶、明暗主题、失焦自动隐藏（150ms）、图钉固定。支持**动态翻译**（输入停顿 0.8s 自动翻译）、**第二目标语言**（源语言自动检测且与目标相同时改译）、**精简显示**（隐藏原文 / 隐藏语言栏）、**记住窗口位置**（拖动后下次沿用，否则跟随鼠标）。 |
| 全局热键 | 默认 `Ctrl+Alt+D`：有选中文本时读取选区并呼出面板翻译（划词），没有选中文本时打开面板输入（面板已打开则收起）。热键是显式操作，非终端 GUI 应用中优先使用一次受控 Ctrl+C 读取「实际选中内容」（先备份并立即还原剪贴板），规避 UIA 文本偏移；终端类进程跳过 Ctrl+C（中断信号），仍先尝试 UIA / Win32 Edit 安全读取。始终受截图/标注工具与排除进程保护。无选区时已缩短剪贴板等待（普通应用 180ms，PDF 阅读器保持完整等待）以加快面板唤起。可在设置中修改。 |
| 在线服务（免配置） | 火山翻译、腾讯翻译君、彩云小译、Papago，全部无 Key、国内直连；每个独立开关、失败隔离，单条失败不影响其它卡片。**服务健康检测**：连续失败 3 次后熔断（60 秒起指数退避，最长 5 分钟），冷却后自动探测恢复，点卡片重试可立即解除。**本地翻译缓存**：成功译文在当前进程内存中按 LRU 缓存（最多 300 条、15 分钟过期、可关闭），重复内容不再请求服务，退出即清空、不写磁盘。 |
| 在线服务（官方 API，需 Key） | 火山引擎机器翻译（AK/SK 签名，每月免费 200 万字符）、小牛翻译（APPID + API-KEY，每日赠 100 积分 ≈ 20 万字符）、百度翻译（APPID + 密钥，标准版 5 万字符/月，个人认证后 100 万字符/月）。设置 → 服务设置里**列表只显示已添加的服务并负责开关**，页面底部常驻「内置服务 / 自定义服务」入口可添加或移除（已启用或已配置的服务移除前会确认）；点击条目进入二级配置页填凭据与额度上限；默认关闭。**凭据使用 Windows DPAPI 按当前用户加密保存在本机 `settings.json`**，换 Windows 用户或换机后需重新填写。**本机额度保护**：按官方文档默认上限在本地累计输入字符（火山/百度按月、小牛按日，跨期自动清零），达到上限后直接跳过该服务不发请求，可在配置页修改上限（0 为不限制、留空恢复默认）。 |
| OpenAI 兼容 | 任意 Chat Completions 接口（OpenAI / DeepSeek / OneAPI / Ollama 等），支持 SSE 流式解析；在服务列表点击「OpenAI 兼容」进入二级配置页填写 BaseUrl / Key / 模型，API Key 同样 DPAPI 加密；也可在「自定义服务」中添加多个 OpenAI 兼容接口并分别命名。 |
| 离线翻译 `local` | 英→中单词/短语查 **ECDICT**（SQLite 只读，按需下载，MIT）；整句走 `OfflineHost` 的 **OPUS-MT（MarianMT）ONNX int8**（en↔zh）。优先使用带 KV cache 的 **merged decoder**，每步只算新 token；质量档可选快速（贪心）/ 均衡（beam=2）/ 高质量（beam=4），旧版非缓存 decoder 自动回退。 |
| 划词助手 | 低级鼠标钩子（`WH_MOUSE_LL`）+ 手势判定（拖选 / 双击 / Shift+点击扩展选区）→ 默认用无副作用方式读选区：UI Automation `TextPattern` 直读 + 经典 Win32 `Edit` 控件消息直读（`EM_GETSEL` + `WM_GETTEXT`，密码框拒绝）→ 选区旁弹出 32×32 单按钮无激活工具条（`WS_EX_NOACTIVATE`，不抢焦点）→ 点击后进入面板翻译。可选**取词兼容模式**（默认关闭）：安全读取失败时受控模拟一次 Ctrl+C 并备份/还原剪贴板，用于兼容 Electron / Qt 等不暴露选区的应用；终端类进程不会发送 Ctrl+C。**PDF 优先使用剪贴板取词**默认开启，修复部分 PDF 阅读器（尤其 LaTeX 编译的 PDF）UI Automation 选区文本偏移的问题，关闭后可恢复纯安全读取。两者均受截图工具与排除进程保护。 |
| 其它 | 托盘、单实例（重复启动唤醒已有实例）、开机自启、设置窗（通用 / 服务 / 划词助手 / 离线翻译 / 快捷键 / 关于）、中英界面、日志滚动文件。安装包分**完整离线版**（内置模型 + 精简词典）与**轻量在线版**（不含离线资源，体积小）。 |

**不做**：截图/OCR、TTS、生词本、剪贴板监听、WebDAV、HTTP 外部接口、自动更新、`.potext` 插件系统。

## 目录结构

```
MeteorFlash.slnx
src/
  MeteorFlash.Core/          # 设置、语言检测、服务抽象、4 个免配置服务、OpenAI 兼容、Local、协调器、ECDICT、OfflineClient、手势判定
  MeteorFlash.App/           # WinForms：自绘面板/工具条/设置窗、主题、P/Invoke、热键、鼠标钩子、取词、托盘、控制器
  MeteorFlash.OfflineHost/   # 离线工作进程：命名管道服务 + Unigram 分词器 + OPUS-MT ONNX 引擎
tests/
  MeteorFlash.Tests/         # 轻量测试运行器（无第三方框架）
tools/
  model-prep/                # 模型下载脚本
  DictSlimmer/               # ECDICT 精简工具
  build-installer.ps1 / installer.iss / publish.ps1 / sign.ps1 / make-icon.py
models/                      # 模型目录（大文件不入库，见 models/README.md）
docs/plans/                  # 设计与规划文档（当前 v4；历史 v3 / v2 方案同目录留存）
docs/images/                 # README 截图
spikes/                      # 研究阶段产物：面板原型对比、免配置服务实测、OPUS 原型（见 spikes/README.md）
.github/                     # CI、Issue / PR 模板
```

规划文档：[当前方案 v4（WinForms + 离线工作进程）](docs/plans/PLAN.md)；历史方案 [v3（WPF）](docs/plans/PLAN.v3-wpf.md)、[v2（Tauri 2）](docs/plans/PLAN.v2-tauri.md)。变更记录见 [CHANGELOG.md](CHANGELOG.md)。

## 构建与运行

需要 .NET SDK 10（本机已装 10.0.302），以及 Windows 10/11。

```bash
dotnet build MeteorFlash.slnx -c Release
# 启动（托盘常驻）
src/MeteorFlash.App/bin/Release/net10.0-windows/MeteorFlash.exe
```

离线模型与 ECDICT 下载见 `models/README.md` 与设置窗的「离线翻译」页。若模型或离线工作进程缺失，仅 `local` 卡片显示失败，其它在线服务不受影响。源码运行默认使用仓库根目录 `models/`；完整离线版安装包已内置 merged 模型与精简词典。

### 命令行自检

```bash
# 4 个免配置在线服务实测（不启动界面）
MeteorFlash.exe --selftest online
# 离线整句 en→zh / zh→en（通过命名管道拉起 OfflineHost）
MeteorFlash.exe --selftest local
MeteorFlash.exe --selftest local-en
# ECDICT 状态/查询
MeteorFlash.exe --selftest dict
# 离屏渲染面板到 PNG（dark|light；可选 compact / hideLang / remember 验证精简显示与记住位置）
MeteorFlash.exe --selftest render out.png dark "Hello World" [compact]
# 动态翻译冒烟（面板打开后不按键，输入变化自动翻译）
MeteorFlash.exe --selftest dynamic
```

### 测试

```bash
dotnet run --project tests/MeteorFlash.Tests -c Release
```

### 打包发布（Windows 安装包）

采用 **Inno Setup 6.3+ / 7（按用户安装，免管理员权限）**：安装到 `%LOCALAPPDATA%\Programs\MeteorFlash`，写入当前用户的卸载项，「设置 → 应用 → 已安装的应用 / 控制面板 → 程序和功能」里可卸载；目标机不需要预装 .NET 或其它软件（发布目录自带 win-x64 运行时）。

```powershell
# 构建机一次性安装 Inno Setup 6.3+ 或 7（例如 winget install JRSoftware.InnoSetup）
powershell -ExecutionPolicy Bypass -File tools\build-installer.ps1
# 完整离线版 → dist\MeteorFlash-Setup-<版本>.exe；发布目录：publish\MeteorFlash-win-x64\
powershell -ExecutionPolicy Bypass -File tools\build-installer.ps1 -Variant lite
# 轻量在线版 → dist\MeteorFlash-Setup-<版本>-lite.exe；发布目录：publish\MeteorFlash-lite-win-x64\
powershell -ExecutionPolicy Bypass -File tools\build-installer.ps1 -Variant all
# 同时构建两个版本；配置签名证书后加 -Sign 可同时签名程序与安装包
```

- `tools\publish.ps1`：`dotnet publish -r win-x64 --self-contained` 发布主程序与离线宿主（合并到同一目录共用运行时）→ 完整版用 `tools\DictSlimmer` 把官方 ECDICT 全量库重建成精简词典（只保留查询用的 9 列与 word 主键索引，340 万词条不删，812MB → 305MB）并复制 encoder + merged decoder + tokenizer → 轻量版跳过词典与模型 → 裁剪多语言资源（只留 `zh-Hans`，英文为中性资源）、用不到的 WPF 程序集（保留 UIAutomation 及 PresentationCore 依赖链）、`onnxruntime*.lib` 与调试工具 → 校验必备文件。首次运行会从 NuGet 下载 win-x64 运行时包；不要开 Trim/AOT。
- `tools\installer.iss`：安装脚本（AppId 固定，可覆盖升级复用同一卸载项；卸载时清理开机自启 Run 项；用户配置 `%APPDATA%\MeteorFlash` 保留）。安装向导语言：**中文 + 英文**（Inno 安装目录存在 `Languages\ChineseSimplified.isl` 时提供中文，否则仅英文）。
- 仅重打安装包（复用已发布目录）：`build-installer.ps1 -SkipPublish`；指定 ISCC：`-Iscc <路径>`。
- 两个版本使用同一 AppId，可直接覆盖安装；完整版发布目录约 931MB（merged 模型约 481MB + 精简词典 305MB + 运行时/程序约 145MB），轻量版约 144MB（以实际构建为准）。覆盖安装轻量版不会自动删除完整版已有的离线资源。
- 代码签名：`tools\sign.ps1` 支持 PFX 或当前用户证书存储，`build-installer.ps1 -Sign` 会依次签主程序、离线宿主与安装包；CI 签名配置见 [docs/RELEASING.md](docs/RELEASING.md)。未签名安装包可能触发 Windows SmartScreen 提示。
- 版本号唯一来源为根目录 [Directory.Build.props](Directory.Build.props)。

## 配置与数据位置

- 设置：`%APPDATA%\MeteorFlash\settings.json`（原子写；首次启动会从旧目录 `%APPDATA%\pot-meteor` 自动复制配置）
- 日志：`%LOCALAPPDATA%\MeteorFlash\logs\app.log`（512KB 轮转，保留 1 份）
- ECDICT：程序目录下的 `dict/stardict.db`（如 `bin/.../dict/stardict.db`；旧版 `%LOCALAPPDATA%\pot-meteor\dict\` 的词典首次启动自动迁移过来）
- 模型：程序目录或仓库根目录下的 `models/en-zh`、`models/zh-en`

## 安全与隐私

- API Key / Secret Key 在写入 `settings.json` 前使用 Windows DPAPI（当前用户范围）加密，界面输入框默认掩码显示；旧版明文配置首次启动自动迁移为密文。换 Windows 用户或换机后凭据无法解密，需要重新填写。
- 翻译缓存仅存在于当前进程内存，不写磁盘、不上传；可在设置 → 常规设置中关闭。
- 划词助手默认只做无副作用读取；兼容模式默认关闭。PDF 阅读器默认优先使用受控 Ctrl+C（可在「划词助手」中关闭），以规避 LaTeX PDF 的 UI Automation 选区文本偏移。全局热键在非终端 GUI 应用中优先受控 Ctrl+C 以取得实际选中内容，终端类进程跳过 Ctrl+C。所有路径始终受截图/标注工具识别与排除进程列表约束，剪贴板在读取后立即还原。

## 离线引擎

- 分词：直接解析 `tokenizer.json` 的 Unigram 词表做 Viterbi 编码；`en-zh` 在源序列前加 `>>cmn_Hans<<` 目标语言标记。
- 推理：编码器一次前向；优先使用 `decoder_model_merged_quantized.onnx` 的 KV cache：首步计算全量，之后每步只喂最后一个 token 与缓存的 K/V（encoder cross-attention 缓存只算一次）。支持贪心（beam=1，默认）与 beam search（2 / 4，设置 → 离线翻译中调整），beam 4 质量通常更好但约慢 2–5 倍。旧目录只有非缓存 `decoder_model_quantized.onnx` 时自动回退到旧贪心实现。
- 生命周期：主进程通过命名管道（`MeteorFlash-offline-<pid>`）发送 JSON 行协议；首次离线整句请求时拉起 `MeteorFlash.OfflineHost.exe`，空闲 `OfflineIdleMinutes`（默认 3 分钟）自动退出；子进程崩溃后下次请求自动重启。ECDICT 查询留在主进程（SQLite 只读 + 4MB 缓存）。

## 已知限制 / 未验证项

- 免配置在线服务来自社区逆向的公开接口，非官方承诺，可能随时失效；已实测（2026-12-14）：火山 0.2–0.8s、腾讯翻译君 0.15–0.7s、彩云 0.04–0.5s、Papago 0.5–2.6s，四个中英双向均可用。pot 内置 Bing、Lingva、腾讯交互、有道、百度 hjfile、MOJi 等接口已失效，未内置。
- 三家需 Key 的官方 API 已按各自官方文档实现：百度通用翻译 API（MD5 签名）、小牛翻译 v2 文本翻译（参数 ASCII 排序 + MD5 权限串）、火山引擎机器翻译 `TranslateText`（火山 OpenAPI V4 HMAC-SHA256 签名，区域 `cn-north-1`）。已用假凭据实测三家端点可达且错误响应能被正确解析（百度 52003、小牛 20001、火山 `ResponseMetadata.Error`），**尚未用真实凭据做端到端翻译验证**。
- 离线模型体积：`encoder_model_quantized` 50.4MB + `decoder_model_merged_quantized` 184.3MB + tokenizer 6.1MB ≈ **241MB / 方向**，双向约 **482MB**；完整离线版安装包只携带 merged decoder，非缓存旧 decoder 仅在开发目录存在时用于回退。
- 离线翻译默认贪心解码以优先延迟；可在设置中切到 beam=2 / 4 提升质量。短问候语在贪心模式下仍可能出现生硬译文（如 "Hello, world!"），beam 模式通常更稳。
- 取词分两层：**划词助手（拖选/双击）默认走无副作用读取**——UI Automation `TextPattern`（向上 6 层 + 有界向下 3 层）与经典 Win32 `Edit` 控件消息直读；未暴露 `TextPattern` 的应用（部分 Electron/Qt 应用等）可手动复制后粘贴进面板、用热键，或在设置中开启「取词兼容模式」。**PDF 阅读器**（Edge / Chrome / WPS 等标题含 `.pdf` 的窗口，Adobe Acrobat / SumatraPDF / Foxit / PDF-XChange / Nitro / PDFgear / UPDF 等进程）在划词助手中默认优先使用受控 Ctrl+C，因为部分 PDF（尤其 LaTeX 编译）的 `TextPattern` 选区文本会偏移；可在「划词助手」中关闭「PDF 优先使用剪贴板取词」。**热键取词**在非终端 GUI 应用中一律优先受控 Ctrl+C，直接复制实际选中内容；终端类进程跳过 Ctrl+C（避免中断信号），仍先安全读取。受控 Ctrl+C 始终先备份剪贴板、等物理按键松开、读回后立即还原，并受截图/标注工具与排除进程保护。
- ECDICT 下载会依次尝试 GitHub Release 与两个加速镜像（gh-proxy.com、ghfast.top）；本机实测镜像可连但速度较慢，完整 206MB 下载未跑完，代码用模拟 stardict.db 验证了查询/变形回查/换行解析。若下载不便，可自行下载 `ecdict-sqlite-28.zip` 解压出 `stardict.db` 放到程序目录的 `dict/` 下。
- 设置窗为 pot 风格自绘实现（左侧 Logo + 导航，右侧圆角卡片设置行，NextUI 风开关 / 输入框 / 下拉 / 快捷键录入，自绘细滚动条）。真实桌面交互（下拉、主题切换、滚轮）仍建议手动过一遍。

## 许可与署名

- 本项目：MIT（`LICENSE`）。界面观感与交互致敬 pot-app/pot-desktop（GPL-3.0），未复制其代码。
- 第三方：OPUS-MT / onnx-community ONNX 转换（Apache-2.0，模型来自 Helsinki-NLP/opus-mt-en-zh、opus-mt-zh-en）、ECDICT（MIT）、ONNX Runtime（MIT）、Microsoft.Data.Sqlite（MIT）。
