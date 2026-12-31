# MeteorFlash

[简体中文](README.md) | English

A lightweight Windows translation tool: a **pot-style translation panel** plus a **Manggo-style selection assistant**, with an offline dictionary and offline neural machine translation built in.

<p align="center">
  <img src="docs/images/panel-dark.png" width="330" alt="MeteorFlash dark panel">
  <img src="docs/images/panel-light.png" width="330" alt="MeteorFlash light panel">
</p>

## Highlights

- **Native and lightweight**: .NET 10 + custom-drawn WinForms (no WebView; UIAutomation is referenced only to read selections and no WPF windows are used). Clean-room implementation under the MIT license.
- **Low idle footprint**: the resident main process uses about 15–25 MB of private memory in the background (measured around 15 MB idle). ONNX models live in an on-demand `MeteorFlash.OfflineHost` process that exits after being idle, so they do not occupy the resident main process.
- **Panel**: 350 px wide, multi-service result cards, dictionary card, copy / retry / collapse / pin, light and dark themes, hide on focus loss, optional dynamic translation, second target language, compact mode, and remembered panel position.
- **Global hotkey** (`Ctrl+Alt+D` by default): translates the current selection or opens the input panel. Because the hotkey is an explicit action, non-terminal GUI apps use a guarded Ctrl+C first to copy the actual selection (the clipboard is backed up and restored immediately); terminal processes skip Ctrl+C because it is an interrupt signal and still try safe UI Automation / Win32 Edit reading first. Screenshot/annotation tools and excluded processes remain blocked. This path avoids offset UI Automation text in apps such as PDF readers. Panel opening is tuned for speed: the clipboard-change wait is 180 ms for regular apps (PDF viewers keep the full wait), with a lightweight fallback when there is no selection.
- **Keyless online services**: Volcengine, Tencent Translate, Caiyun and Papago. Each can be toggled separately and failures are isolated.
- **Official API services (bring your own key)**: Volcengine Machine Translation, Niutrans and Baidu Translate, with local character-quota protection. The service list shows only added services and controls their switches; the persistent **Built-in services / Custom services** entries at the bottom of Settings → Services add or remove services (removal asks for confirmation when a service is enabled or configured). Credentials are encrypted at rest with Windows DPAPI (current-user scope).
- **OpenAI-compatible**: any Chat Completions endpoint, including OpenAI, DeepSeek, local Ollama and OneAPI, with SSE streaming parsing. Multiple named custom endpoints can be added under **Custom services**.
- **Offline `local` service**: ECDICT dictionary lookup plus OPUS-MT (MarianMT) ONNX int8 en↔zh translation. A merged KV-cache decoder is preferred, with greedy or beam-2 / beam-4 decoding, and automatic fallback to the legacy non-cached decoder.
- **Service health and caching**: consecutive online-service failures trip a circuit breaker (60 s initial cooldown with exponential backoff up to 5 min) that recovers automatically or via card retry. Successful translations are kept in an in-memory LRU cache (300 entries, 15-minute TTL, optional, never written to disk).
- **Selection assistant**: low-level mouse hook and gesture detection (drag, double-click, Shift+click) with a non-activating 32×32 button beside the selection. The optional **compatibility mode** (off by default) allows a guarded Ctrl+C fallback for Electron / Qt apps that do not expose selection through UI Automation; terminal processes never receive Ctrl+C. **Prefer clipboard for PDFs** is on by default because some PDF readers (notably LaTeX-compiled documents) return offset text via UI Automation; it backs up and restores the clipboard and still excludes screenshot/annotation tools and configured processes.

**Deliberately not included**: screenshot OCR, TTS, vocabulary notebook, clipboard monitoring, WebDAV, external HTTP API, auto-update and a `.potext` plugin system.

## Screenshots

The panel in dark and light themes is shown above. The settings window:

<p align="center">
  <img src="docs/images/config-general-dark.png" width="720" alt="MeteorFlash settings">
</p>

## Download

Download the latest installer from [GitHub Releases](https://github.com/meteor-liu-xinyu/MeteorFlash/releases):

- **Full offline edition** (`MeteorFlash-Setup-<version>.exe`): includes the .NET runtime, offline models and a slimmed ECDICT dictionary. Everything works without network access after installation.
- **Lite online edition** (`MeteorFlash-Setup-<version>-lite.exe`): no offline models or dictionary; much smaller download, online services work out of the box.

Requirements: Windows 10/11 x64. The installer is per-user (`%LOCALAPPDATA%\Programs\MeteorFlash`) and does not require administrator privileges. No separate .NET installation is required. User settings in `%APPDATA%\MeteorFlash` are kept when uninstalling.

## Build from source

Requires the .NET SDK 10 and Windows 10/11.

```powershell
dotnet build MeteorFlash.slnx -c Release
# Start (tray-resident)
src\MeteorFlash.App\bin\Release\net10.0-windows\MeteorFlash.exe
# Run the test runner
dotnet run --project tests\MeteorFlash.Tests -c Release
```

Offline models are not committed. Download them with:

```bash
bash tools/model-prep/fetch-models.sh all
```

and see [models/README.md](models/README.md) for details and manual URLs. The ECDICT dictionary can be downloaded from Settings → Offline translation.

### Self-test commands

```powershell
MeteorFlash.exe --selftest online      # keyless online services
MeteorFlash.exe --selftest local       # offline zh output through the named pipe
MeteorFlash.exe --selftest local-en
MeteorFlash.exe --selftest dict
MeteorFlash.exe --selftest render out.png dark "Hello World"
MeteorFlash.exe --selftest dynamic
```

### Package installers

Inno Setup 6.3+ or 7 is required on the build machine.

```powershell
powershell -ExecutionPolicy Bypass -File tools\build-installer.ps1                 # full offline edition
powershell -ExecutionPolicy Bypass -File tools\build-installer.ps1 -Variant lite # lite online edition
powershell -ExecutionPolicy Bypass -File tools\build-installer.ps1 -Variant all  # both
```

Outputs go to `dist\`. Both editions share the same AppId and can overwrite each other. Full build needs the models in `models\` and an ECDICT `stardict.db` (see `tools\publish.ps1`). Add `-Sign` after configuring code-signing credentials to sign binaries and the installer; see [docs/RELEASING.md](docs/RELEASING.md). The version is defined once in [Directory.Build.props](Directory.Build.props).

## Architecture and data locations

```
src/
  MeteorFlash.Core/          settings, language detection, services, cache, health monitor, ECDICT client, offline pipe client
  MeteorFlash.App/           WinForms panel / toolbar / settings, theme, native interop, hotkeys, mouse hook, selection reader, tray
  MeteorFlash.OfflineHost/   offline worker: named pipe + Unigram tokenizer + OPUS-MT ONNX engine
tests/
  MeteorFlash.Tests/         dependency-free test runner
tools/
  model-prep/                model download script
  build-installer.ps1 / installer.iss / publish.ps1 / sign.ps1
docs/                        planning documents and images
spikes/                      research prototypes and measurements
```

- Settings: `%APPDATA%\MeteorFlash\settings.json` (credentials encrypted with DPAPI; legacy plaintext is migrated on first start).
- Logs: `%LOCALAPPDATA%\MeteorFlash\logs\app.log` (512 KB rotation, one previous file kept).
- ECDICT: `dict\stardict.db` next to the executable.
- Models: `models\en-zh` and `models\zh-en` next to the executable (or repository root when running from source).

The main process talks to the offline worker over a named pipe (`MeteorFlash-offline-<pid>`) using JSON lines. The worker starts on the first offline sentence request and exits after `OfflineIdleMinutes` (default 3 minutes) of inactivity. ECDICT lookups stay in the main process with a 4 MB SQLite cache.

## Security and privacy

- API keys and secrets are encrypted with Windows DPAPI for the current user before being written to `settings.json`. Moving to another Windows user or machine requires re-entering them. Legacy plaintext settings are automatically re-saved encrypted.
- The translation cache is memory-only and cleared on exit. It can be disabled in Settings → General.
- The selection assistant reads selections without side effects for normal apps by default. Compatibility mode is opt-in; in PDF viewer windows the guarded clipboard path is preferred (configurable). The global hotkey prefers guarded Ctrl+C for non-terminal GUI apps, and skips Ctrl+C in terminals. All paths refuse to act in screenshot/annotation tools and excluded processes, and restore the clipboard after reading.
- No telemetry is collected. Logs never include credentials.

## Known limitations

- Keyless online services rely on public endpoints used by community plugins, not official APIs. They may break or change at any time.
- Official API providers are implemented from their public documentation; endpoint reachability and error parsing were verified with dummy credentials, but not every provider has been tested end-to-end with a real key.
- Offline translation covers en↔zh only. Greedy decoding (default) favours latency; switch to beam-2/4 in settings for better quality at the cost of speed. Short phrases can still be awkward.
- Selection reading for the assistant relies on apps exposing UI Automation `TextPattern` or classic Edit controls. Enable compatibility mode for apps that do not. PDF viewers use the guarded clipboard path by default to avoid offset selection text in some readers; the global hotkey uses guarded clipboard copying in non-terminal GUI apps.
- ECDICT downloads may be slow from GitHub or mirrors. The full installer already bundles a slim dictionary.

## License and attribution

MIT. See [LICENSE](LICENSE). The UI look and interaction are inspired by [pot-app/pot-desktop](https://github.com/pot-app/pot-desktop) (GPL-3.0); no code from it is copied. Third-party components: OPUS-MT / onnx-community ONNX models (Apache-2.0), ECDICT (MIT), ONNX Runtime (MIT), Microsoft.Data.Sqlite (MIT).
