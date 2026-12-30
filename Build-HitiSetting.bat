@echo off
chcp 65001 >nul
setlocal

set "WORK_DIR=%USERPROFILE%\Desktop"
set "CSC_EXE=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
set "SRC_DIR=src"
set "OUT_EXE=Hiti Setting.exe"
set "UPDATE_EXE=Hiti.Setting.Update.exe"
set "ICON_FILE=1.ico"
set "RES_DRIVER=CS2_Driver_2.6.26.51.zip"
set "RES_CARD=CardDesireeCS_v1.1.53.30.zip"
set "BUILD_ID=%RANDOM%-%RANDOM%"
set "BUILD_DIR=%WORK_DIR%\.hiti-build-%BUILD_ID%"
set "BACKUP_DIR=%WORK_DIR%\BuildBackups\%BUILD_ID%"

cd /d "%WORK_DIR%" || goto :fail

echo [1/7] Checking required files...
if not exist "%CSC_EXE%" (
    echo [ERROR] Compiler not found: "%CSC_EXE%"
    goto :fail
)
if not exist "%SRC_DIR%\Program.cs" (
    echo [ERROR] Missing source folder: "%SRC_DIR%"
    goto :fail
)
if not exist "%RES_DRIVER%" (
    echo [ERROR] Missing driver archive: "%RES_DRIVER%"
    goto :fail
)

set "ICON_ARG="
if exist "%ICON_FILE%" (
    set "ICON_ARG=/win32icon:%ICON_FILE%"
) else (
    echo [WARN] "%ICON_FILE%" not found, compiling without custom icon.
)

set "RES_ARGS=/resource:%RES_DRIVER%,%RES_DRIVER%"
if exist "%RES_CARD%" (
    set "RES_ARGS=%RES_ARGS% /resource:%RES_CARD%,%RES_CARD%"
) else (
    echo [WARN] "%RES_CARD%" not found, skipping resource.
)

rem The app rejects any package whose SHA-256 is not listed in Packages.cs.
powershell.exe -NoProfile -Command "$code=Get-Content -Raw (Join-Path $env:SRC_DIR 'Packages.cs'); foreach($f in $env:RES_DRIVER,$env:RES_CARD){ if(Test-Path $f){ $h=(Get-FileHash $f -Algorithm SHA256).Hash.ToLower(); if(-not $code.Contains($h)){ Write-Host ('[ERROR] Update the hash in Packages.cs for ' + $f + ': ' + $h); exit 1 } } }"
if errorlevel 1 goto :fail

mkdir "%BUILD_DIR%" || goto :fail

echo [2/7] Extracting the cleaning tool into the build stage...
powershell.exe -NoProfile -ExecutionPolicy Bypass -Command "$ErrorActionPreference='Stop'; $unpack=Join-Path $env:BUILD_DIR 'driver'; Expand-Archive -LiteralPath (Join-Path $env:WORK_DIR $env:RES_DRIVER) -DestinationPath $unpack -Force; $source=Join-Path $unpack 'CS2xx\Tool'; if (-not (Test-Path (Join-Path $source 'CleanKit.exe'))) { throw 'CleanKit.exe is missing from the driver archive.' }; $target=Join-Path $env:BUILD_DIR 'HitiCleaningTool\CS2xx\Tool'; New-Item -ItemType Directory -Path $target -Force | Out-Null; Copy-Item (Join-Path $source '*') $target -Recurse -Force; Compress-Archive -Path (Join-Path $env:BUILD_DIR 'HitiCleaningTool') -DestinationPath (Join-Path $env:BUILD_DIR 'Hiti.CleaningTool.zip') -Force"
if errorlevel 1 (
    echo [ERROR] Could not prepare the cleaning tool package.
    goto :fail
)

echo [3/7] Compiling the full application...
"%CSC_EXE%" /nologo /target:winexe ^
    /r:System.Drawing.dll ^
    /r:System.Windows.Forms.dll ^
    /r:System.Management.dll ^
    /r:System.ServiceProcess.dll ^
    /r:System.Web.Extensions.dll ^
    %ICON_ARG% %RES_ARGS% ^
    /out:"%BUILD_DIR%\%OUT_EXE%" "%SRC_DIR%\*.cs"
if errorlevel 1 goto :fail

echo [4/7] Compiling the lightweight updater application...
"%CSC_EXE%" /nologo /target:winexe ^
    /r:System.Drawing.dll ^
    /r:System.Windows.Forms.dll ^
    /r:System.Management.dll ^
    /r:System.ServiceProcess.dll ^
    /r:System.Web.Extensions.dll ^
    %ICON_ARG% ^
    /out:"%BUILD_DIR%\%UPDATE_EXE%" "%SRC_DIR%\*.cs"
if errorlevel 1 goto :fail

if not exist "%BUILD_DIR%\%OUT_EXE%" goto :fail
if not exist "%BUILD_DIR%\%UPDATE_EXE%" goto :fail
if not exist "%BUILD_DIR%\HitiCleaningTool\CS2xx\Tool\CleanKit.exe" goto :fail
if not exist "%BUILD_DIR%\Hiti.CleaningTool.zip" goto :fail

echo [5/7] Checking that neither application is running...
powershell.exe -NoProfile -Command "$targets=@((Join-Path $env:WORK_DIR $env:OUT_EXE),(Join-Path $env:WORK_DIR $env:UPDATE_EXE)); $running=Get-Process | Where-Object { $targets -contains $_.Path }; if ($running) { Write-Error 'Close the HiTi application before replacing its files.'; exit 1 }"
if errorlevel 1 goto :fail

echo [6/7] Backing up current outputs and promoting the completed build...
mkdir "%BACKUP_DIR%" || goto :fail
if exist "%WORK_DIR%\%OUT_EXE%" (
    copy /y "%WORK_DIR%\%OUT_EXE%" "%BACKUP_DIR%\%OUT_EXE%" >nul
    if errorlevel 1 goto :fail
)
if exist "%WORK_DIR%\%UPDATE_EXE%" (
    copy /y "%WORK_DIR%\%UPDATE_EXE%" "%BACKUP_DIR%\%UPDATE_EXE%" >nul
    if errorlevel 1 goto :fail
)
if exist "%WORK_DIR%\Hiti.CleaningTool.zip" (
    copy /y "%WORK_DIR%\Hiti.CleaningTool.zip" "%BACKUP_DIR%\Hiti.CleaningTool.zip" >nul
    if errorlevel 1 goto :fail
)
if exist "%WORK_DIR%\HitiCleaningTool" (
    xcopy "%WORK_DIR%\HitiCleaningTool" "%BACKUP_DIR%\HitiCleaningTool\" /E /I /H /Y >nul
    if errorlevel 1 goto :fail
)

move /Y "%BUILD_DIR%\%OUT_EXE%" "%WORK_DIR%\%OUT_EXE%" >nul
if errorlevel 1 goto :rollback
move /Y "%BUILD_DIR%\%UPDATE_EXE%" "%WORK_DIR%\%UPDATE_EXE%" >nul
if errorlevel 1 goto :rollback
xcopy "%BUILD_DIR%\HitiCleaningTool" "%WORK_DIR%\HitiCleaningTool\" /E /I /H /Y >nul
if errorlevel 1 goto :rollback
move /Y "%BUILD_DIR%\Hiti.CleaningTool.zip" "%WORK_DIR%\Hiti.CleaningTool.zip" >nul
if errorlevel 1 goto :rollback

echo [7/7] Build succeeded. Backups: "%BACKUP_DIR%"
rmdir /S /Q "%BUILD_DIR%"
exit /b 0

:rollback
echo [ERROR] Promotion failed. Restoring backed-up outputs...
if exist "%BACKUP_DIR%\%OUT_EXE%" copy /y "%BACKUP_DIR%\%OUT_EXE%" "%WORK_DIR%\%OUT_EXE%" >nul
if exist "%BACKUP_DIR%\%UPDATE_EXE%" copy /y "%BACKUP_DIR%\%UPDATE_EXE%" "%WORK_DIR%\%UPDATE_EXE%" >nul
if exist "%BACKUP_DIR%\Hiti.CleaningTool.zip" copy /y "%BACKUP_DIR%\Hiti.CleaningTool.zip" "%WORK_DIR%\Hiti.CleaningTool.zip" >nul
if exist "%BACKUP_DIR%\HitiCleaningTool" xcopy "%BACKUP_DIR%\HitiCleaningTool" "%WORK_DIR%\HitiCleaningTool\" /E /I /H /Y >nul

:fail
echo.
echo [ERROR] Build failed. Existing outputs were not intentionally removed.
if exist "%BUILD_DIR%" rmdir /S /Q "%BUILD_DIR%"
pause
exit /b 1
