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

Write-Host "[WDTECH Update] Executando backup preventivo antes da atualização..."
& (Join-Path $WorkspaceDir "scripts\backup\backup_wdtech.ps1") -WorkspaceDir $WorkspaceDir -InstallRoot $InstallRoot -BackupRoot (Join-Path $InstallRoot "Backups") -SkipPgDump

Write-Host "[WDTECH Update] Reinstalando binários Release e wwwroot preservando Data/ e Config/..."
& (Join-Path $PSScriptRoot "install_service.ps1") -WorkspaceDir $WorkspaceDir -InstallRoot $InstallRoot -ServiceName $ServiceName -ListenPort $ListenPort -ErpWriteEnabled $ErpWriteEnabled -AccessUrl $AccessUrl
Write-Host "[WDTECH Update] Atualização concluída com sucesso."
