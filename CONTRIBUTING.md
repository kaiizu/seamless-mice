# Contributing

## Prerequisites

- Windows 10 or 11, x64
- .NET SDK 10.0.x (the exact version is pinned in `global.json`; `dotnet build`
  will use or request it). The SDK is a *build-time* requirement only: the
  editor and checks still run on the inbox .NET Framework 4.8.
- Visual Studio Build Tools with the **Desktop development with C++** workload
  and a Windows SDK (for the native engine and the MSI build/ICE validation).

## Build and verify

```bat
build.cmd          REM managed editor/core/baseline engine + xUnit tests (39, incl. parity) + editor checks
build-native.cmd   REM additionally: native projects, 30,408 geometry assertions (incl. parity) + 15 parser/logging checks
```

`build-native.cmd` accepts the `build.ps1` switches (`-SkipTests`,
`-SkipEditorChecks`) and forwards them. All artifacts land in the flat `bin\`
folder that `package.ps1` and the installer consume.

The full `SeamlessMice.sln` (managed + native) builds in Visual Studio. On a
Build-Tools-only machine, use the scripts above instead: `dotnet build`
handles the managed projects (`SeamlessMice.Managed.slnf`) and MSBuild handles
the `native\*.vcxproj` projects. A Build-Tools MSBuild without the .NET
workload cannot resolve `Microsoft.NET.Sdk` for the managed projects.

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File package.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File installer\build-msi.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File installer\verify.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tools\CheckVersions.ps1
dotnet test tests\SeamlessMice.Tests\SeamlessMice.Tests.csproj -c Release --collect:"XPlat Code Coverage" --results-directory artifacts\coverage
bin\SeamlessMice.GenerateParityVectors.exe tests\parity-vectors.txt   REM regenerate only after intentional geometry changes; review the diff
```

CI (`.github/workflows/ci.yml`) runs the same steps on every push/PR.

## Mixed-DPI editor checks

On a Windows desktop with two monitors using different scale factors, run these from PowerShell after building. Each test starts an invisible editor on the specified screen, visits the other monitors and returns repeatedly. It checks the text scale, button bounds on both pages and window size stability without applying settings or contacting GitHub.

```powershell
foreach ($screen in 0, 1) {
    $run = Start-Process .\bin\SeamlessMice.Settings.exe -ArgumentList "--dpi-checks $screen" -Wait -PassThru -WindowStyle Hidden
    if ($run.ExitCode) { throw "DPI check failed on screen $screen with code $($run.ExitCode)" }
}
```

## Versioning

`Directory.Build.props` holds the single `<VersionPrefix>` (for example
`0.2.3`); managed assembly versions derive from it at build time. To bump it:

1. Edit `<VersionPrefix>` in `Directory.Build.props`.
2. Run `tools\CheckVersions.ps1 -Stamp` to sync `src\app.manifest`,
   `native\engine.manifest` and `native\engine.rc`. The README badge follows the latest published release.
3. Add a `CHANGELOG.md` entry. The MSI `ProductCode` is derived from the
   version, so no GUID editing is needed.

## Code signing (optional)

```powershell
# List certificates:  Get-ChildItem Cert:\CurrentUser\My
.\tools\Sign-Artifacts.ps1 -Thumbprint <thumbprint> -AllowSelfSigned
```

Sign `bin\` artifacts **before** `package.ps1` / `installer\build-msi.ps1` so
the signed binaries are what gets packaged. A self-signed certificate is only
trusted by machines that explicitly trust it; for enterprise distribution use
a CA-issued code-signing certificate or Azure Trusted Signing (CI signs when
the `SIGNING_THUMBPRINT` repository variable is set).

## Style

- C# and C++ code follows `.editorconfig`/`.clang-format`; warnings are errors,
  so keep the build at zero warnings. Intentional analyzer suppressions are
  documented in `.editorconfig` — shrink that baseline instead of adding to it.
- Keep the background engine allocation-free on the mouse-move path and keep
  file/display IO out of the hook (see `DESIGN.md`/`PERFORMANCE.md`).
