<#
.SYNOPSIS
  一键回滚至指定时间戳备份（默认回滚到最近一次备份）。
.EXAMPLE
  powershell -ExecutionPolicy Bypass -File .\tools\restore-backup.ps1
  powershell -ExecutionPolicy Bypass -File .\tools\restore-backup.ps1 -BackupStamp "20261126_140000"
#>
param(
    [string]$WorkspaceRoot = ".",
    [string]$GameDir = "D:\SteamLibrary\steamapps\common\Esports Manager 2026",
    [string]$BackupStamp = ""
)

$backupsRoot = Join-Path $WorkspaceRoot "backups"
if (-not (Test-Path $backupsRoot)) { throw "No backups directory found at $backupsRoot" }

$chosen = if ($BackupStamp) {
    Join-Path $backupsRoot $BackupStamp
} else {
    (Get-ChildItem $backupsRoot -Directory | Sort-Object Name -Descending | Select-Object -First 1).FullName
}
if (-not $chosen -or -not (Test-Path $chosen)) { throw "Backup not found: $chosen" }

Write-Output "Restoring backup from: $chosen"
$bPlugins = Join-Path $chosen "plugins"
if (Test-Path $bPlugins) {
    Get-ChildItem $bPlugins -Directory | ForEach-Object {
        $dst = Join-Path $GameDir "BepInEx\plugins\$($_.Name)"
        New-Item -ItemType Directory -Force -Path $dst | Out-Null
        Get-ChildItem $_.FullName -File | ForEach-Object { Copy-Item $_.FullName (Join-Path $dst $_.Name) -Force }
        Write-Output "  Restored plugin folder: $($_.Name)"
    }
}
$bCfg = Join-Path $chosen "config_EM.ModSuite"
if (Test-Path $bCfg) {
    $dstCfg = Join-Path $GameDir "BepInEx\config\EM.ModSuite"
    New-Item -ItemType Directory -Force -Path $dstCfg | Out-Null
    Copy-Item "$bCfg\*" $dstCfg -Recurse -Force
    Write-Output "  Restored config\EM.ModSuite"
}
$bGp = Join-Path $chosen "ua.esm26.godpanel.cfg"
if (Test-Path $bGp) {
    Copy-Item $bGp (Join-Path $GameDir "BepInEx\config\ua.esm26.godpanel.cfg") -Force
    Write-Output "  Restored ua.esm26.godpanel.cfg"
}
Write-Output "Restore complete."
