<#
.SYNOPSIS
  EM2026 ModSuite 同步与自动备份脚本（工作区单一事实源 -> 游戏挂载目录）。
  每次同步前自动对游戏内目标插件/配置/自定义赛事图标创建时间戳备份，防 Steam 工坊更新覆盖。
.EXAMPLE
  powershell -ExecutionPolicy Bypass -File .\tools\sync-to-game.ps1
  powershell -ExecutionPolicy Bypass -File .\tools\sync-to-game.ps1 -SkipBuild
#>
param(
    [string]$WorkspaceRoot = ".",
    [string]$GameDir = "D:\SteamLibrary\steamapps\common\Esports Manager 2026",
    [string]$LocalLowDir = "$env:USERPROFILE\AppData\LocalLow\NeuronaGames\EsportsManager",
    [switch]$SkipBuild,
    [switch]$SkipLogos
)

$ErrorActionPreference = "Stop"
$dotnetExe = Join-Path $WorkspaceRoot ".dotnet\dotnet.exe"
$pluginsRoot = Join-Path $GameDir "BepInEx\plugins"
$gameCfgDir = Join-Path $GameDir "BepInEx\config\EM.ModSuite"
$gameLogosDir = Join-Path $LocalLowDir "CustomAssets\Tournaments"
$modNames = @("EM.AiBridgeProbe", "EM.ZhAndVrsPatch", "EM.ClubAndTourneySuite", "EM.SimFixKit")

# 1. Create timestamped backup before touching game files
$stamp = Get-Date -Format "yyyyMMdd_HHmmss"
$backupDir = Join-Path $WorkspaceRoot "backups\$stamp"
New-Item -ItemType Directory -Force -Path $backupDir | Out-Null
Write-Output "=== [1/4] Creating pre-sync backup -> $backupDir ==="

foreach ($pName in ($modNames + @("EM.Framework", "PlayerControl"))) {
    $srcP = Join-Path $pluginsRoot $pName
    if (Test-Path $srcP) {
        $dstP = Join-Path $backupDir "plugins\$pName"
        New-Item -ItemType Directory -Force -Path $dstP | Out-Null
        Get-ChildItem $srcP -File -Filter "*.dll*" | ForEach-Object { Copy-Item $_.FullName $dstP -Force }
    }
}
if (Test-Path $gameCfgDir) {
    Copy-Item $gameCfgDir (Join-Path $backupDir "config_EM.ModSuite") -Recurse -Force
}
$gpCfg = Join-Path $GameDir "BepInEx\config\ua.esm26.godpanel.cfg"
if (Test-Path $gpCfg) { Copy-Item $gpCfg (Join-Path $backupDir "ua.esm26.godpanel.cfg") -Force }
Write-Output "Backup saved cleanly."

# 2. Build all plugins from workspace source
if (-not $SkipBuild) {
    Write-Output "`n=== [2/4] Building $($modNames.Count) plugins in Release mode ==="
    $env:DOTNET_CLI_TELEMETRY_OPTOUT = "1"
    $env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = "1"
    foreach ($name in $modNames) {
        $proj = Join-Path $WorkspaceRoot "src\$name\$name.csproj"
        & $dotnetExe build $proj -c Release --nologo "-p:GameDir=$GameDir"
        if ($LASTEXITCODE -ne 0) { throw "Build failed for $proj" }
    }
}

# 3. Sync compiled plugin DLLs + workspace JSON configs -> Game
Write-Output "`n=== [3/4] Syncing DLLs and workspace configs -> Game ==="
$builtDlls = foreach ($name in $modNames) {
    Get-Item -LiteralPath (Join-Path $WorkspaceRoot "src\$name\bin\Release\$name.dll")
}
foreach ($dll in $builtDlls) {
    $dstDir = Join-Path $pluginsRoot $dll.BaseName
    New-Item -ItemType Directory -Force -Path $dstDir | Out-Null
    Copy-Item -LiteralPath $dll.FullName -Destination (Join-Path $dstDir $dll.Name) -Force
    Write-Output "  Synced DLL: $($dll.Name)"
}

New-Item -ItemType Directory -Force -Path $gameCfgDir | Out-Null
New-Item -ItemType Directory -Force -Path (Join-Path $gameCfgDir "custom_trophies") | Out-Null
Get-ChildItem (Join-Path $WorkspaceRoot "config") -Filter "*.json" | ForEach-Object {
    Copy-Item $_.FullName (Join-Path $gameCfgDir $_.Name) -Force
    Write-Output "  Synced Config: $($_.Name)"
}

# Sync any custom 3D .obj/.png trophies placed in workspace/assets/custom_trophies
$wsTrophies = Join-Path $WorkspaceRoot "assets\custom_trophies"
if (Test-Path $wsTrophies) {
    Get-ChildItem $wsTrophies -File | ForEach-Object {
        Copy-Item $_.FullName (Join-Path $gameCfgDir "custom_trophies\$($_.Name)") -Force
    }
}

# 4. Sync 512x512 transparent tournament & custom sponsor logos -> CustomAssets
if (-not $SkipLogos) {
    Write-Output "`n=== [4/4] Syncing transparent tournament & custom sponsor PNG logos ==="
    $wsLogos = Join-Path $WorkspaceRoot "assets\tournaments_png"
    New-Item -ItemType Directory -Force -Path $gameLogosDir | Out-Null
    if (Test-Path $wsLogos) {
        $pngs = Get-ChildItem $wsLogos -Filter "*.png"
        foreach ($p in $pngs) { Copy-Item $p.FullName (Join-Path $gameLogosDir $p.Name) -Force }
        Write-Output "  Synced $($pngs.Count) tournament PNG logos -> $gameLogosDir"
    }

    $wsSponsorLogos = Join-Path $WorkspaceRoot "assets\sponsors_png"
    $gameSponsorLogosDir = Join-Path $LocalLowDir "CustomAssets\Sponsors"
    New-Item -ItemType Directory -Force -Path $gameSponsorLogosDir | Out-Null
    if (Test-Path $wsSponsorLogos) {
        $spngs = Get-ChildItem $wsSponsorLogos -Filter "*.png"
        foreach ($p in $spngs) { Copy-Item $p.FullName (Join-Path $gameSponsorLogosDir $p.Name) -Force }
        Write-Output "  Synced $($spngs.Count) custom sponsor PNG logos -> $gameSponsorLogosDir"
    }

    $wsPlayerLogos = Join-Path $WorkspaceRoot "assets\players_png"
    $gamePlayerLogosDir = Join-Path $LocalLowDir "CustomAssets\Players"
    New-Item -ItemType Directory -Force -Path $gamePlayerLogosDir | Out-Null
    if (Test-Path $wsPlayerLogos) {
        $ppngs = Get-ChildItem $wsPlayerLogos -Filter "*.png"
        foreach ($p in $ppngs) { Copy-Item $p.FullName (Join-Path $gamePlayerLogosDir $p.Name) -Force }
        Write-Output "  Synced $($ppngs.Count) custom player PNG portraits -> $gamePlayerLogosDir"
    }
}

Write-Output "`n=== SYNC COMPLETE (Backup: $stamp) ==="
