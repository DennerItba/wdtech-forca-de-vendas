# WDTECH Força de Vendas

Aplicativo comercial Android, iOS, tablet e PWA integrado ao ERP local por API autenticada. Projeto em fase de diagnóstico; nenhuma escrita no ERP está habilitada.

## Arquitetura
- Frontend React/TypeScript e Capacitor.
- Serviço Windows ASP.NET Core/Npgsql.
- Acesso remoto HTTPS por túnel autenticado, sem publicar a porta PostgreSQL.
- Fila offline com idempotência e confirmação do ERP.
- Backups locais; nunca publicar dados ou credenciais.

## Primeiro passo
Execute o diagnóstico em uma base de teste autorizada, usando `scripts/diagnostico.ps1`. O resultado permanece local. Revise e sanitize antes de compartilhar. Não executar inserções até homologar o fluxo nativo de venda, estoque, financeiro e faturamento.
