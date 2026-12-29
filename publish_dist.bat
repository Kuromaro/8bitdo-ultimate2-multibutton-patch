@echo off
cd /d "%~dp0"
dotnet build U2MultiPatchHelper\U2MultiPatchHelper.csproj -c Release
if errorlevel 1 goto :fail
dotnet publish u2-multi-patcher\u2-multi-patcher.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:AssemblyName=PatchBuilder -p:DebugType=none -o dist
if errorlevel 1 goto :fail
copy /Y docs\README_dist.md dist\README.md >nul
echo.
echo === DONE: Single-file distribution built in dist\PatchBuilder.exe ===
exit /b 0

:fail
echo.
echo [FAILED] Publish stopped due to an error.
pause
exit /b 1
