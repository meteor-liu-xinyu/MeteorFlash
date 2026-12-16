# MeteorFlash 项目规划 v2（Windows 专用 · 从头实现）

> 相对 v1 的变更：**只面向 Windows**；不做「fork Tauri 1 老代码做减法」，改为**新仓库、新架构从头实现**（Tauri 2 + React/NextUI），**UI 风格照搬 pot**（沿用其界面组件、Tailwind 主题与视觉 token）。
> 参考基线仍是 `.ref/pot-desktop`（pot-desktop v3.0.7 @`594d32e`，已归档，GPL-3.0-only）。

---

## 0. 结论摘要

- **壳**：Tauri 2（`tauri 2.13.1`）+ WebView2 + Rust 后端，清掉 pot 的 Tauri 1.8 / 归档 git 依赖包袱，直接拿 Win32 能力（低级鼠标钩子、UIA、无激活窗口）。
- **界面**：React 18 + Vite + Tailwind 3.4 + NextUI 2.4.8 + next-themes + jotai + react-i18next —— 与 pot 完全同款；Tailwind 配置、全局样式、Translate 面板三组件（LanguageArea/SourceArea/TargetArea）和 Config 侧栏布局从 pot 迁移改写，视觉与操作手感保持一致。
- **只留两个入口、一个面板**：① 全局热键（划词翻译 / 呼出输入面板） ② 划词助手（拖选或双击 → 选区旁单按钮工具条） → 都进同一个翻译面板。
- **离线翻译内置为 `local` 服务**：ECDICT 离线词典（按需下载）+ Bergamot WASM + Mozilla en↔zh-Hans 模型（~84MB 随包内置），断网可用；有明确的兼容性验证门与 `ort`+ONNX 兜底。
- **Windows only 带来的简化**：无 macOS/Linux 条件编译、无 NSPanel/CGEventTap/X11、无 Wayland 方案；只保留一份 Windows 实现。
- **工期**：约 13–16 人日（见 §9），比 v1 多 1–2 天用于搭骨架，换来无归档依赖、依赖可控、结构干净。

---

## 1. 架构选型：为什么是 Tauri 2 + React/NextUI

| 方案 | 保留 pot UI 风格 | 体积/内存 | Win32 钩子/UIA | 结论 |
|---|---|---|---|---|
| **Tauri 2 + React/NextUI（选定）** | 直接复用 pot 的 React + NextUI + Tailwind 组件与 token，改造成本最低 | 小（pot 量级） | Rust 直接调 `windows` crate，同进程 | ✅ |
| fork pot（Tauri 1.8）做减法（v1 方案） | 原生一致 | 小 | 可行 | 归档仓库 + Tauri 1 EOL + git 依赖，长期维护差 |
| Electron + React | 可复用 React 组件 | 大（100MB+ 运行时、常驻内存高） | 仍要写 native 模块 | ❌ 与 Manggo/pot 的轻量定位相反 |
| C# WinUI3 / WPF | 需用 XAML 重画 pot 风格，工作量大且难「像」 | 小 | 最顺手 | ❌ 牺牲 UI 风格一致性 |
| Qt（Manggo 同款） | QML 重画 | 小 | 顺手 | ❌ 同上 |

> 结论：**壳换新（Tauri 2），脸不变（React/NextUI）**。这是唯一能同时满足「pot UI 风格」和「从头实现、依赖干净」的组合。

## 2. 从 pot 迁移的 UI 资产（照样式改写，不照搬业务）

| pot 来源 | 迁移方式 |
|---|---|
| `tailwind.config.cjs`、`src/style.css`、NextUI Provider / next-themes 主题切换（`src/App.jsx`） | 原样复制 token 与主题逻辑（明/暗/跟随系统、字体、字号缩放） |
| `src/window/Translate/{index.jsx, components/LanguageArea,SourceArea,TargetArea}` | 作为面板蓝本：保留卡片布局、语言下拉、源文本/结果卡片、置顶/复制/字号/窗口缩放等；删掉 recognize/image/voice/tts/collection/plugin 分支；Tauri 1→2 的 JS API 调用替换为 v2（`core.invoke`、`plugin-fs` 等） |
| `src/window/Config`（侧栏 + 页面 + style.css） | 复用侧栏布局与设置行样式；页面重排为：通用、翻译、服务、划词助手、快捷键、关于 |
| `src/i18n`（react-i18next） | 只留 `zh_CN`、`en_US`；key 重新整理，新增 `toolbar.*`、`offline.*` |
| 托盘交互（`tray.rs` 的行为，不是代码） | 用 Tauri 2 `TrayIconBuilder` 重写：左键开配置，右键菜单（输入翻译/配置/重启/退出） |

视觉验收方式：同一屏截图与 pot 原版并排比对（面板尺寸 350×420 默认、圆角、阴影、卡片间距、暗色底），偏差 > 几个像素即修。

## 3. 目标架构与目录

```
┌─────────────── WebView2（Tauri 2）────────────────┐
│ panel(Translate)  config  toolbar(44×44)  worker(隐藏, 离线 MT WASM) │
└───────────────┬──────────────────────────────────┘
                │ Tauri IPC (commands / events)
┌───────────────▼──────────── Rust 核心 ─────────────┐
│ settings(typed JSON)  tray  hotkey  windows(panel/config/toolbar) │
│ selection/: hook(WH_MOUSE_LL) → gesture → capture(UIA→剪贴板→WM_COPY) → filter → toolbar(no-activate) │
│ offline/: dict(rusqlite ECDICT)  models(manifest/sha256/路径)  ·  worker 桥接 │
└───────────────┬──────────────────────────────────┘
                │ Win32 (windows crate)
        鼠标钩子 / UIA / 剪贴板 / 窗口样式 / 焦点窗口
```

```
MeteorFlash/
  package.json  vite.config.js  tailwind.config.cjs  index.html  toolbar.html  worker.html
  src/
    main.jsx  App.jsx            # 按窗口 label 路由：panel / config / toolbar / worker
    ui/                          # 主题、通用组件（迁移自 pot 风格）
    windows/Translate/  windows/Config/  windows/Toolbar/  windows/Worker/
    services/translate/          # local(离线)  openai-compat  bing … 统一 {info, translate, Config}
    i18n/  utils/  hooks/
  src-tauri/
    Cargo.toml  tauri.conf.json  capabilities/default.json  icons/
    resources/models/bergamot/en-zh-Hans/  zh-Hans-en/      # 随包内置模型
    src/
      main.rs lib.rs state.rs settings.rs tray.rs hotkey.rs commands.rs
      windows/{mod.rs, toolbar.rs}
      selection/{mod.rs, hook.rs, gesture.rs, uia.rs, clipboard.rs, filter.rs}
      offline/{mod.rs, dict.rs, models.rs}
```

**Tauri 命令（示例）**：`toolbar_translate`、`toolbar_hide`、`offline_dict_lookup`、`offline_models_status`、`download_dict`、`reload_hotkeys`、`restart_app`。
**事件**：`translate://new_text`（发给 panel）、`toolbar://hide`、`offline://progress`。

## 4. 功能范围

**保留/实现**
- 划词翻译（热键）：选中 → 热键 → 面板在鼠标处翻译。
- 面板翻译：热键/托盘呼出输入面板，输入即译；多服务并行结果卡片；词典卡片；复制/置顶/固定；历史可留（本地 sqlite 或 JSON）。
- 托盘、开机自启、单实例、全局热键设置、服务设置、外观设置、本地日志。
- 在线服务（精简起步）：**OpenAI 兼容接口**（一个实现覆盖 OpenAI / DeepSeek / 智谱 / Ollama / one-api，可配 baseURL/model/key）+ **1–2 个免配置服务**（Bing、DeepL 二选一或都做）。其余 pot 服务后续按需补。
- 离线翻译 `local`（默认服务，开箱即用）。
- 划词助手（拖选 / 双击 → 单按钮翻译工具条 → 面板）。

**不做（从 pot 整车丢弃）**
截图/OCR/截图翻译/识图热键、TTS 朗读、生词本导出、剪贴板监听、WebDAV 备份、HTTP 外部调用（60828）、自动更新、`.potext` 插件系统（内置离线替代其核心用途）。

## 5. 关键模块设计

### 5.1 窗口与面板（Tauri 2 改进点）

- **面板常驻隐藏复用**：启动时创建 `panel` 窗口（隐藏），热键/工具条只 `show + set_position + emit new_text`，不再像 pot 那样 blur 后销毁重建（省去每次 WebView 冷启动的 100–300ms）。`blur` 后 100ms 隐藏（保留 pot 的拖动误判宽限逻辑）；可配置「保持打开/置顶」。
- 定位：鼠标所在显示器工作区，`mouse + 默认宽高` 越界则翻到左侧/上方（与 pot `translate_window` 行为一致）；工具条点开时鼠标就在选区旁，复用同一逻辑。
- 窗口组成：`panel`(350×420, 无边框透明, 置顶, 不进任务栏)、`config`(800×600 常规窗口)、`toolbar`(44×44, 无边框, 透明, 不进任务栏, 不抢焦点)、`worker`(隐藏, 不进任务栏)。
- 前端从单 Vite 入口改为多 HTML 入口：`index.html`(panel/config 复用同一 App 路由，同 pot 做法)、`toolbar.html`、`worker.html`。

### 5.2 全局热键

`tauri-plugin-global-shortcut` 在 Rust 侧注册两个动作：`hotkey_selection_translate`、`hotkey_input_translate`（延续 pot 配置 key 便于理解）。划词热键取词沿用「模拟复制」思路但走我们自己的 `selection` 模块（见 5.3），因为 Windows 上 UIA 优先更稳。

### 5.3 划词助手（Windows 单平台，无抽象层）

状态机：`IDLE →（拖选松开 | 双击）→ PENDING(60–80ms 等选区落定) → 取词+过滤 → VISIBLE(toolbar) → 点击 → hide → panel 翻译`；外部点击/滚轮/前台窗口变化/超时(5s)/取词失败 → 回 IDLE。

- **钩子**：独立线程 `SetWindowsHookExW(WH_MOUSE_LL)` + `GetMessage`；回调只判定入队。忽略 `LLMHF_INJECTED`（自身 `SendInput` 与自动化回环）、忽略光标落在自身进程窗口（`WindowFromPoint`→pid）。
- **手势**（`gesture.rs` 纯函数，可单测）：拖选 = down→up 位移 ≥5px 且 ≥40ms；双击 = 两次 down 间隔 ≤`GetDoubleClickTime()` 且位移 ≤`SM_CXDOUBLECLK/SM_CYDOUBLECLK`；只认左键。
- **取词**（`uia.rs` → `clipboard.rs`）：
  1. `IUIAutomation::ElementFromPoint(松开点)` → 向上找 `TextPattern` → `GetSelection().GetText(-1)`，同时 `GetBoundingRectangles()` 拿锚点；
  2. 失败则记 `GetClipboardSequenceNumber()` → `SendInput(Ctrl+C)` → 轮询 ≤150ms → 读文本 → 恢复原文本剪贴板（原内容非文本则不破坏性恢复）；终端补发 `Ctrl+Insert`；
  3. 再失败对焦点控件发 `WM_COPY`。
- **过滤**（`filter.rs`）：trim 后 1..5000 字、非纯标点/空白、与上次不同、UIA `IsPassword` 排除、排除进程列表。
- **工具条**（`windows/toolbar.rs`）：`WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW`，`ShowWindow(SW_SHOWNOACTIVATE)`、`SetWindowPos(HWND_TOPMOST, SWP_NOACTIVATE)`；`WM_MOUSEACTIVATE → MA_NOACTIVATE`（点按钮不夺焦点、选区不塌）。位置：选区矩形右下 + (8,10)，夹到工作区，放不下翻上方。样式对齐截图：竖排胶囊、圆角、半透明深色底、单个「文A」按钮 + hover tooltip「翻译」。
- **衔接面板**：按钮 `invoke("toolbar_translate")` → 后端取已存 `pending_text` → `hide(toolbar)` → `show(panel)` + `emit translate://new_text`。
- **配置**：`selection_toolbar_enable`、`selection_toolbar_trigger(drag|double_click|both)`、`selection_toolbar_auto_hide_ms(5000)`、`selection_toolbar_exclude_apps[]`、`selection_capture_mode(auto|uia|clipboard)`。

### 5.4 离线翻译（服务 `local`）

- 接口与在线服务一致：`translate(text, from, to, opts)`；源语判定用 CJK 占比 + 拉丁词形（比引入 lingua 轻）。
- **词模式**（单 token 或 CJK ≤4 字且 ≤32 字符）先查 ECDICT：Rust `offline/dict.rs`，`rusqlite` 只读 + 连接缓存，精确/小写匹配，解析 `phonetic/translation/exchange/tag`，返回 pot 词典卡片同构数据（`TargetArea` 现成渲染）。
- **句模式**：按句切分 → 隐藏 `worker` 窗口里的 Bergamot WASM（`@browsermt/bergamot-translator@0.4.9`，vendor 到 `public/`，启动 WebView2 加 `--disable-background-timer-throttling --disable-renderer-backgrounding`）→ 逐句 greedy → 拼接；LRU 缓存；串行队列；模型常驻热态。
- **模型**：Mozilla Firefox Translations，deploy 时写入 manifest（版本+大小+SHA-256）：`en-zh-Hans` 3.0 base-memory 36.1MB、`zh-Hans-en` 3.0 base 47.6MB，合计 ~84MB **打进安装包**（`resources/models/bergamot/`）；更多方向（ja/ko/fr/de/… 经英语 pivot）后续按需下载。
- **ECDICT**：`ecdict-sqlite-28.zip`（206MB，MIT）不随包；设置页/首次查词一键下载 + SHA-256，解压到 `%APPDATA%\com.MeteorFlash.desktop\dict\stardict.db`；支持指定已有 db（含旧 pot ecdict 插件里的）。
- **兜底**：0.4.9 wasm 若加载 3.0 模型异常 → 切 Rust `ort` + ONNX int8（社区已有 Firefox en→zh 转换版 COMET 0.858；MTranServer v5 也改为 ONNX Runtime 跑 Firefox NMT 模型，路线被验证）。若走兜底，交付形态变为 Rust 侧常驻引擎，反而少一个隐藏窗口。

### 5.5 配置与状态

单一 typed settings（`settings.rs` + `tauri-plugin-store` 持久化 JSON）：外观（主题/字体/字号/语言）、面板（位置策略/置顶/关闭行为/默认服务列表）、服务实例列表及各自 config、热键、划词助手、离线（词典状态/模型状态）。与 pot 的 `translate_service_list` 等服务实例模型保持一致，便于理解。

### 5.6 托盘 / 自启 / 单实例 / 日志

`TrayIconBuilder` 托盘；`tauri-plugin-autostart`；`tauri-plugin-single-instance`；`tauri-plugin-log` 落盘；关窗不退出，托盘退出才退出。

## 6. 版本清单（2026-12 crates.io 实测最新稳定）

Rust：`tauri 2.13.1`、`tauri-build 2.8.1`、`tauri-plugin-global-shortcut 2.4.1`、`tauri-plugin-store 2.5.1`、`tauri-plugin-autostart 2.7.0`、`tauri-plugin-single-instance 2.5.5`、`tauri-plugin-log 2.10.2`、`rusqlite 0.44.0 (bundled)`、`zip`、`sha2`、`reqwest`、`serde/serde_json`、`windows`(latest 0.x，features: `Win32_UI_Accessibility`、`Win32_UI_WindowsAndMessaging`、`Win32_UI_Input_KeyboardAndMouse`、`Win32_System_Com`、`Win32_System_Ole`、`Win32_System_DataExchange`、`Win32_System_Memory`、`Win32_System_LibraryLoader`、`Win32_UI_Shell`、`Win32_UI_HiDpi`)。
前端：`react 18.3`、`@nextui-org/react 2.4.8`、`framer-motion 11`、`tailwindcss 3.4`、`vite 5`、`@tauri-apps/api ^2` + 对应 plugin JS 包、`jotai`、`next-themes`、`i18next/react-i18next`、`react-icons`、`react-spinners`、`react-hot-toast`、`@browsermt/bergamot-translator 0.4.9`(vendored)。
> NextUI 已更名 HeroUI；为与 pot 界面逐像素一致，锁 2.4.8，后续可择机迁 HeroUI。

## 7. 许可与署名

- 复用 pot 的界面代码/样式 token（GPL-3.0-only）⇒ 本项目**整体 GPL-3.0**，保留 pot 版权与 `LICENSE`，README/NOTICE 注明「UI 组件与视觉风格源自 pot-app/pot-desktop @594d32e」。
- ECDICT（MIT）、Mozilla Firefox Translations 模型与 Bergamot 引擎（MPL-2.0）在「关于」页与 NOTICE 署名。
- 若你希望**不承接 GPL**（例如以后想闭源/换许可），则界面必须净室重写（只模仿风格不复制代码），预计多 2–3 人日，且视觉还原度会略降——默认按 GPL 走。

## 8. 仓库与构建

- 新仓库 `MeteorFlash`（不 fork pot 的 git 历史；上游只作只读参考留在 `.ref/`，不提交）。
- 构建环境：Node 24 + pnpm 11（已有）、**Rust stable + MSVC 工具链 + VS Build Tools(C++) + WebView2**（本机当前无 Rust，**需你同意后安装**）；打包用 Tauri NSIS。
- `Cargo.lock` 提交锁死；Tauri 2 全部用 crates.io 稳定版，无 git 依赖。

## 9. 里程碑与验收

| 里程碑 | 内容 | 验收 | 预估 |
|---|---|---|---|
| M0 骨架 | 装 Rust 工具链；新建仓库；Tauri 2 + React + NextUI + Tailwind；移植 pot 主题/token；panel/config/toolbar/worker 四个窗口可开；多 HTML 入口 | `pnpm tauri dev` 启动，四窗按 label 正常渲染，明暗主题切换正常 | 1–1.5d |
| M1 面板 + 热键 | 迁移 Translate 三组件（去 OCR/TTS/生词本）；统一服务接口 + OpenAI 兼容 + Bing/DeepL；热键划词/呼出面板；托盘/单实例/自启/日志；settings 骨架 | 划词热键与输入面板可用、与 pot 界面截图并排比对无明显偏差；托盘 4 项 | 2.5–3d |
| M2 离线翻译 | Spike（Bergamot wasm + Mozilla zh↔en）；ECDICT 查询+下载器；`local` 服务；模型打包进 resource；服务设置卡 | 断网下单词出词典卡片、中英整句互译；50 词句子热态 ≤1s；缺模型有可读报错 | 3.5–4d（含 1d spike） |
| M3 划词助手 | `selection/` 五件套 + 工具条窗口 + 不抢焦点 + 定位/隐藏 + 设置页 | Chrome/Edge/Word/VSCode/记事本/终端 中拖选与双击均弹单按钮工具条，点击 150ms 内出译文且不触发循环；点外/滚轮/超时隐藏 | 4–5d |
| M4 打磨发布 | Config 各页补全、i18n、图标、NSIS 安装包、自启回归、README/NOTICE | 干净 Win10/11 安装即用、断网可译、未签名安装包可跑 | 1.5–2d |

合计约 13–16 人日（单人，含调试）。

## 10. 风险与对策

| # | 风险 | 对策 |
|---|---|---|
| R1 | Bergamot wasm 0.4.9 与 Mozilla 3.0 模型不兼容（静默乱码） | M2 首日 spike 固定 20 句验收；失败切 `ort`+ONNX（已有社区转换与 MTranServer v5 验证路线） |
| R2 | 隐藏 worker 窗口被 WebView2 节流 | 加禁节流 browser args + 预热；不达标直接切 `ort` 原生引擎 |
| R3 | 工具条抢焦点导致选区塌陷 | `WS_EX_NOACTIVATE` + `SW_SHOWNOACTIVATE` + `WM_MOUSEACTIVATE` 拦截；单独验收「点按钮仍收到 click」 |
| R4 | UIA 覆盖不全（Qt/Java/游戏/远程桌面） | 三层取词兜底 + 静默降级；README 列边界；可切 `selection_capture_mode` |
| R5 | 移植 pot UI 到 Tauri 2 时视觉漂移（API v1→v2 改动） | 只改 API 调用不动 markup/class；每页截图对比 pot 原版 |
| R6 | 误触发（拖窗口/图标/滑块） | 取词校验 + 延迟 + 自身进程过滤 + 排除列表 + 丢弃注入事件 |
| R7 | GPL 约束 | 默认整体 GPL-3.0 并署名；要换许可需提前决定净室重写 UI |
| R8 | 安装包 +84MB 模型 | 只内置 en↔zh；ECDICT 及其他方向按需下载 |
| R9 | 本机无 Rust 工具链 | M0 第一步，等你同意后安装 |
| R10 | NextUI 2.4.8 已停更（改名 HeroUI） | 锁版本可正常安装；组件均为本地依赖，不影响构建；后续可迁 |

## 11. 待拍板（括号为默认）

1. **许可**（默认整体 GPL-3.0、复用 pot UI 代码并署名；若想非 GPL 则 UI 净室重写 +2–3d）。
2. **仓库形态**（默认新建 `MeteorFlash`，不保留 pot 提交历史，仅署名）。
3. **在线服务首期**（默认 OpenAI 兼容 + Bing，其余后续按需加）。
4. **面板窗口**（默认常驻隐藏复用，比 pot 每次重建更快；如在意常驻内存可改懒加载）。
5. **是否开工**（M0 需安装 Rust MSVC 工具链，需你明确同意）。
