# Manual de Instalação — WDTECH Força de Vendas (v1.0.0-rc.1)

> **Marca:** WDTECH | **Slogan:** *A tecnologia em suas mãos.*

## 1. Requisitos de Ambiente (Servidor Local Windows)
- Windows 10/11 ou Windows Server 2019/2022 (x64) com privilégios de Administrador.
- Acesso de rede local ao PostgreSQL do ANSG (porta `5432`, usuário exclusivo de leitura `wdtech_ro`).
- Nenhuma porta precisa ser aberta no roteador (acesso externo opcional via Cloudflare Tunnel HTTPS).

## 2. Instalação no Windows (Instalador Unificado)
1. Execute `WDTECH-ForcaVendas-Setup.exe` como **Administrador** (ou execute `scripts\windows\install_service.ps1`).
2. Informe IP/servidor PostgreSQL, porta (`5432`), banco (`ansg`), usuário exclusivo de leitura (`wdtech_ro`), senha e código da empresa (`id_emp`).
3. O instalador publica a aplicação em `C:\WDTECH\ForcaVendas\App\`, preserva dados/configurações em `C:\WDTECH\ForcaVendas\Data\` e `Config\`, registra o serviço Windows **`WDTECHForcaVendas`** com inicialização automática e recuperação automática em falhas (`5s/15s/30s`).
4. Acesse localmente: **http://localhost:5080/** (API + PWA servidos pelo mesmo endereço).

## 3. Atualização sem Perda de Dados
- Execute `scripts\windows\update_service.ps1` ou aplique o pacote `WDTECH-ForcaVendas-Update-1.0.0-rc.1.zip`.
- Um backup criptografado preventivo é gerado automaticamente antes da troca dos binários; `Data\wdtech_local.db`, chaves e `Config\.env.local` permanecem preservados.

## 4. Instalação Android (APK / AAB)
- **Homologação / Distribuição direta:** transfira `WDTECH-ForcaVendas-Android.apk` para o dispositivo Android, autorize instalação de fonte confiável e configure o endereço do servidor na tela de login (*"Configurar endereço do servidor"*).
- **Google Play:** utilize o bundle `WDTECH-ForcaVendas-Android-release.aab` assinado com a chave privada local.

## 5. Instalação iOS (PWA imediato e compilação nativa Xcode)
- **Imediato (PWA):** abra o endereço HTTPS no Safari do iPhone/iPad -> **Compartilhar** -> **Adicionar à Tela de Início**.
- **Compilação nativa (.ipa — requer macOS + Xcode):**
  1. Copie o diretório `frontend/` para um Mac com Xcode 15+ e CocoaPods.
  2. Execute `npm install && npm run build && npx cap sync ios && npx cap open ios`.
  3. Configure o Team/Signing Certificate Apple Developer e gere o Archive `.ipa` pelo Xcode.
