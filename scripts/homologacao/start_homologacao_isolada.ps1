<#
.SYNOPSIS
    Inicializa um ambiente ISOLADO de homologação para testes de transmissão de pedidos.
.DESCRIPTION
    Executa a API WDTECH em porta separada (5081) com banco operacional SQLite isolado
    (local-data/wdtech_homolog.db), mantendo o banco de produção ANSG completamente intocado.
    Por padrão mantém ERP_WRITE_ENABLED=false; só habilite contra um servidor de homologação isolado.
#>
[CmdletBinding()]
param(
    [int]$ApiPort = 5081,
    [string]$HomologErpUrl = "",
    [string]$HomologOrderPath = "",
    [switch]$EnableWriteToIsolatedHomolog
)

$ErrorActionPreference = "Stop"
$workspace = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
$dotnet = "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe"
if (-not (Test-Path $dotnet)) { $dotnet = "dotnet" }

$homologDb = Join-Path $workspace "local-data\wdtech_homolog.db"
$env:ASPNETCORE_URLS = "http://localhost:$ApiPort"
$env:WDTECH_LOCAL_DB = $homologDb
$env:NEREUS_IDEMPOTENCY_VERIFIED = "false"

if ($EnableWriteToIsolatedHomolog) {
    if ([string]::IsNullOrWhiteSpace($HomologErpUrl) -or [string]::IsNullOrWhiteSpace($HomologOrderPath)) {
        throw "Para habilitar escrita em homologação isolada, informe -HomologErpUrl e -HomologOrderPath de um ambiente NÃO-PRODUÇÃO."
    }
    $env:ERP_WRITE_ENABLED = "true"
    $env:NEREUS_INTERMEDIARY_URL = $HomologErpUrl
    $env:NEREUS_ORDER_PATH = $HomologOrderPath
    Write-Host "[WDTECH Homologação] Modo ISOLADO com escrita apontada para $HomologErpUrl$HomologOrderPath (SQLite: $homologDb)"
} else {
    $env:ERP_WRITE_ENABLED = "false"
    Write-Host "[WDTECH Homologação] Modo ISOLADO seguro (ERP_WRITE_ENABLED=false, SQLite: $homologDb)"
}

& $dotnet run --project (Join-Path $workspace "backend\WdtechForcaVendas.Api\WdtechForcaVendas.Api.csproj") --no-launch-profile
