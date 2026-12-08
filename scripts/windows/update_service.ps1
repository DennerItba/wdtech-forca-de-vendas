<#
.SYNOPSIS
    Atualiza o serviço Windows WDTECHForcaVendas preservando configurações, credenciais e pedidos locais.
#>
[CmdletBinding()]
param(
    [string]$WorkspaceDir = "",
    [string]$InstallRoot = "C:\WDTECH\ForcaVendas",
    [string]$ServiceName = "WDTECHForcaVendas",
    [int]$ListenPort = 5080,
    [ValidateSet("Preserve", "true", "false")]
    [string]$ErpWriteEnabled = "Preserve",
    [string]$AccessUrl
)

$ErrorActionPreference = "Stop"
if ([string]::IsNullOrWhiteSpace($WorkspaceDir)) {
    $WorkspaceDir = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
}

$svc = Get-Service -Name $ServiceName -ErrorAction Stop
$wasRunning = $svc.Status -eq 'Running'
if (-not (Test-Path (Join-Path $InstallRoot "Data\wdtech_local.db"))) {
    throw 'Banco operacional instalado nao encontrado. Confira InstallRoot.'
}
Write-Host "[WDTECH Update] Backup preventivo com a API parada..."
if ($wasRunning) {
    Stop-Service -Name $ServiceName
    (Get-Service -Name $ServiceName).WaitForStatus("Stopped", [TimeSpan]::FromSeconds(30))
}
try {
    & (Join-Path $WorkspaceDir "scripts\backup\backup_wdtech.ps1") -WorkspaceDir $WorkspaceDir -InstallRoot $InstallRoot -BackupRoot (Join-Path $InstallRoot "Backups") -SkipPgDump
} finally {
    if ($wasRunning) { Start-Service -Name $ServiceName }
}

Write-Host "[WDTECH Update] Reinstalando binários Release e wwwroot preservando Data/ e Config/..."
& (Join-Path $PSScriptRoot "install_service.ps1") -WorkspaceDir $WorkspaceDir -InstallRoot $InstallRoot -ServiceName $ServiceName -ListenPort $ListenPort -ErpWriteEnabled $ErpWriteEnabled -AccessUrl $AccessUrl
Write-Host "[WDTECH Update] Atualização concluída com sucesso."
