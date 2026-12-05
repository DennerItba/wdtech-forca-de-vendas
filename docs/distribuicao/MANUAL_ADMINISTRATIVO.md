# Manual Administrativo — WDTECH Força de Vendas (v1.0.0-rc.1)

## 1. Painel Executivo e Monitor Nereus (`Admin` / `Gerente`)
Na aba **Monitor Nereus**, o administrador acompanha em tempo real:
- **Status API / Versão** (`1.0.0-rc.1` e tempo online)
- **PostgreSQL ANSG** (usuário conectado `wdtech_ro`, latência e alerta caso superusuário)
- **Serviço Nereus** (`anServer.exe` DataSnap REST `:8888`)
- **Cloudflare Tunnel** (instalado/ativo)
- **Último Backup** (data/hora e confirmação de criptografia AES-256)
- **Fila de Pedidos** (Pendentes, Confirmados no ERP, Rejeitados, Reconciliação Obrigatória, Falhas e Usuários Ativos).

## 2. Configuração do PostgreSQL ANSG (`Config. ANSG`)
- Configure IP/servidor, porta, banco de dados, usuário exclusivo de leitura (`wdtech_ro`), senha e empresa (`id_emp`).
- As senhas são cifradas em repouso (**AES-256-GCM**) exclusivamente no backend e nunca retornam ao navegador.
- Utilize **"Testar Conexão & Diagnóstico"** para validar conectividade `READ ONLY`, versão PostgreSQL e contagens reais.

## 3. Reconciliação de Pedidos em `resultado_desconhecido`
- Se ocorrer timeout ou queda de rede durante uma transmissão (ou reinicialização da API em trânsito), o pedido assume o estado persistente **`resultado_desconhecido`** e fica **bloqueado para reenvio manual ou automático** (`HTTP 409`).
- O administrador deve verificar no ERP Nereus se o pedido foi gravado e acionar `POST /api/admin/integracoes/{operationUuid}/reconciliar`:
  - `CONFIRMAR_ERP` (informando o `ErpPedidoId` real localizado no Nereus); ou
  - `LIBERAR_REENVIO` (justificando que o pedido não existe no Nereus, retornando-o à fila `pendente`).

## 4. Backups Criptografados e Restauração
- Backups diários automáticos às `02:00` via tarefa Windows **`WDTECH_ForcaVendas_DailyBackup`** em `C:\WDTECH\ForcaVendas\Backups` (retenção de 30 dias, criptografia AES-256 com chave em `C:\WDTECH\ForcaVendas\Keys\backup_aes256.key`).
- Backup manual: `powershell -ExecutionPolicy Bypass -File scripts\backup\backup_wdtech.ps1`
- Teste de integridade e descriptografia: `powershell -ExecutionPolicy Bypass -File scripts\backup\test_restore_wdtech.ps1`

## 5. Governança de Produção e Homologação
- Mantenha **`ERP_WRITE_ENABLED=false`** em produção até homologação completa em instância Nereus isolada (`docs\PROCEDIMENTO_HOMOLOGACAO_NEREUS.md`).
- Ative o Cloudflare Tunnel somente após autorização formal (`infra\cloudflare\README_CLOUDFLARE.md`).
