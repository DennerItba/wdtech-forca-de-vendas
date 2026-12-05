# Cloudflare Tunnel — Procedimento de Ativação Segura (WDTECH Força de Vendas)

> **Status atual:** `cloudflared` instalado em `C:\Program Files (x86)\cloudflared\cloudflared.exe`, **túnel mantido INATIVO** até autorização formal do responsável.

## Pré-requisitos de segurança (já verificados)
1. **Sem portas abertas no roteador** (conexão outbound HTTPS/QUIC).
2. **PostgreSQL (`5432`) e DataSnap (`8888`/`3360`/`3560`) NUNCA expostos** no ingress.
3. **Swagger desabilitado em Production** (`SWAGGER_ENABLED=false`) e bloqueado no ingress (`^/swagger.* -> 404`).
4. **Credenciais padrão eliminadas** em Production (`AllowDevSeed=false`).
5. **Rate limiting contra força bruta** (HTTP `429`), cabeçalhos de segurança (`X-Content-Type-Options`, `X-Frame-Options`, `Referrer-Policy`, `Permissions-Policy`), JWT e segregação por empresa/vendedor ativos.

## Etapas manuais (exigem login na conta Cloudflare do responsável)
```powershell
# 1. Autenticar na conta Cloudflare (abre navegador)
cloudflared tunnel login

# 2. Criar túnel nomeado
cloudflared tunnel create wdtech-forca-vendas

# 3. Vincular domínio personalizado (HTTPS automático)
cloudflared tunnel route dns wdtech-forca-vendas vendas.<DOMINIO_PERSONALIZADO>

# 4. Copiar infra\cloudflare\config.template.yml para C:\WDTECH\ForcaVendas\Cloudflare\config.yml
#    preenchendo <TUNNEL_UUID> e <DOMINIO_PERSONALIZADO>

# 5. Instalar como serviço Windows (somente após autorização)
cloudflared --config C:\WDTECH\ForcaVendas\Cloudflare\config.yml service install
```
