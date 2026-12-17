# Release Process

## 1. Version

Version numbers live in the root [`Directory.Build.props`](../Directory.Build.props):

```xml
<Version>1.1.0</Version>
<AssemblyVersion>1.1.0.0</AssemblyVersion>
<FileVersion>1.1.0.0</FileVersion>
<InformationalVersion>1.1.0</InformationalVersion>
```

Update all four fields together and note the change in [CHANGELOG.md](../CHANGELOG.md). Build scripts and the About dialog read the version from here.

## 2. Build artifacts (local)

Prerequisite on the build machine: .NET SDK 10, Inno Setup 6.3+ / 7, offline models in `models/` and an ECDICT `stardict.db` (the default path is the app build output, or pass `-DictDb`).

```powershell
# full offline + lite online installers
powershell -ExecutionPolicy Bypass -File tools\build-installer.ps1 -Variant all

# outputs
# dist\MeteorFlash-Setup-1.1.0.exe       (full, bundled models + slim dictionary)
# dist\MeteorFlash-Setup-1.1.0-lite.exe  (lite, online only)
```

Run the tests first:

```powershell
dotnet build MeteorFlash.slnx -c Release
dotnet run --project tests/MeteorFlash.Tests -c Release
```

## 3. Code signing

Windows SmartScreen only trusts a publicly trusted Authenticode certificate (OV/EV, e.g. issued by DigiCert, Sectigo or SSL.com). A self-signed certificate is useful for local verification only.

Set one of these credential sources and add `-Sign`:

```powershell
# Option A: PFX file (recommended for CI)
$env:METEORFLASH_SIGN_PFX = "C:\secure\meteorflash-codesign.pfx"
$env:METEORFLASH_SIGN_PFX_PASSWORD = "***"
powershell -ExecutionPolicy Bypass -File tools\build-installer.ps1 -Variant all -Sign

# Option B: certificate already imported into CurrentUser\My
$env:METEORFLASH_SIGN_THUMBPRINT = "XXXXXXXXXXXXXXXXXXXXXXXXXXXXXXXXXXXXXXXX"
powershell -ExecutionPolicy Bypass -File tools\build-installer.ps1 -Variant all -Sign
```

`tools\sign.ps1` signs with SHA-256 and timestamps via `http://timestamp.digicert.com` (override with `METEORFLASH_TIMESTAMP_URL`), and verifies `SignatureStatus = Valid` after signing. With `-Sign`, the main exe, offline host exe and installer are signed in that order.

### GitHub Actions signing secrets

Add these repository secrets (Settings → Secrets and variables → Actions):

- `CODESIGN_PFX_BASE64`: `certutil -encode codesign.pfx codesign.b64`, paste the Base64 body (without header/footer) into the secret.
- `CODESIGN_PFX_PASSWORD`: PFX password.

The `Release` workflow decodes the PFX into the runner workspace, sets `METEORFLASH_SIGN_PFX` for the build, and deletes it afterward. Never commit certificates or passwords.

## 4. Publish

Push a tag matching the version:

```powershell
git tag -a v1.1.0 -m "MeteorFlash v1.1.0"
git push origin main
git push origin v1.1.0
```

The [Release workflow](../.github/workflows/release.yml) runs on `v*` tags, downloads models and ECDICT on the runner, builds both installers, generates `dist\SHA256SUMS.txt` and creates/updates the GitHub Release. If signing secrets are absent it still builds unsigned installers with a clear note.

For a manual release:

```powershell
gh release create v1.1.0 dist\MeteorFlash-Setup-1.1.0.exe dist\MeteorFlash-Setup-1.1.0-lite.exe `
  --title "MeteorFlash v1.1.0" --notes-file docs\release-notes\v1.1.0.md --latest
```

Include SHA-256 hashes of both installers in the release notes and state clearly which one is offline and which one is lite.

## 5. Checklist

- [ ] Version and changelog updated
- [ ] CI green (build + all tests)
- [ ] Both installers built and smoke-tested on Windows
- [ ] `SHA256SUMS.txt` generated
- [ ] Signed (if a certificate is configured) and signature verified
- [ ] Release notes describe full vs lite edition and offline model size
- [ ] Tag pushed and release assets uploaded
