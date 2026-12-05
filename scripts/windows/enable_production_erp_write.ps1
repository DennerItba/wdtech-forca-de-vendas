<#
.SYNOPSIS
    Ativação controlada da escrita no ERP Nereus (ERP_WRITE_ENABLED=true) após aprovação formal da homologação.
.DESCRIPTION
    Exige confirmação explícita (-ConfirmProductionApproval), valida o serviço Windows WDTECHForcaVendas,
    configura a URL do anServer DataSnap autorizado e reinicia o serviço preservando todos os pedidos pendentes.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$NereusDataSnapUrl,

    [Parameter(Mandatory = $true)]
    [string]$DataSnapUser,

    [switch]$ConfirmProductionApproval,

    [string]$ServiceName = "WDTECHForcaVendas",
    [string]$InstallRoot = "C:\WDTECH\ForcaVendas"
)

$ErrorActionPreference = "Stop"

if (-not $ConfirmProductionApproval) {
    throw "BLOQUEIO DE SEGURANÇA: A ativação em produção exige aprovação expressa do responsável (-ConfirmProductionApproval)."
}

$secPass = Read-Host "Informe a senha DataSnap autorizada para '$DataSnapUser'" -AsSecureString
$bstr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secPass)
try {
    $dsPass = [Runtime.InteropServices.Marshal]::PtrToStringAuto($bstr)
} finally {
    [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bstr)
}

$envFile = Join-Path $InstallRoot "Config\service.env"
New-Item -ItemType Directory -Force -Path (Split-Path $envFile -Parent) | Out-Null

# Atualiza arquivo de ambiente local (fora do Git) preservando pedidos em Data\wdtech_local.db
$lines = @(
    "ERP_WRITE_ENABLED=true",
    "NEREUS_INTERMEDIARY_URL=$NereusDataSnapUrl",
    "NEREUS_ORDER_PATH=/datasnap/rest/TDynamicServerModuleSession/CallMethodOnServerJSON",
    "NEREUS_DATASNAP_USER=$DataSnapUser",
    "NEREUS_DATASNAP_PASSWORD=$dsPass"
)
Set-Content -Path $envFile -Value $lines -Encoding UTF8

# Configura variáveis no serviço Windows via registro (MultiString Environment)
$regPath = "HKLM:\SYSTEM\CurrentControlSet\Services\$ServiceName"
if (-not (Test-Path $regPath)) {
    throw "Serviço Windows '$ServiceName' não encontrado."
}

$existing = @()
try { $existing = (Get-ItemProperty -Path $regPath -Name Environment -ErrorAction SilentlyContinue).Environment } catch { }
$filtered = $existing | Where-Object { $_ -notmatch "^(ERP_WRITE_ENABLED|NEREUS_INTERMEDIARY_URL|NEREUS_ORDER_PATH|NEREUS_DATASNAP_USER|NEREUS_DATASNAP_PASSWORD)=" }
$merged = @($filtered) + $lines
Set-ItemProperty -Path $regPath -Name Environment -Type MultiString -Value $merged

Restart-Service -Name $ServiceName
Start-Sleep -Seconds 3
$health = Invoke-RestMethod -Uri "http://localhost:5080/api/health"
Write-Host ("Serviço reiniciado. Health: " + ($health | ConvertTo-Json -Compress)) -ForegroundColor Green
