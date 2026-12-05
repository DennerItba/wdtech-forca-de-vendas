# Relatório de Testes — WDTECH Força de Vendas (v1.0.0-rc.1)

## 1. Resumo Executivo
- **Versão avaliada:** `1.0.0-rc.1`
- **Backend (.NET 10.0.404 LTS):** `18/18` testes xUnit aprovados (`0` falhas, `0` ignorados).
- **Frontend (React 19 + TypeScript + Vite 6 + PWA):** `eslint`, `tsc -b`, `vite build` e Service Worker PWA (`dist/sw.js`) concluídos com `0` erros.
- **Serviço Windows (`WDTECHForcaVendas`):** publicado self-contained (`win-x64`), instalado com inicialização automática e recuperação em falhas (`5s/15s/30s`), reiniciado e validado em `http://localhost:5080/`.
- **Backup & Restauração:** backup AES-256 + SHA-256 gerado e descriptografado/restaurado com `109` arquivos e SQLite preservado.

## 2. Cobertura dos Testes Automatizados (xUnit)
- **Segurança e Autenticação (`SecurityAndIntegrationTests.cs` — 9 testes):**
  - Criptografia/descriptografia AES-256-GCM de credenciais.
  - Rejeição de chaves JWT/AES fracas ou placeholder (`LocalSecretKeyStore`).
  - Flag `ERP_WRITE_ENABLED=false` ativa por padrão no `/api/health`.
  - RBAC administrativo (`/api/admin/erp-config` retorna `403` para `Vendedor` e oculta senha).
  - Liberação gerencial de desconto obrigatoriamente vinculada ao `OperationUuid`.
  - Estresse concorrente: `8` envios simultâneos com o mesmo `OperationUuid` resultando em exatamente `1` criação e `7` duplicidades prevenidas.
  - Bloqueio `HTTP 423 Locked` (`ERP_WRITE_DISABLED`) na tentativa de sincronização.
  - Proteção contra força bruta: `6ª` falha de login consecutiva bloqueada com `HTTP 429 Too Many Requests` + `Retry-After`.
- **Contrato DataSnap REST e Recuperação (`NereusContractTests.cs` — 9 testes):**
  - Mapeamento canônico `ProcPedido` com `VND_PEDIDO`, `VND_PEDIDO_PROD`, `VND_PEDIDO_PGTO` e `TIPO = DAV/ORC`.
  - Bloqueio imediato quando `ERP_WRITE_ENABLED=false` (0 chamadas HTTP).
  - Envio de `Authorization: Basic`, gerenciamento de sessão `Pragma: dssession=...` e confirmação efetiva via `IErpOrderConfirmationLookup`.
  - Recusa de confirmação quando HTTP `200` não é confirmado no ERP (`ERP_CONFIRMATION_NOT_FOUND` -> `OUTCOME_UNKNOWN_NO_RETRY`).
  - Reconciliação de duplicidade `HTTP 409` somente com confirmação efetiva no ERP.
  - Política no-retry em timeout sem idempotência comprovada (`1` única chamada) vs retry controlado quando `NereusIdempotencyVerified=true`.
  - Recuperação após reinicialização da API: pedidos em trânsito (`sync_in_flight_at_utc`) convertidos automaticamente para `resultado_desconhecido`.
  - Validação de `/api/admin/painel` e cabeçalhos de segurança (`nosniff`, `DENY`).

## 3. Validação Visual Multi-Resolução (Navegador)
- **Desktop (1440×900):** Login, Dashboard ANSG real, Clientes, Catálogo + Carrinho simultâneos, Monitor Nereus e Config ANSG (`wdtech_ro`) — **APROVADO** (0 erros de console, 0 falhas HTTP).
- **Tablet (1024×768):** Catálogo e Carrinho exibidos simultaneamente lado a lado sem overflow horizontal — **APROVADO**.
- **Celular (390×844):** Barra de navegação inferior, badge do Carrinho e layout responsivo sem overflow — **APROVADO**.
- **Temas Claro e Escuro:** Alternância validada com contraste adequado — **APROVADO**.
