# WDTECH — acesso privado e reconexão

Status: proposta de implantação para testes, ainda não validada no Windows nem em aparelhos reais.

## Objetivo

Uma única origem HTTPS para PWA em Wi-Fi e 4G/5G, acessível somente a dispositivos autorizados. Não alternar automaticamente entre URLs HTTP e HTTPS nem entre origens distintas: IndexedDB, service worker e sessões são vinculados à origem. Os pedidos antigos permanecem na origem anterior e não são migrados automaticamente. A API .NET continua na porta 5080; DataSnap 8888 e PostgreSQL 5432 nunca são publicados. Não modificar ProcPedido, GenNroPedido, UUID, pagamentos ou numeração.

## Plano de teste NetBird

O plano Free divulgado pelo fornecedor atende até 5 usuários e 100 máquinas. Confirmar no painel a disponibilidade do Reverse Proxy em beta, do domínio gratuito e de um cluster com capacidade Private. Se NetBird-Only Access não estiver disponível, parar; não criar serviço público nem retirar a proteção Google do ngrok. Não contratar plano pago.

1. Criar conta gratuita em https://app.netbird.io/ e instalar o cliente oficial Windows e os clientes Android/iOS/iPadOS: https://netbird.io/download.
2. Conectar servidor e aparelhos à mesma rede privada; criar grupos específicos WDTECH-Servidor e WDTECH-Vendedores. Restringir políticas de acesso: não conceder acesso amplo a outras portas, máquinas ou redes. Remover a política ampla padrão somente após confirmar que não serve a outras aplicações. Não expor 5432 ou 8888.
3. Verificar API local: `Invoke-RestMethod http://127.0.0.1:5080/api/health`. Verificar endereço de escuta de 5080 com `Get-NetTCPConnection -LocalPort 5080 -State Listen`. Se a API escutar somente em loopback, o alvo Peer pode não alcançá-la: interromper a implantação até configurar um listener/proxy restrito à interface NetBird e uma regra de firewall restrita ao tráfego necessário. Não abrir a porta para a internet, não desativar firewall.
4. Em Networking > Reverse Proxy > Services, Add Service, escolher HTTP e um domínio gratuito de cluster Private. Alvo: Peer do Windows, HTTP, porta 5080, caminho padrão. Manter autenticação por serviço em todos os alvos; bloquear /swagger quando disponível; Swagger desabilitado no servidor de produção.
5. Antes de salvar/ativar, habilitar NetBird-Only Access, restringir ao grupo de aparelhos autorizados e verificar que nenhum alvo ignora autenticação. Nunca criar um endpoint público como alternativa. Aguardar status active e HTTPS válido. O endereço real deve vir do painel.
6. Testar primeiro de um dispositivo conectado ao NetBird, via navegador e sem registrar venda real. Desconectar o NetBird e verificar que o mesmo endereço não entrega a aplicação. Testar também um peer sem autorização. Somente o login próprio WDTECH deve aparecer para o dispositivo autorizado; autenticação inicial do cliente NetBird ainda é necessária.
7. Verificar que /api/health responde JSON, que APIs comerciais rejeitam chamadas sem JWT, e que a mesma origem HTTPS funciona ao alternar Wi-Fi e rede móvel. Confirmar PWA instalável e reconexão após interrupção. Se o DNS privado não resolver, consultar troubleshooting do fornecedor; não desabilitar proteções globalmente.
8. Antes de migrar do endereço ngrok, conferir e regularizar todos os rascunhos/pedidos pendentes na origem anterior, sem apagar dados, limpar armazenamento ou desinstalar PWA. O novo endereço requer nova sessão e carga offline. Testar novamente envio, UUID e revalidação antes de uso comercial. Não remover o ngrok até aceite do novo acesso.
9. Quando aprovado, desabilitar somente a tarefa ngrok com `& "$env:LOCALAPPDATA\WDTECH\Ngrok\setup_ngrok_tunnel.ps1" -Mode Stop`. Para retornar, desabilitar o serviço NetBird no painel e executar o mesmo script com -Mode Start, mantendo OAuth. Nunca operar simultaneamente duas origens para o mesmo pedido pendente.

## Mudanças no aplicativo

- Verificação GET /api/health com limite de cinco segundos, sem JWT e sem repetição de operações de escrita.
- Verificação ao voltar à tela, mudar rede e periodicamente em primeiro plano.
- Resposta de proxy em HTML não é tratada como sucesso de API.
- API sem cache HTTP; snapshots offline continuam no IndexedDB. Nenhum armazenamento de pedidos é excluído por essa mudança.
- Uma URL HTTPS estável é preferível a IP primário/secundário no PWA. A alternância física Wi-Fi/4G ocorre na rede privada. Dois servidores distintos ou troca automática de origem ficam fora do escopo até validação de identidade do servidor e migração de pedidos.

## Referências

- https://netbird.io/pricing
- https://docs.netbird.io/manage/reverse-proxy
- https://docs.netbird.io/manage/reverse-proxy/authentication
- https://docs.netbird.io/manage/reverse-proxy/troubleshooting
