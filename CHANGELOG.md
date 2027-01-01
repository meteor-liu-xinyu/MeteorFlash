# Changelog

All notable changes to this project are documented here. The format follows [Keep a Changelog](https://keepachangelog.com/) and versions use [Semantic Versioning](https://semver.org/).

## [1.1.5] - 2027-01-01

### Fixed

- Translation panel mouse-wheel scrolling direction now matches Windows conventions: wheel up scrolls toward the top of the results, wheel down scrolls toward the bottom (both on the result list and while the pointer is over the source input box).

## [1.1.4] - 2026-12-31

### Added

- Service management in Settings → Services: the bottom bar now has persistent **Built-in services** and **Custom services** entries, each opening a secondary page to add or remove services. The main service list shows only added services, and the built-in library lists all services preset in the app.
- Custom services: create, edit and remove OpenAI Chat Completions compatible endpoints with a custom display name (BaseUrl, API key, model, system prompt); credentials remain DPAPI-protected in local settings.

### Performance

- Faster hotkey panel opening: after the clipboard copy attempt for regular (non-PDF) applications, the wait for a clipboard change is capped at 180 ms instead of 900 ms, and when the copy produced nothing the UI Automation fallback skips deep subtree traversal. PDF viewers keep the full wait for slow readers.
- Removed the fixed 25 ms delay before reading copied clipboard text, avoided a duplicate layout pass when setting selected text, pre-created the panel window handle at startup, and delayed starting translation/settings persistence until after the panel has painted.

### Changed

- Removing a built-in service hides it from the service list while keeping its credentials, quota usage and other settings, so it can be added back later. A restored service starts enabled only when it already has the required configuration. Removing an enabled service or one with saved configuration asks for confirmation first; enabled or configured custom services also confirm before removal.
- Settings schema bumped to v2; configurations from older versions are migrated automatically so every service present before the upgrade stays added to the list.

## [1.1.2] - 2026-12-23

### Fixed

- The global hotkey now prefers a guarded Ctrl+C copy for non-terminal GUI applications instead of trusting UI Automation text first. This fixes offset selection text in PDF readers (including LaTeX-compiled PDFs), where the foreground-edge PDF provider returned the same wrong selection for every text element while the real clipboard content was correct. Screenshot/annotation tools and excluded processes are still blocked; terminal processes never receive Ctrl+C.
- Clipboard fallback now waits for all physical keys (not only modifiers) to be released before injecting Ctrl+C, and allows more time for slow PDF readers to update and expose clipboard text.
- The selection assistant now gives clipboard/PDF paths a 4 second timeout instead of the 900 ms safe-read timeout.
- If a PDF viewer is detected and the clipboard copy still returns nothing, the app no longer falls back to the known-offset UI Automation text; it reports no selection for that attempt instead of returning wrong text.

## [1.1.1] - 2026-12-23

### Fixed

- PDF viewer selection extraction: some PDF readers (notably documents compiled by LaTeX) return text with a character/offset mismatch from UI Automation `TextPattern` even though manual Ctrl+C copies the correct selection. Selection from PDF viewer windows now prefers the guarded clipboard Ctrl+C path, which copies the actual selection, backs up and restores the clipboard, and still refuses screenshot/annotation tools and excluded processes. This applies to both the global hotkey and the selection assistant.
- Added a new setting **Settings → Selection assistant → Prefer clipboard for PDFs**, enabled by default. It can be turned off to return to pure UI Automation reading.

## [1.1.0] - 2026-12-17

### Added

- Credentials (`ApiKey` / `SecretKey`) are now encrypted at rest with Windows DPAPI (current-user scope); legacy plaintext settings are migrated automatically on first start, and credential inputs are masked in Settings.
- Selection assistant **compatibility mode** (opt-in, off by default): when safe UI Automation / Win32 Edit reading fails, a single controlled Ctrl+C is sent with clipboard backup and restoration. Screenshot/annotation tools and excluded processes remain protected.
- Online service health monitor with circuit breaker: after 3 consecutive failures a service is skipped for 60 seconds, then backs off exponentially up to 5 minutes; cooldown probes recover automatically and the card retry button bypasses both breaker and cache.
- In-memory LRU translation cache (300 entries, 15 minutes, memory only, toggle in Settings → General). Cache hits are marked as `缓存` and do not consume API quota.
- Offline translation now prefers the merged KV-cache ONNX decoder, cutting per-token work from O(n²) to O(n). New decoding quality setting: greedy / beam-2 / beam-4. Legacy non-cached decoder remains as a fallback for existing model directories.
- Installer is split into a **full offline edition** (`MeteorFlash-Setup-<version>.exe`) and a **lite online edition** (`MeteorFlash-Setup-<version>-lite.exe`) sharing the same AppId. `build-installer.ps1 -Variant all` builds both; the full edition ships the merged decoder and slim dictionary only.
- Authenticode signing script (`tools/sign.ps1`) for PFX or certificate-store signing, wired into `build-installer.ps1 -Sign`; release workflow supports optional signing via GitHub Secrets.
- GitHub Actions CI (build + tests) and tag-driven release workflow; English README, screenshots, changelog, contributing guide, security policy, issue and PR templates.
- Version number now comes from a single `Directory.Build.props`; the About dialog reads the assembly version at runtime.
- Settings → Offline shows whether offline models are installed, which distinguishes full and lite editions.

### Changed

- `TranslationCoordinator.TranslateAsync` accepts optional `useCache`, `bypassCacheServiceId` and `settings` arguments; existing callers remain source-compatible.
- `publish.ps1` accepts `-Variant full|lite`, writes `variant.txt` into the staging directory, and no longer stages the legacy decoder when the merged decoder is available.
- Model download script fetches the merged decoder instead of the legacy decoder.

### Fixed

- Repeated translations of the same text no longer trigger duplicate online requests by default.
- A service that keeps failing no longer makes every translation wait for its timeout.
- Fresh retry after a cached result now forces a new request and resets the circuit breaker for that service.

## [0.1.0] - 2026-12-16

### Added

- Initial public release: pot-style translation panel, selection assistant, global hotkey, keyless online services, official API services with quota protection, OpenAI-compatible endpoint, ECDICT offline dictionary, OPUS-MT ONNX en↔zh offline translation, tray, single instance, auto-start, Chinese/English UI and per-user installer.

[1.1.5]: https://github.com/meteor-liu-xinyu/MeteorFlash/compare/v1.1.4...v1.1.5
[1.1.4]: https://github.com/meteor-liu-xinyu/MeteorFlash/compare/v1.1.2...v1.1.4
[1.1.2]: https://github.com/meteor-liu-xinyu/MeteorFlash/compare/v1.1.1...v1.1.2
[1.1.1]: https://github.com/meteor-liu-xinyu/MeteorFlash/compare/v1.1.0...v1.1.1
[1.1.0]: https://github.com/meteor-liu-xinyu/MeteorFlash/compare/v0.1.0...v1.1.0
[0.1.0]: https://github.com/meteor-liu-xinyu/MeteorFlash/releases/tag/v0.1.0
