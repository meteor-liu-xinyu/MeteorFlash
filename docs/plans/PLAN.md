# MeteorFlash 项目规划 v4（Windows 专用 · 内存优先：.NET 10 + WinForms 轻壳 + 自绘面板 + 离线工作进程）

> 相对 v3 的变更：**界面从 WPF 换成 WinForms 自绘**（本机实测：WPF 只要创建过窗口，私有内存 ~90MB 且关窗不回落；WinForms 仅 ~12–17MB）；**离线 ONNX 推理移入独立工作进程**，按空闲退出，主进程常驻内存不随模型增长。
> 功能范围不变；不新增任何本机环境（仍只用已装的 .NET 10 SDK）。v3（WPF）保留在 `PLAN.v3-wpf.md`，v2（Tauri 2）保留在 `PLAN.v2-tauri.md`。

---

## 0. 结论摘要

- **目标形态**：一个常驻托盘的轻量主进程（WinForms 消息循环 + 托盘 + 热键 + 划词钩子/取词 + 自绘 pot 风格面板 + 在线服务协调），离线神经网络推理放在按需启动、空闲自动退出的子进程里。
- **换掉 WPF 的依据（本机实测，见 §1）**：.NET 10 下最小探针——WinForms 仅托盘：私有 11.9MB / 工作集 39.5MB；窗口创建后隐藏：16.6MB / 55.7MB。WPF 无窗口时 11.2MB，但**一旦创建窗口（无论透明与否、硬件还是软件渲染）私有内存跳到 84–91MB、工作集 129–144MB、线程 40+，且关闭窗口后不回落（指进程仍常驻时；进程退出后由系统回收，不必测）**。对常驻小工具，这是 5 倍以上的差距。
- **内存分层**：主进程常驻约 15–25MB 私有内存（实测基线 + 业务余量）；ONNX 模型（OPUS-MT int8，双向约 266MB）只在离线工作进程存活期间占用（预计 +150–300MB，未实测），空闲 3–5 分钟自动退出，内存确定性地归还系统；ECDICT 查询留在主进程（SQLite 缓存限 4MB）。
- **环境**：仍只用本机已装的 .NET SDK 10.0.302 + Desktop 运行时 10.0.10；MSVC/Windows SDK、Rust 均未装，本方案不需要。
- **代价**：pot 观感靠自绘（估 80–88%，略低于 WPF 的 85–90%）；动画与矢量缩放不如 XAML 顺手；离线引擎多一个进程和一条命名管道协议。
- **工期**：约 11–14 人日（§10），与 v3 持平。

---

## 1. 内存实测（本机，.NET 10.0.10，Release，启动 2.5s 后，最小探针）

| 形态 | 私有内存 | 工作集 | 线程 |
|---|---|---|---|
| WinForms 仅托盘图标（无窗口） | 11.9 MB | 39.5 MB | 10 |
| WinForms 窗口创建后隐藏 | 16.6 MB | 55.7 MB | 16 |
| WPF 无窗口（仅 Application 循环） | 11.2 MB | 38.3 MB | 9 |
| WPF 面板创建后隐藏（透明窗） | 90.2 MB | 143.7 MB | 42 |
| WPF 面板创建后隐藏（非透明窗） | 91.4 MB | 142.6 MB | 42 |
| WPF 面板创建后隐藏（强制软件渲染） | 84.3 MB | 129.3 MB | 41 |
| WPF 面板关闭后 | 84.4–90.1 MB | 127.3–133.3 MB | 40–41 |
| 参考：本机某 WebView2 应用当前 6 个进程合计 | — | 约 153 MB | — |

说明：以上是手写最小探针（单窗口、一个 Border/TextBlock），不是完整应用；WPF 数值是创建过任一窗口之后的水位（关闭窗口不释放）；参考 WebView2 进程来自本机正在运行的其它应用，仅用于量级对比。ONNX 模型内存未实测（未下载模型），按权重与运行时估算，且由架构保证不落在主进程。

结论：**要让「常驻翻译工具」的常驻内存维持在 20MB 量级，界面不能用 WPF/WebView，离线模型不能常驻主进程。**

## 2. 其他架构候选（内存 × 观感/工作 × 环境）

| 方案 | 常驻内存量级 | pot 观感 / 开发量 | 本机环境 | 结论 |
|---|---|---|---|---|
| **.NET 10 + WinForms 轻壳 + 自绘面板 + ONNX 子进程（选定）** | ✅ 主进程 15–25MB；面板复用不增窗口开销；模型仅在子进程 | 自绘控件：80–88%，工作量与 WPF 模板相当但动画弱 | ✅ 已装 .NET 10，无需新装 | ✅ |
| .NET 10 + WPF（v3 方案） | ⚠️ 创建面板后常驻私有 ~90MB | XAML 模板/动画/富文本更顺，85–90% | ✅ 已装 .NET 10 | 备选：能接受 ~90MB 就选它，UI 最省心 |
| C++ Win32 + Direct2D/DirectWrite 自绘 | ✅ 最低（约 5–15MB，exe 几 MB） | 完全可控但开发量最大（+40–60%）；富文本/IME/滚动全手写 | ❌ 需装 MSVC Build Tools + Windows SDK（数 GB）；本机只有 mingw gcc，可编但不标准 | 只在追求极致轻量且愿装环境时考虑 |
| Go + 纯 Win32 GDI（无 WebView） | ✅ 低（约 10–25MB） | 观感与富文本实现费劲；Go 调 UIA COM 很痛苦 | ✅ Go 1.27 已装 | ❌ 卡在 UIA 互操作 |
| Flutter Windows | ❌ 引擎基线约 80–150MB | 自绘可控；Win32/UIA 需 FFI，取词痛苦 | ✅ Flutter 3.47.9 已装 | ❌ 内存无优势 |
| Python + PySide6 | ❌ 约 80–150MB，打包臃肿 | QSS 模仿 NextUI 费劲 | ❌ 需装 PySide6 | ❌ |
| Tauri 2 / Wails / Electron（WebView2/Chromium） | ❌ 多进程内核，空闲也 100MB+ | 最高（可复用 React/NextUI） | Tauri 需 Rust+MSVC（未装）；Wails 有 Go；Electron 有 Node | ❌ 与「内存开销小」直接冲突 |
| Rust + egui/Slint | ✅ 低（15–35MB） | egui 中文富文本与 pot 观感吃力；Slint 许可需注意 | ❌ 需装 Rust + MSVC | ❌ |

参考项目结论不变：pot 是观感蓝本；STranslate 2.0（WPF）证明 Windows 划词工具形态可行但用 WPF 是同量级内存；MTranServer/LMSupply 验证 ONNX Runtime 跑轻量 NMT。WinForms 自绘路线没有直接可抄的开源翻译项目，需要自己把控观感。

## 3. 内存优先的设计要点

1. **一个 UI 技术，零 WebView**：WinForms 自绘面板、设置窗、工具条；不引 WPF/WebView2/浏览器内核。
2. **面板常驻隐藏复用**：WinForms 隐藏窗口只增加约 5MB（实测 16.6MB vs 11.9MB），换来热键呼出无冷启动；不采用「隐藏即销毁」。
3. **离线推理外置进程 `MeteorFlash.OfflineHost`**：
   - 主进程首次需要离线整句翻译时按需拉起（命名管道，请求-响应 JSON 行协议，带请求 id/取消）；
   - 子进程持有 ONNX Runtime + tokenizer + 当前方向的 `InferenceSession`，同一时间只保留一个方向；
   - 空闲 `offline_worker_idle_minutes`（默认 3 分钟）无请求自动退出；子进程崩溃不影响主进程，下次请求重新拉起；
   - 设置项「离线引擎常驻（更快）/ 空闲退出（更省内存，默认）」；子进程退出后主进程内存回到基线；
   - 冷启动延迟（进程启动 + 会话加载 + 首次推理）在 M2 实测并写进说明；若 >1.5s 明显影响体验，可把默认空闲时间调到 10 分钟。
4. **ECDICT 留在主进程**：只读 SQLite，`PRAGMA cache_size=-4000`（约 4MB）、关闭 mmap；词典下载用流式解压，不整包进内存。
5. **其它守则**：启动不预热模型；日志滚动小文件；`HttpClient` 单例；结果区用虚拟化/按需绘制，不缓存整页位图；避免 LOH 大分配。
6. **Worker 仅引用推理相关包**（ONNX Runtime、Tokenizers、System.Text.Json），不加载任何 UI/服务代码，保证子进程自身也轻。

## 4. pot 面板观感在 WinForms 里的实现

- **tokens**：仍从 pot 的 CSS 只取值（色板、圆角、间距、字号、阴影）落到 `Theme.cs` / `theme.json`；明暗主题 + 跟随系统。
- **窗体**：`FormBorderStyle.None` + 自绘；Win11 用 `DwmSetWindowAttribute(DWMWA_WINDOW_CORNER_PREFERENCE, DWMWCP_ROUND)` 得圆角；Win10 回退 `SetWindowRgn` 圆角（边缘略硬）或方角纯色；亚克力用 `SetWindowCompositionAttribute`（Win11 拖动可能滞涩，默认关，可配置），默认用双缓冲自绘的实色/半透明底 + 1px 高光描边。`DoubleBuffered = true`、`SetStyle(OptimizedDoubleBuffer | AllPaintingInWmPaint | UserPaint)`。
- **面板布局**（350×420 起，随内容增高）：自绘语言栏（自绘下拉：`ToolStripDropDown` 承载列表）→ 源文本区（边框化 `RichTextBox`，支持选区/IME）→ 结果卡列表（每服务一张圆角卡，词典卡用音标/释义/标签排版；译文用只读 `RichTextBox` 保持可选可复制）→ 底部动作条（自绘图标按钮 + 悬停态）。
- **设置窗**：左侧自绘导航（通用、翻译、服务、划词助手、快捷键、关于）+ 右侧卡片式设置行（自绘开关、下拉、输入框）。
- **工具条**：WinForms 天然支持无激活窗口——`ShowWithoutActivation => true` + `CreateParams.ExStyle |= WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | WS_EX_TOPMOST`，`Show()` 即 `SW_SHOWNOACTIVATE`；`WM_MOUSEACTIVATE` 经 `WndProc` 重写返回 `MA_NOACTIVATE`。比 WPF 更直接（原 R2 风险明显降低）。
- **DPI**：`Application.SetHighDpiMode(PerMonitorV2)`，自绘尺寸/字号按 `DeviceDpi` 缩放。
- **原型对比（2026-12-14，`spikes/panel-compare/`）**：用同一套逻辑坐标（350×542）和 pot 深色 token 做了 WPF 与 WinForms 两个静态原型，2x 渲染后与 pot 真实截图（`asset/1.png` 裁切）并排见 `spikes/panel-compare/out/compare-dark.png`。静态观感两者都在 pot 的 ~90%，肉眼不易分辨；差异集中在图标集（pot 为 react-icons + 品牌 SVG，原型用 MDL2 + 近似图形）、文字栅格化（DirectWrite / GDI+ / WebView2）、以及动态交互（hover、滚动、选中、IME、过渡）——静态稿没有覆盖后者。全量面板 UI 估算：WPF 3.5–4.5 人日；WinForms 5–6.5 人日（多出的 1.5–2.5 人日几乎全在自绘交互与状态）。
- **验收**：面板截图与 pot 并排比对；目标是「一眼像 pot」（圆角、卡片层次、配色、紧凑排版），不追求逐像素；动画只做简单的 hover/淡入，不做复杂过渡。

## 5. 目标架构与目录

```
主进程 MeteorFlash.App（WinForms 轻壳，常驻 ~15–25MB 私有内存）
  ├─ 入口：全局热键 · 划词助手（拖选/双击 → 单按钮工具条）· 托盘
  ├─ 界面：PanelForm（自绘 pot 风格）· ConfigForm · ToolbarForm（WS_EX_NOACTIVATE）
  ├─ 核心：翻译协调 · 服务实例（OpenAI 兼容 / 免配置在线 / Local 路由）· 语言检测 · 设置 · 日志
  ├─ 本机：Win32（WH_MOUSE_LL · UIAutomation · 剪贴板/SendInput · RegisterHotKey · 托盘 · DWM）
  └─ 词典：ECDICT（SQLite 只读，缓存 4MB）
        │  命名管道（按需启动 · 空闲退出 · 请求 id/取消）
离线工作进程 MeteorFlash.OfflineHost（仅离线整句时存活）
  └─ ONNX Runtime（CPU）· OPUS-MT int8 en↔zh · tokenizer · 贪心解码 + KV cache
```

```
MeteorFlash/
  MeteorFlash.sln
  src/
    MeteorFlash.Core/                 # net10.0 类库：设置、翻译抽象与在线服务、语言检测、分句、划词纯逻辑、词典、worker 协议客户端
    MeteorFlash.App/                  # WinForms net10.0-windows：自绘 UI、互操作、托盘/热键/钩子、状态机
      Theme/ Views/ ViewModels/ Interop/ Services/ Assets/
    MeteorFlash.OfflineHost/          # 控制台 net10.0：命名管道服务 + OpusMtEngine + tokenizer
  tests/
    MeteorFlash.Tests/                # 手势、分句、语言检测、ECDICT、tokenizer、引擎黄金句、管道协议
  models/                           # 构建时嵌入/随发布分发的 OPUS-MT 模型与 manifest(sha256)
  tools/model-prep/                 # 开发期模型下载/校验/裁剪脚本（运行时不需要 Python）
  installer/                        # Velopack 打包
```

## 6. 功能范围

**做**：热键划词翻译、输入翻译（多服务并列结果、复制/置顶/字号/清空）、托盘、自启、单实例、热键/服务/外观设置、中英 i18n、本地日志；在线 OpenAI 兼容 + 免配置在线（火山/腾讯翻译君/彩云/Papago，见 §7.5）；离线 `local`（ECDICT 词典卡 + OPUS-MT 整句）；划词助手（拖选/双击 → 44×44 单按钮工具条 → 面板）。
**不做**：截图/OCR/识图、TTS、生词本、剪贴板监听、WebDAV、HTTP 外部接口、自动更新、`.potext` 插件系统。

## 7. 关键模块

### 7.1 窗口与面板
- 启动时创建并隐藏 `PanelForm`（`ShowInTaskbar=false`、`StartPosition=Manual`）；热键/工具条只做「定位 + 显示 + 注入文本」；`Deactivate` 后 150ms 隐藏（防抖）；图钉保持显示；关闭面板/设置 = 隐藏，托盘「退出」才退出。
- 定位：鼠标所在显示器工作区，越界翻转到左/上并夹紧。

### 7.2 全局热键
`RegisterHotKey` + 隐藏消息窗口（`NativeWindow`）收 `WM_HOTKEY`；单一「翻译」热键：有选中文本→取词并呼出面板翻译，无选中→打开面板（已打开则收起）；取词优先无副作用读取（UIA / Win32 Edit 消息），失败且前台通过安全门时允许兜底模拟一次 Ctrl+C（先备份剪贴板、读回后还原）；设置页录入与占用检测（旧版 `HotkeySelection`/`HotkeyPanel` 双热键配置读取时自动迁移）。

### 7.3 划词助手
- 状态机：`IDLE →（拖选松开 | 双击）→ PENDING(60–80ms) → 取词+过滤 → VISIBLE(toolbar) → 点击 → 隐藏 → panel 翻译`；外部点击/滚轮/前台窗口变化/超时(5s)/取词失败 → `IDLE`。
- 钩子：独立线程 `SetWindowsHookExW(WH_MOUSE_LL)` + 消息泵；忽略 `LLMHF_INJECTED` 与自身窗口。
- 手势：纯函数 `GestureDetector`（左键拖选 ≥5px 且 ≥40ms；双击间隔 ≤ `GetDoubleClickTime()` 且位移在双击阈值内）。
- 取词：**安全读取** — UIA（`AutomationElement.FromPoint/FocusedElement` → `TextPattern.GetSelection`，向上 6 层 + 有界向下 3 层）→ 经典 Win32 `Edit` 控件消息直读（`EM_GETSEL` + `WM_GETTEXT`，密码框拒绝）；**划词助手只用安全读取**，不模拟 `Ctrl+C`/`Ctrl+Insert`/`WM_COPY`，不读写剪贴板。**热键兜底** — 仅当安全读取为空且前台通过 `SelectionGuard`（排除截图/标注类窗口、无边框置顶覆盖层、用户排除进程、自身进程）时，等修饰键松开 → 备份剪贴板 → `SendInput` Ctrl+C → 轮询读回 → 还原剪贴板（多格式快照）。过滤 1–5000 字、非纯标点。
- 工具条：竖排胶囊单按钮「文A」，位置 = 选区右下 + (8,10)，越界翻转；`ShowWithoutActivation` + `WS_EX_NOACTIVATE`。

### 7.4 离线翻译
- `local` 服务与在线服务同接口：词语/短语（单 token、CJK ≤4 字且 ≤32 字符）查 ECDICT；整句走 OfflineHost。
- **词典**：ECDICT `stardict.db`（MIT，206MB）按需下载 + SHA-256 + 解压到 `%LOCALAPPDATA%\MeteorFlash\dict\`；`Microsoft.Data.Sqlite` 只读，连接复用，缓存 4MB；返回与 pot 词典卡同构数据。
- **整句**：OPUS-MT（MarianMT）ONNX 量化：zh→en 编码器 52.9MB + 合并解码器 60.2MB ≈ 113MB；en→zh 52.9 + 93.8 ≈ 147MB；tokenizer 来自同仓库 `tokenizer.json`（`Tokenizers.DotNet` 加载，失败则用最小 SentencePiece unigram 实现）。编码器一次前向，解码器 `use_cache_branch` + KV cache 贪心解码。manifest 锁模型 commit + 每文件 SHA-256，黄金 20 句回归。
- **工作进程协议**：`translate{id,text,from,to}` / `cancel{id}` / `ping` → `result{id,text}` / `error{id,code,msg}`；启动时父进程传 `--pipe <name> --models <dir>`；空闲计时器归零退出；父进程在进程退出/超时时重启一次并给出可读错误。首个请求等待上限可配置。
- **兜底**：解码/分词卡壳时换 `LMSupply.Translator` 或调整导出；Firefox NMT（~84MB）作为远期压缩包体候选。

### 7.5 在线服务与协调
- `ITranslationCoordinator` 并发调用启用的服务实例、单服务失败不影响其它卡片、同文本去重与取消；首期 Provider：OpenAI 兼容（SSE 流式）+ 免配置在线服务。
- **免配置在线服务选型（2026-12-14 实测，详见 `spikes/keyless-services-test/RESULTS.md`）**：
  - ✅ 内置：**火山翻译**（`translate.volcengine.com/crx/translate/v1`，0.2–0.56s，双向可用）、**腾讯翻译君**（`wxapp.translator.qq.com/api/translate`，0.45–1.06s，双向）、**彩云小译**（`interpreter.cyapi.cn/v1/translator`，0.49–0.77s，偏意译）、**Papago**（`papago.naver.com/api/text/translation`，1.7–3.0s，小语种强项）。均为社区插件逆向出来的无 key 接口，国内直连可通，但非官方承诺，需独立开关、失败隔离、每条带黄金用例冒烟。
  - ◐ 可选：微软翻译新接口 `edge.microsoft.com/translate/translatetext`（替代已 404 的 pot 内置 Bing；en→zh 可用 1.1–1.8s，但 zh→en 本次持续 500）；Google gtx（大陆直连不通，不作默认）。
  - ❌ 不要内置：pot 内置 Bing（edge auth 404）、Bing 词典（403）、Lingva（实例停）、腾讯交互（超时）、有道（返回无关句子的风控投毒）、百度 hjfile（content 空）、MOJi（拒绝）、LibreTranslate 默认实例（非 API）、SimplyTranslate（403）、Tatoeba（超时）、pot-app.com/api/dict（404）。
  - 其他社区插件（DeepSeek/Qwen/Gemini/DeepL/Azure/云厂商/Ollama 等）均需 key 或本地模型，统一由 OpenAI 兼容 Provider 覆盖即可。
  - **官方 API（需 Key，默认关闭）**：火山引擎机器翻译（`TranslateText` 2020-06-01，AK/SK V4 签名，host `translate.volcengineapi.com`，每月 200 万字符）、小牛翻译 v2（`/v2/text/translate`，APPID + API-KEY，参数 ASCII 排序 MD5 权限串，每日 100 积分 ≈ 20 万字符）、百度翻译（`fanyi-api.baidu.com/api/trans/vip/translate`，APPID + 密钥 MD5 签名，标准版 5 万字符/月、个人认证 100 万字符/月）。凭据存本机 `settings.json` 的 `ApiKey`/`SecretKey`。**本机额度保护**（`ServiceQuota`）：按文档默认上限（`QuotaLimit` -1=默认、0=不限、正数=上限；`QuotaUsed`/`QuotaPeriodKey` 随配置保存）在发送前预扣输入字符，超限直接返回错误不发请求，失败/取消退回；协调器通过 `QuotaChanged` 立即落盘。设置页：服务列表只保留开关，需凭据的服务点击条目进入二级配置页（凭据 + 用量 + 额度上限），标题栏面包屑 + 返回按钮。

### 7.6 设置 / 托盘 / 自启 / 单实例 / 日志 / 线程
- 设置 `%APPDATA%\MeteorFlash\settings.json`（原子写 + schema 版本）；托盘用 WinForms `NotifyIcon`（无额外依赖）；自启 `HKCU\Run`；单实例命名 Mutex + 命名管道/`WM_COPYDATA` 唤醒；日志 Serilog 滚动文件（可后续换轻量实现）。
- 线程：UI 线程（WinForms）；钩子线程（消息泵）；UIA 取词后台线程（MTA）；在线请求 `HttpClient` 异步；管道读写异步；推理在子进程内串行。

## 8. 依赖与版本（2026-12-14 实测）
- 本机：.NET SDK 10.0.302；运行时 10.0.10 / 10.0.9 / 9.0.3；Windows 11 26200；RAM 15.5GB。无 MSVC、无 Rust；有 mingw gcc 16.1、Go 1.27、Flutter 3.47.9、Node 24、Python(pytorch)。
- NuGet：`Microsoft.ML.OnnxRuntime 1.32.0`（仅 OfflineHost）、`Microsoft.Data.Sqlite 11.0.1`、`CommunityToolkit.Mvvm 8.4.2`、`Tokenizers.DotNet 1.4.1`（仅 OfflineHost）、`Serilog 4.4.2`、`Velopack 1.2.161`。托盘用内置 `NotifyIcon`，不需要 Hardcodet/WPF 包；Win32 全部自己 P/Invoke。
- 目标框架：`MeteorFlash.Core`/`OfflineHost` 为 `net10.0`；`MeteorFlash.App` 为 `net10.0-windows`（`UseWindowsForms`）。

## 9. 许可与署名
- 净室重写，不复制 pot/STranslate/其它项目代码 ⇒ 不承接 GPL，默认 **MIT**；README/关于页署名「界面观感与交互致敬 pot-app/pot-desktop」。
- 第三方：OPUS-MT（Apache-2.0）、ECDICT（MIT）、ONNX Runtime（MIT）、Tokenizers（Apache-2.0）。

## 10. 里程碑与验收

| 里程碑 | 内容 | 验收 | 预估 |
|---|---|---|---|
| M0 骨架 | solution/Core/App/OfflineHost/Tests；WinForms 消息循环 + 托盘 + 单实例 + 设置/日志；主题 token + 自绘窗体骨架（圆角/明暗）；管道协议桩 | `dotnet run` 托盘可用；空壳面板按 pot 风格渲染；明暗切换；常驻内存与探针量级一致（私有 ≤25MB） | 0.5–1d |
| M1 面板 + 热键 + 服务 | PanelForm 完整自绘（语言栏/源区/结果卡/词典卡/动作条）；协调器 + OpenAI 兼容 + 先 2 个免配置服务（火山、腾讯翻译君）；语言检测；热键注册/录入；定位/失焦隐藏；设置窗初版 | 热键划词与输入即译可用；截图对比 pot 无明显违和；面板隐藏后内存不增长 | 2–2.5d |
| M2 离线翻译 | Day1 spike：OfflineHost + OPUS-MT ONNX + tokenizer 20 句黄金用例；管道生命周期（按需拉起/空闲退出/取消/重启）；ECDICT 查询 + 下载校验；`local` 服务 | 断网可译；仅翻译时出现子进程、空闲后自动退出且主进程回到基线；50 词句热态 ≤1s；冷启动延迟实测记录 | 3–3.5d |
| M3 划词助手 | 手势/状态机 + Hook + UIA/剪贴板/WM_COPY + 无激活工具条 + 设置页 | Chrome/Edge/Word/VSCode/记事本/终端 拖选与双击均弹工具条，点击 150ms 内出译文、不夺焦点不循环；点外/滚轮/超时隐藏 | 3.5–4d |
| M4 打磨发布 | 设置页补全、i18n、图标、Velopack 安装包、干净机回归、README/NOTICE | 干净 Win10/11 安装即用；断网可译；卸载干净；常驻内存验收 | 1–1.5d |

合计约 11–14 人日。

## 11. 风险与对策

| # | 风险 | 对策 |
|---|---|---|
| R1 | WinForms 自绘观感/交互不如 WPF 细腻（滚动、下拉、悬停、DPI） | 先做面板视觉稿与 3 个核心控件（下拉、滚动结果区、按钮）验收后再铺开；限制动效；全程 PerMonitorV2；若最终无法接受自绘观感，退回 v3 的 WPF 方案（Core/OfflineHost 不动，仅换 App 工程） |
| R2 | ONNX 分词/词表 ID 错位、解码乱码 | 锁模型 commit + SHA-256 + 20 句黄金用例；用现成 tokenizer 绑定；不过就换 `LMSupply.Translator` 或重导 |
| R3 | 离线子进程冷启动慢或退出后首译等待久 | M2 实测；默认空闲 3 分钟、可调常驻；父进程可提前拉起（设置项）；超时给出可读提示；必要时把空闲调到 10 分钟 |
| R4 | 命名管道/子进程生命周期问题（僵尸进程、并发请求、退出竞态） | 协议含请求 id + 取消 + ping；父进程退出时终止子进程；单写单读线程安全队列；单测覆盖并发与重启 |
| R5 | UIA 覆盖不全（Qt/Java/终端/游戏/远程桌面） | 三层取词兜底 + 静默降级；热键路径取词失败转入输入面板 |
| R6 | 工具条抢焦点/收不到点击 | WinForms `ShowWithoutActivation` + `WS_EX_NOACTIVATE` + `WM_MOUSEACTIVATE`，单独验收；失败退回同进程原生 HWND |
| R7 | 全局鼠标钩子被杀软误报 | 钩子只监听不注入；可关开关；可选代码签名；README 说明 |
| R8 | 模型体积（双向 ~266MB，安装包 300MB+） | 仅内置 en↔zh；可选只内置 en→zh 或按需下载；远期评估 Firefox NMT ONNX 化 |
| R9 | Win10 无 DWM 圆角 / 亚克力在 Win11 拖动滞后 | DWM 能力探测 + 纯色/方角回退；亚克力默认关、可配置 |
| R10 | 自包含发布体积（几十 MB 级，未实测） | Velopack 打包；必要时 framework-dependent + 引导装 Desktop Runtime |

## 12. 待拍板（括号为默认）

1. **界面框架**：**已定（2026-12-14）：WinForms 自绘**（常驻私有 ~15–25MB；静态原型对比见 §4）。WPF（v3）留作退路。Core/OfflineHost 两者通用。
2. **离线引擎常驻策略**（默认：按需拉起、空闲 3 分钟退出，可设常驻）。
3. **许可**（默认 MIT，不复制 pot 代码）。
4. **模型体积**（默认内置双向 ≈266MB；可选只内置 en→zh 或按需下载）。
5. **在线服务首期**（默认 OpenAI 兼容 + 火山/腾讯翻译君/彩云/Papago 四个免配置服务；实测与取舍见 §7.5 与 `spikes/keyless-services-test/RESULTS.md`）。
6. **是否开工 M0**（无需安装任何新环境，确认即开始）。

---

## 13. 实施进展（2026-12-14，v0.1 已落地）

工程已创建并整体可构建（`dotnet build MeteorFlash.slnx -c Release` 通过，0 警告；测试 71 项通过）：

| 里程碑 | 状态 | 说明 |
|---|---|---|
| M0 骨架 | ✅ | Core / App(WinForms) / OfflineHost / Tests 四工程；设置 JSON、日志轮转、单实例命名管道唤醒、主题 token（明/暗）、托盘、热键、自绘窗体与圆角（DWM + SetWindowRgn） |
| M1 面板 + 热键 + 服务 | ✅ | `PanelForm` 完成：源文本区（真实 TextBox 支持 IME/选区）、语言胶囊与语言栏、语言下拉、多服务结果卡、复制/重试/折叠/置顶/清空、失焦 150ms 隐藏、滚动；4 个免配置服务（火山/腾讯翻译君/彩云/Papago）全部实测通过；OpenAI 兼容（SSE 流式）；设置窗 6 页 |
| M2 离线翻译 | ✅ | `OfflineHost` 命名管道服务 + 空闲退出 + 自动重启；Unigram 分词器解析 tokenizer.json；OPUS-MT **quantized 非缓存 decoder** 贪心解码；`local` 服务（词典优先，否则 NMT）；ECDICT 实库（851MB / 340 万条）已下载至 `%LOCALAPPDATA%\MeteorFlash\dict\stardict.db` 并端到端验证（词典卡 hello/running 命中，查询 1ms 级）；变形回查由 `exchange LIKE` 全表扫描（340 万行实测 1.1s）改为词尾规则剥词缀的索引查询；下载源 GitHub 直连 + gh-proxy + ghfast（本机实测 gh-proxy 4.5MB/s，支持 Range 续传） |
| M3 划词助手 | ✅ 代码完成，未在真实桌面逐应用目视验收 | `WH_MOUSE_LL` 独立线程、`GestureDetector`、模拟 `Ctrl+C`/`Ctrl+Insert`/`WM_COPY` UIA `TextPattern` 直接读选区（不模拟按键）、`SelectionGuard` 安全门、`ToolbarForm`（`WS_EX_NOACTIVATE` + `WM_MOUSEACTIVATE` 返回 `MA_NOACTIVATE`）、点外/滚轮/超时隐藏 |
| M4 打磨发布 | ⏳ 部分 | 设置窗已重做为 pot 风格自绘（`PotControls.cs` + `SettingsCard.cs`，六页卡片布局、自绘滚动条、主题实时预览）；余 Velopack 打包、完整 i18n、干净机回归、发布脚本 |

**实测记录（本机，2026-12-14）**

- 主程序空闲常驻：私有内存 **15.4MB** / 工作集 55.5MB / 16 线程（启动 4s 后，未开面板）。
- 在线服务（`--selftest online`）：英→中 火山 292ms、彩云 229ms、腾讯 345ms、Papago 1562ms；中→英 彩云 42ms、腾讯 148ms、火山 232ms、Papago 473ms，四家双向均正确。火山需保留 URL 末尾 `/`（否则 307/500）。
- 离线（`--selftest local` / `local-en`）：en→zh 首句冷启动 1.44s（含拉起进程、加载两个 ONNX 会话、推理），热态 150ms；zh→en 首句 1.53s，热态 142ms；译文质量正常（"离线翻译不需要网络连接。" → "Offline translation does not require network connections."）。
- 模型实际体积：`encoder_model_quantized` 50.4MB + `decoder_model_quantized` 184.0MB ≈ **235MB / 方向，双向 ≈ 470MB**（原规划 266MB 的估计偏小，以实测为准）。merged decoder 的空 past 在 ORT 1.20 下会触发 Reshape 0 维错误，v0.1 改用非缓存 decoder，后续可再试 KV cache 换速度。
- 面板渲染（`--selftest render`）：`spikes/app-render/panel-dark.png`、`panel-light.png`，与 pot 截图并排观感接近；修复了缓存字体被释放、源文本区与底栏重叠（TextRenderer 测量 + 字体点值不应再乘 DPI 缩放）两个问题。
- ECDICT 实库：压缩包 216.8MB → `stardict.db` 851MB（3,402,564 条），安装于 `%LOCALAPPDATA%\MeteorFlash\dict\`。`--selftest dict` 与 `--selftest render hello` 验证通过：词典卡 43ms 返回「hello [hә'lәu] interj. 喂, 嘿」，与 4 个在线结果同屏渲染（`spikes/app-render/panel-dict-dark.png`）。真实库里屈折形式（went/running/unhappier）本身就是独立词条，`Lookup` 的 `exchange LIKE '%x%'` 回查对未知词会全表扫描 1.1s，已改为词尾规则候选（ies/ing/ed/er/est/es/s/ly + 去重字母 + 补 e）的索引查询。
- 未完成/风险：划词助手与热键需要用户在真实桌面验收；M4 打包未做。
- 设置窗重做（pot 风格）：`PotControls.cs`（CardPanel / ToggleSwitch / PillButton / InputField / SelectField+PotPopupMenu / HotkeyField / ServiceItemPanel / AboutView / NavIcons）与 `SettingsCard.cs`（卡片设置行自动换行测量 + ServiceListCard + ScrollHost 自绘滚动条）；`ConfigForm.cs` 重写为 208 逻辑像素侧栏（Logo 由嵌入 ico 加载）+ 顶栏标题 + 底部「取消 / 保存并关闭」+ 六页卡片；主题下拉实时预览；`--selftest config <outDir> all [dark|light] [scrollNotches]` 全部渲染通过，74 项测试通过、0 警告。顺带修复 `Draw.WrapPara` 逐字测量未包含空格宽度（GenericTypographic 节省尾随空格）导致含空格说明行溢出的问题。
- 新增四项 pot 面板功能（2026-12-15）：**动态翻译**（输入停顿 800ms 自动翻译，`Settings.DynamicTranslate`，不覆盖程序写入与划词自动翻译）；**第二目标语言**（`Settings.SecondTargetLanguage`，`Lang.ResolveTarget` 在源自动检测且与目标相同时改用它，兼容旧回退）；**精简显示**（`HideSource`：划词/取词结果隐藏原文输入区，手动打开输入仍显示；`HideLanguageBar`：隐藏语言栏）；**记住窗口位置**（`RememberPosition` + `LastPanelX/Y`，拖动防抖保存、隐藏时保存，失效位置回退鼠标；`--selftest render ... [compact|hideLang|remember]`、`--selftest dynamic` 验证；自检改用隔离配置避免写脏用户 settings.json）。81 项测试通过、0 警告。
