# Contributing to MeteorFlash

Thanks for your interest! This is a Windows-only .NET 10 project.

## Development setup

1. Install the .NET SDK 10 on Windows 10/11.
2. Clone the repository and build:
   ```powershell
   dotnet build MeteorFlash.slnx -c Release
   dotnet run --project tests/MeteorFlash.Tests -c Release
   ```
3. For offline translation, download the models (not committed) into `models/`:
   ```bash
   bash tools/model-prep/fetch-models.sh all
   ```
   ECDICT can be downloaded from the app (Settings → Offline translation) or placed at `dict/stardict.db` for packaging.

## Pull requests

- Keep changes focused. Add or update tests in `tests/MeteorFlash.Tests` for behaviour changes.
- Run `dotnet build MeteorFlash.slnx -c Release` and the full test runner before opening a PR.
- Do not commit API keys, settings, models, dictionaries, installers or `dist/` / `publish/` output.
- This is a clean-room implementation. Do not copy code from pot-desktop (GPL-3.0) or other GPL projects; UI inspiration and public API documentation are fine.
- User-facing text is Chinese with English where the app already provides it; keep the two consistent.

## Reporting issues

Use the GitHub issue templates. For security issues do not open a public issue — see [SECURITY.md](SECURITY.md).

## Code style

- C# with nullable reference types enabled; prefer small focused classes and clear names.
- Keep the main process free of ONNX inference; offline work belongs in `MeteorFlash.OfflineHost`.
- Never log credentials, raw authorization headers or full clipboard contents.
