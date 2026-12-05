<#
.SYNOPSIS
    Backup automatizado local do WDTECH Força de Vendas.
.DESCRIPTION
    Realiza backup em C:\WDTECH\ForcaVendas\Backups contendo:
    - Código-fonte (sem node_modules/bin/obj)
    - Banco de dados PostgreSQL ANSG (pg_dump -Fc) e banco operacional SQLite
    - Configurações protegidas (.env.local)
    - Logs da API
    Gera manifesto SHA-256 para verificação de integridade e aplica política de retenção.
    NUNCA envie backups para o GitHub.
#>
[CmdletBinding()]
param(
    [string]$WorkspaceDir = "",
    [string]$BackupRoot = "C:\WDTECH\ForcaVendas\Backups",
    [int]$RetentionDays = 14,
    [switch]$SkipPgDump
)

$ErrorActionPreference = "Stop"
if ([string]::IsNullOrWhiteSpace($WorkspaceDir)) {
    $WorkspaceDir = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
}
$timestamp = Get-Date -Format "yyyyMMdd_HHmmss"
$destDir = Join-Path $BackupRoot $timestamp
New-Item -ItemType Directory -Force -Path $destDir | Out-Null

Write-Host "[WDTECH Backup] Iniciando backup em: $destDir"

# 1. Carrega .env.local no processo sem exibir credenciais
$envFile = Join-Path $WorkspaceDir ".env.local"
if (Test-Path $envFile) {
    Get-Content $envFile | Where-Object { $_ -and -not $_.StartsWith("#") } | ForEach-Object {
        $parts = $_ -split "=", 2
        if ($parts.Length -eq 2) {
            [Environment]::SetEnvironmentVariable($parts[0].Trim(), $parts[1].Trim(), "Process")
        }
    }
    Copy-Item $envFile (Join-Path $destDir "config_env.local.bak") -Force
}

# 2. Backup do código-fonte (excluindo artefatos pesados e .git)
$srcZip = Join-Path $destDir "source_code.zip"
$staging = Join-Path $env:TEMP "wdtech_src_$timestamp"
New-Item -ItemType Directory -Force -Path $staging | Out-Null
$robocopyArgs = @(
    $WorkspaceDir, $staging, "/E",
    "/XD", "node_modules", "bin", "obj", ".git", "dist", "local-data", "logs",
    "/XF", "*.dump", "*.backup", "*.db", "*.db-shm", "*.db-wal", ".env.local",
    "/NFL", "/NDL", "/NJH", "/NJS", "/NC", "/NS"
)
& robocopy @robocopyArgs | Out-Null
Compress-Archive -Path "$staging\*" -DestinationPath $srcZip -Force
Remove-Item $staging -Recurse -Force

# 3. Backup do banco operacional local SQLite
$localDb = Join-Path $WorkspaceDir "backend\WdtechForcaVendas.Api\local-data\wdtech_local.db"
if (Test-Path $localDb) {
    Copy-Item $localDb (Join-Path $destDir "wdtech_local.db") -Force
}

# 4. Backup dos logs (leitura compartilhada para suportar arquivos abertos pelo Serilog)
$logsDir = Join-Path $WorkspaceDir "logs"
if (Test-Path $logsDir) {
    $logsStage = Join-Path $env:TEMP "wdtech_logs_$timestamp"
    New-Item -ItemType Directory -Force -Path $logsStage | Out-Null
    Get-ChildItem $logsDir -File | ForEach-Object {
        $inStream = [System.IO.File]::Open($_.FullName, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::ReadWrite)
        try {
            $outPath = Join-Path $logsStage $_.Name
            $outStream = [System.IO.File]::Create($outPath)
            try { $inStream.CopyTo($outStream) } finally { $outStream.Dispose() }
        } finally { $inStream.Dispose() }
    }
    if ((Get-ChildItem $logsStage -File).Count -gt 0) {
        $logsZip = Join-Path $destDir "logs.zip"
        Compress-Archive -Path "$logsStage\*" -DestinationPath $logsZip -Force
    }
    Remove-Item $logsStage -Recurse -Force
}

# 5. Backup do banco PostgreSQL ANSG via pg_dump (formato custom comprimido)
if (-not $SkipPgDump) {
    $pgDump = Get-ChildItem "C:\Program Files\PostgreSQL\*\bin\pg_dump.exe" -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($pgDump) {
        $dumpFile = Join-Path $destDir "ansg_$timestamp.dump"
        Write-Host "[WDTECH Backup] Executando pg_dump do banco ANSG..."
        & $pgDump.FullName -Fc -f $dumpFile
        if ($LASTEXITCODE -ne 0) {
            throw "pg_dump retornou código de erro $LASTEXITCODE"
        }
    } else {
        Write-Warning "[WDTECH Backup] pg_dump.exe não localizado em C:\Program Files\PostgreSQL."
    }
}

# 6. Manifesto de integridade SHA-256
$manifestPath = Join-Path $destDir "SHA256SUMS.txt"
Get-ChildItem $destDir -File | Where-Object { $_.Name -ne "SHA256SUMS.txt" } | ForEach-Object {
    $hash = (Get-FileHash -Path $_.FullName -Algorithm SHA256).Hash
    "$hash  $($_.Name)"
} | Set-Content -Path $manifestPath -Encoding UTF8

# 7. Retenção automática
$cutoff = (Get-Date).AddDays(-$RetentionDays)
Get-ChildItem $BackupRoot -Directory | Where-Object { $_.CreationTime -lt $cutoff } | ForEach-Object {
    Write-Host "[WDTECH Backup] Removendo backup expirado: $($_.FullName)"
    Remove-Item $_.FullName -Recurse -Force
}

Write-Host "[WDTECH Backup] Concluído com sucesso em: $destDir"
