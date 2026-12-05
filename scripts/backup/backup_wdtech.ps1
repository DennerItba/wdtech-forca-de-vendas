<#
.SYNOPSIS
    Backup diário automatizado e criptografado (AES-256-CBC) do WDTECH Força de Vendas.
.DESCRIPTION
    - Diretório principal: C:\WDTECH\ForcaVendas\Backups
    - Retenção padrão: 30 dias
    - Preserva banco operacional (pedidos pendentes e estados resultado_desconhecido), configurações, código e logs
    - Criptografa o pacote com AES-256 usando chave local em C:\WDTECH\ForcaVendas\Keys\backup_aes256.key (fora do Git)
    - Gera manifesto SHA-256 para verificação de integridade
#>
[CmdletBinding()]
param(
    [string]$WorkspaceDir = "",
    [string]$InstallRoot = "C:\WDTECH\ForcaVendas",
    [string]$BackupRoot = "C:\WDTECH\ForcaVendas\Backups",
    [int]$RetentionDays = 30,
    [switch]$SkipPgDump
)

$ErrorActionPreference = "Stop"
if ([string]::IsNullOrWhiteSpace($WorkspaceDir)) {
    $WorkspaceDir = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
}

$timestamp = Get-Date -Format "yyyyMMdd_HHmmss"
$destDir = Join-Path $BackupRoot $timestamp
$keysDir = Join-Path $InstallRoot "Keys"
New-Item -ItemType Directory -Force -Path $destDir, $keysDir | Out-Null

# 1. Garante chave AES-256 local fora do repositório
$keyFile = Join-Path $keysDir "backup_aes256.key"
if (-not (Test-Path $keyFile)) {
    $keyBytes = New-Object byte[] 32
    [System.Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($keyBytes)
    [System.IO.File]::WriteAllBytes($keyFile, $keyBytes)
} else {
    $keyBytes = [System.IO.File]::ReadAllBytes($keyFile)
}

Write-Host "[WDTECH Backup] Iniciando backup criptografado (AES-256) em: $destDir"

$stageRoot = Join-Path $env:TEMP "wdtech_bkp_stage_$timestamp"
New-Item -ItemType Directory -Force -Path $stageRoot | Out-Null

try {
    # 2. Carrega .env.local e inclui no pacote criptografado
    $envCandidates = @(
        (Join-Path $InstallRoot "Config\.env.local"),
        (Join-Path $WorkspaceDir ".env.local")
    )
    foreach ($ef in $envCandidates) {
        if (Test-Path $ef) {
            Get-Content $ef | Where-Object { $_ -and -not $_.StartsWith("#") } | ForEach-Object {
                $parts = $_ -split "=", 2
                if ($parts.Length -eq 2) {
                    [Environment]::SetEnvironmentVariable($parts[0].Trim(), $parts[1].Trim(), "Process")
                }
            }
            Copy-Item $ef (Join-Path $stageRoot "config_env.local.bak") -Force
            break
        }
    }

    # 3. Backup do código-fonte (excluindo artefatos pesados, .git e referências)
    $srcStage = Join-Path $stageRoot "source"
    New-Item -ItemType Directory -Force -Path $srcStage | Out-Null
    $robocopyArgs = @(
        $WorkspaceDir, $srcStage, "/E",
        "/XD", "node_modules", "bin", "obj", ".git", "dist", "local-data", "logs", "Referencia", "Referencias",
        "/XF", "*.dump", "*.backup", "*.db", "*.db-shm", "*.db-wal", ".env.local", "*.apk", "*.rar",
        "/NFL", "/NDL", "/NJH", "/NJS", "/NC", "/NS"
    )
    & robocopy @robocopyArgs | Out-Null

    # 4. Backup do banco operacional SQLite (preserva pedidos pendentes e estados de reconciliação)
    $dbCandidates = @(
        (Join-Path $InstallRoot "Data\wdtech_local.db"),
        (Join-Path $WorkspaceDir "backend\WdtechForcaVendas.Api\local-data\wdtech_local.db")
    )
    foreach ($dbPath in $dbCandidates) {
        if (Test-Path $dbPath) {
            $inStream = [System.IO.File]::Open($dbPath, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::ReadWrite)
            try {
                $outStream = [System.IO.File]::Create((Join-Path $stageRoot "wdtech_local.db"))
                try { $inStream.CopyTo($outStream) } finally { $outStream.Dispose() }
            } finally { $inStream.Dispose() }
            break
        }
    }

    # 5. Backup das chaves runtime locais (se existirem)
    foreach ($kf in @(
        (Join-Path $InstallRoot "Data\wdtech_runtime_keys.json"),
        (Join-Path $WorkspaceDir "backend\WdtechForcaVendas.Api\local-data\wdtech_runtime_keys.json")
    )) {
        if (Test-Path $kf) {
            Copy-Item $kf (Join-Path $stageRoot "wdtech_runtime_keys.json") -Force
            break
        }
    }

    # 6. Backup dos logs (leitura compartilhada)
    $logsStage = Join-Path $stageRoot "logs"
    New-Item -ItemType Directory -Force -Path $logsStage | Out-Null
    foreach ($ld in @((Join-Path $InstallRoot "Logs"), (Join-Path $WorkspaceDir "logs"))) {
        if (Test-Path $ld) {
            Get-ChildItem $ld -File | ForEach-Object {
                $inS = [System.IO.File]::Open($_.FullName, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::ReadWrite)
                try {
                    $outS = [System.IO.File]::Create((Join-Path $logsStage $_.Name))
                    try { $inS.CopyTo($outS) } finally { $outS.Dispose() }
                } finally { $inS.Dispose() }
            }
        }
    }

    # 7. Backup do PostgreSQL ANSG (se não pulado)
    if (-not $SkipPgDump) {
        $pgDump = Get-ChildItem "C:\Program Files\PostgreSQL\*\bin\pg_dump.exe" -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($pgDump) {
            $dumpFile = Join-Path $stageRoot "ansg_$timestamp.dump"
            Write-Host "[WDTECH Backup] Executando pg_dump do banco ANSG..."
            & $pgDump.FullName -Fc -f $dumpFile
            if ($LASTEXITCODE -ne 0) { throw "pg_dump retornou erro $LASTEXITCODE" }
        }
    }

    # 8. Compacta em ZIP temporário e criptografa com AES-256-CBC (IV aleatório prefixado)
    $plainZip = Join-Path $env:TEMP "wdtech_plain_$timestamp.zip"
    Compress-Archive -Path "$stageRoot\*" -DestinationPath $plainZip -Force

    $encFile = Join-Path $destDir "wdtech_backup_$timestamp.enc"
    $aes = [System.Security.Cryptography.Aes]::Create()
    $aes.KeySize = 256
    $aes.Key = $keyBytes
    $aes.GenerateIV()
    $aes.Mode = [System.Security.Cryptography.CipherMode]::CBC
    $aes.Padding = [System.Security.Cryptography.PaddingMode]::PKCS7

    try {
        $outFs = [System.IO.File]::Create($encFile)
        try {
            $outFs.Write($aes.IV, 0, $aes.IV.Length)
            $crypto = New-Object System.Security.Cryptography.CryptoStream($outFs, $aes.CreateEncryptor(), [System.Security.Cryptography.CryptoStreamMode]::Write)
            try {
                $inFs = [System.IO.File]::OpenRead($plainZip)
                try { $inFs.CopyTo($crypto) } finally { $inFs.Dispose() }
            } finally { $crypto.Dispose() }
        } finally { $outFs.Dispose() }
    } finally {
        $aes.Dispose()
        Remove-Item $plainZip -Force -ErrorAction SilentlyContinue
    }
}
finally {
    Remove-Item $stageRoot -Recurse -Force -ErrorAction SilentlyContinue
}

# 9. Manifesto SHA-256
$manifestPath = Join-Path $destDir "SHA256SUMS.txt"
Get-ChildItem $destDir -File | Where-Object { $_.Name -ne "SHA256SUMS.txt" } | ForEach-Object {
    $hash = (Get-FileHash -Path $_.FullName -Algorithm SHA256).Hash
    "$hash  $($_.Name)"
} | Set-Content -Path $manifestPath -Encoding UTF8

# 10. Retenção automática (30 dias)
$cutoff = (Get-Date).AddDays(-$RetentionDays)
Get-ChildItem $BackupRoot -Directory | Where-Object { $_.CreationTime -lt $cutoff } | ForEach-Object {
    Write-Host "[WDTECH Backup] Removendo backup expirado (> $RetentionDays dias): $($_.FullName)"
    Remove-Item $_.FullName -Recurse -Force
}

Write-Host "[WDTECH Backup] Concluído e criptografado (AES-256) com sucesso em: $destDir"
