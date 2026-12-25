@echo off
rem Checks the part for Unity games, without Unity and without a game. Close the app first.
setlocal
cd /d "%~dp0"
set net=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319
if not exist "%net%" set net=%WINDIR%\Microsoft.NET\Framework\v4.0.30319
set to=%TEMP%\renpytools-unity-%RANDOM%
mkdir "%to%"
"%net%\csc.exe" /nologo /noconfig /target:library /optimize+ /warn:4 /codepage:65001 /out:"%to%\RenpyToolsUnity.dll" ..\..\unity\Connector.cs || exit /b 1
"%net%\csc.exe" /nologo /codepage:65001 /nowarn:0649,0169 /r:System.Core.dll /r:System.Web.Extensions.dll /out:"%to%\TheGame.exe" Test.cs || exit /b 1
"%to%\TheGame.exe" "%to%\RenpyToolsUnity.dll"
set result=%ERRORLEVEL%
rem Once more as a 32-bit program.
"%net%\csc.exe" /nologo /platform:x86 /codepage:65001 /nowarn:0649,0169 /r:System.Core.dll /r:System.Web.Extensions.dll /out:"%to%\TheGame32.exe" Test.cs || exit /b 1
"%to%\TheGame32.exe" "%to%\RenpyToolsUnity.dll" || set result=1
rmdir /s /q "%to%"
exit /b %result%
