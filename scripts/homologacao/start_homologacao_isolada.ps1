<#
.SYNOPSIS
    Inicializa um ambiente EFETIVAMENTE ISOLADO de homologação para testes de transmissão de pedidos.
.DESCRIPTION
    Isola completamente configurações, chaves, banco operacional SQLite (local-data/wdtech_homolog.db)
    e variáveis de conexão (.env.homolog) sem carregar o .env.local de produção (WDTECH_SKIP_DOTENV=true).
    Bloqueia execução se PGDATABASE apontar para 'ansg' com escrita habilitada.
#>
[CmdletBinding()]
param(
    [int]$ApiPort = 5081,
    [string]$HomologPgDatabase = "ansg_homolog",
    [string]$HomologErpUrl = "",
    [string]$HomologOrderPath = "/datasnap/rest/TDynamicServerModuleSession/CallMethodOnServerJSON",
    [switch]$EnableWriteToIsolatedHomolog
)

$ErrorActionPreference = "Stop"
$workspace = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
$dotnet = "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe"
if (-not (Test-Path $dotnet)) { $dotnet = "dotnet" }

if ($EnableWriteToIsolatedHomolog -and $HomologPgDatabase -eq "ansg") {
    throw "BLOQUEIO DE SEGURANÇA: Não é permitido habilitar escrita apontando para o banco de produção 'ansg'."
}

$homologDir = Join-Path $workspace "local-data\homologacao"
New-Item -ItemType Directory -Force -Path $homologDir | Out-Null
$homologDb = Join-Path $homologDir "wdtech_homolog.db"

# Isolamento total: ignora .env.local de produção
$env:WDTECH_SKIP_DOTENV = "true"
$homologEnvFile = Join-Path $workspace ".env.homolog"
if (Test-Path $homologEnvFile) {
    $env:WDTECH_SKIP_DOTENV = "false"
    $env:WDTECH_ENV_FILE = $homologEnvFile
}

$env:ASPNETCORE_URLS = "http://localhost:$ApiPort"
$env:WDTECH_LOCAL_DB = $homologDb
$env:PGDATABASE = $HomologPgDatabase
$env:NEREUS_IDEMPOTENCY_VERIFIED = "false"

if ($EnableWriteToIsolatedHomolog) {
    if ([string]::IsNullOrWhiteSpace($HomologErpUrl)) {
        throw "Informe -HomologErpUrl apontando para o anServer de HOMOLOGAÇÃO isolado (ex.: http://127.0.0.1:8889)."
    }
    $env:ERP_WRITE_ENABLED = "true"
    $env:NEREUS_INTERMEDIARY_URL = $HomologErpUrl
    $env:NEREUS_ORDER_PATH = $HomologOrderPath
    Write-Host "[WDTECH Homologação] Modo ISOLADO apontado para $HomologErpUrl$HomologOrderPath (DB=$HomologPgDatabase, SQLite=$homologDb)"
} else {
    $env:ERP_WRITE_ENABLED = "false"
    Write-Host "[WDTECH Homologação] Modo ISOLADO seguro (ERP_WRITE_ENABLED=false, DB=$HomologPgDatabase, SQLite=$homologDb)"
}

& $dotnet run --project (Join-Path $workspace "backend\WdtechForcaVendas.Api\WdtechForcaVendas.Api.csproj") --no-launch-profile
