# MeteorFlash 项目规划 v3（Windows 专用 · .NET 10 + WPF 纯原生）

> 相对 v2 的变更：**放弃 Tauri 2 + React/NextUI**，改为 **C# / .NET 10 / WPF** 纯原生 Windows 桌面应用。
> 功能范围不变（只有两块：pot 式翻译面板 + Manggo 式划词助手，内置离线翻译）；UI 目标是「类似 pot 的面板观感」，不再复用 pot 源码，改为净室重写。
> v2 方案原文保留在 `PLAN.v2-tauri.md`；`.ref/pot-desktop` 仅作视觉与交互参考，不再作为代码来源。

---

## 0. 结论摘要

- **壳与界面**：.NET 10（LTS）+ WPF，单进程、单 exe；不依赖 WebView2、Node、Rust。面板用 WPF 自定义 `ControlTemplate` + 主题资源字典复刻 pot 的观感（无边框圆角、半透明底、卡片式结果区、明暗主题）。
- **换架构的理由**：v2 的 Tauri 2 方案要装 Rust + MSVC 工具链（本机没有，数 GB），并且复用 pot 的 NextUI 代码意味着整体 GPL-3.0。换 WPF 后：**本机 .NET 10 SDK 10.0.302 与 WindowsDesktop 运行时已就绪，无需安装任何新工具链**；划词/取词/工具条全部是进程内 P/Invoke + 内置 UIAutomationClient；离线推理直接走 ONNX Runtime；UI 只借鉴风格不复制代码，许可自由。
- **同类项目佐证**：STranslate 2.0（WPF / net10.0 / MIT / 8.9k★ / 解压即用 ~53MB）用同一技术栈做出了成熟的 Windows 划词翻译工具；pot 仍是面板观感的蓝本；OpenAI Translator 的引擎抽象、MTranServer 的 ONNX 推理路线作参考。
- **离线翻译**：词典 = ECDICT（SQLite，按需下载，MIT，206MB）；整句 = ONNX Runtime + OPUS-MT 中英 ONNX 量化模型（Apache-2.0，双向合计约 266MB，随包内置）。不再需要 Bergamot WASM 与隐藏 worker 窗口，v2 的 R1/R2（WASM/模型兼容性、后台节流）随之消失。
- **只留 planned 功能**：热键划词 / 输入翻译、托盘、设置、离线 + 精简在线服务、划词助手（拖选/双击 → 单按钮工具条 → 面板）。
- **工期**：约 11–14 人日（见 §9），不增加装环境的前置环节。

---

## 1. 架构重选：候选对比

| 方案 | pot 面板还原 | Win32 划词/工具条 | 离线 MT | 本机工具链 | 体积/内存 | 结论 |
|---|---|---|---|---|---|---|
| **.NET 10 + WPF（选定）** | XAML 自绘，观感约 85–90%，细节需手调 | 最顺手：P/Invoke + 内置 `UIAutomationClient`，同进程 | ONNX Runtime 原生，无 WASM | ✅ SDK 10.0.302 + WindowsDesktop 已装 | 小（STranslate 量级），启动快 | ✅ |
| Tauri 2 + React/NextUI（v2） | 最高（复用 pot 组件与 token） | Rust `windows` crate，可行 | Bergamot WASM（兼容性风险）或 Rust ort | ❌ 需装 Rust + MSVC（数 GB，待批准） | 小，但多一个 WebView2 | 备选，降级为保底 |
| WPF 外壳 + WebView2 面板 | 最高（HTML/CSS 直写） | 同 WPF | 同 WPF | 已装 .NET + Node，但双技术栈 + IPC | 中 | 只有在「必须像素级像 pot」时才值得 |
| WinUI 3 | 自绘模板多，设计器弱 | 可用，但 UIA 需 COM 互操作 | 同 .NET | 需 Windows App SDK，部署较重 | 小 | ❌ 收益不如 WPF |
| Avalonia / Flutter / Qt / PySide | 都是自绘，模仿成本不低于 WPF | 消费系统 UIA 要额外 FFI 或 COM，麻烦 | 可行 | Qt/PySide/Flutter 部分已装 | 中 | ❌ Windows-only 场景无跨平台收益 |
| Electron + React | 高（可沿用 NextUI） | 需 native 模块或外部 helper | onnxruntime-node 可行 | Node 已装 | 大（安装包与常驻内存高） | ❌ 与轻量常驻工具定位相反 |
| Go + Wails | 高（Web UI） | Go 调 UIA COM 痛苦 | 可行 | Go 1.27 已装 | 小 | ❌ 卡在 UIA |

### 参考的开源项目（只借鉴思路/观感，不复制代码）

| 项目 | 技术栈 | 借鉴点 |
|---|---|---|
| **pot-app/pot-desktop**（GPL-3.0，已归档 v3.0.7） | Tauri 1 + React 18 + NextUI | 面板布局与交互：语言栏、源文本区、多服务结果卡、词典卡、热键划词/输入、托盘；视觉 token（圆角、间距、配色、暗色底） |
| **STranslate 2.0**（MIT，8.9k★，~53MB） | WPF / net10.0 / Windows 10+ | 证明同一栈可行：即用即走面板、鼠标划词/热键取词、取词失败转输入翻译、多服务并发结果、开机自启；`.NET 插件化服务` 的思路（首期不做插件系统） |
| **OpenAI Translator** | Tauri + React + TS | 翻译服务统一抽象（引擎无关、故障隔离）与类型安全的前后端约定 |
| **MTranServer v5**（Apache-2.0） | Node + C++ / ONNX Runtime + Firefox NMT | 验证 ONNX Runtime 跑轻量 NMT 的路线与低资源占位；Firefox 模型可作后续「更小体积」的候选 |
| **LMSupply.Translator**（MIT，.NET 10） | C# / ONNX Runtime | OPUS-MT ONNX 的现成 .NET 实现参考；若自研解码周期超预期，可整体替换为依赖该 NuGet |

## 2. WPF 如何做出 pot 的面板观感

从 pot 的 CSS 里**只取值**（色板、圆角、间距、字号、阴影），放进 `Themes/Tokens.xaml`，不改写/复制其组件代码：

- **窗口**：无边框透明窗体 + 圆角 12–16px + 1px 高光描边 + 大阴影；Win11 用 `DwmSetWindowAttribute` 开 Mica/Acrylic，Win10 用 `SetWindowCompositionAttribute` 开亚克力，不支持时退化为纯色半透明底。
- **面板布局**（面板默认 350×420，随内容增高，与 pot 同构）：顶部语言栏（源语言下拉 · 交换 · 目标语言下拉 · 图钉/关闭）→ 源文本区（自增高、占位文案）→ 结果区（每服务一张卡片：服务名/状态/译文；词典结果用音标 + 释义 + 标签结构）→ 底部动作条（复制、字号、清空等）。
- **设置窗**：左侧导航（通用、翻译、服务、划词助手、快捷键、关于）+ 右侧卡片式设置行，同样是圆角卡片 + 明暗主题。
- **自绘控件清单（控制范围，不做通用控件库）**：`ComboBox` 下拉、`ScrollViewer` 细滚动条、`ToggleButton` 开关、`TextBox` 去默认边框、`ToolTip`、`Window` 外框；其余用原生 WPF 控件改样式。
- **主题**：`Light.xaml` / `Dark.xaml` / 跟随系统（`SystemParameters` + `WM_SETTINGCHANGE`），字号缩放走根 `FontSize` 资源。
- **字体**：`Segoe UI Variable`，中文回退 `Microsoft YaHei UI`。
- **验收**：面板同屏截图与 pot 原版并排比对，圆角/间距/字号/暗色底逐项对齐（目标「一眼像 pot」，不追求逐像素）。

## 3. 目标架构与目录

```
入口：全局热键 · 划词助手（拖选/双击）· 托盘
        │
WPF 界面层：PanelWindow（翻译面板）· ConfigWindow（设置）· ToolbarWindow（44×44 单按钮）
        │  MVVM（CommunityToolkit.Mvvm）+ 事件/回调
核心层 MeteorFlash.Core：翻译协调 · 服务实例（Local / OpenAI 兼容 / Bing）· 语言检测
                      · 划词状态机（手势判定/过滤）· 设置 · 日志
        │
平台与资产：Win32 互操作（WH_MOUSE_LL · UIAutomation · 剪贴板/SendInput · RegisterHotKey · 托盘 · DWM）
            ECDICT（SQLite）  ·  ONNX Runtime + OPUS-MT ONNX（en↔zh）+ tokenizer
```

```
MeteorFlash/
  MeteorFlash.sln
  src/
    MeteorFlash.Core/                 # 类库 net10.0，无 UI 依赖，可单测
      Settings/                     # Settings 模型 + JSON 存取
      Translation/                  # ITranslator、TranslationCoordinator、服务实例
        Providers/                  # LocalProvider、OpenAiCompatProvider、BingProvider
      Offline/                      # EcdictStore、OpusMtEngine、SentencePiece/Tokenizer、ModelStore、Downloader
      Selection/                    # GestureDetector（纯函数）、SelectionFilter、SelectionStateMachine
      Text/                         # 语言检测（CJK 占比 + 拉丁词形）、分句
    MeteorFlash.App/                  # WPF net10.0-windows
      App.xaml(.cs)                 # 单实例、DI、异常处理、日志
      Themes/                       # Tokens / Light / Dark / Controls / Panel
      Views/                        # PanelWindow、ConfigWindow、ToolbarWindow、TrayIcon
      ViewModels/                   # PanelVM、Config/*VM
      Interop/                      # NativeMethods、MouseHook、UiaCapture、ClipboardCapture、WindowEx、Dwm
      Services/                     # HotkeyService、TrayService、AutostartService、SingleInstance
      Assets/                       # 图标、i18n JSON（zh-CN / en-US）
  tests/
    MeteorFlash.Tests/                # GestureDetector、分句/语言检测、ECDICT、tokenizer、引擎冒烟
  models/                           # 构建时嵌入资源的模型与清单（manifest + sha256），不进 git 大文件
  tools/model-prep/                 # 仅开发期：下载/校验/裁剪 OPUS-MT ONNX 与 tokenizer 的脚本
  installer/                        # Velopack 打包配置
```

## 4. 功能范围

**做**
- 划词翻译（热键）：选中文本 → 热键 → 面板在鼠标附近翻译。
- 输入翻译：热键/托盘呼出面板直接输入，输入即译；多服务结果并列展示；复制/置顶/字号/清空。
- 托盘、开机自启、单实例、全局热键、服务配置、离线状态、明暗主题、中英 i18n、本地日志。
- 在线服务（精简）：OpenAI 兼容接口（覆盖 OpenAI/DeepSeek/智谱/Ollama 等）+ Bing 免配置。
- 离线服务 `local`（默认，开箱即用）：单词/短语走 ECDICT 词典卡，整句走 OPUS-MT ONNX。
- 划词助手：拖选或双击 → 选区旁 44×44 单按钮工具条 → 点击进面板翻译。

**不做**
截图/OCR/识图、TTS、生词本、剪贴板监听、WebDAV 备份、HTTP 外部接口、自动更新、`.potext` 插件系统（均从范围内剔除）。

## 5. 关键模块设计

### 5.1 窗口与面板

- **常驻隐藏复用**：启动时创建 `PanelWindow`（不显示），热键/工具条只做「定位 + 显示 + 注入文本」，省去每次的窗口/WebView 冷启动；`Deactivated` 后 150ms 隐藏（带防抖，拖滚动条不误隐藏）；图钉可保持显示。
- **定位**：鼠标所在显示器工作区，`mouse + 面板尺寸` 越界时向左/向上翻转并夹紧。
- **工具条**：`WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | WS_EX_TOPMOST`，`ShowWindow(SW_SHOWNOACTIVATE)`，`HwndSource` 钩 `WM_MOUSEACTIVATE → MA_NOACTIVATE`，不夺焦点、不塌选区；WPF 输入若在无激活窗口下收不到点击，退路是同进程内用 Win32 `CreateWindowEx` 自建一个纯 HWND 工具条。
- **生命周期**：关闭面板/设置窗 = 隐藏；仅托盘「退出」真正退出。

### 5.2 全局热键

`RegisterHotKey`（P/Invoke，挂到隐藏消息窗口 `HwndSource`）+ `WM_HOTKEY` 分发：`hotkey_selection_translate`（取词后翻译）、`hotkey_input_translate`（呼出输入面板）。设置页支持组合键录入与冲突提示（`RegisterHotKey` 失败即报占用）。不引入第三方全局热键库。

### 5.3 划词助手

状态机：`IDLE →（拖选松开 | 双击）→ PENDING(60–80ms 等选区落定) → 取词+过滤 → VISIBLE(toolbar) → 点击 → 隐藏 → panel 翻译`；外部点击/滚轮/前台窗口变化/超时(5s)/取词失败回 `IDLE`。

- **钩子**：独立线程 `SetWindowsHookExW(WH_MOUSE_LL)` + `GetMessage` 消息泵；回调只做轻量判定后入队；忽略 `LLMHF_INJECTED` 与光标落在自身进程窗口的事件。
- **手势**（`GestureDetector`，纯函数可单测）：拖选 = 左键 down→up 位移 ≥5px 且持续 ≥40ms；双击 = 两次 down 间隔 ≤ `GetDoubleClickTime()` 且位移在双击阈值内。
- **取词**（`UiaCapture` → `ClipboardCapture`）：
  1. `IUIAutomation.ElementFromPoint(松开点)` → 上溯带 `TextPattern` 的元素 → `GetSelection().GetText(-1)`，并用 `GetBoundingRectangles()` 得锚点；密码框（`IsPassword`）直接排除；
  2. 失败则记录 `GetClipboardSequenceNumber()` → `SendInput(Ctrl+C)`（终端补 `Ctrl+Insert`）→ 轮询 ≤150ms → 读取并恢复原剪贴板文本；
  3. 再失败对焦点控件发 `WM_COPY`。
  UIA 调用放在 MTA 后台线程，避免阻塞 UI 与钩子线程。
- **过滤**：trim 后 1–5000 字、非纯标点/空白、与上次不同、排除进程列表、排除自身窗口。
- **工具条**：竖排胶囊（圆角、半透明深色底），单个「文A」图标按钮 + 悬停提示「翻译」；位置 = 选区矩形右下 + (8,10)，夹在工作区内，放不下翻上方；点击 → 隐藏工具条 → 显示面板并发起翻译。
- **配置**：开关、触发方式（拖选/双击/两者）、自动隐藏毫秒、排除应用、取词模式（自动/UIA/剪贴板）。

### 5.4 离线翻译（服务 `local`）

- **路由**：`local` 与在线服务同接口；词语/短语（单 token、CJK ≤4 字且 ≤32 字符）先查 ECDICT，整句走 NMT；命中词典仍可补一行整句译文（可选）。
- **词典**：`Microsoft.Data.Sqlite` 只读打开 `stardict.db`（连接复用），精确/小写匹配，解析 `phonetic/translation/exchange/tag` 成词典卡数据。ECDICT 包（MIT，206MB）不随包：设置页一键下载 + SHA-256 校验 + 解压到 `%LOCALAPPDATA%\MeteorFlash\dict\`；支持指向已有 `stardict.db`。
- **整句 NMT**：进程内 `Microsoft.ML.OnnxRuntime`（CPU EP，线程数 = 物理核-1），模型为 OPUS-MT（MarianMT）ONNX 量化版：
  - `zh→en`：`encoder_model_quantized` 52.9MB + `decoder_model_merged_quantized` 60.2MB ≈ 113MB；
  - `en→zh`：`encoder_model_quantized` 52.9MB + `decoder_model_merged_quantized` 93.8MB ≈ 147MB；
  - 分词：仓库自带 `tokenizer.json`（SentencePiece）——优先 `Tokenizers.DotNet`（HF tokenizers 绑定）加载；如 native 打包有坑，按 `tools/model-prep` 参考实现最小的 SentencePiece unigram 分词（归一化 + Viterbi + `▁` 处理）。
  - 解码：encoder 一次前向；decoder 用 `decoder_model_merged` 的 `use_cache_branch` + KV cache 贪心解码（`eos` 停、长度上限、`no_repeat_ngram` 可选）；不引入 Beam Search 以控复杂度（质量不够再开）。
  - 工程化：`OpusMtEngine` 按方向懒加载并缓存 `InferenceSession`（同一时间仅持有一个方向，切换时释放另一个）；翻译请求经单线程队列串行执行；结果走 LRU 缓存；长文按句切分逐句翻译再拼装，支持取消（代次令牌）。
  - **词表对齐是头号坑**：tokenizer 与 ONNX 权重必须来自同一模型提交；manifest 固定 commit + 每个文件的 SHA-256，spike 用 20 句中英句子做黄金用例（校验无乱码、无截断、中英混排正确）。
- **模型资产**：en↔zh 两方向 + 两个 tokenizer 共约 **266MB**，随安装包内置；其他语言对（经英语 pivot 或直连 OPUS-MT）后续按需下载。设置页展示模型/词典状态与占用。
- **兜底**：若自研解码/分词卡壳，可选 `LMSupply.Translator`（MIT，.NET 10，OPUS-MT ONNX；已确认别名 zh-en/ja-en/ko-en，en-zh 需用自定义 HF 仓库验证）；更远期可评估 Firefox NMT（~84MB）ONNX 化以把安装包压回去。

### 5.5 在线服务与协调

- `ITranslationService`：`{ Id, Name, NeedConfig, TranslateAsync(text, from, to, ct), ConfigViewModel }`，每个实例独立配置；`TranslationCoordinator` 并发调用启用的服务、按实例返回流式/完成事件、单服务失败不影响其它卡片、同一文本请求去重与取消。
- 首期 Provider：`local`、`openai-compat`（baseURL/model/key/systemPrompt，流式 SSE）、`bing`（免费网页接口，解析结果，失效时明确报错不静默）。
- 语言检测：CJK 字符占比 + 拉丁词形规则；`auto` 源语言实时判定。

### 5.6 设置、托盘、自启、单实例、日志、并发模型

- 设置：`System.Text.Json` 存 `%APPDATA%\MeteorFlash\settings.json`（原子写、schema 版本、服务实例列表与 pot 的 `translate_service_list` 概念对齐）。
- 托盘：`Hardcodet.NotifyIcon.Wpf`（或 WinForms `NotifyIcon`）：左键开设置/面板，右键菜单（翻译面板/设置/重启/退出）。
- 自启：`HKCU\Run` 写当前 exe（带 `--autostart`）；单实例：命名 Mutex + 命名管道/`WM_COPYDATA` 唤醒已有实例；日志：Serilog 文件滚动（`%LOCALAPPDATA%\MeteorFlash\logs`）。
- 线程：UI 线程（WPF）；钩子线程（消息泵）；UIA 取词线程（MTA 后台）；推理队列（后台 `Task` 串行）；剪贴板操作回 STA。

## 6. 依赖与版本（2026-12-14 实测）

- 运行时/工具链：本机 **.NET SDK 10.0.302**、`Microsoft.WindowsDesktop.App` 已装；Windows 11 26200。目标框架 `net10.0-windows`；WPF 自包含发布（不要求用户装运行时）或 framework-dependent 二选一。
- NuGet（已查最新稳定）：`Microsoft.ML.OnnxRuntime 1.32.0`、`Microsoft.Data.Sqlite 11.0.1`、`CommunityToolkit.Mvvm 8.4.2`、`Hardcodet.NotifyIcon.Wpf 2.0.1`、`Tokenizers.DotNet 1.4.1`、`Serilog 4.4.2`、`Velopack 1.2.161`（打包/安装器）。Win32 全部自己 P/Invoke（`NativeMethods.cs`），不引第三方钩子/热键库。
- 资产：ECDICT `ecdict-sqlite-28.zip`（MIT，206MB，按需下载）；OPUS-MT ONNX（Helsinki-NLP，Apache-2.0）+ tokenizer；`ecdict` 表结构保持 `stardict` 以兼容既有 db。

## 7. 许可与署名

- **净室重写**：不复制 pot 的源代码/样式文件，只参考其界面观感与交互；不复制 STranslate/OpenAI Translator/LMSupply 的代码。因此本项目**不承接 GPL**，许可由你定（默认 **MIT**）。
- 署名：README/关于页注明「界面观感与交互致敬 pot-app/pot-desktop」「参考 STranslate 的 Windows 划词工具形态」。
- 第三方：OPUS-MT 模型 Apache-2.0（Helsinki-NLP，ONNX 导出 Xenova/onnx-community）；ECDICT MIT；ONNX Runtime MIT；Tokenizers Apache-2.0；均在 NOTICE 列明。

## 8. 仓库与构建

- 新仓库 `MeteorFlash`，无 pot 提交历史；`.ref/` 不入库。
- 构建：`dotnet build` / `dotnet test`；发布 `dotnet publish -c Release -r win-x64 --self-contained`；安装包用 Velopack 生成（exe 安装器 + 可选增量更新，本期不接自动更新）。模型用构建脚本下载校验后放进 `models/` 以资源嵌入或随发布目录分发。
- 开发期模型准备可用项目约定环境（`pytorch` conda）跑导出/校验脚本；**运行时不需要 Python**。

## 9. 里程碑与验收

| 里程碑 | 内容 | 验收 | 预估 |
|---|---|---|---|
| M0 骨架 | `dotnet new` 建 solution/Core/App/Tests；主题 token 与明暗切换；三窗口骨架 + 托盘 + 单实例 + 设置/日志；CI 可 build/test | `dotnet run` 启动，托盘可用，面板/设置窗按 pot 风格渲染，明暗切换正常 | 0.5–1d |
| M1 面板 + 热键 + 服务 | PanelWindow 完整布局与交互（语言栏/源区/结果卡/动作条）；翻译协调器 + OpenAI 兼容 + Bing；语言检测；热键注册与录入；面板定位/失焦隐藏；设置页初版 | 选中文本按热键出译文；输入即译；截图对比 pot 面板无显著观感偏差 | 2–2.5d |
| M2 离线翻译 | Day1 spike：OPUS-MT ONNX 编解码 + tokenizer + 20 句黄金用例；ECDICT 查询 + 下载校验器；`local` 服务（词典卡 + 整句）；模型随包；离线设置页 | 断网：单词出词典卡、中英整句互译正确；50 词句子热态 ≤1s（现代 4 核 CPU）；缺模型报错可读 | 3–3.5d（含 1d spike） |
| M3 划词助手 | `selection` 状态机 + 五件套（hook/gesture/uia/clipboard/filter）+ ToolbarWindow（不抢焦点/定位/隐藏）+ 设置页 | Chrome/Edge/Word/VSCode/记事本/终端 拖选与双击均弹单按钮工具条，点击 150ms 内出译文、不触发循环；点外/滚轮/超时隐藏 | 3.5–4d |
| M4 打磨发布 | 设置页补全、i18n、图标、Velopack 安装包、干净机回归、README/NOTICE | Win10/11 干净安装即用，断网可译，卸载干净 | 1–1.5d |

合计约 11–14 人日（单人，含调试）；比 v2 少约 2 天：省掉装工具链与剪枝归档代码，多出的 WPF 样式工作与 ONNX 解码相互抵消。

## 10. 风险与对策

| # | 风险 | 对策 |
|---|---|---|
| R1 | ONNX 分词/词表 ID 错位、解码实现有坑（输出乱码/截断） | 固定模型 commit + SHA-256 + 黄金句用例；tokenizer 用现成 HF 绑定，不自造；spike 不过直接换 `LMSupply.Translator` 或转 Ops 导出脚本重导 |
| R2 | WPF 无激活工具条收不到点击或抢焦点 | `WS_EX_NOACTIVATE` + `SW_SHOWNOACTIVATE` + `WM_MOUSEACTIVATE` 三件套，单独验收「点击仍触发」；失败退回同进程原生 HWND 按钮 |
| R3 | UIA 取词覆盖不全（Qt/Java/游戏/远程桌面/终端） | 三层取词兜底 + 静默降级；取词失败时（热键路径）转输入翻译面板 |
| R4 | WPF 自绘控件导致「不够像 pot」 | 先固定 token 与模板清单；面板每改一版与 pot 截图并排比对；限定范围不做通用控件库 |
| R5 | 透明圆角窗 + 亚克力在 Win10/多屏/缩放下的性能或观感问题 | DWM 能力探测 + 纯色半透明回退；只在面板用阴影效果，列表卡片不用 `DropShadowEffect` 堆叠 |
| R6 | 安装包 +266MB 模型 | 仅内置 en↔zh；后续方向按需下载；远期评估 Firefox NMT（~84MB）ONNX 化 |
| R7 | 全局鼠标钩子被杀软/安全软件拦或误报 | 代码签名（可选，需证书）；README 说明；钩子只监听不注入；提供关闭开关（关闭后仅保留热键） |
| R8 | 在线免费接口（Bing）变更/失效 | 独立 Provider，失败仅该卡片报错；主推 OpenAI 兼容与离线 |
| R9 | 自包含发布体积偏大（WPF 约 70–100MB） | 开启 trimming 评估（WPF 支持有限）；或 framework-dependent + 引导装 .NET Desktop Runtime；以 Velopack 打包时实测体积 |

## 11. 待拍板（括号为默认）

1. **确认切到 .NET 10 + WPF**（保留 v2 Tauri 方案为备选，见 `PLAN.v2-tauri.md`；如需回退随时可改）。
2. **许可**（默认 MIT，净室重写，不复制 pot 代码）。
3. **离线模型体积**（默认内置 OPUS-MT int8 双向 ≈266MB，安装包约 300MB+；若想更小：只内置 en→zh，或两方向都改为首次按需下载）。
4. **在线服务首期**（默认 OpenAI 兼容 + Bing）。
5. **发布形态**（默认自包含 win-x64 + Velopack 安装器，未签名）。
6. **是否开工 M0**（本机工具链已就绪，无需安装新依赖，确认即可开始）。
