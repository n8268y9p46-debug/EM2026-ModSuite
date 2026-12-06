<#
.SYNOPSIS
  一键回滚至指定时间戳备份（默认回滚到最近一次完整发布的 yyyyMMdd_HHmmss 备份）。
  - 严格跳过未完成的 .staging_* 目录和缺件半成品备份。
  - 对 v2 清单备份：精准恢复被覆盖的 DLL/配置/奖杯/PNG，并对本次同步新增的所有文件
    （含新增插件 DLL、配置、奖杯和 PNG）逐一校验 SHA-256——仅删除与同步写入一致的文件，
    若玩家事后自行替换/修改了同名文件则自动保留绝不误删。
  - 兼容恢复旧版 v1 / 无清单完整备份。
.EXAMPLE
  powershell -ExecutionPolicy Bypass -File .\tools\restore-backup.ps1
  powershell -ExecutionPolicy Bypass -File .\tools\restore-backup.ps1 -BackupStamp "20261204_081500"
#>
param(
    [string]$WorkspaceRoot = ".",
    [string]$GameDir = "D:\SteamLibrary\steamapps\common\Esports Manager 2026",
    [string]$LocalLowDir = "$env:USERPROFILE\AppData\LocalLow\NeuronaGames\EsportsManager",
    [string]$BackupStamp = ""
)

$ErrorActionPreference = "Stop"

$running = Get-Process -Name "EsportsManager" -ErrorAction SilentlyContinue
if ($running) {
    throw "EsportsManager.exe is currently running (PID: $($running.Id -join ', ')). Please close the game before restoring."
}

$wsRootFull = (Resolve-Path -LiteralPath $WorkspaceRoot).Path.TrimEnd('\', '/')
$GameDir = $GameDir.Trim().TrimEnd('\', '/')
$LocalLowDir = $LocalLowDir.Trim().TrimEnd('\', '/')
$backupsRoot = Join-Path $wsRootFull "backups"
if (-not (Test-Path -LiteralPath $backupsRoot)) { throw "No backups directory found at $backupsRoot" }
if ([string]::IsNullOrWhiteSpace($GameDir) -or -not (Test-Path -LiteralPath $GameDir)) {
    throw "Game directory not found: '$GameDir'"
}

function Test-ValidBackupDir([string]$dirPath) {
    $manifestPath = Join-Path $dirPath "backup_manifest.json"
    if (Test-Path -LiteralPath $manifestPath) {
        try {
            $m = Get-Content -LiteralPath $manifestPath -Raw -Encoding UTF8 | ConvertFrom-Json
            # Schema v2 explicitly requires complete = true
            if ($null -ne $m.schemaVersion -and [int]$m.schemaVersion -ge 2) {
                return ($m.complete -eq $true)
            }
            # Schema v1 manifests must have at least plugins/ or config_EM.ModSuite/
            $hasPlugins = Test-Path -LiteralPath (Join-Path $dirPath "plugins")
            $hasCfg = Test-Path -LiteralPath (Join-Path $dirPath "config_EM.ModSuite")
            return ($hasPlugins -or $hasCfg)
        } catch {
            return $false
        }
    }

    # Legacy pre-manifest backup: require BOTH a non-empty plugins folder with DLLs AND config_EM.ModSuite
    $pDir = Join-Path $dirPath "plugins"
    $cDir = Join-Path $dirPath "config_EM.ModSuite"
    if ((Test-Path -LiteralPath $pDir) -and (Test-Path -LiteralPath $cDir)) {
        $dlls = Get-ChildItem -LiteralPath $pDir -File -Filter "*.dll" -Recurse -ErrorAction SilentlyContinue
        return ($dlls.Count -gt 0)
    }
    return $false
}

function Resolve-TargetRoot([string]$rootName) {
    if ($rootName -eq "Game") { return $GameDir }
    if ($rootName -eq "LocalLow") { return $LocalLowDir }
    throw "Unknown backup manifest root '$rootName'"
}

$chosen = $null
if ($BackupStamp) {
    $candidate = Join-Path $backupsRoot $BackupStamp
    if (-not (Test-Path -LiteralPath $candidate)) {
        throw "Requested backup directory not found: $candidate"
    }
    if (-not (Test-ValidBackupDir $candidate)) {
        throw "Requested backup '$candidate' is incomplete or corrupted; aborting restore."
    }
    $chosen = $candidate
} else {
    $dirs = Get-ChildItem -LiteralPath $backupsRoot -Directory | Where-Object {
        $_.Name -match '^\d{8}_\d{6}(_\d+)?$'
    } | Sort-Object Name -Descending
    foreach ($d in $dirs) {
        if (Test-ValidBackupDir $d.FullName) {
            $chosen = $d.FullName
            break
        }
    }
}

if (-not $chosen) {
    throw "No valid complete timestamped backup found under '$backupsRoot'."
}

Write-Output "Restoring verified backup from: $chosen"
$restoredItems = 0
$removedAdded = 0
$preservedUserModified = 0

$manifestPath = Join-Path $chosen "backup_manifest.json"
$manifest = $null
if (Test-Path -LiteralPath $manifestPath) {
    $manifest = Get-Content -LiteralPath $manifestPath -Raw -Encoding UTF8 | ConvertFrom-Json
}

if ($null -ne $manifest -and $null -ne $manifest.schemaVersion -and [int]$manifest.schemaVersion -ge 2) {
    # === Schema v2: two-pass atomic verification BEFORE mutating any live file ===
    $ovList = @()
    if ($null -ne $manifest.overwrittenFiles) {
        $ovList = @($manifest.overwrittenFiles | Where-Object { $null -ne $_ -and -not [string]::IsNullOrWhiteSpace($_.relPath) })
    }
    $addList = @()
    if ($null -ne $manifest.addedFiles) {
        $addList = @($manifest.addedFiles | Where-Object { $null -ne $_ -and -not [string]::IsNullOrWhiteSpace($_.relPath) })
    }

    $verifiedCopies = New-Object System.Collections.Generic.List[object]
    foreach ($ov in $ovList) {
        $targetRoot = Resolve-TargetRoot $ov.root
        if ([string]::IsNullOrWhiteSpace($ov.backupRelPath)) {
            throw "Manifest entry for '$($ov.relPath)' is missing backupRelPath; aborting before modifying any files."
        }
        $bakFull = Join-Path $chosen $ov.backupRelPath
        if (-not (Test-Path -LiteralPath $bakFull)) {
            throw "Backup file missing inside '$chosen': $($ov.backupRelPath); aborting before modifying any files."
        }
        if (-not [string]::IsNullOrWhiteSpace($ov.originalSha256)) {
            $actualBakHash = (Get-FileHash -LiteralPath $bakFull -Algorithm SHA256).Hash
            if ($actualBakHash -ne $ov.originalSha256) {
                throw "Backup integrity mismatch for $($ov.backupRelPath) (expected $($ov.originalSha256), got $actualBakHash); aborting before modifying any files."
            }
        }
        $verifiedCopies.Add(@{
            BakFull = $bakFull
            DstFull = (Join-Path $targetRoot $ov.relPath)
            RelPath = $ov.relPath
        })
    }

    $verifiedAddedChecks = New-Object System.Collections.Generic.List[object]
    foreach ($ad in $addList) {
        $targetRoot = Resolve-TargetRoot $ad.root
        $verifiedAddedChecks.Add(@{
            DstFull = (Join-Path $targetRoot $ad.relPath)
            RelPath = $ad.relPath
            Kind = $ad.kind
            WrittenSha256 = [string]$ad.writtenSha256
        })
    }

    # Pass 2: All integrity checks passed -> apply file restorations and verified removals
    foreach ($cp in $verifiedCopies) {
        $dstParent = Split-Path -Parent $cp.DstFull
        if (-not (Test-Path -LiteralPath $dstParent)) {
            New-Item -ItemType Directory -Force -Path $dstParent | Out-Null
        }
        Copy-Item -LiteralPath $cp.BakFull -Destination $cp.DstFull -Force
        $restoredItems++
    }
    if ($verifiedCopies.Count -gt 0) {
        Write-Output "  Restored $($verifiedCopies.Count) overwritten file(s) (DLLs / configs / trophies / CustomAssets)"
    }

    # Revert newly added files ONLY if writtenSha256 is non-empty AND their live SHA-256 still matches what sync-to-game.ps1 wrote
    foreach ($ad in $verifiedAddedChecks) {
        if (-not (Test-Path -LiteralPath $ad.DstFull)) { continue }

        if ([string]::IsNullOrWhiteSpace($ad.WrittenSha256)) {
            $preservedUserModified++
            Write-Output "  [PRESERVED] Missing writtenSha256 in manifest, skipping deletion: $($ad.RelPath)"
            continue
        }

        $liveHash = (Get-FileHash -LiteralPath $ad.DstFull -Algorithm SHA256).Hash
        if ($liveHash -eq $ad.WrittenSha256) {
            Remove-Item -LiteralPath $ad.DstFull -Force
            $removedAdded++
            $restoredItems++

            # Clean up now-empty plugin subfolder if a newly added plugin DLL was removed
            if ($ad.Kind -eq "PluginDll") {
                $parentDir = Split-Path -Parent $ad.DstFull
                if ((Test-Path -LiteralPath $parentDir) -and (Get-ChildItem -LiteralPath $parentDir -Force).Count -eq 0) {
                    Remove-Item -LiteralPath $parentDir -Force
                }
            }
        } else {
            $preservedUserModified++
            Write-Output "  [PRESERVED] User-modified file kept (hash differs from synced version): $($ad.RelPath)"
        }
    }
    if ($removedAdded -gt 0) {
        Write-Output "  Removed $removedAdded verified newly-added file(s) (plugins / configs / trophies / assets)"
    }
} else {
    # === Legacy v1 / pre-manifest backup restore ===
    $bPlugins = Join-Path $chosen "plugins"
    if (Test-Path -LiteralPath $bPlugins) {
        Get-ChildItem -LiteralPath $bPlugins -Directory | ForEach-Object {
            $dst = Join-Path $GameDir "BepInEx\plugins\$($_.Name)"
            New-Item -ItemType Directory -Force -Path $dst | Out-Null
            $files = Get-ChildItem -LiteralPath $_.FullName -File
            foreach ($f in $files) {
                Copy-Item -LiteralPath $f.FullName -Destination (Join-Path $dst $f.Name) -Force
                $restoredItems++
            }
            Write-Output "  Restored plugin folder: $($_.Name) ($($files.Count) file(s))"
        }
    }

    $bCfg = Join-Path $chosen "config_EM.ModSuite"
    if (Test-Path -LiteralPath $bCfg) {
        $dstCfg = Join-Path $GameDir "BepInEx\config\EM.ModSuite"
        New-Item -ItemType Directory -Force -Path $dstCfg | Out-Null
        Copy-Item -Path "$bCfg\*" -Destination $dstCfg -Recurse -Force
        $restoredItems++
        Write-Output "  Restored config\EM.ModSuite"
    }

    $bGp = Join-Path $chosen "ua.esm26.godpanel.cfg"
    if (Test-Path -LiteralPath $bGp) {
        $dstGpDir = Join-Path $GameDir "BepInEx\config"
        New-Item -ItemType Directory -Force -Path $dstGpDir | Out-Null
        Copy-Item -LiteralPath $bGp -Destination (Join-Path $dstGpDir "ua.esm26.godpanel.cfg") -Force
        $restoredItems++
        Write-Output "  Restored ua.esm26.godpanel.cfg"
    }

    $bAssets = Join-Path $chosen "custom_assets"
    $liveAssetsRoot = Join-Path $LocalLowDir "CustomAssets"
    if (Test-Path -LiteralPath $bAssets) {
        $assetFiles = Get-ChildItem -LiteralPath $bAssets -File -Recurse
        foreach ($af in $assetFiles) {
            $rel = $af.FullName.Substring($bAssets.Length).TrimStart('\', '/')
            $dstAsset = Join-Path $liveAssetsRoot $rel
            New-Item -ItemType Directory -Force -Path (Split-Path -Parent $dstAsset) | Out-Null
            Copy-Item -LiteralPath $af.FullName -Destination $dstAsset -Force
            $restoredItems++
        }
        if ($assetFiles.Count -gt 0) {
            Write-Output "  Restored $($assetFiles.Count) backed-up CustomAssets file(s)"
        }
    }
    # Note: legacy v1 manifests lacked per-file hashes for addedCustomAssets, so we do NOT blindly delete files that may have been replaced by the user.
}

if ($restoredItems -eq 0 -and $preservedUserModified -eq 0) {
    throw "Backup '$chosen' contained 0 restorable files; restore aborted to avoid false success."
}

Write-Output "Restore complete ($restoredItems item(s) restored/reverted, $preservedUserModified user-modified file(s) preserved, from '$chosen')."
