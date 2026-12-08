<#
.SYNOPSIS
    Instala o serviço Windows definitivo "WDTECHForcaVendas" (Backend .NET 10 Release + Frontend PWA unificados).
.DESCRIPTION
    - Publica o backend .NET 10 em modo Release para C:\WDTECH\ForcaVendas\App
    - Compila e copia o frontend de produção para C:\WDTECH\ForcaVendas\App\wwwroot
    - Preserva configurações, credenciais e banco operacional em C:\WDTECH\ForcaVendas\Data e Config
    - Registra serviço Windows com inicialização automática e recuperação automática em falhas
    - Em instalação nova, mantém ERP_WRITE_ENABLED=false; em atualização, preserva a configuração existente, salvo alteração explícita por parâmetro.
    - Importação de dados do workspace exige -ImportExistingWorkspaceData (somente mesmo cliente).
#>
[CmdletBinding()]
param(
    [string]$WorkspaceDir = "",
    [string]$InstallRoot = "C:\WDTECH\ForcaVendas",
    [string]$ServiceName = "WDTECHForcaVendas",
    [int]$ListenPort = 5080,
    [switch]$SkipFrontendBuild,
    [switch]$ImportExistingWorkspaceData,
    [ValidateSet('Preserve','true','false')]
    [string]$ErpWriteEnabled = 'Preserve',
    [string]$AccessUrl,
    [long]$EmpresaId = 0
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

# Preserva todas as variaveis de ambiente do servico, inclusive URL e modo ERP.
$existing = Get-Service -Name $ServiceName -ErrorAction SilentlyContinue
$regPath = "HKLM:\SYSTEM\CurrentControlSet\Services\$ServiceName"
$envMap = @{}
if ($existing) {
    $oldEnv = (Get-ItemProperty -Path $regPath -Name Environment -ErrorAction SilentlyContinue).Environment
    foreach ($entry in $oldEnv) {
        if ($entry -match '^([^=]+)=(.*)$') { $envMap[$Matches[1]] = $Matches[2] }
    }
}
if ($ErpWriteEnabled -eq 'Preserve') {
    if (-not $existing) { $effectiveWrite = 'false' }
    elseif ($existing.Status -eq 'Running') {
        $previousPort = $ListenPort
        if ($envMap['ASPNETCORE_URLS'] -match ':(\d+)$') { $previousPort = [int]$Matches[1] }
        $healthBefore = Invoke-RestMethod "http://127.0.0.1:$previousPort/api/health" -TimeoutSec 5
        if ($null -eq $healthBefore.erpWriteEnabled) { throw 'Nao foi possivel confirmar o modo ERP atual.' }
        $effectiveWrite = $healthBefore.erpWriteEnabled.ToString().ToLowerInvariant()
    } elseif ($envMap['ERP_WRITE_ENABLED'] -in @('true','false')) {
        $effectiveWrite = $envMap['ERP_WRITE_ENABLED'].ToLowerInvariant()
    } else { throw 'Modo ERP existente indeterminado. Verifique antes de atualizar.' }
} else { $effectiveWrite = $ErpWriteEnabled.ToLowerInvariant() }
if ($AccessUrl) {
    $parsed = $null
    if (-not [Uri]::TryCreate($AccessUrl, [UriKind]::Absolute, [ref]$parsed) -or
        $parsed.Scheme -notin @('http','https') -or $parsed.UserInfo -or $parsed.Query -or
        $parsed.Fragment -or $parsed.AbsolutePath -ne '/') { throw 'URL de acesso invalida.' }
    $envMap['WDTECH_ACCESS_URL'] = $parsed.AbsoluteUri
}
if ($EmpresaId -lt 0) { throw 'EmpresaId invalido.' }
if ($existing -and $EmpresaId -gt 0) {
    throw 'EmpresaId somente na instalacao nova. Nao altere a empresa de uma instalacao existente.'
}
if (-not $existing) {
    if ($EmpresaId -gt 0) { $envMap['WDTECH_EMPRESA_ID'] = $EmpresaId.ToString() }
    else { $envMap['WDTECH_EMPRESA_ID'] = '1' }
    if (Test-Path (Join-Path $dataDir "wdtech_local.db")) {
        throw 'Ja existe banco nesta pasta sem servico registrado. Revise os dados antes de instalar.'
    }
}
if ($existing -and $envMap['WDTECH_LOCAL_DB'] -and
    $envMap['WDTECH_LOCAL_DB'] -ne (Join-Path $dataDir "wdtech_local.db")) {
    throw 'Banco operacional usa caminho personalizado. Ajuste InstallRoot antes de atualizar; nenhum dado foi alterado.'
}
if ($existing -and $envMap['WDTECH_ENV_FILE'] -and
    $envMap['WDTECH_ENV_FILE'] -ne (Join-Path $cfgDir ".env.local")) {
    throw 'Arquivo de configuracao usa caminho personalizado. Ajuste InstallRoot antes de atualizar.'
}
if (-not $existing -and $effectiveWrite -ne 'false') {
    throw 'Nova instalacao deve iniciar com ERP_WRITE_ENABLED=false.'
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
$publishDir = Join-Path $env:TEMP ("wdtech-publish-" + [Guid]::NewGuid().ToString("N"))
& $dotnet publish (Join-Path $WorkspaceDir "backend\WdtechForcaVendas.Api\WdtechForcaVendas.Api.csproj") -c Release -r win-x64 --self-contained true -o $publishDir --nologo
if ($LASTEXITCODE -ne 0) { throw "Falha no dotnet publish. Servico existente nao foi parado." }
$distDir = Join-Path $frontendDir "dist"
foreach ($requiredFile in @("index.html", "manifest.webmanifest", "sw.js")) {
    if (-not (Test-Path (Join-Path $distDir $requiredFile))) { throw "Build PWA incompleto: $requiredFile" }
}
# Build e publish validados antes de interromper o servico.
if ($existing -and $existing.Status -ne "Stopped") {
    Stop-Service -Name $ServiceName -Force
    (Get-Service -Name $ServiceName).WaitForStatus("Stopped", [TimeSpan]::FromSeconds(30))
}
Copy-Item (Join-Path $publishDir "*") $appDir -Recurse -Force
Remove-Item $publishDir -Recurse -Force

# 4. Copia o frontend compilado para App\wwwroot (servido pelo mesmo endereço da API)
$wwwroot = Join-Path $appDir "wwwroot"
if (Test-Path $wwwroot) { Remove-Item $wwwroot -Recurse -Force }
Copy-Item (Join-Path $frontendDir "dist") $wwwroot -Recurse -Force

# 5. Preserva configuração local (.env.local) e banco SQLite operacional sem sobrescrever existentes
$targetEnv = Join-Path $cfgDir ".env.local"
$sourceEnv = Join-Path $WorkspaceDir ".env.local"
if ($ImportExistingWorkspaceData -and -not (Test-Path $targetEnv) -and (Test-Path $sourceEnv)) {
    Copy-Item $sourceEnv $targetEnv -Force
}

$targetDb = Join-Path $dataDir "wdtech_local.db"
$devDb = Join-Path $WorkspaceDir "backend\WdtechForcaVendas.Api\local-data\wdtech_local.db"
if ($ImportExistingWorkspaceData -and -not (Test-Path $targetDb) -and (Test-Path $devDb)) {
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
        ErpWriteEnabled = ($effectiveWrite -eq "true")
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
& sc.exe description $ServiceName "WDTECH Forca de Vendas - API .NET 10 LTS e PWA unificados." | Out-Null
# Recuperação automática: reinicia após 5s, 15s e 30s; reseta contador após 24h
& sc.exe failure $ServiceName reset= 86400 actions= restart/5000/restart/15000/restart/30000 | Out-Null
& sc.exe failureflag $ServiceName 1 | Out-Null

# Configura variáveis de ambiente específicas do serviço via Registro (WDTECH_ENV_FILE)
$regPath = "HKLM:\SYSTEM\CurrentControlSet\Services\$ServiceName"
$envMap['ASPNETCORE_ENVIRONMENT'] = 'Production'
$envMap['ASPNETCORE_URLS'] = "http://0.0.0.0:$ListenPort"
$envMap['WDTECH_ENV_FILE'] = $targetEnv
$envMap['WDTECH_LOCAL_DB'] = $targetDb
$envMap['WDTECH_LOGS_DIR'] = $logsDir
$envMap['ERP_WRITE_ENABLED'] = $effectiveWrite
$envMap['SWAGGER_ENABLED'] = 'false'
$envMap['WDTECH_ALLOW_DEV_SEED'] = 'false'
$envVars = @($envMap.GetEnumerator() | ForEach-Object { "$($_.Key)=$($_.Value)" })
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
