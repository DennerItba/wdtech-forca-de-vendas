<#
.SYNOPSIS
    Desinstala o serviço Windows WDTECHForcaVendas preservando dados e backups por padrão.
#>
[CmdletBinding()]
param(
    [string]$InstallRoot = "C:\WDTECH\ForcaVendas",
    [string]$ServiceName = "WDTECHForcaVendas",
    [switch]$PurgeData
)

$ErrorActionPreference = "Stop"
$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) { throw "Execute como Administrador." }

$svc = Get-Service -Name $ServiceName -ErrorAction SilentlyContinue
if ($svc) {
    if ($svc.Status -ne "Stopped") {
        Stop-Service -Name $ServiceName -Force
        Start-Sleep -Seconds 2
    }
    & sc.exe delete $ServiceName | Out-Null
    Write-Host "[WDTECH Uninstall] Serviço $ServiceName removido."
} else {
    Write-Host "[WDTECH Uninstall] Serviço $ServiceName não encontrado."
}

$appDir = Join-Path $InstallRoot "App"
if (Test-Path $appDir) {
    Remove-Item $appDir -Recurse -Force
    Write-Host "[WDTECH Uninstall] Binários removidos de $appDir."
}

if ($PurgeData) {
    Remove-Item (Join-Path $InstallRoot "Data") -Recurse -Force -ErrorAction SilentlyContinue
    Remove-Item (Join-Path $InstallRoot "Config") -Recurse -Force -ErrorAction SilentlyContinue
    Write-Host "[WDTECH Uninstall] Dados locais removidos (-PurgeData)."
} else {
    Write-Host "[WDTECH Uninstall] Data/, Config/ e Backups/ preservados em $InstallRoot."
}
