@echo off
setlocal
pushd "%~dp0" || exit /b 1
set "PSModulePath=%SystemRoot%\System32\WindowsPowerShell\v1.0\Modules"
"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoLogo -NoProfile -ExecutionPolicy Bypass -File "%~dp0src\Toolkit.ps1"
set "rc=%errorlevel%"
popd
if not "%rc%"=="0" pause
exit /b %rc%
