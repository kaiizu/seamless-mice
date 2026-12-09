# Changelog

All notable changes to Seamless Mice are documented here, following
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and
[Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Changed

- Build system modernized without changing the shipped footprint: SDK-style
  projects (`SeamlessMice.sln`, `*.csproj`) built with the .NET SDK pinned in
  `global.json` instead of direct `csc.exe` invocations; the editor and core
  still target the inbox .NET Framework 4.8 runtime.
- Native engine, geometry checks and runtime checks are now Visual Studio C++
  projects (`native\*.vcxproj`) built through MSBuild by `build-native.cmd`,
  with `/sdl`, Control Flow Guard and CET compatibility enabled.
- Product version now has a single source of truth (`<VersionPrefix>` in
  `Directory.Build.props`); `tools\CheckVersions.ps1 -Stamp` syncs the
  manifests, native `VERSIONINFO` and README badge, and CI verifies it.
- MSI `ProductCode` and package code are now derived deterministically per
  release (stable `UpgradeCode`), so rebuilding a release keeps the same
  product and package identity instead of generating fresh GUIDs.
- Managed unit tests migrated from the custom assertion harness to xUnit
  (`tests\SeamlessMice.Tests`, `dotnet test`); `SeamlessMice.Check.exe` keeps
  the displays/benchmark/engine-smoke modes. Analyzer baseline shrunk:
  `CA1859`/`CA1861` fixed in code, `CA2201`/`CA1838` scoped to tests/tools.

### Added

- GitHub Actions CI (`.github/workflows/ci.yml`): managed + native builds, all
  geometry/configuration/parser checks, portable ZIP and MSI packaging with
  SDK ICE verification, SHA-256 sums and artifact upload. Optional Authenticode
  signing when the `SIGNING_THUMBPRINT` repository variable is configured.
- `tools\Sign-Artifacts.ps1` for local Authenticode signing.
- `SECURITY.md`, `CONTRIBUTING.md`, this changelog, and a `.clang-format`.
- Offline diagnostics logging to `seamless-mice.log` beside the calibration
  file (managed editor/engine and the native engine; 512 KiB rotation, never
  on the mouse-move path). Silent catch blocks now log; the editor gains
  global exception handlers and a **Diagnostics log...** toolbar button.
- Generated golden parity vectors (`tests\parity-vectors.txt`, 21,792 moves
  from `tools\GenerateParityVectors.cs`) replayed by both the managed xUnit
  suite and the native geometry checks, so managed/native drift fails loudly.
- Coverlet coverage collection in CI (Core line coverage baseline ~68 %;
  uncovered code is mostly displays/engine P/Invoke exercised by the smoke).
- Engine lifecycle smoke now also runs with a single connected screen
  (waiting-for-second-screen state) for VMs and single-monitor machines.

## [0.2.3]

### Added

- Physically natural cursor crossings through left, right, top and bottom edges,
  with gaps crossed directly and exposed edges blocking the pointer.
- Layout editor with drag/snap/keyboard editing, EDID panel names and sizes,
  light/dark themes, and optional per-user "Start with Windows".
- Native background engine (separate short-lived settings editor), MSI installer
  and portable ZIP. No network requests, telemetry or update checks.
