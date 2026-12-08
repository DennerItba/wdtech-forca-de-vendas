# Manual de Instalação — WDTECH Força de Vendas

**Para uma nova empresa ou atualização:** consulte [Implantação em novo cliente](IMPLANTACAO_NOVO_CLIENTE.md). A conexão privada NetBird é a opção em teste; os túneis abaixo são alternativas legadas. O painel agora oferece QR local e gestão de credenciais. HTTP privado não é instalação PWA HTTPS definitiva.

> **Aplicativo:** WDTECH Força de Vendas  
> **Slogan:** *A tecnologia em suas mãos.*  
> **Modo de execução:** PWA multiplataforma (abre em tela cheia, sem barras do navegador, com operação online/offline e preservação de pedidos pendentes) + APK Android assinado opcional.

---

## 1. Instalação no Android (Celular e Tablet — PWA)
1. Abra o **link HTTPS oficial** (ou aponte a câmera para o **QR Code de instalação**) no **Google Chrome**.
2. Toque no banner **Instalar aplicativo** (ou no menu **⋮** no canto superior direito → **Instalar aplicativo** / **Adicionar à tela inicial**).
3. Confirme em **Instalar**.
4. O ícone **WDTECH Força de Vendas** será criado na tela inicial e abrirá em modo aplicativo (sem barra de endereços).

### Opção alternativa nativa no Android (APK assinado)
1. Transfira o arquivo `WDTECH-ForcaVendas-Android.apk` (assinado) para o dispositivo.
2. Autorize a instalação de aplicativos da fonte selecionada quando solicitado.
3. Abra o aplicativo **WDTECH Força de Vendas** e, na tela de login, toque em **Configurar endereço do servidor** para informar o link HTTPS oficial.

---

## 2. Instalação no iPhone e iPad (iOS / iPadOS — Safari PWA)
1. Abra o **link HTTPS oficial** (ou leia o **QR Code de instalação**) exclusivamente no navegador **Safari**.
2. Toque no botão **Compartilhar** (ícone de quadrado com seta para cima, na barra inferior do iPhone ou superior do iPad).
3. Role para baixo e toque em **Adicionar à Tela de Início**.
4. Confirme o nome **WDTECH Força de Vendas** e toque em **Adicionar**.
5. Abra sempre pelo ícone criado na Tela de Início (modo aplicativo em tela cheia, sem barras do Safari).

---

## 3. Instalação no Windows (Computador / Notebook — Chrome ou Edge)
1. Abra o **link HTTPS oficial** no **Google Chrome** ou **Microsoft Edge**.
2. Clique no ícone **Instalar aplicativo** na barra de endereços (canto direito) ou em **Menu → Aplicativos → Instalar WDTECH Força de Vendas**.
3. O aplicativo será instalado com ícone próprio na Área de Trabalho e no Menu Iniciar, abrindo em janela dedicada.

---

## 4. Primeiro Acesso e Operação Diária
1. Faça login com seu usuário e senha do aplicativo.
2. Para contas de vendedor, o vínculo ativo é validado no Nereus no login, a empresa e o vendedor são identificados automaticamente e o aplicativo abre Vendas sem segunda seleção. Admin/Gerente conservam a seleção explícita para operação comercial e acesso administrativo. As credenciais são do WDTECH, cadastradas pelo administrador com vínculo ao Nereus; não são a senha do ERP. Um novo login de vendedor requer acesso ao Nereus; uma sessão existente pode trabalhar offline conforme a carga local.
3. Utilize os três módulos principais: **Clientes**, **Produtos** e **Vendas**.
4. **Operação offline:** caso fique sem internet, o pedido é salvo com segurança no aparelho e pode ser sincronizado ao Nereus assim que a conexão voltar, sem duplicidade.
5. **Compartilhamento:** após finalizar ou ao abrir um pedido, utilize **WhatsApp**, **PDF / Imprimir**.

---

## 5. Requisitos de Segurança do Acesso Externo (Servidor)
- O acesso externo é publicado via **Cloudflare Tunnel (HTTPS)** ou, para testes autorizados, **ngrok com OAuth Google** apontando para `http://127.0.0.1:5080`.
- **PostgreSQL (`5432`)** e **DataSnap (`8888`)** nunca são expostos à internet.
- `/swagger` permanece desabilitado em produção e bloqueado na politica do tunel.
- O serviço Windows **`WDTECHForcaVendas`** deve iniciar automaticamente. Se usado, o serviço `cloudflared` tem inicialização automática; a alternativa ngrok abaixo inicia no logon do usuário Windows.


## 6. Alternativa gratuita para testes: ngrok no Windows

O GitHub armazena a automação, não hospeda a API .NET nem o banco ANSG. O servidor Windows deve estar ligado, conectado à internet e com a conta Windows logada. O modo abaixo usa o agente ngrok instalado pelo usuário (inclusive MSIX da Microsoft Store) e o domínio de desenvolvimento atribuído à conta. Não altera firewall, banco, serviço da API ou credenciais do ERP.

1. Na mesma conta Windows, instale o ngrok e autentique pelo painel oficial (https://dashboard.ngrok.com/get-started/your-authtoken). Nunca publique tokens no GitHub, em logs ou chats. Revogue qualquer credencial já compartilhada.
2. Encerre somente o túnel manual WDTECH que esteja aberto; não encerre o serviço WDTECHForcaVendas.
3. Em PowerShell, na raiz do repositório atualizado, execute:

```powershell
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\scripts\windows\setup_ngrok_tunnel.ps1
```

4. Informe o domínio HTTPS gratuito atribuído pelo ngrok e o e-mail Google autorizado. Leia o aviso de gravação ERP e confirme TESTE somente para testar a abertura protegida, sem enviar pedidos reais.
5. O script registra a tarefa WDTECH-ForcaVendas-Ngrok na conta corrente. Ela inicia no logon e tenta reiniciar após falhas, sem exigir janela de terminal aberta. Não é um serviço de sistema: não funciona antes do logon, após logoff, com o computador suspenso ou desligado.
6. Diagnóstico e controle na mesma conta Windows:

```powershell
$script = "$env:LOCALAPPDATA\WDTECH\Ngrok\setup_ngrok_tunnel.ps1"
& $script -Mode Status
& $script -Mode Stop
# Para reativar depois de Stop:
& $script -Mode Start
# Para remover apenas a tarefa WDTECH ngrok:
# & $script -Mode Remove
```

Logs locais: `%LOCALAPPDATA%\WDTECH\Ngrok\ngrok.log` e `runner-errors.log`. Não compartilhe tokens, cookies ou registros sensíveis. As opções de controle podem ser executadas separadamente; Stop desativa a inicialização automática até Start. A política OAuth restringe o acesso a um e-mail e desativa inspeção HTTP. Não existe fallback público sem política.

### Critérios obrigatórios para liberar o teste

- API local saudável e endpoint ngrok online no painel oficial.
- Janela anônima: nenhuma tela/dados da aplicação antes da autenticação Google.
- Conta Google diferente: acesso negado; conta autorizada: abre a tela do WDTECH, ainda sujeita ao login próprio.
- Android e iOS com rede móvel, sem pedidos reais; validar também a instalação PWA.
- Reiniciar a sessão Windows, confirmar a tarefa ativa e o mesmo endereço.
- Revisar segurança das APIs, dados offline e limites do plano antes de uso comercial. Não considerar o sistema aprovado para vendas externas somente por ter um túnel online.

O script deve ser testado no Windows de destino; a presença no GitHub não confirma a instalação, disponibilidade externa ou aprovação de segurança.
