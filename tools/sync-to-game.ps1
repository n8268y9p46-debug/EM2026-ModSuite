<#
.SYNOPSIS
  EM2026 ModSuite 同步与原子备份脚本（工作区单一事实源 -> 游戏挂载目录）。
  支持全量 7 个插件（含 Hull Match Center & Life、Hull realization supplement 与可独立卸载的 Hull Sell-On Clauses），
  采用暂存目录 (.staging_<stamp>) 完整写入 + 逐文件 SHA-256 清单后再原子发布备份，
  并完整追踪本次同步覆盖与新增的插件 DLL、JSON 配置、奖杯和 CustomAssets PNG，
  确保回滚可精准逆转且绝不误删玩家后续自行替换的文件。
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

# 0. Pre-flight validation BEFORE touching backups or game files
$running = Get-Process -Name "EsportsManager" -ErrorAction SilentlyContinue
if ($running) {
    throw "EsportsManager.exe is currently running (PID: $($running.Id -join ', ')). Please close the game before syncing."
}

$wsRootFull = (Resolve-Path -LiteralPath $WorkspaceRoot).Path.TrimEnd('\', '/')
$GameDir = $GameDir.Trim().TrimEnd('\', '/')
$LocalLowDir = $LocalLowDir.Trim().TrimEnd('\', '/')

if ([string]::IsNullOrWhiteSpace($GameDir) -or -not (Test-Path -LiteralPath $GameDir)) {
    throw "Game directory not found: '$GameDir'"
}
$pluginsRoot = Join-Path $GameDir "BepInEx\plugins"
if (-not (Test-Path -LiteralPath (Join-Path $GameDir "BepInEx"))) {
    throw "BepInEx directory not found under '$GameDir'. Verify -GameDir points to a BepInEx-enabled game root."
}
$gameCfgDir = Join-Path $GameDir "BepInEx\config\EM.ModSuite"

$pluginSpecs = @(
    @{ Project = "EM.AiBridgeProbe";             Dll = "EM.AiBridgeProbe.dll";           Folder = "EM.AiBridgeProbe" }
    @{ Project = "EM.ZhAndVrsPatch";             Dll = "EM.ZhAndVrsPatch.dll";           Folder = "EM.ZhAndVrsPatch" }
    @{ Project = "EM.ClubAndTourneySuite";       Dll = "EM.ClubAndTourneySuite.dll";     Folder = "EM.ClubAndTourneySuite" }
    @{ Project = "EM.SimFixKit";                 Dll = "EM.SimFixKit.dll";               Folder = "EM.SimFixKit" }
    @{ Project = "EM.HullRealizationSupplement"; Dll = "HullRealizationSupplement.dll";  Folder = "Hull realization supplement" }
    @{ Project = "EM.MatchCenterAndLife";        Dll = "HullMatchCenterAndLife.dll";     Folder = "Hull Match Center & Life" }
    @{ Project = "EM.SellOnClauses";             Dll = "HullSellOnClauses.dll";          Folder = "Hull Sell-On Clauses" }
)

$dotnetExe = $null
if (-not $SkipBuild) {
    $bundledDotnet = Join-Path $wsRootFull ".dotnet\dotnet.exe"
    if (Test-Path -LiteralPath $bundledDotnet) {
        $dotnetExe = $bundledDotnet
    } else {
        $cmdDotnet = Get-Command dotnet -ErrorAction SilentlyContinue
        if ($cmdDotnet) {
            $dotnetExe = $cmdDotnet.Source
        }
    }
    if (-not $dotnetExe) {
        throw "Could not find dotnet SDK at '$bundledDotnet' or in PATH. Install .NET 8 SDK or pass -SkipBuild."
    }
}

# 1. Build ALL plugins BEFORE creating backup so build failures never leave empty/orphaned backups
if (-not $SkipBuild) {
    Write-Output "=== [1/4] Building $($pluginSpecs.Count) plugins in Release mode (SDK: $dotnetExe) ==="
    $env:DOTNET_CLI_TELEMETRY_OPTOUT = "1"
    $env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = "1"
    foreach ($spec in $pluginSpecs) {
        $proj = Join-Path $wsRootFull "src\$($spec.Project)\$($spec.Project).csproj"
        & $dotnetExe build $proj -c Release --nologo "-p:GameDir=$GameDir"
        if ($LASTEXITCODE -ne 0) { throw "Build failed for $proj" }
    }
} else {
    Write-Output "=== [1/4] Skipping build (-SkipBuild); verifying pre-built DLLs ==="
}

foreach ($spec in $pluginSpecs) {
    $dllPath = Join-Path $wsRootFull "src\$($spec.Project)\bin\Release\$($spec.Dll)"
    if (-not (Test-Path -LiteralPath $dllPath)) {
        throw "Expected built plugin DLL not found: $dllPath"
    }
}

# Build exact per-file sync plan (DLLs, configs, trophies, and CustomAssets PNGs)
$plannedWrites = New-Object System.Collections.Generic.List[object]

foreach ($spec in $pluginSpecs) {
    $srcDll = Join-Path $wsRootFull "src\$($spec.Project)\bin\Release\$($spec.Dll)"
    $rel = "BepInEx\plugins\$($spec.Folder)\$($spec.Dll)"
    $plannedWrites.Add(@{ Root = "Game"; RelPath = $rel; Source = $srcDll; Dest = (Join-Path $GameDir $rel); Kind = "PluginDll" })
}

$wsConfigDir = Join-Path $wsRootFull "config"
if (Test-Path -LiteralPath $wsConfigDir) {
    foreach ($cfg in (Get-ChildItem -LiteralPath $wsConfigDir -File -Filter "*.json")) {
        $rel = "BepInEx\config\EM.ModSuite\$($cfg.Name)"
        $plannedWrites.Add(@{ Root = "Game"; RelPath = $rel; Source = $cfg.FullName; Dest = (Join-Path $GameDir $rel); Kind = "ConfigJson" })
    }
}

$wsTrophies = Join-Path $wsRootFull "assets\custom_trophies"
if (Test-Path -LiteralPath $wsTrophies) {
    foreach ($tr in (Get-ChildItem -LiteralPath $wsTrophies -File)) {
        $rel = "BepInEx\config\EM.ModSuite\custom_trophies\$($tr.Name)"
        $plannedWrites.Add(@{ Root = "Game"; RelPath = $rel; Source = $tr.FullName; Dest = (Join-Path $GameDir $rel); Kind = "CustomTrophy" })
    }
}

$wsFlags = Join-Path $wsRootFull "assets\flags_png"
if (Test-Path -LiteralPath $wsFlags) {
    foreach ($fl in (Get-ChildItem -LiteralPath $wsFlags -File -Filter "*.png")) {
        $relCfg = "BepInEx\config\EM.ModSuite\flags\$($fl.Name)"
        $plannedWrites.Add(@{ Root = "Game"; RelPath = $relCfg; Source = $fl.FullName; Dest = (Join-Path $GameDir $relCfg); Kind = "ConfigFlagPng" })
        $relAsset = "CustomAssets\Flags\$($fl.Name)"
        $plannedWrites.Add(@{ Root = "LocalLow"; RelPath = $relAsset; Source = $fl.FullName; Dest = (Join-Path $LocalLowDir $relAsset); Kind = "CustomAssetPng" })
    }
}

$assetMaps = @(
    @{ Source = Join-Path $wsRootFull "assets\tournaments_png"; Sub = "Tournaments" }
    @{ Source = Join-Path $wsRootFull "assets\sponsors_png";    Sub = "Sponsors" }
    @{ Source = Join-Path $wsRootFull "assets\players_png";     Sub = "Players" }
)

if (-not $SkipLogos) {
    foreach ($am in $assetMaps) {
        if (-not (Test-Path -LiteralPath $am.Source)) { continue }
        foreach ($p in (Get-ChildItem -LiteralPath $am.Source -File -Filter "*.png")) {
            $rel = "CustomAssets\$($am.Sub)\$($p.Name)"
            $plannedWrites.Add(@{ Root = "LocalLow"; RelPath = $rel; Source = $p.FullName; Dest = (Join-Path $LocalLowDir $rel); Kind = "CustomAssetPng" })
        }
    }
}

# 2. Create atomic staged backup (.staging_<stamp>_<id> -> backups\<stamp>) before touching game files
$baseStamp = Get-Date -Format "yyyyMMdd_HHmmss"
$stamp = $baseStamp
$backupsRoot = Join-Path $wsRootFull "backups"
New-Item -ItemType Directory -Force -Path $backupsRoot | Out-Null
$suffixIdx = 1
while (Test-Path -LiteralPath (Join-Path $backupsRoot $stamp)) {
    $stamp = "${baseStamp}_${suffixIdx}"
    $suffixIdx++
}
$stagingId = [Guid]::NewGuid().ToString("N").Substring(0, 8)
$stagingDir = Join-Path $backupsRoot ".staging_${stamp}_${stagingId}"
$backupDir = Join-Path $backupsRoot $stamp
New-Item -ItemType Directory -Force -Path $stagingDir | Out-Null
Write-Output "`n=== [2/4] Creating atomic pre-sync backup -> $backupDir ==="

$overwrittenFiles = New-Object System.Collections.Generic.List[object]
$addedFiles = New-Object System.Collections.Generic.List[object]

try {
    # Snapshot extra reference files (EM.Framework, PlayerControl, godpanel cfg) for full reference backup
    foreach ($extraFolder in @("EM.Framework", "PlayerControl")) {
        $srcP = Join-Path $pluginsRoot $extraFolder
        if (Test-Path -LiteralPath $srcP) {
            $dstP = Join-Path $stagingDir "plugins\$extraFolder"
            New-Item -ItemType Directory -Force -Path $dstP | Out-Null
            Get-ChildItem -LiteralPath $srcP -File -Filter "*.dll*" | ForEach-Object {
                Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $dstP $_.Name) -Force
            }
        }
    }
    $gpCfg = Join-Path $GameDir "BepInEx\config\ua.esm26.godpanel.cfg"
    if (Test-Path -LiteralPath $gpCfg) {
        Copy-Item -LiteralPath $gpCfg -Destination (Join-Path $stagingDir "ua.esm26.godpanel.cfg") -Force
    }

    # Per-file existence check + SHA-256 recording for every single planned write
    foreach ($item in $plannedWrites) {
        $writtenHash = (Get-FileHash -LiteralPath $item.Source -Algorithm SHA256).Hash
        if (Test-Path -LiteralPath $item.Dest) {
            $bakRel = "files\$($item.Root)\$($item.RelPath)"
            $bakFull = Join-Path $stagingDir $bakRel
            New-Item -ItemType Directory -Force -Path (Split-Path -Parent $bakFull) | Out-Null
            Copy-Item -LiteralPath $item.Dest -Destination $bakFull -Force
            $origHash = (Get-FileHash -LiteralPath $bakFull -Algorithm SHA256).Hash
            $overwrittenFiles.Add(@{
                root = $item.Root
                relPath = $item.RelPath
                kind = $item.Kind
                backupRelPath = $bakRel
                originalSha256 = $origHash
                writtenSha256 = $writtenHash
            })
        } else {
            $addedFiles.Add(@{
                root = $item.Root
                relPath = $item.RelPath
                kind = $item.Kind
                writtenSha256 = $writtenHash
            })
        }
    }

    $manifestObj = @{
        schemaVersion = 2
        complete = $true
        stamp = $stamp
        createdUtc = (Get-Date).ToUniversalTime().ToString("O")
        overwrittenFiles = $overwrittenFiles
        addedFiles = $addedFiles
    }
    $manifestObj | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $stagingDir "backup_manifest.json") -Encoding UTF8

    # Atomic publish: only completed backups ever receive the yyyyMMdd_HHmmss directory name
    Move-Item -LiteralPath $stagingDir -Destination $backupDir
} catch {
    if (Test-Path -LiteralPath $stagingDir) {
        Remove-Item -LiteralPath $stagingDir -Recurse -Force -ErrorAction SilentlyContinue
    }
    throw
}

Write-Output "Backup published atomically (backed up $($overwrittenFiles.Count) existing file(s), tracked $($addedFiles.Count) newly added file(s) with SHA-256)."

# 3. Execute planned writes (DLLs, configs, trophies, and CustomAssets PNGs)
Write-Output "`n=== [3/4] Syncing $($plannedWrites.Count) file(s) -> Game & LocalLow ==="
$countsByKind = @{}
foreach ($item in $plannedWrites) {
    $dstParent = Split-Path -Parent $item.Dest
    if (-not (Test-Path -LiteralPath $dstParent)) {
        New-Item -ItemType Directory -Force -Path $dstParent | Out-Null
    }
    Copy-Item -LiteralPath $item.Source -Destination $item.Dest -Force
    if (-not $countsByKind.ContainsKey($item.Kind)) { $countsByKind[$item.Kind] = 0 }
    $countsByKind[$item.Kind]++
    if ($item.Kind -eq "PluginDll" -or $item.Kind -eq "ConfigJson") {
        Write-Output "  Synced [$($item.Kind)]: $($item.RelPath)"
    }
}

Write-Output "`n=== [4/4] Summary ==="
foreach ($k in ($countsByKind.Keys | Sort-Object)) {
    Write-Output "  $k : $($countsByKind[$k]) file(s)"
}
Write-Output "=== SYNC COMPLETE (Backup: $stamp) ==="
