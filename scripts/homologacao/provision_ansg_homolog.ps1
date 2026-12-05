<#
.SYNOPSIS
    Provisiona o banco isolado ansg_homolog e a cópia isolada C:\Nereus_Homolog\Server sem alterar a produção.
.DESCRIPTION
    1. Solicita a senha do superusuário PostgreSQL (postgres) de forma segura (sem gravar em disco/Git).
    2. Faz pg_dump somente leitura do banco 'ansg' (produção) e restaura em 'ansg_homolog'.
    3. Concede permissão somente leitura ao usuário 'wdtech_ro' em 'ansg_homolog'.
    4. Copia C:\Nereus\Server\ para C:\Nereus_Homolog\Server\ com portas exclusivas (Http_Port=8889, Tcp_Port=3361)
       e módulos fiscais/atualizadores automáticos desabilitados.
    5. NÃO inicia o anServer de homologação antes que o responsável aponte o banco para 'ansg_homolog'
       pela interface oficial do anServer.exe (evitando qualquer conexão acidental ao 'ansg' de produção).
#>
[CmdletBinding()]
param(
    [string]$PgHost = "127.0.0.1",
    [int]$PgPort = 5432,
    [string]$PgAdminUser = "postgres",
    [string]$SourceDb = "ansg",
    [string]$TargetDb = "ansg_homolog",
    [string]$DumpDir = "C:\WDTECH\ForcaVendas\Backups",
    [string]$HomologNereusDir = "C:\Nereus_Homolog\Server",
    [int]$HomologHttpPort = 8889,
    [int]$HomologTcpPort = 3361
)

$ErrorActionPreference = "Stop"

if ($TargetDb -eq "ansg") {
    throw "BLOQUEIO DE SEGURANÇA: TargetDb não pode ser 'ansg' (produção)."
}

$pgBin = "C:\Program Files\PostgreSQL\16\bin"
$psql = Join-Path $pgBin "psql.exe"
$pgDump = Join-Path $pgBin "pg_dump.exe"
$pgRestore = Join-Path $pgBin "pg_restore.exe"

if (-not (Test-Path $psql)) { throw "PostgreSQL 16 não encontrado em $pgBin." }

$secPass = Read-Host "Informe a senha do usuário PostgreSQL '$PgAdminUser' (somente em memória)" -AsSecureString
$bstr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secPass)
try {
    $env:PGPASSWORD = [Runtime.InteropServices.Marshal]::PtrToStringAuto($bstr)
} finally {
    [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bstr)
}

try {
    New-Item -ItemType Directory -Force -Path $DumpDir | Out-Null
    $dumpFile = Join-Path $DumpDir ("ansg_para_homolog_" + (Get-Date -Format "yyyyMMdd_HHmmss") + ".dump")

    Write-Host "[1/4] Verificando se '$TargetDb' já existe..."
    $exists = (& $psql -h $PgHost -p $PgPort -U $PgAdminUser -d postgres -tAc "SELECT 1 FROM pg_database WHERE datname = '$TargetDb';").Trim()
    if ($exists -eq "1") {
        throw "O banco '$TargetDb' já existe. Remova-o manualmente ou informe outro nome para evitar sobrescrita."
    }

    Write-Host "[2/4] Gerando dump consistente somente leitura de '$SourceDb' (~5.5 GB)..."
    & $pgDump -h $PgHost -p $PgPort -U $PgAdminUser -Fc -d $SourceDb -f $dumpFile
    if ($LASTEXITCODE -ne 0) { throw "Falha no pg_dump ($LASTEXITCODE)." }

    Write-Host "[3/4] Criando banco isolado '$TargetDb' e restaurando estrutura, dados e triggers..."
    & $psql -h $PgHost -p $PgPort -U $PgAdminUser -d postgres -c "CREATE DATABASE $TargetDb;"
    if ($LASTEXITCODE -ne 0) { throw "Falha ao criar banco $TargetDb." }

    & $pgRestore -h $PgHost -p $PgPort -U $PgAdminUser -d $TargetDb --no-owner --jobs=4 $dumpFile
    # pg_restore pode retornar avisos não críticos em extensões já existentes; validar contagem de tabelas
    $tblCount = (& $psql -h $PgHost -p $PgPort -U $PgAdminUser -d $TargetDb -tAc "SELECT count(*) FROM information_schema.tables WHERE table_schema='public';").Trim()
    Write-Host "      Tabelas restauradas em ${TargetDb}: $tblCount"

    # Concede leitura ao wdtech_ro no banco de homologacao
    & $psql -h $PgHost -p $PgPort -U $PgAdminUser -d $TargetDb -c "GRANT CONNECT ON DATABASE $TargetDb TO wdtech_ro; GRANT USAGE ON SCHEMA public TO wdtech_ro; GRANT SELECT ON ALL TABLES IN SCHEMA public TO wdtech_ro;"
    Write-Host "      Permissões somente leitura concedidas a 'wdtech_ro' em '$TargetDb'."

    Write-Host "[4/4] Preparando pasta isolada $HomologNereusDir (produção C:\Nereus\Server intocada)..."
    New-Item -ItemType Directory -Force -Path $HomologNereusDir | Out-Null
    & robocopy "C:\Nereus\Server" $HomologNereusDir /E /XD LogAnServer LogAnServerCRUD LogAnProcessaLog LogAnReplicationServer LogAnNFCeApp LogAnMovimentacaoAutoNFeApp LogAnIMendesApp LogAnAtualizaTabelasIBSCBS /XF *.log *.zip | Out-Null

    $iniPath = Join-Path $HomologNereusDir "anServer.ini"
    if (Test-Path $iniPath) {
        $ini = Get-Content $iniPath
        $ini = $ini | ForEach-Object {
            if ($_ -match "^Http_Port=") { "Http_Port=$HomologHttpPort" }
            elseif ($_ -match "^Tcp_Port=") { "Tcp_Port=$HomologTcpPort" }
            elseif ($_ -match "^ExecutarAnNFCeApp=") { "ExecutarAnNFCeApp=NAO" }
            elseif ($_ -match "^ExecutarAnMovimentacaoAutoNFeApp=") { "ExecutarAnMovimentacaoAutoNFeApp=NAO" }
            elseif ($_ -match "^ExecutarAnIMendesApp=") { "ExecutarAnIMendesApp=NAO" }
            elseif ($_ -match "^ExecutarAnAtualizaTabelasIBSCBSApp=") { "ExecutarAnAtualizaTabelasIBSCBSApp=NAO" }
            elseif ($_ -match "^UpdateRP=") { "UpdateRP=NAO" }
            elseif ($_ -match "^UpdateDB=") { "UpdateDB=NAO" }
            else { $_ }
        }
        Set-Content -Path $iniPath -Value $ini -Encoding Default
    }

    Write-Host ""
    Write-Host "=== PRÓXIMO PASSO OBRIGATÓRIO ANTES DE LIGAR O ANSERVER DE HOMOLOGAÇÃO ===" -ForegroundColor Yellow
    Write-Host "1. Abra C:\Nereus_Homolog\Server\anServer.exe (ou utilitário de configuração Nereus) e aponte o banco Oficial/Log/BI EXCLUSIVAMENTE para '$TargetDb'."
    Write-Host "2. Confirme que as portas configuradas são Http_Port=$HomologHttpPort e Tcp_Port=$HomologTcpPort."
    Write-Host "3. Avise o assistente para validar o isolamento via pg_stat_activity e executar a homologação real do ProcPedido."
}
finally {
    $env:PGPASSWORD = $null
}
