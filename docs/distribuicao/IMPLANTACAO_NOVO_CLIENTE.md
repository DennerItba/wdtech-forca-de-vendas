# WDTECH — implantação em novo cliente

## Arquitetura por cliente

Cada empresa recebe uma instalação independente no servidor Windows onde está o Nereus (ou em servidor autorizado com acesso ao ERP pela LAN). O código é o mesmo; o banco ANSG, SQLite operacional, chaves de sessão, credenciais, configurações e rede NetBird são exclusivos. Não compartilhar a base, backups, arquivos .env.local, chaves, contas ou IP de outro cliente. Não criar banco PostgreSQL de homologação.

A conexão dos vendedores não depende de estarem no mesmo Wi-Fi da empresa. O NetBird usa rede privada criptografada e o servidor precisa permanecer ligado, conectado e autorizado. O IP privado é atribuído na instalação, não fixado no código.

## Instalação inicial no servidor do cliente

1. Confirme ANSG funcionando e a versão do DataSnap, empresa (id_emp), estação/PDV, e a política de numeração e pagamentos nativa. Faça backup do ANSG pelos procedimentos do cliente.
2. Instale Git, Node.js compatível com Vite e SDK .NET 10. Obtenha somente o código atualizado do repositório autorizado; não copie a pasta Data ou Config de outro cliente.
3. Abra PowerShell como administrador, na raiz do repositório. Substitua 1 pelo id_emp real antes da primeira inicialização:

```powershell
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\scripts\windows\install_service.ps1 -EmpresaId 1 -ErpWriteEnabled false
```

O instalador cria serviço Windows WDTECHForcaVendas e um banco SQLite operacional independente. O modo de gravação do ERP inicia desabilitado. O parâmetro -ImportExistingWorkspaceData é somente para migração autorizada do MESMO cliente; não use em instalação nova para outro cliente.
4. Abra http://127.0.0.1:5080/ no próprio servidor. Na primeira inicialização do banco operacional, o aplicativo gera usuário wdtech_admin e senha aleatória se não foi configurado bootstrap próprio. O arquivo inicial fica em C:\WDTECH\ForcaVendas\Data\initial_admin_credentials.txt. O banco pode inicializar na primeira chamada de login. Leia a senha apenas localmente, entre e altere as credenciais. Proteja e remova o arquivo de senha inicial depois de confirmar a mudança. Não compartilhe o arquivo, não use admin/admin em produção.
5. Em Área Administrativa > Configurações ANSG, informe host, porta 5432 (ou a porta real), nome do banco, usuário autorizado, senha, empresa e estação reais. Configure o DataSnap pelo endereço/porta oficiais do cliente. Teste a conexão; não publique portas 5432 e 8888 na internet.
6. Em Usuário e senha > Cadastrar vendedor, selecione um vendedor ativo do Nereus, crie nome de usuário e senha exclusiva e confirme a senha do administrador. O cadastro é somente no banco operacional WDTECH. O vínculo empresa/vendedor permanece no servidor. O administrador pode alterar credenciais de contas existentes; vendedores e gerentes só alteram as próprias. Após alterar credenciais, a conta deve autenticar novamente.
7. Use uma conta/rede NetBird separada por cliente. Instale o cliente oficial no servidor, configure grupo exclusivo de servidores e grupo de vendedores, e uma política que permita apenas a comunicação necessária à porta WDTECH. Remova políticas amplas somente após verificar que não são necessárias a outros serviços. Não reutilize a rede de outro cliente. Para o servidor, prefira uma setup key limitada ao grupo correto, armazenada apenas localmente; dispositivos de vendedores são cadastrados individualmente. Use o plano gratuito dentro dos limites vigentes; não assuma que atende toda implantação comercial.
8. Instale NetBird nos dispositivos autorizados. Abra Área Administrativa > Monitor Nereus. O painel mostra o status reportado pelo agente NetBird, seu IP/FQDN, teste TCP DataSnap, e QR Code local. O QR usa o IP NetBird detectado e porta padrão 5080, a menos que WDTECH_ACCESS_URL esteja configurada. Não pressupõe DNS funcional nem verifica o certificado ou disponibilidade externa. O administrador pode definir a URL raiz validada (sem credenciais, parâmetros ou fragmentos) por instalação com -AccessUrl no instalador/atualizador. Para porta diferente de 5080, configure explicitamente a URL.
9. Teste primeiro via Wi-Fi e 4G/5G com um aparelho autorizado. Em HTTP privado o WireGuard protege o transporte no túnel, mas o navegador não considera a origem segura. Não trate HTTP como PWA definitivo. Para instalação completa e uso comercial, configure HTTPS com certificado confiável no dispositivo e valide o endereço estável dentro da rede autorizada. Não desative o firewall nem faça redirecionamento público de 5080, 5432 ou 8888.
10. Confirme que dispositivos fora da rede ou sem política autorizada não acessam o serviço; valide login, bloqueio de usuários sem permissão, vendedor ativo, cliente CLI, pagamento, numeração DAV/PRE/OS, concorrência, reconexão e pedidos offline. Ative gravação real somente após aceite formal e backup, usando o procedimento administrativo autorizado do serviço. Não envie pedidos fiscais fictícios. Nunca altere diretamente tabelas de vendas do Nereus.

## Atualização da instalação existente

Na máquina do cliente, confirme a pasta do repositório, o serviço ativo, o backup e a inexistência de pedidos em transmissão. Em PowerShell elevado na raiz:

```powershell
git pull --ff-only origin main
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\scripts\windows\update_service.ps1 -ErpWriteEnabled Preserve
```

O atualizador preserva o modo ERP observado na API, banco operacional e configurações do cliente, e tenta realizar backup preventivo com o serviço WDTECH parado. Antes de interromper para substituir os binários, o instalador valida build e publish. A atualização exige uma janela de manutenção e verificação do backup. Nereus/PostgreSQL não devem ser parados. Todas as sessões JWT antigas, sem a marca de credenciais, serão invalidadas na atualização e exigirão login novamente. Rascunhos e pedidos locais permanecem em seus armazenamentos originais. Não limpe o cache/IndexedDB nem troque a origem até conferir os pedidos pendentes. O novo painel não desativa automaticamente o ngrok/Cloudflare; encerre o acesso anterior somente depois de validar o acesso novo e migrar pendências.

## Verificação de entrega

- API local saudável; Nereus TCP acessível e PostgreSQL conectado.
- Nenhum IP, e-mail, token ou senha do cliente anterior.
- Administrador consegue alterar usuário/senha e criar vendedor ativo; vendedor não gerencia outras contas; duplicatas ignorando maiúsculas/minúsculas rejeitadas; sessão anterior revogada.
- QR de acesso não contém segredo; validar em Android, iOS e tablets autorizados.
- Sem exposição pública indevida; HTTPS confiável antes de instalação PWA definitiva.
- Reiniciar Windows e confirmar serviço/rede. Testar mudança Wi-Fi/4G sem duplicar pedidos.
- Revisar cotas do plano, restauração de backup e permissões antes de comercializar.

Referências: https://docs.netbird.io/manage/access-control e https://docs.netbird.io/manage/settings/enforce-periodic-user-authentication.
