@echo off
rem Build the app, make a side-loadable XAP, and install it on the phone.
rem Usage: build.cmd [Debug|Release] [nodeploy|install]
rem
rem The raw MSBuild .xap cannot be loaded by AppDeployCmd. tools\make-deployable.ps1
rem strips AppxManifest.xml and sets WMAppManifest's platform to 8.0; the result
rem (..._AnyCPU_deploy.xap) is what gets deployed. The target phone must be
rem interop-unlocked (see README) or deploy fails with "developer lock".
rem
rem The default deploy is an update (/updatelaunch): it keeps the app's data,
rem so settings and downloaded songs stay. "install" (/installlaunch) is only
rem for the first installation; on an installed app it deletes all app data.
setlocal
set CONF=%~1
if "%CONF%"=="" set CONF=Debug
set MSBUILD=%ProgramFiles(x86)%\MSBuild\14.0\Bin\MSBuild.exe
set APPDEPLOY=%ProgramFiles(x86)%\Microsoft SDKs\Windows Phone\v8.1\Tools\AppDeploy\AppDeployCmd.exe
set BIN=%~dp0src\WpNavidrome\Bin\%CONF%
set XAP=%BIN%\WpNavidrome_%CONF%_AnyCPU.xap
set DXAP=%BIN%\WpNavidrome_%CONF%_AnyCPU_deploy.xap

if not exist "%MSBUILD%" (
  echo MSBuild 14 not found. Install Visual Studio 2015 and the Windows Phone 8.1 SDK.
  exit /b 1
)

"%MSBUILD%" "%~dp0WpNavidrome.sln" /p:Configuration=%CONF% /p:Platform="Any CPU" /v:minimal /nologo
if errorlevel 1 exit /b 1

powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0tools\make-deployable.ps1" "%XAP%"
if errorlevel 1 exit /b 1

if /i "%~2"=="nodeploy" (
  echo Built %DXAP%
  exit /b 0
)

if not exist "%APPDEPLOY%" (
  echo AppDeployCmd not found. Check the Windows Phone 8.1 SDK installation.
  exit /b 1
)
if /i "%~2"=="install" (
  "%APPDEPLOY%" /installlaunch "%DXAP%" /targetdevice:de
  exit /b
)
"%APPDEPLOY%" /updatelaunch "%DXAP%" /targetdevice:de
