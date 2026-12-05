# Relatório de Segurança — WDTECH Força de Vendas (v1.0.0-rc.1)

## 1. Controles de Segurança Implementados e Validados
1. **Proteção do ERP Nereus / ANSG:**
   - `ERP_WRITE_ENABLED=false` mantido em produção; zero comandos `INSERT/UPDATE/DELETE` executados no ANSG.
   - Usuário PostgreSQL dedicado exclusivamente para leitura (`wdtech_ro`, `NOSUPERUSER`, `default_transaction_read_only = on`), validado contra tentativas de escrita no próprio SGBD.
   - Todas as consultas SQL são 100% parametrizadas em transação `READ ONLY`.
2. **Segredos e Credenciais:**
   - Chaves JWT e AES não possuem fallback estático no código (`LocalSecretKeyStore`).
   - Credenciais do PostgreSQL cifradas em repouso com **AES-256-GCM** exclusivamente no backend local; nunca trafegam de volta ao frontend.
   - Credenciais padrão eliminadas em `Production` (`AllowDevSeed=false`).
3. **Autenticação, Autorização e Segregação:**
   - JWT assinado com HMAC-SHA256 + RBAC (`Admin`, `Gerente`, `Vendedor`).
   - Rate limiting contra força bruta (`LoginRateLimiter`: HTTP `429` após 5 falhas em 5 minutos) em login e liberação gerencial.
   - Segregação rigorosa por empresa (`id_emp`) e carteira de vendedor (`id_pes_ven`) em clientes, histórico de compras, pedidos locais, logs de erros e auditoria.
   - Liberações gerenciais de desconto vinculadas no servidor ao `(operation_uuid, id_emp, requested_by_ven, max_approved_discount_pct, expires_at_utc)` com consumo único (`consumed_at_utc`).
4. **Concorrência, Idempotência e Recuperação Pós-Queda:**
   - Lock por `OperationUuid` (`OrderConcurrencyGuard`) + transação SQLite `BEGIN IMMEDIATE`.
   - Estado persistente `resultado_desconhecido` e `sync_in_flight_at_utc`: impede reenvio manual/automático após falhas ambíguas ou reinicialização da API até reconciliação auditada.
5. **Superfície de Exposição e Cabeçalhos HTTP:**
   - Swagger desabilitado em `Production` (`SWAGGER_ENABLED=false`) e bloqueado no template Cloudflare Tunnel.
   - PostgreSQL (`5432`) e DataSnap (`8888`/`3360`/`3560`) nunca expostos à internet.
   - Cabeçalhos `X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy: no-referrer`, `Permissions-Policy: camera=(self), geolocation=()`.
   - Backups locais em `C:\WDTECH\ForcaVendas\Backups` criptografados com **AES-256-CBC** e validados por SHA-256.

## 2. Auditoria de Dependências (Transparência)
- **Backend (.NET 10):** Aviso transitivo `NU1903` em `SQLitePCLRaw.lib.e_sqlite3 2.1.11` (GHSA-2m69-gcr7-jv3q — dependência transitiva do `Microsoft.Data.Sqlite 10.0.5`). Mitigação: o banco SQLite é estritamente local e nunca recebe SQL arbitrário externo; monitorar atualização do pacote `Microsoft.Data.Sqlite` pela Microsoft.
- **Frontend (npm):** `npm audit` reportou 5 avisos em dependências de build/dev (sem exposição de segredos em runtime); manter atualização periódica de `vite`/`eslint` antes de releases futuros.
