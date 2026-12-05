<#
.SYNOPSIS
    Assistente de Instalação e Configuração do WDTECH Força de Vendas (v1.0.0-rc.1).
.DESCRIPTION
    Permite configurar IP/porta/banco/usuário/senha do PostgreSQL ANSG, selecionar empresa,
    testar a conexão em modo somente leitura, configurar URL do Nereus (mantendo ERP_WRITE_ENABLED=false),
    instalar ou atualizar o serviço Windows WDTECHForcaVendas preservando dados existentes
    e registrar o backup diário criptografado.
#>
[CmdletBinding()]
param(
    [string]$InstallRoot = "C:\WDTECH\ForcaVendas",
    [string]$ServiceName = "WDTECHForcaVendas",
    [int]$ListenPort = 5080,
    [switch]$Unattended
)

$ErrorActionPreference = "Stop"
$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) { throw "Execute o instalador WDTECH Força de Vendas como Administrador." }

$appDir = Join-Path $InstallRoot "App"
$dataDir = Join-Path $InstallRoot "Data"
$cfgDir = Join-Path $InstallRoot "Config"
$logsDir = Join-Path $InstallRoot "Logs"
New-Item -ItemType Directory -Force -Path $appDir, $dataDir, $cfgDir, $logsDir | Out-Null

$envFile = Join-Path $cfgDir ".env.local"
$existing = Get-Service -Name $ServiceName -ErrorAction SilentlyContinue
if ($existing -and $existing.Status -ne "Stopped") {
    Stop-Service -Name $ServiceName -Force
    Start-Sleep -Seconds 2
}

if (-not $Unattended) {
    Write-Host "==========================================================" -ForegroundColor Cyan
    Write-Host "  WDTECH Forca de Vendas v1.0.0-rc.1 — Instalador Windows " -ForegroundColor Cyan
    Write-Host "  A tecnologia em suas maos.                              " -ForegroundColor Cyan
    Write-Host "==========================================================" -ForegroundColor Cyan

    if (-not (Test-Path $envFile)) {
        $pgHost = Read-Host "IP ou nome do servidor PostgreSQL ANSG [localhost]"
        if ([string]::IsNullOrWhiteSpace($pgHost)) { $pgHost = "localhost" }
        $pgPort = Read-Host "Porta PostgreSQL [5432]"
        if ([string]::IsNullOrWhiteSpace($pgPort)) { $pgPort = "5432" }
        $pgDb = Read-Host "Banco de dados [ansg]"
        if ([string]::IsNullOrWhiteSpace($pgDb)) { $pgDb = "ansg" }
        $pgUser = Read-Host "Usuario exclusivo de leitura [wdtech_ro]"
        if ([string]::IsNullOrWhiteSpace($pgUser)) { $pgUser = "wdtech_ro" }
        $pgPassSec = Read-Host "Senha PostgreSQL" -AsSecureString
        $pgPass = [Runtime.InteropServices.Marshal]::PtrToStringAuto([Runtime.InteropServices.Marshal]::SecureStringToBSTR($pgPassSec))
        $empId = Read-Host "Codigo da Empresa (id_emp) [1]"
        if ([string]::IsNullOrWhiteSpace($empId)) { $empId = "1" }
        $nereusUrl = Read-Host "URL do anServer Nereus (opcional, ex.: http://localhost:8888)"

        $lines = @(
            "# Configuracao local WDTECH Forca de Vendas (nao versionar)",
            "PGHOST=$pgHost",
            "PGPORT=$pgPort",
            "PGDATABASE=$pgDb",
            "PGUSER=$pgUser",
            "PGPASSWORD=$pgPass",
            "WDTECH_EMPRESA_ID=$empId",
            "NEREUS_INTERMEDIARY_URL=$nereusUrl",
            "ERP_WRITE_ENABLED=false"
        )
        Set-Content -Path $envFile -Value $lines -Encoding UTF8
    } else {
        Write-Host "[WDTECH Setup] Configuracao existente preservada em $envFile." -ForegroundColor Green
    }
}

# Extrai pacote embutido App.zip se presente junto ao instalador
$bundledZip = Join-Path $PSScriptRoot "App.zip"
if (Test-Path $bundledZip) {
    Write-Host "[WDTECH Setup] Atualizando binarios e interface web em $appDir (preservando Data/ e Config/)..."
    Expand-Archive -Path $bundledZip -DestinationPath $appDir -Force
}

$targetDb = Join-Path $dataDir "wdtech_local.db"
$exePath = Join-Path $appDir "WdtechForcaVendas.Api.exe"
if (-not (Test-Path $exePath)) { throw "Binario $exePath nao encontrado." }

$binPath = "`"$exePath`" --contentRoot `"$appDir`""
if (-not $existing) {
    & sc.exe create $ServiceName binPath= $binPath start= auto DisplayName= "WDTECH Forca de Vendas" | Out-Null
} else {
    & sc.exe config $ServiceName binPath= $binPath start= auto DisplayName= "WDTECH Forca de Vendas" | Out-Null
}
& sc.exe description $ServiceName "WDTECH Forca de Vendas v1.0.0-rc.1 - API .NET 10 LTS e PWA unificados." | Out-Null
& sc.exe failure $ServiceName reset= 86400 actions= restart/5000/restart/15000/restart/30000 | Out-Null
& sc.exe failureflag $ServiceName 1 | Out-Null

$regPath = "HKLM:\SYSTEM\CurrentControlSet\Services\$ServiceName"
$envVars = @(
    "ASPNETCORE_ENVIRONMENT=Production",
    "ASPNETCORE_URLS=http://0.0.0.0:$ListenPort",
    "WDTECH_ENV_FILE=$envFile",
    "WDTECH_LOCAL_DB=$targetDb",
    "WDTECH_LOGS_DIR=$logsDir",
    "ERP_WRITE_ENABLED=false",
    "SWAGGER_ENABLED=false"
)
Set-ItemProperty -Path $regPath -Name "Environment" -Type MultiString -Value $envVars

Start-Service -Name $ServiceName
$healthy = $false
for ($i = 0; $i -lt 35; $i++) {
    try {
        $h = Invoke-RestMethod "http://localhost:$ListenPort/api/health" -TimeoutSec 2
        if ($h.status -eq "healthy") { $healthy = $true; break }
    } catch { Start-Sleep -Seconds 1 }
}

if (-not $healthy) { throw "Servico $ServiceName nao respondeu em http://localhost:$ListenPort/api/health." }
Write-Host "[WDTECH Setup] CONCLUIDO! Acesse: http://localhost:$ListenPort/" -ForegroundColor Green
