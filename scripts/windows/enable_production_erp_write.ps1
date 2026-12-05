<#
.SYNOPSIS
    Ativação controlada da escrita no ERP Nereus (ERP_WRITE_ENABLED=true) após aprovação formal da homologação.
.DESCRIPTION
    - Exige confirmação explícita (-ConfirmProductionApproval).
    - NUNCA grava senha ou token DataSnap em texto simples (nem em service.env nem no Registro do Windows).
    - Persiste as credenciais DataSnap cifradas em repouso com AES-256-GCM via PUT /api/admin/nereus-config.
    - Remove eventuais variáveis antigas de senha DataSnap em texto simples do Registro/arquivo.
    - NÃO libera nem transmite automaticamente os pedidos pendentes acumulados (revisão e revalidação manual obrigatórias).
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$NereusDataSnapUrl,

    [Parameter(Mandatory = $true)]
    [string]$DataSnapUser,

    [string]$AdminUser = "wdtech_admin",
    [string]$ApiBaseUrl = "http://localhost:5080",
    [switch]$ConfirmProductionApproval,
    [string]$ServiceName = "WDTECHForcaVendas",
    [string]$InstallRoot = "C:\WDTECH\ForcaVendas"
)

$ErrorActionPreference = "Stop"

if (-not $ConfirmProductionApproval) {
    throw "BLOQUEIO DE SEGURANÇA: A ativação em produção exige aprovação expressa do responsável (-ConfirmProductionApproval)."
}

$secAdmin = Read-Host "Senha do administrador WDTECH ('$AdminUser')" -AsSecureString
$secDs = Read-Host "Senha DataSnap autorizada para '$DataSnapUser' (será cifrada em AES-256-GCM)" -AsSecureString

$bAdmin = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secAdmin)
$bDs = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secDs)
try {
    $adminPass = [Runtime.InteropServices.Marshal]::PtrToStringAuto($bAdmin)
    $dsPass = [Runtime.InteropServices.Marshal]::PtrToStringAuto($bDs)

    # 1. Autentica como Admin na API local e persiste credenciais DataSnap cifradas (AES-256-GCM) no SQLite local
    $login = Invoke-RestMethod -Method Post -Uri "$ApiBaseUrl/api/auth/login" -ContentType "application/json" -Body (@{
        username = $AdminUser
        password = $adminPass
    } | ConvertTo-Json)

    $headers = @{ Authorization = "Bearer $($login.token)" }
    $cfgResp = Invoke-RestMethod -Method Put -Uri "$ApiBaseUrl/api/admin/nereus-config" -Headers $headers -ContentType "application/json" -Body (@{
        baseUrl = $NereusDataSnapUrl
        orderPath = "/datasnap/rest/TDynamicServerModuleSession/CallMethodOnServerJSON"
        username = $DataSnapUser
        password = $dsPass
    } | ConvertTo-Json)

    Write-Host ("Credenciais DataSnap salvas com criptografia AES-256-GCM (EncryptedAtRest=$($cfgResp.encryptedAtRest), HasPassword=$($cfgResp.hasPassword)).") -ForegroundColor Green
} finally {
    [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bAdmin)
    [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bDs)
}

# 2. Remove qualquer arquivo legado em texto simples e atualiza o serviço Windows APENAS com ERP_WRITE_ENABLED=true (ZERO segredos no Registro)
$legacyEnvFile = Join-Path $InstallRoot "Config\service.env"
if (Test-Path $legacyEnvFile) { Remove-Item $legacyEnvFile -Force }

$regPath = "HKLM:\SYSTEM\CurrentControlSet\Services\$ServiceName"
if (-not (Test-Path $regPath)) {
    throw "Serviço Windows '$ServiceName' não encontrado."
}

$existing = @()
try { $existing = (Get-ItemProperty -Path $regPath -Name Environment -ErrorAction SilentlyContinue).Environment } catch { }
$filtered = $existing | Where-Object { $_ -notmatch "^(ERP_WRITE_ENABLED|NEREUS_INTERMEDIARY_URL|NEREUS_ORDER_PATH|NEREUS_DATASNAP_USER|NEREUS_DATASNAP_PASSWORD|NEREUS_AUTH_TOKEN)=" }
$merged = @($filtered) + @("ERP_WRITE_ENABLED=true")
Set-ItemProperty -Path $regPath -Name Environment -Type MultiString -Value $merged

Restart-Service -Name $ServiceName
Start-Sleep -Seconds 3
$health = Invoke-RestMethod -Uri "$ApiBaseUrl/api/health"
Write-Host ("Serviço reiniciado. Health: " + ($health | ConvertTo-Json -Compress)) -ForegroundColor Green
Write-Host "ATENÇÃO: Os pedidos pendentes acumulados NÃO foram transmitidos automaticamente. Revise e revalide cada pedido no Monitor Nereus antes de enviar." -ForegroundColor Yellow
