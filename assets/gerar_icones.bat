@echo off
rem Recria os icones (assets\*.png e assets\app.ico) a partir de assets\originais.
cd /d "%~dp0"
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
"%CSC%" /nologo /codepage:65001 /out:"%TEMP%\gerar_icones.exe" /r:System.Drawing.dll gerar_icones.cs || (pause & exit /b 1)
"%TEMP%\gerar_icones.exe" "%~dp0."
