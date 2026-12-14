@echo off
cd /d "%~dp0"
"%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /optimize+ /target:winexe /out:VPX-Migration-Assistant.exe Helper.cs
if errorlevel 1 exit /b 1
