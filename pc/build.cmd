@echo off
rem Builds RenpyTools.exe with the compiler that is part of Windows 10 and 11. Nothing has to be installed.
rem "build.cmd test FILE" builds the checks in tests\pc instead, and "build.cmd 32 FILE" the 32-bit version.
setlocal
cd /d "%~dp0"
set net=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319
if not exist "%net%" set net=%WINDIR%\Microsoft.NET\Framework\v4.0.30319
set assets=..\app\src\main\assets
set files=
for %%e in (zz_renpytools_editor.rpy editor.json) do for /d %%d in (..\editors\*) do if exist %%d\%%e call set files=%%files%% /resource:%%d\%%e,%%~nxd/%%e
set kind=/target:winexe /out:RenpyTools.exe /main:RenpyTools.App /win32icon:icon.ico /win32manifest:app.manifest
set platform=anycpu
if "%1"=="32" set kind=/target:winexe /out:%2 /main:RenpyTools.App /win32icon:icon.ico /win32manifest:app.manifest
if "%1"=="32" set platform=x86
if "%1"=="test" set kind=/target:exe /out:%2 /main:RenpyTools.Test ..\tests\pc\Test.cs
if not exist unity mkdir unity
call ..\unity\build.cmd unity || exit /b 1
"%net%\csc.exe" /nologo /platform:%platform% /optimize+ /warn:4 /codepage:65001 %kind% ^
  /lib:"%net%\WPF" /r:PresentationCore.dll /r:PresentationFramework.dll /r:WindowsBase.dll /r:System.Xaml.dll /r:UIAutomationTypes.dll /r:UIAutomationProvider.dll ^
  /r:System.Web.Extensions.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /r:System.Drawing.dll ^
  /resource:%assets%\zz_renpytools_link.rpy,zz_renpytools_link.rpy /resource:%assets%\zz_renpytools_tools.rpy,zz_renpytools_tools.rpy /resource:%assets%\zz_voices.rpy,zz_voices.rpy /resource:%assets%\languages.txt,languages.txt ^
  /resource:unity\RenpyToolsUnity.dll,RenpyToolsUnity.dll /resource:unity\RenpyToolsStart.dll,RenpyToolsStart.dll /resource:unity\winmm64.dll,winmm64.dll /resource:unity\winmm32.dll,winmm32.dll /resource:unity\unity-source.txt,unity-source.txt /resource:..\maker\RenpyTools.js,RenpyTools.js /resource:..\unreal\main.lua,main.lua ^
  /resource:..\editors\index.json,index.json %files% *.cs
