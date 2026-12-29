@echo off
cd /d "%~dp0"
dotnet build U2MultiPatchHelper\U2MultiPatchHelper.csproj -c Release
if errorlevel 1 goto :fail
dotnet build u2-multi-patcher\u2-multi-patcher.csproj -c Release
if errorlevel 1 goto :fail
u2-multi-patcher\bin\Release\net8.0\u2-multi-patcher.exe --no-pause
if errorlevel 1 goto :fail
exit /b 0

:fail
echo.
echo [FAILED] Rebuild stopped due to an error.
pause
exit /b 1
