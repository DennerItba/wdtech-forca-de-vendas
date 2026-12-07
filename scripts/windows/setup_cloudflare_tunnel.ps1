<#
.SYNOPSIS
    Configura e instala o Cloudflare Tunnel permanente como serviço Windows para o WDTECH Força de Vendas (http://127.0.0.1:5080).
.DESCRIPTION
    Suporta dois modos seguros:
      1) -TunnelToken <TOKEN> (recomendado: túnel gerenciado via Cloudflare Zero Trust Dashboard)
      2) -Hostname <vendas.seudominio.com.br> (cria/configura túnel nomeado local com cloudflared tunnel login)
    NUNCA expõe PostgreSQL (5432) ou DataSnap (8888). Bloqueia /swagger*.
#>
[CmdletBinding()]
param(
    [string]$TunnelToken = "",
    [string]$Hostname = "",
    [string]$TunnelName = "wdtech-forca-vendas",
    [string]$InstallRoot = "C:\WDTECH\ForcaVendas"
)

$ErrorActionPreference = "Stop"

$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) { throw "Execute este script em um terminal PowerShell como Administrador." }

$cloudflared = (Get-Command cloudflared -ErrorAction SilentlyContinue).Source
if (-not $cloudflared) { throw "cloudflared não encontrado no PATH." }

# Valida serviço local antes de expor
$health = Invoke-RestMethod -Uri "http://127.0.0.1:5080/api/health" -TimeoutSec 5
if ($health.status -ne "healthy") { throw "Serviço local WDTECHForcaVendas não está saudável em http://127.0.0.1:5080." }

if (-not [string]::IsNullOrWhiteSpace($TunnelToken)) {
    Write-Host "[WDTECH Cloudflare] Instalando serviço cloudflared com token Zero Trust..."
    & $cloudflared service uninstall 2>$null | Out-Null
    & $cloudflared service install $TunnelToken
    if ($LASTEXITCODE -ne 0) { throw "Falha ao instalar serviço cloudflared com token." }
    Set-Service -Name "cloudflared" -StartupType Automatic
    Start-Service -Name "cloudflared"
    Write-Host "[WDTECH Cloudflare] Serviço cloudflared instalado e ativo com inicialização automática."
    exit 0
}

if ([string]::IsNullOrWhiteSpace($Hostname)) {
    throw "Informe -TunnelToken (Zero Trust) ou -Hostname (ex.: vendas.seudominio.com.br)."
}

$cfDir = Join-Path $InstallRoot "Cloudflare"
New-Item -ItemType Directory -Force -Path $cfDir | Out-Null

# Requer cert.pem autenticado via cloudflared tunnel login
$certPath = Join-Path $env:USERPROFILE ".cloudflared\cert.pem"
if (-not (Test-Path $certPath)) {
    Write-Host "[WDTECH Cloudflare] Abrindo autenticação Cloudflare (cloudflared tunnel login)..."
    & $cloudflared tunnel login
    if (-not (Test-Path $certPath)) { throw "Autenticação Cloudflare não concluída (cert.pem ausente)." }
}

# Cria túnel nomeado caso ainda não exista
$existing = & $cloudflared tunnel list --output json | ConvertFrom-Json | Where-Object { $_.name -eq $TunnelName } | Select-Object -First 1
if (-not $existing) {
    Write-Host "[WDTECH Cloudflare] Criando túnel permanente '$TunnelName'..."
    & $cloudflared tunnel create $TunnelName
    if ($LASTEXITCODE -ne 0) { throw "Falha ao criar túnel '$TunnelName'." }
    $existing = & $cloudflared tunnel list --output json | ConvertFrom-Json | Where-Object { $_.name -eq $TunnelName } | Select-Object -First 1
}

$tunnelId = $existing.id
$srcCred = Join-Path $env:USERPROFILE ".cloudflared\$tunnelId.json"
$dstCred = Join-Path $cfDir "$tunnelId.json"
if (Test-Path $srcCred) { Copy-Item -Force $srcCred $dstCred }
if (-not (Test-Path $dstCred)) { throw "Arquivo de credenciais do túnel não encontrado: $dstCred" }

# Vincula DNS HTTPS
& $cloudflared tunnel route dns $TunnelName $Hostname
if ($LASTEXITCODE -ne 0) { throw "Falha ao configurar rota DNS para $Hostname." }

# Grava config.yml estrito (somente http://127.0.0.1:5080, bloqueando /swagger*)
$configPath = Join-Path $cfDir "config.yml"
$configYaml = @"
tunnel: $tunnelId
credentials-file: $dstCred

ingress:
  - hostname: $Hostname
    path: ^/swagger.*
    service: http_status:404

  - hostname: $Hostname
    service: http://127.0.0.1:5080
    originRequest:
      noTLSVerify: false
      connectTimeout: 10s
      httpHostHeader: $Hostname

  - service: http_status:404
"@
Set-Content -Path $configPath -Value $configYaml -Encoding UTF8

& $cloudflared service uninstall 2>$null | Out-Null
& $cloudflared --config $configPath service install
if ($LASTEXITCODE -ne 0) { throw "Falha ao instalar serviço Windows cloudflared." }
Set-Service -Name "cloudflared" -StartupType Automatic
Start-Service -Name "cloudflared"

Write-Host "[WDTECH Cloudflare] Túnel '$TunnelName' ativo em https://$Hostname (serviço Windows automático)."
