# Diagnostico somente leitura: nao coleta usuarios, senhas, hashes ou dados de clientes.
[CmdletBinding()]
param(
    [string]$PgHost = '127.0.0.1',
    [ValidateRange(1,65535)][int]$PgPort = 5432,
    [string]$PgDatabase = 'ansg',
    [string]$PgUser = 'postgres',
    [string]$ReportDirectory = 'D:\WDTECH forca de venda\Diagnosticos'
)
$ErrorActionPreference = 'Stop'
$psqlCmd = Get-Command psql.exe -ErrorAction SilentlyContinue | Select-Object -First 1
if ($psqlCmd) { $psql = $psqlCmd.Source }
else {
    $found = Get-ChildItem 'C:\Program Files\PostgreSQL\*\bin\psql.exe' -File -ErrorAction SilentlyContinue |
        Sort-Object { if ($_.FullName -match 'PostgreSQL\\(\d+)\\') { [int]$Matches[1] } else { 0 } } -Descending | Select-Object -First 1
    if (-not $found) { throw 'psql.exe nao encontrado. Informe o caminho do PostgreSQL ao suporte.' }
    $psql = $found.FullName
}
New-Item -ItemType Directory -Force -Path $ReportDirectory | Out-Null
$report = Join-Path $ReportDirectory ('login_nereus_' + (Get-Date -Format 'yyyyMMdd_HHmmss') + '.txt')
$sql = @'
\pset pager off
\pset footer off
BEGIN TRANSACTION READ ONLY;
SET LOCAL statement_timeout = '15s';
\qecho === 1. BANCO E VERSAO ===
SELECT current_database() AS banco, current_setting('server_version') AS versao;
\qecho === 2. ESTRUTURA DE USUARIOS E RELACIONAMENTOS (SEM REGISTROS) ===
SELECT table_schema, table_name, ordinal_position, column_name, data_type, is_nullable
FROM information_schema.columns
WHERE table_schema NOT IN ('pg_catalog','information_schema')
  AND (table_name ~* '^seg_' OR table_name ~* '(^|_)(usr|usuario|usuarios|login|vendedor)(_|$)')
ORDER BY table_schema, table_name, ordinal_position;
\qecho === 3. CHAVES E RELACIONAMENTOS (SEM REGISTROS) ===
SELECT n.nspname AS esquema, c.relname AS tabela, co.contype AS tipo,
       pg_catalog.pg_get_constraintdef(co.oid, true) AS definicao
FROM pg_catalog.pg_constraint co
JOIN pg_catalog.pg_class c ON c.oid=co.conrelid
JOIN pg_catalog.pg_namespace n ON n.oid=c.relnamespace
WHERE n.nspname NOT IN ('pg_catalog','information_schema')
  AND co.contype IN ('p','u','f')
  AND (c.relname ~* '^seg_' OR c.relname ~* '(^|_)(usr|usuario|usuarios|login)(_|$)')
ORDER BY 1,2,3;
\qecho === 4. ASSINATURAS DE ROTINAS CANDIDATAS (NAO EXECUTADAS) ===
SELECT n.nspname AS esquema, p.proname AS rotina,
       pg_catalog.pg_get_function_identity_arguments(p.oid) AS argumentos,
       pg_catalog.pg_get_function_result(p.oid) AS retorno,
       l.lanname AS linguagem
FROM pg_catalog.pg_proc p
JOIN pg_catalog.pg_namespace n ON n.oid=p.pronamespace
JOIN pg_catalog.pg_language l ON l.oid=p.prolang
WHERE n.nspname NOT IN ('pg_catalog','information_schema')
  AND p.prokind IN ('f','p')
  AND (p.proname ~* '(autent|auth|login|logon|senha|password|passwd|usuario|seg_usr|valid.*usr|check.*usr)')
ORDER BY 1,2,3;
\qecho === 5. EXTENSOES RELACIONADAS ===
SELECT extname, extversion FROM pg_catalog.pg_extension
WHERE extname IN ('pgcrypto','uuid-ossp');
ROLLBACK;
\qecho === FIM: NENHUM REGISTRO DE USUARIO CONSULTADO ===
'@
$tmp = Join-Path ([IO.Path]::GetTempPath()) ('wdtech_auth_' + [guid]::NewGuid().ToString('N') + '.sql')
try {
    Set-Content -LiteralPath $tmp -Value $sql -Encoding ASCII
    Write-Host 'Informe a senha do PostgreSQL apenas no prompt local do psql. Ela nao sera incluida no relatorio.' -ForegroundColor Cyan
    & $psql -X -W -h $PgHost -p $PgPort -U $PgUser -d $PgDatabase -v ON_ERROR_STOP=1 -f $tmp -o $report
    if ($LASTEXITCODE -ne 0) { throw "Diagnostico PostgreSQL falhou (codigo $LASTEXITCODE)." }
} finally { Remove-Item -LiteralPath $tmp -Force -ErrorAction SilentlyContinue }
Add-Content -LiteralPath $report -Value "`r`n=== 6. SERVICO WDTECH ==="
$svc = Get-Service WDTECHForcaVendas -ErrorAction SilentlyContinue
if ($svc) { Add-Content -LiteralPath $report -Value ('WDTECHForcaVendas: ' + $svc.Status) }
else { Add-Content -LiteralPath $report -Value 'Servico nao encontrado' }
try {
    $health = Invoke-RestMethod 'http://127.0.0.1:5080/api/health' -TimeoutSec 4
    Add-Content -LiteralPath $report -Value ('API: ' + $health.status)
    Add-Content -LiteralPath $report -Value ('Versao: ' + $health.version)
} catch { Add-Content -LiteralPath $report -Value 'API local nao respondeu' }
$project = 'D:\WDTECH forca de venda\Projeto'
if (Test-Path (Join-Path $project '.git')) {
    Add-Content -LiteralPath $report -Value '=== 7. REVISAO LOCAL ==='
    & git -C $project rev-parse HEAD | Add-Content -LiteralPath $report
    & git -C $project status --short | Add-Content -LiteralPath $report
}
Write-Host "Relatorio concluido: $report" -ForegroundColor Green
Write-Host 'Revise o relatorio antes de enviar. Nao envie senhas, tokens ou backups.'
