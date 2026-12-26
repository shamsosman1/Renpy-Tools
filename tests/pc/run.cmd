@echo off
rem Builds the Windows app as a test and runs it in a folder of its own.
setlocal
cd /d "%~dp0"
set RENPYTOOLS_PIPE=-pc%RANDOM%
set APPDATA=%TEMP%\renpytools-test-%RANDOM%
mkdir "%APPDATA%"
call ..\..\pc\build.cmd test "%APPDATA%\test.exe" || exit /b 1
"%APPDATA%\test.exe"
set result=%ERRORLEVEL%
rmdir /s /q "%APPDATA%"
exit /b %result%
