@echo off
set "APP=%~dp0Hiti Setting.exe"
if not exist "%APP%" set "APP=%USERPROFILE%\Desktop\Hiti Setting.exe"
if not exist "%APP%" (
  echo Run Build-HitiSetting.bat first.
  pause
  exit /b 1
)
start "" "%APP%" --demo
