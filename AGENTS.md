# WDTECH Força de Vendas — execução local
Use React/TypeScript/Vite, Tailwind, Capacitor e PWA; API ASP.NET Core .NET 10 e Npgsql. Trabalhe no Windows e preserve commits existentes. Não use Lovable.
## Sprint 1
1. Verifique git status, dependências e ambiente; não sobrescreva trabalho local.
2. Crie frontend responsivo premium azul profundo/elétrico, temas claro/escuro, dashboard, clientes, produtos, carrinho e fila de pedidos.
3. Crie API com autenticação, autorização por vendedor/empresa, endpoints de consulta paginados e teste de conexão local. Use credenciais somente no servidor, armazenadas fora do frontend e do Git.
4. Consulte os relatórios locais de diagnóstico para mapear tabelas e campos reais. Use consultas parametrizadas e transações read-only; não invente campos. Não publique relatórios, APK, dados, SQL proprietário ou credenciais.
5. Implemente fila offline com UUID, persistência, revalidação de preço/estoque/crédito e status distintos: rascunho, pendente, confirmado, rejeitado. Não simule confirmação do ERP.
6. Mantenha escrita no ERP desabilitada. Investigue serviço nativo de integração e valide protocolo, autenticação, idempotência e efeitos de uma venda em homologação antes de qualquer escrita.
7. Backups locais separados do repositório; teste restauração. Não exponha PostgreSQL à internet.
8. Execute build, testes e lint; documente resultados e faça commits apenas de arquivos não sensíveis. Não publique dados internos nem abra túnel público nesta fase.
## Aceite
Interface utilizável em celular e tablet; leitura real do catálogo quando conexão configurada; carrinho e fila persistentes; nenhuma operação de escrita no ERP; testes comprovando bloqueio de integração. Não marque etapas concluídas sem evidência.
