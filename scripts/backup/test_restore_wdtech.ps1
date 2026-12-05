<#
.SYNOPSIS
    Teste automatizado de integridade, descriptografia AES-256 e restauração de backup WDTECH.
#>
[CmdletBinding()]
param(
    [string]$InstallRoot = "C:\WDTECH\ForcaVendas",
    [string]$BackupRoot = "C:\WDTECH\ForcaVendas\Backups",
    [string]$BackupDir
)

$ErrorActionPreference = "Stop"

if (-not $BackupDir) {
    $latest = Get-ChildItem $BackupRoot -Directory | Sort-Object Name -Descending | Select-Object -First 1
    if (-not $latest) { throw "Nenhum backup encontrado em $BackupRoot." }
    $BackupDir = $latest.FullName
}

Write-Host "[WDTECH Restore Test] Validando backup: $BackupDir"

# 1. Verificação SHA-256
$manifest = Join-Path $BackupDir "SHA256SUMS.txt"
if (-not (Test-Path $manifest)) { throw "Manifesto SHA256SUMS.txt não encontrado." }

$checked = 0
foreach ($line in Get-Content $manifest) {
    if ([string]::IsNullOrWhiteSpace($line)) { continue }
    $parts = $line -split "\s+", 2
    $expected = $parts[0].Trim()
    $fileName = $parts[1].Trim()
    $fullPath = Join-Path $BackupDir $fileName
    if (-not (Test-Path $fullPath)) { throw "Arquivo ausente no backup: $fileName" }
    $actual = (Get-FileHash -Path $fullPath -Algorithm SHA256).Hash
    if ($actual -ne $expected) { throw "Falha de integridade SHA-256 em $fileName" }
    $checked++
}
Write-Host "[WDTECH Restore Test] SHA-256 OK ($checked arquivo(s) validados)."

# 2. Descriptografia AES-256 e extração em pasta temporária
$encFile = Get-ChildItem $BackupDir -Filter "*.enc" | Select-Object -First 1
if (-not $encFile) { throw "Arquivo criptografado (.enc) não encontrado em $BackupDir." }

$keyFile = Join-Path $InstallRoot "Keys\backup_aes256.key"
if (-not (Test-Path $keyFile)) { throw "Chave AES-256 não encontrada em $keyFile." }
$keyBytes = [System.IO.File]::ReadAllBytes($keyFile)

$tmpZip = Join-Path $env:TEMP ("wdtech_dec_" + (Get-Date -Format "yyyyMMdd_HHmmss") + ".zip")
$tmpRestore = Join-Path $env:TEMP ("wdtech_restore_test_" + (Get-Date -Format "yyyyMMdd_HHmmss"))

try {
    $inFs = [System.IO.File]::OpenRead($encFile.FullName)
    try {
        $iv = New-Object byte[] 16
        $read = $inFs.Read($iv, 0, 16)
        if ($read -ne 16) { throw "IV AES inválido no arquivo de backup." }

        $aes = [System.Security.Cryptography.Aes]::Create()
        $aes.KeySize = 256
        $aes.Key = $keyBytes
        $aes.IV = $iv
        $aes.Mode = [System.Security.Cryptography.CipherMode]::CBC
        $aes.Padding = [System.Security.Cryptography.PaddingMode]::PKCS7
        try {
            $crypto = New-Object System.Security.Cryptography.CryptoStream($inFs, $aes.CreateDecryptor(), [System.Security.Cryptography.CryptoStreamMode]::Read)
            try {
                $outFs = [System.IO.File]::Create($tmpZip)
                try { $crypto.CopyTo($outFs) } finally { $outFs.Dispose() }
            } finally { $crypto.Dispose() }
        } finally { $aes.Dispose() }
    } finally { $inFs.Dispose() }

    Expand-Archive -Path $tmpZip -DestinationPath $tmpRestore -Force
    $fileCount = (Get-ChildItem $tmpRestore -Recurse -File).Count
    $hasLocalDb = Test-Path (Join-Path $tmpRestore "wdtech_local.db")
    Write-Host "[WDTECH Restore Test] Descriptografia AES-256 OK | Arquivos restaurados: $fileCount | SQLite preservado: $hasLocalDb"

    $dump = Get-ChildItem $tmpRestore -Filter "*.dump" | Select-Object -First 1
    if ($dump) {
        $pgRestore = Get-ChildItem "C:\Program Files\PostgreSQL\*\bin\pg_restore.exe" -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($pgRestore) {
            $toc = & $pgRestore.FullName --list $dump.FullName
            if ($LASTEXITCODE -ne 0) { throw "pg_restore --list falhou." }
            Write-Host "[WDTECH Restore Test] Dump PostgreSQL íntegro ($($toc.Count) entradas)."
        }
    }
}
finally {
    Remove-Item $tmpZip -Force -ErrorAction SilentlyContinue
    Remove-Item $tmpRestore -Recurse -Force -ErrorAction SilentlyContinue
}

Write-Host "[WDTECH Restore Test] APROVADO — Backup criptografado íntegro e restauração validada."
