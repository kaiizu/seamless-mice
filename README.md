<p align="center">
  <img src="assets/logo.png" width="104" alt="Seamless Mice logo">
</p>

<h1 align="center">Seamless Mice</h1>

<p align="center">
  <strong>Physically natural cursor crossings between displays of different sizes.</strong>
</p>

<p align="center">
  <a href="../../releases/latest"><img alt="Download the latest release" src="https://img.shields.io/github/v/release/kaiizu/seamless-mice?label=Download&color=0C6968&style=for-the-badge"></a>
  <img alt="Windows 10 and 11, x64" src="https://img.shields.io/badge/Windows-10%2F11%20x64-0C6968">
  <img alt="MIT license" src="https://img.shields.io/badge/License-MIT-0C6968">
</p>

<p align="center">
  <img src="docs/settings-light.png" width="49%" alt="Seamless Mice layout editor in the light theme">
  <img src="docs/settings-dark.png" width="49%" alt="Seamless Mice layout editor in the dark theme">
</p>

## What it does

If your laptop is shorter than your monitor, raw pixel coordinates make the pointer jump vertically when it crosses the seam. Seamless Mice uses the physical dimensions of each panel and the layout you arrange in the editor to preserve the pointer's physical height across the crossing.

It is a small Windows utility, not a display manager. It does not resize windows, change text scaling, or replace your graphics driver.

- Physical-height crossings through **left, right, top, and bottom** edges
- Gaps are crossed directly; exposed edges stop the pointer
- Overlapping physical rectangles are rejected before applying
- Panel names and sizes are read from EDID when available
- Native background engine, separate short-lived settings editor
- No network requests, telemetry, update checks, or background polling
- Light and dark themes with WinUI-style rounded controls
- Optional per-user **Start with Windows** entry, off by default

## Install

1. Exit any running copy of Seamless Mice from the notification area.
2. Download the latest **Windows x64 MSI** from [Releases](../../releases/latest) and run it.
3. Launch **Seamless Mice** from the Start menu.
4. Match the screen rectangles to your desk, then click **Apply layout**.

The installer places the program in `C:\Program Files\Seamless Mice` and requests administrator rights. Calibration lives in `%APPDATA%\SeamlessMice`, so the editor and engine run normally without elevation. Portable builds keep `seamless-mice.ini` beside the executable.

To bring over a portable configuration, use **Import layout** in the editor. Existing 0.2.x installations are upgraded in place, and calibration is retained on uninstall.

## Using the layout editor

Drag a screen rectangle to move it. Edges and centers snap; hold **Alt** while dragging to disable snapping. Select a rectangle and use the keyboard for exact placement.

| Action | Control |
|---|---|
| Move by 1 mm | Arrow keys |
| Move by 10 mm | Shift + arrow keys |
| Drag without snapping | Hold Alt |
| Cancel a drag | Esc |
| Fit the complete layout in view | **Fit view** |
| Use Windows' normal crossing at a seam | Hold Shift |
| Pause or resume correction | Ctrl + Alt + Shift + M |

Right-click the tray icon for **Settings**, **Pause/Resume correction**, **Re-detect screens / repair hook**, and **Exit**.

The first launch follows the Windows app theme. Use the **Dark theme** / **Light theme** button in the header to override it; the choice is stored in `editor.ini` beside the calibration file.

## Build from source

Requirements:

- Windows 10 or 11, x64
- .NET SDK 10.0.x (pinned in `global.json`) to build; this is build-time only — the editor and checks still run on the inbox .NET Framework 4.8, so installing Seamless Mice adds no runtime prerequisite
- Visual Studio Build Tools with the **Desktop development with C++** workload and a Windows SDK for the native engine and MSI validation

Build and run the checks:

```bat
build-native.cmd
bin\SeamlessMice.Settings.exe --editor-checks
bin\SeamlessMice.Check.exe --displays
```

Create the portable ZIP and MSI:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File package.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File installer\build-msi.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File installer\verify.ps1
```

`build.cmd` builds the managed editor, shared core, and tests with `dotnet build` (`SeamlessMice.Managed.slnf`) and runs the managed and editor checks. `build-native.cmd` additionally builds the native projects (`native\*.vcxproj`, via MSBuild located with `vswhere`) and places the native engine at `bin\SeamlessMice.exe`. The full solution is `SeamlessMice.sln`; CI runs the same steps on every push (`.github/workflows/ci.yml`).

The product version has a single source of truth: `<VersionPrefix>` in `Directory.Build.props`. After bumping it, run `tools\CheckVersions.ps1 -Stamp` to sync the manifests, native `VERSIONINFO` and the badge above. Release binaries can be Authenticode-signed with `tools\Sign-Artifacts.ps1` (see [CONTRIBUTING.md](CONTRIBUTING.md)).

## Verification

- Managed unit tests (xUnit, `dotnet test`): **39 tests passed** — geometry sweeps, configuration round-trip/rejection, diagnostics logging (format, rotation, concurrency), and golden-vector parity (21,792 moves replayed in managed code)
- Native geometry: **30,408 assertions**, including the same 21,792 parity moves replayed in C++
- Native installed-path, settings parser and logging: **15 checks**
- Editor drag, snap, keyboard, numeric-field, and picker checks: passed
- MSI: **104 SDK ICE actions (100 native executed; 4 script-based unavailable here)**, zero errors or warnings
- Installer runtime regressions: **20 assertions**
- All six embedded MSI payload files match the tested binaries by SHA-256

Four script-based SDK ICE checks were unavailable in the validation environment. The 0.2.3 MSI has been installed successfully on Windows 11; uninstall and the engine lifecycle smoke test (which needs the installed engine closed) remain untested here.

## Project layout

| Path | Purpose |
|---|---|
| `native/geometry.hpp` | Allocation-free native crossing calculation |
| `native/engine.cpp` | Native Win32 background engine |
| `src/Settings.cs` | Layout editor and calibration workflow |
| `src/Theme.cs` | Light/dark palettes and rounded controls |
| `src/ScreenPicker.cs` | Themed display picker |
| `src/NumericField.cs` | Themed numeric field with spinner |
| `src/Config.cs` | Validated calibration and atomic persistence |
| `src/Diagnostics.cs` | Offline rotating diagnostics log (`seamless-mice.log`, 512 KiB) beside the calibration file |
| `src/Displays.cs` | Monitor bounds, device identities, EDID measurements |
| `installer/` | MSI authoring and validation |
| `tests/` | xUnit suite (`tests/SeamlessMice.Tests/`), lifecycle harness (`tests/Checks.cs`), and generated golden parity vectors (`tests/parity-vectors.txt`) |
| `SeamlessMice.sln`, `*.csproj`, `native/*.vcxproj` | SDK-style managed projects and native C++ projects (flat `bin\` output) |
| `.github/workflows/ci.yml` | CI: build, all checks, ZIP/MSI packaging and ICE validation |
| `tools/CheckVersions.ps1`, `tools/Sign-Artifacts.ps1` | Single-source version check/stamp and Authenticode signing |
| `tools/GenerateParityVectors.cs` | Regenerates `tests/parity-vectors.txt` from the managed geometry |
| `docs/` | README screenshots |

## Notes and limitations

The engine honors cursor clipping and, by default, uses Windows cursor behavior in full-screen applications. A normal-privilege low-level hook cannot cover elevated applications or the secure desktop. Games using raw input or aggressive cursor clipping may also bypass correction.

Hardware-specific polling rates, input latency, docking/sleep transitions, and long-running stability still need real-world testing. See [PERFORMANCE.md](docs/PERFORMANCE.md) for the measured resource budget and remaining benchmarks.

## License

MIT. See [LICENSE](LICENSE).

The feature scope and physical-coordinate approach were informed by [LittleBigMouse](https://github.com/mgth/LittleBigMouse) and [physmouse](https://github.com/lieberlenny/physmouse). No upstream implementation is vendored. Design notes are in [DESIGN.md](docs/DESIGN.md).
