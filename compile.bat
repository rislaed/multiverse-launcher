@echo off
cd /d "%~dp0"
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /target:winexe /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /win32icon:program.ico /resource:config.ini /out:program.exe launcher.cs
pause
