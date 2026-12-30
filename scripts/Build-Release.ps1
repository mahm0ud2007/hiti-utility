param(
    [Parameter(Mandatory = $true)]
    [string]$OutputDirectory
)

$ErrorActionPreference = "Stop"
$repository = Split-Path -Parent $PSScriptRoot
$sourceDirectory = Join-Path $repository "src"
$driverName = "CS2_Driver_2.6.26.51.zip"
$cardName = "CardDesireeCS_v1.1.53.30.zip"
$driverHash = "dd71314d08800cb492118bd3834b11d4eac92701096d3a1fe14787d33b16c16d"
$cardHash = "0f4c87bf6431791cb44404f7dd0f0d776819dc1c4566b7ae7e3ddc599381ef9c"
$packageRelease = "https://github.com/mahm0ud2007/hiti-utility/releases/download/packages"
$workDirectory = Join-Path $env:TEMP ("hiti-release-" + [Guid]::NewGuid().ToString("N"))

try {
    New-Item -ItemType Directory -Path $workDirectory -Force | Out-Null
    New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null

    $driverPath = Join-Path $workDirectory $driverName
    $cardPath = Join-Path $workDirectory $cardName
    Invoke-WebRequest -UseBasicParsing -Uri "$packageRelease/$driverName" -OutFile $driverPath
    Invoke-WebRequest -UseBasicParsing -Uri "$packageRelease/$cardName" -OutFile $cardPath

    if ((Get-FileHash -Algorithm SHA256 $driverPath).Hash.ToLowerInvariant() -ne $driverHash) {
        throw "The downloaded driver package checksum does not match Packages.cs."
    }
    if ((Get-FileHash -Algorithm SHA256 $cardPath).Hash.ToLowerInvariant() -ne $cardHash) {
        throw "The downloaded CardDesiree package checksum does not match Packages.cs."
    }

    $compiler = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
    if (-not (Test-Path $compiler)) {
        $compiler = Join-Path $env:WINDIR "Microsoft.NET\Framework\v4.0.30319\csc.exe"
    }
    if (-not (Test-Path $compiler)) {
        throw "The .NET Framework C# compiler was not found."
    }

    $buildDirectory = Join-Path $workDirectory "build"
    New-Item -ItemType Directory -Path $buildDirectory -Force | Out-Null
    $sourceFiles = @(Get-ChildItem -Path $sourceDirectory -Filter "*.cs" | Sort-Object Name | ForEach-Object { $_.FullName })
    $commonArguments = @(
        "/nologo",
        "/target:winexe",
        "/r:System.Drawing.dll",
        "/r:System.Windows.Forms.dll",
        "/r:System.Management.dll",
        "/r:System.ServiceProcess.dll",
        "/r:System.Web.Extensions.dll"
    )
    $icon = Join-Path $repository "1.ico"
    if (Test-Path $icon) {
        $commonArguments += "/win32icon:$icon"
    }

    $mainPath = Join-Path $buildDirectory "Hiti.Setting.exe"
    $mainArguments = $commonArguments + @(
        "/resource:$driverPath,$driverName",
        "/resource:$cardPath,$cardName",
        "/out:$mainPath"
    ) + $sourceFiles
    & $compiler @mainArguments
    if ($LASTEXITCODE -ne 0) { throw "The main application build failed." }

    $updaterPath = Join-Path $buildDirectory "Hiti.Setting.Update.exe"
    $updaterArguments = $commonArguments + @("/out:$updaterPath") + $sourceFiles
    & $compiler @updaterArguments
    if ($LASTEXITCODE -ne 0) { throw "The updater build failed." }

    $driverExtract = Join-Path $workDirectory "driver"
    Expand-Archive -LiteralPath $driverPath -DestinationPath $driverExtract
    $toolSource = Join-Path $driverExtract "CS2xx\Tool"
    if (-not (Test-Path (Join-Path $toolSource "CleanKit.exe"))) {
        throw "CleanKit.exe was not found in the driver package."
    }

    $toolRoot = Join-Path $buildDirectory "HitiCleaningTool"
    $toolTarget = Join-Path $toolRoot "CS2xx\Tool"
    New-Item -ItemType Directory -Path $toolTarget -Force | Out-Null
    Copy-Item -Path (Join-Path $toolSource "*") -Destination $toolTarget -Recurse -Force
    $cleaningArchive = Join-Path $buildDirectory "Hiti.CleaningTool.zip"
    Compress-Archive -Path $toolRoot -DestinationPath $cleaningArchive -CompressionLevel Optimal

    $guide = Join-Path $repository "HiTi_User_Guide.pdf"
    if (-not (Test-Path $guide)) { throw "HiTi_User_Guide.pdf was not found." }
    $bundleDirectory = Join-Path $workDirectory "HiTiUtility"
    New-Item -ItemType Directory -Path $bundleDirectory -Force | Out-Null
    Copy-Item $mainPath, $updaterPath, $cleaningArchive, $guide -Destination $bundleDirectory

    $packagePath = Join-Path $OutputDirectory "HiTiUtility.zip"
    Compress-Archive -Path (Join-Path $bundleDirectory "*") -DestinationPath $packagePath -CompressionLevel Optimal
    Copy-Item $updaterPath -Destination (Join-Path $OutputDirectory "Hiti.Setting.Update.exe") -Force

    Write-Host "Created $packagePath"
    Write-Host "Created $(Join-Path $OutputDirectory 'Hiti.Setting.Update.exe')"
}
finally {
    if (Test-Path $workDirectory) {
        Remove-Item -LiteralPath $workDirectory -Recurse -Force
    }
}
