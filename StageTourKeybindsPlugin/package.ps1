param(
    [string]$GameDir = "D:\Jogos\STAGE.TOUR",
    [string]$Version = "1.0.0"
)

$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot

dotnet build StageTourKeybinds.csproj -c Release -p:GameDir="$GameDir"
if ($LASTEXITCODE -ne 0) { throw "dotnet build failed" }

$name = "StageTourKeybindManager-v$Version"
$stage = Join-Path "release" $name
Remove-Item -Recurse -Force "release" -ErrorAction SilentlyContinue

$pluginDest = Join-Path $stage "BepInEx\plugins\StageTourKeybinds"
New-Item -ItemType Directory -Force -Path $pluginDest | Out-Null

Copy-Item "bin\Release\net6.0\StageTourKeybinds.dll" $pluginDest -Force

$meshesSrc = Join-Path $GameDir "BepInEx\plugins\StageTourKeybinds\FretMeshes"
if (Test-Path $meshesSrc) {
    $meshesDest = Join-Path $pluginDest "FretMeshes"
    New-Item -ItemType Directory -Force -Path $meshesDest | Out-Null
    Copy-Item "$meshesSrc\*.obj" $meshesDest -Force
}

$zipPath = Join-Path (Resolve-Path "release") "$name.zip"
Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory((Resolve-Path $stage), $zipPath, [System.IO.Compression.CompressionLevel]::Optimal, $false)

Write-Host "Created $zipPath" -ForegroundColor Green
