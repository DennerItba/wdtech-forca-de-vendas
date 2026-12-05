<#
.SYNOPSIS
    Teste automatizado de integridade e restauração de backup WDTECH.
.DESCRIPTION
    Valida os hashes SHA-256 do backup mais recente em C:\WDTECH\ForcaVendas\Backups,
    verifica a integridade do ZIP do código-fonte e, quando presente, valida o dump
    PostgreSQL via pg_restore --list sem sobrescrever o banco de produção.
#>
[CmdletBinding()]
param(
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

# 2. Teste de extração do código-fonte em pasta temporária
$srcZip = Join-Path $BackupDir "source_code.zip"
if (Test-Path $srcZip) {
    $tmpRestore = Join-Path $env:TEMP ("wdtech_restore_test_" + (Get-Date -Format "yyyyMMdd_HHmmss"))
    Expand-Archive -Path $srcZip -DestinationPath $tmpRestore -Force
    $fileCount = (Get-ChildItem $tmpRestore -Recurse -File).Count
    Remove-Item $tmpRestore -Recurse -Force
    Write-Host "[WDTECH Restore Test] Restauração de código-fonte validada ($fileCount arquivos extraídos)."
}

# 3. Verificação estrutural do dump PostgreSQL (sem gravar em produção)
$dump = Get-ChildItem $BackupDir -Filter "*.dump" | Select-Object -First 1
if ($dump) {
    $pgRestore = Get-ChildItem "C:\Program Files\PostgreSQL\*\bin\pg_restore.exe" -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($pgRestore) {
        $toc = & $pgRestore.FullName --list $dump.FullName
        if ($LASTEXITCODE -ne 0) { throw "pg_restore --list falhou para $($dump.Name)" }
        Write-Host "[WDTECH Restore Test] Dump PostgreSQL íntegro ($($toc.Count) entradas no catálogo)."
    }
}

Write-Host "[WDTECH Restore Test] APROVADO — Backup íntegro e pronto para restauração."
