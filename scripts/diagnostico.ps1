param(
 [string]$Servidor = 'localhost',
 [int]$Porta = 5432,
 [string]$Banco = 'ansg',
 [string]$Usuario = 'postgres',
 [string]$PgDump = 'C:\Program Files\PostgreSQL\17\bin\pg_dump.exe',
 [string]$Destino = 'C:\WDTECH\ForcaVendas\Diagnosticos'
)
$ErrorActionPreference = 'Stop'
if (-not (Test-Path $PgDump)) { throw 'Informe o caminho de pg_dump.exe compatível com o servidor.' }
New-Item -ItemType Directory -Force -Path $Destino | Out-Null
$arquivo = Join-Path $Destino ("esquema-" + (Get-Date -Format 'yyyyMMdd-HHmmss') + ".sql")
& $PgDump --host=$Servidor --port=$Porta --username=$Usuario --dbname=$Banco --password --schema-only --no-owner --no-privileges --file=$arquivo
if ($LASTEXITCODE -ne 0) { Remove-Item $arquivo -ErrorAction SilentlyContinue; throw 'Falha no diagnóstico.' }
Write-Host "Esquema salvo localmente em $arquivo. Revise antes de compartilhar."
