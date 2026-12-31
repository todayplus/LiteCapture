@echo off
cd /d "%~dp0"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
  echo [ERROR] .NET Framework 4 csc.exe not found.
  if not defined CI pause
  exit /b 1
)
set "OPT=/nologo /codepage:65001 /optimize+ /nowarn:649 /resource:src\app.ico,LiteCapture.app.ico /resource:docs\manual.html,LiteCapture.manual.html /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.IO.Compression.dll"
"%CSC%" %OPT% /target:winexe /out:LiteCapture.exe /win32icon:src\app.ico src\*.cs
if errorlevel 1 (
  echo [ERROR] Build failed.
  if not defined CI pause
  exit /b 1
)
if /i "%~1"=="tests" (
  "%CSC%" %OPT% /target:exe /main:LiteCapture.Tests /out:Tests.exe src\*.cs tests\*.cs
  if errorlevel 1 exit /b 1
)
echo.
echo Build OK: %~dp0LiteCapture.exe
if not defined CI pause
