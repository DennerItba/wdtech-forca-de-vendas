# Manual do Usuário — WDTECH Força de Vendas (v1.0.0-rc.1)

> **WDTECH Força de Vendas** — *A tecnologia em suas mãos.*

## 1. Acesso e Login
- Acesse pelo navegador, PWA instalado ou aplicativo Android/iOS.
- No aplicativo mobile, clique em **"Configurar endereço do servidor"** caso precise apontar para o IP local (`http://192.168.x.x:5080`) ou domínio HTTPS da empresa.
- Informe seu usuário e senha. O tema **Claro / Escuro** pode ser alternado a qualquer momento pelo ícone no canto superior direito.

## 2. Dashboard Comercial
- Exibe em tempo real: **Vendas do Dia**, **Vendas do Mês**, **Ticket Médio**, **Meta do Mês**, **Comissão Estimada**, **Pedidos Pendentes** e gráfico dos últimos 7 dias com movimento no ANSG.

## 3. Clientes e Carteira
- Pesquise por razão social, fantasia, CPF, CNPJ ou código.
- Vendedores visualizam exclusivamente os clientes de sua carteira autorizada.
- Consulte limite de crédito, situação de crediário/bloqueio, endereços e **Histórico de Compras** real.
- Clique em **"Vender p/ Cliente"** para vincular o cliente ao carrinho.

## 4. Catálogo Digital, Câmera e Carrinho Persistente
- Em **tablets e computadores**, o catálogo e o carrinho permanecem abertos simultaneamente lado a lado.
- Em **celulares**, utilize a barra inferior para alternar entre Catálogo e Carrinho.
- Clique em **"Ler Código"** para escanear códigos de barras EAN-13 pela câmera do dispositivo (com opção de digitação manual).
- Escolha preço **Varejo** ou **Atacado**, ajuste quantidades, selecione **Condição de Pagamento** e **Parcelas**, aplique descontos dentro do teto (ou solicite **Liberação Gerencial** vinculada ao pedido), escolha **Pedido** ou **Orçamento** e compartilhe o resumo direto pelo **WhatsApp**.

## 5. Modo Offline e Sincronização
- Caso a conexão caia, o indicador superior muda para **Offline**.
- O carrinho e os pedidos finalizados são salvos com segurança no **IndexedDB** do dispositivo com identificador único **UUID**.
- Ao recuperar a conexão, acesse **Fila / Sync** e envie os pedidos salvos para o servidor local sem risco de duplicidade.
