@echo off
cd /d "%~dp0"
if not exist dist mkdir dist
set "COMPILER=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%COMPILER%" set "COMPILER=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
"%COMPILER%" /nologo /target:winexe /platform:anycpu /optimize+ /out:dist\DNFWindowScale-v8.exe /reference:System.Windows.Forms.dll /reference:System.Drawing.dll WindowScale.cs TypingOverlay.cs
if errorlevel 1 (
    pause
    exit /b 1
)
exit /b 0



