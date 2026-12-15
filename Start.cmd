@echo off
setlocal
cd /d "%~dp0"
"%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /optimize+ /target:winexe /out:VPX-Migration-Assistant.exe /win32icon:icon.ico Helper.cs
if errorlevel 1 (
 pause
 exit /b 1
)
start "" "VPX-Migration-Assistant.exe"
