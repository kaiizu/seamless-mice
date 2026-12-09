@echo off
setlocal
cd /d "%~dp0"
set "sm_vswhere=%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe"
if not exist "%sm_vswhere%" (
  echo Visual Studio Build Tools were not found. Install the Desktop development with C++ workload ^(including MSBuild and a Windows SDK^).
  exit /b 1
)
for /f "usebackq delims=" %%I in (`"%sm_vswhere%" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath`) do set "sm_vs_install=%%I"
if not defined sm_vs_install (
  echo The Desktop development with C++ workload was not found.
  exit /b 1
)
set "sm_msbuild=%sm_vs_install%\MSBuild\Current\Bin\MSBuild.exe"
if not exist "%sm_msbuild%" (
  echo MSBuild was not found under "%sm_vs_install%".
  exit /b 1
)
if not exist obj mkdir obj
if not exist bin mkdir bin
call "%~dp0build.cmd" %*
if errorlevel 1 exit /b 1
"%sm_msbuild%" native\SeamlessMice.NativeChecks.vcxproj /p:Configuration=Release /p:Platform=x64 /m /nologo /v:m
if errorlevel 1 exit /b 1
bin\SeamlessMice.NativeChecks.exe "%~dp0tests\parity-vectors.txt"
if errorlevel 1 exit /b 1
"%sm_msbuild%" native\SeamlessMice.RuntimeChecks.vcxproj /p:Configuration=Release /p:Platform=x64 /m /nologo /v:m
if errorlevel 1 exit /b 1
if not exist artifacts\runtime-checks mkdir artifacts\runtime-checks
bin\SeamlessMice.RuntimeChecks.exe "%~dp0artifacts\runtime-checks"
if errorlevel 1 exit /b 1
"%sm_msbuild%" native\SeamlessMice.Native.vcxproj /p:Configuration=Release /p:Platform=x64 /m /nologo /v:m
if errorlevel 1 exit /b 1
copy /y bin\SeamlessMice.exe bin\SeamlessMice.Managed.exe >nul
if errorlevel 1 exit /b 1
copy /y bin\SeamlessMice.Native.exe bin\SeamlessMice.exe >nul
if errorlevel 1 exit /b 1
echo Native engine built. The previous C# engine is bin\SeamlessMice.Managed.exe.
echo Run bin\SeamlessMice.Check.exe --engine-smoke to measure it and check its lifecycle.
exit /b 0
