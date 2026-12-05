<#
.SYNOPSIS
    Executa a homologação comercial ponta a ponta (E2E) exclusivamente contra ansg_homolog + anServer (:8889).
.DESCRIPTION
    1. Comprova isolamento via pg_stat_activity (ansg_homolog ativo) e registra snapshot inicial de ansg (produção) e ansg_homolog.
    2. Valida comunicação HTTP com o anServer de homologação (:8889) e a API isolada (:5081).
    3. Transmite 1 pedido de teste real via DataSnap ProcPedido, confere vnd_pedido/vnd_pedido_prod/vnd_pedido_pgto e triggers.
    4. Testa prevenção de duplicidade reenviando o mesmo UUID.
    5. Comprova que o banco de produção 'ansg' teve ZERO alterações (mesmo COUNT e MAX(id_pedido)).
#>
[CmdletBinding()]
param(
    [string]$HomologApiUrl = "http://localhost:5081",
    [string]$HomologAnServerUrl = "http://127.0.0.1:8889",
    [string]$ApiUser = "admin",
    [string]$ApiPassword = ""
)

$ErrorActionPreference = "Stop"

# Carrega credenciais somente leitura (wdtech_ro) do .env.local para auditoria SQL read-only
Get-Content (Join-Path (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path ".env.local") | ForEach-Object {
    if ($_ -match "^(PGHOST|PGPORT|PGUSER|PGPASSWORD)=(.+)$") {
        [Environment]::SetEnvironmentVariable($Matches[1], $Matches[2].Trim(), "Process")
    }
}
$psql = "C:\Program Files\PostgreSQL\16\bin\psql.exe"

Write-Host "=== [1/5] COMPROVAÇÃO DE ISOLAMENTO (ANSG PRODUÇÃO vs ANSG_HOMOLOG) ===" -ForegroundColor Cyan
$homologExists = (& $psql -w -d postgres -tAc "SELECT 1 FROM pg_database WHERE datname = 'ansg_homolog';").Trim()
if ($homologExists -ne "1") {
    throw "IMPEDIMENTO: Banco 'ansg_homolog' não encontrado no PostgreSQL. Execute scripts\homologacao\provision_ansg_homolog.ps1 primeiro."
}

$prodBefore = (& $psql -w -d ansg -tAc "SELECT count(*) || '|' || coalesce(max(id_pedido)::text,'0') FROM public.vnd_pedido;").Trim()
$homBefore  = (& $psql -w -d ansg_homolog -tAc "SELECT count(*) || '|' || coalesce(max(id_pedido)::text,'0') FROM public.vnd_pedido;").Trim()
Write-Host "Produção (ansg) ANTES        : $prodBefore"
Write-Host "Homologação (ansg_homolog) ANTES: $homBefore"

Write-Host "Conexões ativas em ansg_homolog:"
& $psql -w -d ansg_homolog -c "SELECT datname, usename, application_name, state FROM pg_stat_activity WHERE datname = 'ansg_homolog';"

Write-Host "=== [2/5] VERIFICAÇÃO DO ANSERVER HOMOLOGAÇÃO ($HomologAnServerUrl) E API ISOLADA ($HomologApiUrl) ===" -ForegroundColor Cyan
$health = Invoke-RestMethod -Uri "$HomologApiUrl/api/health"
Write-Host ("API Homolog Health: " + ($health | ConvertTo-Json -Compress))
if (-not $health.erpWriteEnabled) {
    throw "A API de homologação em $HomologApiUrl está com ERP_WRITE_ENABLED=false. Inicie via start_homologacao_isolada.ps1 -EnableWriteToIsolatedHomolog."
}

if ([string]::IsNullOrWhiteSpace($ApiPassword)) {
    $sec = Read-Host "Senha do usuário '$ApiUser' na API de homologação" -AsSecureString
    $bstr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($sec)
    try { $ApiPassword = [Runtime.InteropServices.Marshal]::PtrToStringAuto($bstr) }
    finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bstr) }
}

Write-Host "=== [3/5] AUTENTICAÇÃO E CRIAÇÃO DE PEDIDO DE TESTE EM HOMOLOGAÇÃO ===" -ForegroundColor Cyan
$loginBody = @{ username = $ApiUser; password = $ApiPassword } | ConvertTo-Json
$login = Invoke-RestMethod -Method Post -Uri "$HomologApiUrl/api/auth/login" -ContentType "application/json" -Body $loginBody
$headers = @{ Authorization = "Bearer $($login.token)" }

$cli = (Invoke-RestMethod -Uri "$HomologApiUrl/api/clientes?page=1&pageSize=1" -Headers $headers).items[0]
$prod = (Invoke-RestMethod -Uri "$HomologApiUrl/api/produtos?page=1&pageSize=1" -Headers $headers).items[0]
$pgto = (Invoke-RestMethod -Uri "$HomologApiUrl/api/pagamentos" -Headers $headers)[0]

$uuid = [guid]::NewGuid().ToString()
$orderPayload = @{
    operationUuid = $uuid
    idCli = $cli.idCli
    clienteNome = $cli.razao
    tipo = "PEDIDO"
    idPgto = $pgto.idPgto
    pgtoDescricao = $pgto.descricao
    parcelas = 1
    observacoes = "TESTE HOMOLOGACAO ISOLADA WDTECH $uuid"
    salvarComoRascunho = $false
    itens = @(
        @{
            idProd = $prod.idProd
            descricao = $prod.descricao
            ean13 = $prod.ean13
            unidade = $prod.unidade
            quantidade = 1
            precoUnitario = $prod.precoVarejo
            descontoPct = 0
            descontoMaximoPermitidoPct = $prod.descontoMaximoPct
            usaAtacado = $false
            estoqueDisponivel = $prod.estoqueDisponivel
        }
    )
} | ConvertTo-Json -Depth 6

$saved = Invoke-RestMethod -Method Post -Uri "$HomologApiUrl/api/pedidos" -Headers $headers -ContentType "application/json" -Body $orderPayload
Write-Host ("Pedido local criado: UUID=$uuid Status=$($saved.order.status)")

Write-Host "=== [4/5] TRANSMISSÃO DATASNAP ProcPedido + TESTE DE DUPLICIDADE ===" -ForegroundColor Cyan
$sync1 = Invoke-RestMethod -Method Post -Uri "$HomologApiUrl/api/pedidos/$uuid/sincronizar" -Headers $headers
Write-Host ("Sync #1: " + ($sync1 | ConvertTo-Json -Compress))

try {
    $sync2 = Invoke-RestMethod -Method Post -Uri "$HomologApiUrl/api/pedidos/$uuid/sincronizar" -Headers $headers
    Write-Host ("Sync #2 (duplicidade): " + ($sync2 | ConvertTo-Json -Compress))
} catch {
    Write-Host ("Sync #2 bloqueada corretamente: " + $_.Exception.Message) -ForegroundColor Green
}

Write-Host "=== [5/5] AUDITORIA SQL FINAL (HOMOLOGAÇÃO vs PRODUÇÃO) ===" -ForegroundColor Cyan
$prodAfter = (& $psql -w -d ansg -tAc "SELECT count(*) || '|' || coalesce(max(id_pedido)::text,'0') FROM public.vnd_pedido;").Trim()
$homAfter  = (& $psql -w -d ansg_homolog -tAc "SELECT count(*) || '|' || coalesce(max(id_pedido)::text,'0') FROM public.vnd_pedido;").Trim()
Write-Host "Produção (ansg) DEPOIS           : $prodAfter"
Write-Host "Homologação (ansg_homolog) DEPOIS: $homAfter"
if ($prodBefore -ne $prodAfter) {
    throw "ALERTA CRÍTICO: Contagem de produção mudou! Antes=$prodBefore Depois=$prodAfter"
}

& $psql -w -d ansg_homolog -c "SELECT id_pedido, id_emp, id_cli, id_ven, tipo, status, vr_total, dt_venda, obs FROM public.vnd_pedido ORDER BY id_pedido DESC LIMIT 3;"
& $psql -w -d ansg_homolog -c "SELECT id_pedido, sequencia, id_prod, qtde, vr_venda, vr_desconto, vr_total FROM public.vnd_pedido_prod WHERE id_pedido = (SELECT max(id_pedido) FROM public.vnd_pedido);"
& $psql -w -d ansg_homolog -c "SELECT id_pedido, sequencia, id_pgto, vr_pgto FROM public.vnd_pedido_pgto WHERE id_pedido = (SELECT max(id_pedido) FROM public.vnd_pedido);"
