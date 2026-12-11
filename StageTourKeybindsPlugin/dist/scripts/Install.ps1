$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$payload = Join-Path $root "game"
$exeName = "StageTour.exe"

function Find-StageTour {
    $candidates = @()
    $steam = $null
    foreach ($key in "HKCU:\Software\Valve\Steam", "HKLM:\SOFTWARE\WOW6432Node\Valve\Steam", "HKLM:\SOFTWARE\Valve\Steam") {
        try {
            $p = Get-ItemProperty -Path $key -ErrorAction Stop
            if ($p.SteamPath) { $steam = $p.SteamPath; break }
            if ($p.InstallPath) { $steam = $p.InstallPath; break }
        } catch { }
    }
    if ($steam) {
        $steam = $steam -replace '/', '\'
        $candidates += $steam
        $vdf = Join-Path $steam "steamapps\libraryfolders.vdf"
        if (Test-Path $vdf) {
            foreach ($m in [regex]::Matches((Get-Content $vdf -Raw), '"path"\s+"([^"]+)"')) {
                $candidates += ($m.Groups[1].Value -replace '\\\\', '\')
            }
        }
    }
    foreach ($lib in ($candidates | Select-Object -Unique)) {
        $dir = Join-Path $lib "steamapps\common\STAGE TOUR"
        if (Test-Path (Join-Path $dir $exeName)) { return $dir }
    }
    return $null
}

try {
    Write-Host ""
    Write-Host "  STAGE TOUR KEYBIND MANAGER - Installer" -ForegroundColor Cyan
    Write-Host "  --------------------------------------" -ForegroundColor DarkCyan
    Write-Host ""

    if (-not (Test-Path $payload)) {
        throw "The 'game' folder is missing. Extract the entire zip first, then run Install.bat again."
    }

    $game = Find-StageTour
    if ($game) {
        Write-Host "  Found Stage Tour at:"
        Write-Host "    $game" -ForegroundColor Green
        $answer = Read-Host "  Install here? (Y/n)"
        if ($answer -match '^[nN]') { $game = $null }
    } else {
        Write-Host "  Couldn't find Stage Tour automatically."
    }

    while (-not $game) {
        Write-Host ""
        Write-Host "  Paste your Stage Tour folder (the folder containing $exeName)."
        Write-Host "  Steam: right-click Stage Tour > Manage > Browse local files, then copy the address bar."
        $path = (Read-Host "  Folder").Trim('"', ' ')
        if ($path -and (Test-Path (Join-Path $path $exeName))) { $game = $path }
        else { Write-Host "  $exeName isn't in that folder. Try again." -ForegroundColor Red }
    }

    if (Get-Process -Name "StageTour" -ErrorAction SilentlyContinue) {
        throw "Stage Tour is currently running. Please close the game first, then run Install.bat again."
    }

    foreach ($other in "version.dll", "MelonLoader") {
        if (Test-Path (Join-Path $game $other)) {
            Write-Host "  Warning: '$other' found - another mod loader may conflict with BepInEx." -ForegroundColor Yellow
        }
    }

    Write-Host ""
    Write-Host "  Installing files..."
    $installed = New-Object System.Collections.Generic.List[string]
    Get-ChildItem -Path $payload -Recurse -Force -File | ForEach-Object {
        $rel = $_.FullName.Substring($payload.Length).TrimStart('\')
        $dest = Join-Path $game $rel
        $destDir = Split-Path -Parent $dest
        if (-not (Test-Path $destDir)) { New-Item -ItemType Directory -Force -Path $destDir | Out-Null }
        Copy-Item -LiteralPath $_.FullName -Destination $dest -Force
        $installed.Add($rel)
    }

    $manifest = Join-Path $game "BepInEx\plugins\StageTourKeybinds\installed-files.txt"
    $installed | Set-Content -Path $manifest -Encoding UTF8

    Write-Host ""
    Write-Host "  Installed successfully!" -ForegroundColor Green
    Write-Host ""
    Write-Host "  How to use:"
    Write-Host "   1. Launch StageTour.exe."
    Write-Host "      (If this is your first BepInEx launch, wait 2-5 minutes for first-time setup.)"
    Write-Host "   2. Press F9 in-game to open the Keybind Manager."
    Write-Host ""
}
catch {
    Write-Host ""
    Write-Host "  Install failed: $_" -ForegroundColor Red
    exit 1
}
