# Manual de Instalação — WDTECH Força de Vendas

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
2. Na tela **Força de Vendas**, confirme a empresa identificada automaticamente, selecione seu nome na lista de **vendedores ativos** e toque em **Entrar**.
3. Utilize os três módulos principais: **Clientes**, **Produtos** e **Vendas**.
4. **Operação offline:** caso fique sem internet, o pedido é salvo com segurança no aparelho e pode ser sincronizado ao Nereus assim que a conexão voltar, sem duplicidade.
5. **Compartilhamento:** após finalizar ou ao abrir um pedido, utilize **WhatsApp**, **PDF / Imprimir**.

---

## 5. Requisitos de Segurança do Acesso Externo (Servidor)
- O acesso externo é publicado exclusivamente via **Cloudflare Tunnel (HTTPS)** apontando para `http://127.0.0.1:5080`.
- **PostgreSQL (`5432`)** e **DataSnap (`8888`)** nunca são expostos à internet.
- `/swagger` permanece desabilitado em produção e bloqueado na borda Cloudflare.
- Os serviços Windows **`WDTECHForcaVendas`** e **`cloudflared`** operam com inicialização automática junto com o Windows.
