@echo off
rem Builds the parts for Unity games into the folder DIR: "build.cmd DIR". Only needs what is part of Windows 10 and 11.
setlocal
set to=%~f1
cd /d "%~dp0"
set net=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319
if not exist "%net%" set net=%WINDIR%\Microsoft.NET\Framework\v4.0.30319
rem The connector for games of the Mono kind. It only needs mscorlib, see Mono.cs. Built for the oldest one, it fits all games;
rem without that one (".NET Framework 3.5" in the features of Windows), it does not fit the games from before 2018.
set old=%WINDIR%\Microsoft.NET\Framework64\v2.0.50727\mscorlib.dll
set core=
if exist "%old%" set core=/nostdlib+ "/r:%old%"
if not exist "%old%" echo .NET Framework 3.5 is not there: the connector will not fit very old Unity games.
"%net%\csc.exe" /nologo /noconfig %core% /target:library /optimize+ /warn:4 /codepage:65001 /out:"%to%\RenpyToolsUnity.dll" Connector.cs Rules.cs Mono.cs || exit /b 1
rem The same for the IL2CPP kind, with what starts either of them.
"%net%\csc.exe" /nologo /target:library /optimize+ /warn:4 /codepage:65001 /out:"%to%\RenpyToolsStart.dll" Start.cs Connector.cs Rules.cs Il2Cpp.cs || exit /b 1
rem The way into games that have no list for us, see Door.cs.
"%net%\csc.exe" /nologo /optimize+ /warn:4 /codepage:65001 /out:"%to%\door.exe" Door.cs || exit /b 1
"%to%\door.exe" 64 > "%to%\door64.il" || exit /b 1
"%to%\door.exe" 32 > "%to%\door32.il" || exit /b 1
"%net%\ilasm.exe" /nologo /quiet /dll /x64 /pe64 /output="%to%\winmm64.dll" "%to%\door64.il" || exit /b 1
"%net%\ilasm.exe" /nologo /quiet /dll /output="%to%\winmm32.dll" "%to%\door32.il" || exit /b 1
del "%to%\door.exe" "%to%\door64.il" "%to%\door32.il"
rem What the app knows a version by. The files themselves come out a little different each time.
copy /b Connector.cs + Rules.cs + Mono.cs + Il2Cpp.cs + Start.cs + Door.cs "%to%\unity-source.txt" >nul
