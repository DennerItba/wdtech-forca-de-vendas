# WDTECH Força de Vendas — Arquitetura, Segurança e Homologação Nereus

> **Marca:** WDTECH  
> **Produto:** WDTECH Força de Vendas  
> **Slogan:** *A tecnologia em suas mãos.*

## 1. Arquitetura Multiplataforma

- **Frontend (`frontend/`)**: React + TypeScript + Vite + Tailwind CSS + Shadcn UI + TanStack Query + IndexedDB (`idb`) + PWA (`vite-plugin-pwa`) + Capacitor (Android/iOS) + Leitor de código de barras pela câmera (`html5-qrcode`).
  - Em **tablets e desktops**, o catálogo digital e o carrinho persistente operam lado a lado em tela dividida.
  - Em **smartphones**, a navegação utiliza barra inferior adaptativa com indicador de itens no carrinho.
- **Backend (`backend/WdtechForcaVendas.Api/`)**: C# / .NET 10 LTS + ASP.NET Core Web API + Npgsql + SQLite local + Autenticação JWT + RBAC (`Admin`, `Gerente`, `Vendedor`) + Swagger/OpenAPI + Serilog + suporte nativo a **Serviço Windows**.

## 2. Segurança e Controle de Escrita no ERP (`ERP_WRITE_ENABLED=false`)

- Todas as consultas ao PostgreSQL ANSG utilizam usuário dedicado exclusivamente para leitura (`wdtech_ro`, `NOSUPERUSER`, `default_transaction_read_only = on`), transação `READ ONLY` e SQL **100% parametrizado**.
- As credenciais do PostgreSQL permanecem **exclusivamente no backend local**, cifradas em repouso com **AES-256-GCM** (`CredentialProtector`). As chaves JWT e AES não possuem padrão estático no código — são resolvidas por variável de ambiente forte ou geradas aleatoriamente em `local-data/` (fora do Git).
- Proteção contra força bruta (`LoginRateLimiter`): bloqueio HTTP `429 Too Many Requests` após 5 falhas consecutivas de autenticação ou liberação gerencial em janela de 5 minutos.
- Segregação rigorosa por empresa e vendedor em clientes, histórico de compras, pedidos locais, erros de sincronização e auditoria.
- Liberações gerenciais de desconto são vinculadas no servidor ao `OperationUuid`, empresa, vendedor, percentual máximo autorizado e prazo de validade (2h), com consumo único ao finalizar o pedido.
- Prevenção de duplicidade em envios/sincronizações simultâneas via lock por `OperationUuid` (`OrderConcurrencyGuard`) e transação SQLite `BEGIN IMMEDIATE`.
- A flag de segurança `ERP_WRITE_ENABLED` é `false` por padrão. Enquanto não estiver homologada a integração com o Nereus:
  - Pedidos e orçamentos são montados, revalidados comercialmente (preço, estoque, desconto máximo, bloqueio/limite do cliente) e salvos localmente com identificador **UUID**.
  - Qualquer tentativa de sincronização retorna HTTP `423 Locked` com código `ERP_WRITE_DISABLED`, preservando o pedido como `pendente` (`erpIntegrado: false`) — **nunca simulando confirmação de integração**.

## 3. Diagnóstico e Checklist de Homologação Nereus (Sprint 3)

### Achados técnicos locais (somente leitura — Sprints 3 e 4)
- **Serviços e binários Nereus identificados em `C:\Nereus\Server\`**:
  - `anServer.exe` (`anServer.ini`: `Tcp_Port=3360`, `Http_Port=8888`, arquitetura Delphi DataSnap / FireDAC)
  - `anServerCRUD.exe` (`anServerCRUD.ini`: `Port=3560`, família `anServerDMVCCrud` — Delphi MVC Framework)
  - `anReplicationServer.exe` (portas TCP `3460` e `8988`)
  - `anProcessaLog.exe` (processamento de logs/tokens `processa_logwithtoken()`)
- **Estrutura real de pedidos no ANSG (`vnd_pedido`, `vnd_pedido_prod`, `vnd_pedido_pgto`, `vnd_pedido_integracao`)**:
  - Valores reais de `vnd_pedido.tipo`: `DAV` (pedidos), `ORC` (orçamentos), `PRE`, `DAV-OS`.
  - Valores reais de `vnd_pedido.status`: `ABERTO`, `FECHADO`, `ABORTADO`, `CANCELADO`, `INUTILIZADO`.
  - `vnd_pedido.situacao`: `PROCESSADO`.
  - `vnd_pedido_integracao` contém `(id_pedido_integracao, id_pedido, id_emp, id_pdv, json, dt_ht_registro, criticas)` — atualmente com `0` registros no banco local.
  - Triggers ativas preservadas: `trg_vnd_pedido_gerar_log`, `trg_vnd_pedido_log_ae1` (`processa_logwithtoken()`), `trg_vnd_pedido_mobile_dupli` (`func_trg_vnd_pedido_mobile_dupli()`), `trg_vnd_pedido_verif_status` (`func_trg_vnd_pedido_verif_status()`).

### Bloqueio técnico documentado para ativação da escrita nativa
- O APK do aplicativo de balcão original e o respectivo documento de mapeamento de endpoints/autenticação/payload (`anServer` / `anServerCRUD` DMVC) **não foram localizados no workspace nem nos diretórios locais**, e `vnd_pedido_integracao` permanece vazia (0 amostras JSON).
- Conforme as regras de segurança da Sprint 4, **não assumimos que o contrato HTTP/JSON genérico corresponde ao protocolo original do Nereus**, **não repetimos automaticamente requisições com resultado desconhecido** (`NereusIdempotencyVerified=false`) e **mantemos `ERP_WRITE_ENABLED=false`** em produção.
- Para testes isolados de transmissão sem tocar no banco de produção, utilize `scripts/homologacao/start_homologacao_isolada.ps1`.

### Checklist antes de habilitar `ERP_WRITE_ENABLED=true`
1. Obter/validar o mapeamento oficial de protocolo, endpoint e autenticação do serviço intermediário do Nereus (`NEREUS_INTERMEDIARY_URL`, `NEREUS_ORDER_PATH`, `NEREUS_AUTH_TOKEN`).
2. Validar em ambiente de homologação isolado o recebimento do envelope canônico (`NereusOrderEnvelope`), o retorno efetivo de `ErpPedidoId`, e a compatibilidade com os gatilhos nativos (`func_trg_vnd_pedido_mobile_dupli` e `func_trg_vnd_pedido_verif_status`).
3. Confirmar que o Nereus permanece integralmente responsável pelo processamento comercial, baixa de estoque e emissão fiscal.
4. Auditar reprocessamento controlado e reconciliação de duplicidade (`Idempotency-Key` / HTTP `409`) pela tela **Monitor Nereus**.

## 4. Acesso Externo Seguro (Cloudflare Tunnel)

- Utilize `infra/cloudflare/config.template.yml` para expor **exclusivamente** a API local via HTTPS.
- **Nunca** exponha a porta `5432` (PostgreSQL) para a internet.
- Publique externamente somente após conclusão dos testes de segurança e rotação das chaves `JWT_SECRET` e `CONFIG_ENCRYPTION_KEY`.

## 5. Backups Automatizados

- Execução local: `powershell -ExecutionPolicy Bypass -File scripts\backup\backup_wdtech.ps1`
- Teste de integridade e restauração: `powershell -ExecutionPolicy Bypass -File scripts\backup\test_restore_wdtech.ps1`
- Diretório padrão: `C:\WDTECH\ForcaVendas\Backups` (fora do repositório Git).
