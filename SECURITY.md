# Security policy

## Reporting a vulnerability

Please report suspected vulnerabilities privately through
[GitHub private vulnerability reporting](https://github.com/kaiizu/seamless-mice/security/advisories/new)
instead of opening a public issue. Include the version, your Windows build, and the
steps to reproduce. There is no published response-time SLA for this small utility,
but reports are triaged and fixed releases are published through the normal
[Releases](../../releases) channel (see [CHANGELOG.md](CHANGELOG.md)).

## Security posture

- The cursor engine stays offline. The editor contacts GitHub on manual request
  or when automatic update checks are explicitly enabled. No calibration data
  is transmitted. GitHub receives normal HTTPS request metadata, including the
  editor version in the user agent. Downloads require a user action and are
  checked against the release asset digest before being offered. This checks
  file integrity and relies on the GitHub repository and release account.
- The shipped background engine is a native C++ process; the settings editor is a
  separate short-lived process.
- Settings files are size-bounded, validated, and replaced atomically; malformed
  calibration files fail safe (correction stays off) instead of being executed.
- Binaries are built from source with warnings as errors and native hardening
  (`/sdl`, Control Flow Guard, CET compatibility). See `CONTRIBUTING.md` for the
  build and verification steps (`build-native.cmd`, `installer\verify.ps1`).
- Release binaries should be Authenticode-signed for enterprise deployment.
  `tools\Sign-Artifacts.ps1` signs with a certificate from the local store; a
  self-signed development certificate (for example `CN=Seamless Mice` created
  locally) proves integrity only to machines that explicitly trust it and is not a
  substitute for a CA-issued code-signing certificate or Azure Trusted Signing.
