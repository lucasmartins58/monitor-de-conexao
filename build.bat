@echo off
rem Recompila o Monitor de Conexao usando o compilador C# que ja vem no Windows.
rem Os icones ficam em assets\ (para recria-los a partir das imagens originais, rode assets\gerar_icones.bat).
cd /d "%~dp0"
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
set RES=
if exist assets\app.ico set RES=/win32icon:assets\app.ico /resource:assets\app.ico,app.ico
for %%f in (logo escudo ico_latencia ico_variacao ico_upload ico_download) do (
  if exist assets\%%f.png call set RES=%%RES%% /resource:assets\%%f.png,%%f.png
)
"%CSC%" /nologo /target:winexe /optimize+ /codepage:65001 /out:MonitorConexao.exe %RES% ^
  /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Management.dll ^
  MonitorConexao.cs
if errorlevel 1 (echo. & echo Falha ao compilar. & pause & exit /b 1)
echo Pronto: MonitorConexao.exe
