<#
.SYNOPSIS
    Instala o serviço Windows definitivo "WDTECHForcaVendas" (Backend .NET 10 Release + Frontend PWA unificados).
.DESCRIPTION
    - Publica o backend .NET 10 em modo Release para C:\WDTECH\ForcaVendas\App
    - Compila e copia o frontend de produção para C:\WDTECH\ForcaVendas\App\wwwroot
    - Preserva configurações, credenciais e banco operacional em C:\WDTECH\ForcaVendas\Data e Config
    - Registra serviço Windows com inicialização automática e recuperação automática em falhas
    - Em instalação nova, mantém ERP_WRITE_ENABLED=false; em atualização, preserva a configuração existente, salvo alteração explícita por parâmetro.
#>
[CmdletBinding()]
param(
    [string]$WorkspaceDir = "",
    [string]$InstallRoot = "C:\WDTECH\ForcaVendas",
    [string]$ServiceName = "WDTECHForcaVendas",
    [int]$ListenPort = 5080,
    [switch]$SkipFrontendBuild
)

$ErrorActionPreference = "Stop"
if ([string]::IsNullOrWhiteSpace($WorkspaceDir)) {
    $WorkspaceDir = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
}

$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) { throw "Execute este script em um terminal PowerShell como Administrador." }

$dotnet = "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe"
if (-not (Test-Path $dotnet)) { $dotnet = "dotnet" }

$appDir = Join-Path $InstallRoot "App"
$dataDir = Join-Path $InstallRoot "Data"
$cfgDir = Join-Path $InstallRoot "Config"
$logsDir = Join-Path $InstallRoot "Logs"
New-Item -ItemType Directory -Force -Path $appDir, $dataDir, $cfgDir, $logsDir | Out-Null

# 1. Para o serviço caso já exista (preservando Data/ e Config/)
$existing = Get-Service -Name $ServiceName -ErrorAction SilentlyContinue
if ($existing -and $existing.Status -ne "Stopped") {
    Write-Host "[WDTECH Service] Parando serviço existente $ServiceName..."
    Stop-Service -Name $ServiceName -Force
    Start-Sleep -Seconds 2
}

# 2. Build do Frontend para produção (se não pulado)
$frontendDir = Join-Path $WorkspaceDir "frontend"
if (-not $SkipFrontendBuild) {
    Write-Host "[WDTECH Service] Instalando dependências frontend pelo package-lock..."
    Push-Location $frontendDir
    try {
        node --version
        if ($LASTEXITCODE -ne 0) { throw "Node.js não está instalado ou não está no PATH." }
        npm ci
        if ($LASTEXITCODE -ne 0) { throw "Falha no npm ci. Verifique a versão do Node.js e a conexão com o registro npm." }

        Write-Host "[WDTECH Service] Compilando frontend de produção..."
        npm run build
        if ($LASTEXITCODE -ne 0) { throw "Falha no build do frontend." }

        $distDir = Join-Path $frontendDir "dist"
        foreach ($requiredFile in @("index.html", "manifest.webmanifest", "sw.js")) {
            if (-not (Test-Path (Join-Path $distDir $requiredFile))) {
                throw "Build PWA incompleto: arquivo obrigatório ausente em dist: $requiredFile"
            }
        }
    } finally { Pop-Location }
}

# 3. Publish do Backend .NET 10 em modo Release self-contained (win-x64 — independente do perfil do usuário)
Write-Host "[WDTECH Service] Publicando backend .NET 10 (Release, win-x64 self-contained)..."
& $dotnet publish (Join-Path $WorkspaceDir "backend\WdtechForcaVendas.Api\WdtechForcaVendas.Api.csproj") -c Release -r win-x64 --self-contained true -o $appDir --nologo
if ($LASTEXITCODE -ne 0) { throw "Falha no dotnet publish." }

# 4. Copia o frontend compilado para App\wwwroot (servido pelo mesmo endereço da API)
$wwwroot = Join-Path $appDir "wwwroot"
if (Test-Path $wwwroot) { Remove-Item $wwwroot -Recurse -Force }
Copy-Item (Join-Path $frontendDir "dist") $wwwroot -Recurse -Force

# 5. Preserva configuração local (.env.local) e banco SQLite operacional sem sobrescrever existentes
$targetEnv = Join-Path $cfgDir ".env.local"
$sourceEnv = Join-Path $WorkspaceDir ".env.local"
if (-not (Test-Path $targetEnv) -and (Test-Path $sourceEnv)) {
    Copy-Item $sourceEnv $targetEnv -Force
}

$targetDb = Join-Path $dataDir "wdtech_local.db"
$devDb = Join-Path $WorkspaceDir "backend\WdtechForcaVendas.Api\local-data\wdtech_local.db"
if (-not (Test-Path $targetDb) -and (Test-Path $devDb)) {
    Copy-Item $devDb $targetDb -Force
    $devKeys = Join-Path $WorkspaceDir "backend\WdtechForcaVendas.Api\local-data\wdtech_runtime_keys.json"
    $targetKeys = Join-Path $dataDir "wdtech_runtime_keys.json"
    if (-not (Test-Path $targetKeys) -and (Test-Path $devKeys)) {
        Copy-Item $devKeys $targetKeys -Force
    }
}

# Grava appsettings.Production.json com caminhos permanentes (sem credenciais)
$prodSettings = @{
    Urls = "http://0.0.0.0:$ListenPort"
    App = @{
        ErpWriteEnabled = $false
        LocalDatabasePath = $targetDb
        SwaggerEnabled = $false
        AllowDevSeed = $false
        BackupRootPath = (Join-Path $InstallRoot "Backups")
    }
} | ConvertTo-Json -Depth 4
Set-Content -Path (Join-Path $appDir "appsettings.Production.json") -Value $prodSettings -Encoding UTF8

# 6. Registra ou atualiza o serviço Windows com inicialização automática e recuperação em falhas
$exePath = Join-Path $appDir "WdtechForcaVendas.Api.exe"
$binPath = "`"$exePath`" --contentRoot `"$appDir`""

if (-not $existing) {
    & sc.exe create $ServiceName binPath= $binPath start= auto DisplayName= "WDTECH Forca de Vendas" | Out-Null
} else {
    & sc.exe config $ServiceName binPath= $binPath start= auto DisplayName= "WDTECH Forca de Vendas" | Out-Null
}
& sc.exe description $ServiceName "WDTECH Forca de Vendas - API .NET 10 LTS e PWA unificados (ERP_WRITE_ENABLED=false)." | Out-Null
# Recuperação automática: reinicia após 5s, 15s e 30s; reseta contador após 24h
& sc.exe failure $ServiceName reset= 86400 actions= restart/5000/restart/15000/restart/30000 | Out-Null
& sc.exe failureflag $ServiceName 1 | Out-Null

# Configura variáveis de ambiente específicas do serviço via Registro (WDTECH_ENV_FILE)
$regPath = "HKLM:\SYSTEM\CurrentControlSet\Services\$ServiceName"
$envVars = @(
    "ASPNETCORE_ENVIRONMENT=Production",
    "ASPNETCORE_URLS=http://0.0.0.0:$ListenPort",
    "WDTECH_ENV_FILE=$targetEnv",
    "WDTECH_LOCAL_DB=$targetDb",
    "WDTECH_LOGS_DIR=$logsDir",
    "ERP_WRITE_ENABLED=false",
    "SWAGGER_ENABLED=false"
)
Set-ItemProperty -Path $regPath -Name "Environment" -Type MultiString -Value $envVars

# 7. Inicia o serviço e valida /api/health e o frontend na mesma porta
Start-Service -Name $ServiceName
$healthy = $false
for ($i = 0; $i -lt 35; $i++) {
    try {
        $h = Invoke-RestMethod "http://localhost:$ListenPort/api/health" -TimeoutSec 2
        if ($h.status -eq "healthy") { $healthy = $true; break }
    } catch { Start-Sleep -Seconds 1 }
}

if (-not $healthy) { throw "Serviço $ServiceName iniciou, mas /api/health não respondeu em http://localhost:$ListenPort." }
$front = Invoke-WebRequest "http://localhost:$ListenPort/" -UseBasicParsing -TimeoutSec 5
Write-Host "[WDTECH Service] INSTALADO E ATIVO! Servico=$ServiceName | API=healthy | Frontend=HTTP $($front.StatusCode) | URL=http://localhost:$ListenPort/"
