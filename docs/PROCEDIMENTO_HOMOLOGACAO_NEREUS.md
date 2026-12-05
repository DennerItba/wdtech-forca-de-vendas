# Procedimento Oficial — Instância Independente de Homologação Nereus

> **Regra obrigatória:** Não modifique os serviços Nereus de produção (`C:\Nereus\Server\anServer.exe` na porta `8888` nem o banco `ansg`). Mantenha `ERP_WRITE_ENABLED=false` em produção.

## 1. Criar banco de dados isolado `ansg_homolog`
```powershell
# 1. Gerar backup consistente do ANSG de produção
$pgDump = "C:\Program Files\PostgreSQL\16\bin\pg_dump.exe"
$pgRestore = "C:\Program Files\PostgreSQL\16\bin\pg_restore.exe"
$psql = "C:\Program Files\PostgreSQL\16\bin\psql.exe"

& $pgDump -U postgres -Fc -d ansg -f "C:\WDTECH\ForcaVendas\Backups\ansg_para_homolog.dump"

# 2. Criar banco isolado e restaurar com todas as triggers preservadas
& $psql -U postgres -c "CREATE DATABASE ansg_homolog;"
& $pgRestore -U postgres -d ansg_homolog "C:\WDTECH\ForcaVendas\Backups\ansg_para_homolog.dump"
```

## 2. Provisionar instância Nereus de homologação isolada (`C:\Nereus_Homolog\`)
1. Copiar `C:\Nereus\Server\` para `C:\Nereus_Homolog\Server\` (sem alterar a pasta de produção).
2. Editar `C:\Nereus_Homolog\Server\anServer.ini`:
   - Alterar `Tcp_Port=3361` e `Http_Port=8889` (portas exclusivas de homologação).
   - Apontar o banco de dados **exclusivamente** para `ansg_homolog` (comprovar que `ansg` de produção não é referenciado).
   - Desabilitar envio fiscal real (`ExecutarAnNFCeApp=NAO`, `ExecutarAnMovimentacaoAutoNFeApp=NAO`).
3. Iniciar `C:\Nereus_Homolog\Server\anServer.exe` e validar escuta na porta `8889`.

## 3. Executar a API WDTECH em modo de homologação isolado
```powershell
powershell -ExecutionPolicy Bypass -File scripts\homologacao\start_homologacao_isolada.ps1 `
  -ApiPort 5081 `
  -HomologPgDatabase "ansg_homolog" `
  -HomologErpUrl "http://127.0.0.1:8889" `
  -EnableWriteToIsolatedHomolog
```

## 4. Roteiro de validação comercial antes de qualquer liberação
1. Enviar pedido (`DAV`) e orçamento (`ORC`) com cliente, vendedor, produto, desconto autorizado e pagamento reais.
2. Conferir registros gravados em `ansg_homolog`: `vnd_pedido`, `vnd_pedido_prod`, `vnd_pedido_pgto` e execução das triggers originais (`trg_vnd_pedido_gerar_log`, `trg_vnd_pedido_mobile_dupli`, `trg_vnd_pedido_verif_status`).
3. Validar confirmação efetiva via `IErpOrderConfirmationLookup`, prevenção de duplicidade, timeout (`resultado_desconhecido`) e reconciliação administrativa.
