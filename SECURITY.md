# Security Policy

## Supported versions

Security fixes are applied to the latest release.

## Reporting a vulnerability

Please report security issues privately using [GitHub Security Advisories](https://github.com/meteor-liu-xinyu/MeteorFlash/security/advisories/new). Do not open a public issue for vulnerabilities, exposed credentials or clipboard/privacy concerns.

Include:

- affected version and Windows version;
- steps to reproduce;
- impact and any proof of concept (never include real API keys or personal clipboard content).

## Handling credentials

- API keys entered in MeteorFlash are encrypted with Windows DPAPI for the current user before being saved to `%APPDATA%\MeteorFlash\settings.json`.
- Do not attach `settings.json`, logs containing secrets, or screenshots with keys to public issues. If a key was exposed, revoke it with the provider immediately.
- Secret scanning alerts for public third-party app IDs that are part of request headers (for example the Tencent mini-program AppID embedded in the service Referer) are not credentials of this project, but please report anything that looks like a real token or private key.
