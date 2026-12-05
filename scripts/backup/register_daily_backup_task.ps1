<#
.SYNOPSIS
    Registra tarefa agendada diária no Windows para backup criptografado às 02:00 (retenção 30 dias).
#>
[CmdletBinding()]
param(
    [string]$TaskName = "WDTECH_ForcaVendas_DailyBackup",
    [string]$WorkspaceDir = "",
    [string]$StartTime = "02:00"
)

$ErrorActionPreference = "Stop"
if ([string]::IsNullOrWhiteSpace($WorkspaceDir)) {
    $WorkspaceDir = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
}

$scriptPath = Join-Path $WorkspaceDir "scripts\backup\backup_wdtech.ps1"
$action = New-ScheduledTaskAction -Execute "powershell.exe" -Argument "-NoProfile -ExecutionPolicy Bypass -File `"$scriptPath`" -WorkspaceDir `"$WorkspaceDir`" -RetentionDays 30"
$trigger = New-ScheduledTaskTrigger -Daily -At $StartTime
$principal = New-ScheduledTaskPrincipal -UserId "SYSTEM" -LogonType ServiceAccount -RunLevel Highest
$settings = New-ScheduledTaskSettingsSet -StartWhenAvailable -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries

Register-ScheduledTask -TaskName $TaskName -Action $action -Trigger $trigger -Principal $principal -Settings $settings -Force | Out-Null
Write-Host "[WDTECH Backup Task] Tarefa diária '$TaskName' registrada às $StartTime (retenção 30 dias, AES-256)."
