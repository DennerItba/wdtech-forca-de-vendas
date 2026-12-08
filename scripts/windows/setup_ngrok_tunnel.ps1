<#
.SYNOPSIS
    WDTECH: acesso externo de teste por ngrok, com OAuth e tarefa por usuario.
.DESCRIPTION
    Nao altera ERP, banco, firewall, credenciais ou servicos existentes.
    A tarefa inicia no logon da mesma conta Windows (compativel com instalacao
    MSIX por usuario). Nao funciona antes do logon nem com o computador suspenso.
    Instale somente para teste autorizado, nao para vendas reais.
#>
[CmdletBinding()]
param(
    [ValidateSet('Install','Run','Status','Stop','Start','Remove')]
    [string]$Mode = 'Install',
    [string]$PublicUrl,
    [string]$AllowedEmail
)
$ErrorActionPreference = 'Stop'
$root = Join-Path $env:LOCALAPPDATA 'WDTECH\Ngrok'
$task = 'WDTECH-ForcaVendas-Ngrok'
$runner = Join-Path $root 'setup_ngrok_tunnel.ps1'
$settings = Join-Path $root 'settings.json'
$policy = Join-Path $root 'policy.json'
$log = Join-Path $root 'ngrok.log'
$origin = 'http://127.0.0.1:5080'

function Get-Agent {
    $cmd = Get-Command ngrok.exe -CommandType Application -ErrorAction SilentlyContinue
    if (-not $cmd) { throw 'ngrok.exe nao encontrado. Instale e autentique na mesma conta Windows.' }
    return $cmd.Source
}

if ($Mode -eq 'Status') {
    Get-ScheduledTask -TaskName $task -ErrorAction SilentlyContinue |
        Select-Object TaskName, State
    Get-ScheduledTaskInfo -TaskName $task -ErrorAction SilentlyContinue |
        Select-Object LastRunTime, LastTaskResult, NextRunTime
    Get-Process ngrok -ErrorAction SilentlyContinue | Select-Object Id, StartTime
    try {
        $h = Invoke-RestMethod "$origin/api/health" -TimeoutSec 5
        Write-Host "WDTECH: $($h.status); ERP write: $($h.erpWriteEnabled)"
    } catch { Write-Warning 'API local indisponivel.' }
    if (Test-Path $settings) {
        $s = Get-Content $settings -Raw | ConvertFrom-Json
        Write-Host "URL: $($s.url)"
        & curl.exe -sS -o NUL -w "HTTP externo sem login: %{http_code}" --connect-timeout 10 --max-time 20 "$($s.url)/api/health"
        Write-Host ''
        Write-Host 'Esperado: redirecionamento OAuth ou aviso ngrok; 404 nao confirma endpoint ativo.'
    }
    Write-Host "Log local: $log"
    exit 0
}

if ($Mode -eq 'Stop' -or $Mode -eq 'Remove') {
    if (Get-ScheduledTask -TaskName $task -ErrorAction SilentlyContinue) {
        Stop-ScheduledTask -TaskName $task -ErrorAction SilentlyContinue
        Disable-ScheduledTask -TaskName $task | Out-Null
        if ($Mode -eq 'Remove') {
            Unregister-ScheduledTask -TaskName $task -Confirm:$false
        }
    }
    Write-Host 'Tarefa desabilitada. Confira no painel ngrok se o endpoint saiu do ar.'
    exit 0
}

if ($Mode -eq 'Start') {
    if (-not (Test-Path $settings) -or -not (Test-Path $policy)) {
        throw 'Configuracao ausente. Execute Install.'
    }
    Enable-ScheduledTask -TaskName $task | Out-Null
    Start-ScheduledTask -TaskName $task
    exit 0
}

if ($Mode -eq 'Run') {
    try {
        $s = Get-Content $settings -Raw | ConvertFrom-Json
        if ($s.url -notmatch '^https://[a-z0-9-]+\.ngrok-free\.(dev|app)$') {
            throw 'URL invalida.'
        }
        if ($s.email -notmatch '^[a-zA-Z0-9._%+-]+@[a-zA-Z0-9.-]+\.[a-zA-Z]{2,}$') {
            throw 'E-mail invalido.'
        }
        $agent = Get-Agent
        # Aguarda a API local; nunca cria rota sem politica OAuth.
        $ready = $false
        for ($i = 0; $i -lt 12; $i++) {
            try {
                $h = Invoke-RestMethod "$origin/api/health" -TimeoutSec 5
                if ($h.status -eq 'healthy') { $ready = $true; break }
            } catch {}
            Start-Sleep -Seconds 5
        }
        if (-not $ready) { throw 'API local nao saudavel.' }
        # Reconstroi a politica a partir dos parametros locais, sem fallback publico.
        $p = @{
            on_http_request = @(
                @{
                    expressions = @("req.url.path.startsWith('/swagger')")
                    actions = @(@{ type = 'deny'; config = @{ status_code = 403 } })
                },
                @{ actions = @(@{ type = 'oauth'; config = @{ provider = 'google' } }) },
                @{
                    expressions = @("actions.ngrok.oauth.identity.email != '$($s.email)'")
                    actions = @(@{ type = 'deny'; config = @{ status_code = 403 } })
                }
            )
        }
        $p | ConvertTo-Json -Depth 12 | Set-Content $policy -Encoding ASCII
        if ((Test-Path $log) -and (Get-Item $log).Length -gt 10MB) {
            Move-Item $log "$log.old" -Force
        }
        & $agent http $origin "--url=$($s.url)" "--traffic-policy-file=$policy" '--inspect=false' "--log=$log" '--log-level=info'
        # Mesmo uma saida limpa inesperada deve permitir reinicio pelo Agendador.
        exit 1
    } catch {
        Add-Content (Join-Path $root 'runner-errors.log') "$(Get-Date -Format o) $($_.Exception.Message)"
        exit 1
    }
}

$agent = Get-Agent
& $agent config check
if ($LASTEXITCODE -ne 0) { throw 'Configuracao ngrok invalida.' }
if (Get-Process ngrok -ErrorAction SilentlyContinue) {
    throw 'Ja existe ngrok em execucao. Encerre somente o tunel manual WDTECH e repita.'
}
if (Get-ScheduledTask -TaskName $task -ErrorAction SilentlyContinue) {
    throw 'Tarefa WDTECH ja existe. Use Status, Start ou Stop; para reconfigurar, use Remove primeiro.'
}
$health = Invoke-RestMethod "$origin/api/health" -TimeoutSec 5
if ($health.status -ne 'healthy') { throw 'API local nao saudavel.' }
if (-not $PublicUrl) { $PublicUrl = Read-Host 'URL HTTPS gratuita atribuida na conta ngrok' }
$PublicUrl = $PublicUrl.Trim().TrimEnd('/')
if ($PublicUrl -notmatch '^https://[a-z0-9-]+\.ngrok-free\.(dev|app)$') {
    throw 'Informe a URL ngrok-free.dev ou ngrok-free.app atribuida a sua conta.'
}
if (-not $AllowedEmail) { $AllowedEmail = Read-Host 'E-mail Google autorizado' }
$AllowedEmail = $AllowedEmail.Trim().ToLowerInvariant()
if ($AllowedEmail -notmatch '^[a-z0-9._%+-]+@[a-z0-9.-]+\.[a-z]{2,}$') { throw 'E-mail invalido.' }
Write-Warning "ERP write atual: $($health.erpWriteEnabled). Nao faca vendas reais neste teste."
if ((Read-Host 'Digite TESTE para autorizar a publicacao protegida') -cne 'TESTE') {
    throw 'Publicacao cancelada.'
}
New-Item -ItemType Directory -Path $root -Force | Out-Null
if ($PSCommandPath -ne $runner) { Copy-Item -LiteralPath $PSCommandPath -Destination $runner -Force }
# O usuario executa o script versionado localmente; apenas a copia revisada e desbloqueada.
Unblock-File -LiteralPath $runner
@{ url = $PublicUrl; email = $AllowedEmail } |
    ConvertTo-Json | Set-Content -LiteralPath $settings -Encoding ASCII
# O runner gera a politica real antes de iniciar o agente.
'{}' | Set-Content -LiteralPath $policy -Encoding ASCII
$user = [Security.Principal.WindowsIdentity]::GetCurrent().Name
$ps = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
$action = New-ScheduledTaskAction -Execute $ps -Argument "-NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -WindowStyle Hidden -File `"$runner`" -Mode Run" -WorkingDirectory $root
$trigger = New-ScheduledTaskTrigger -AtLogOn -User $user
$principal = New-ScheduledTaskPrincipal -UserId $user -LogonType Interactive -RunLevel Limited
$options = New-ScheduledTaskSettingsSet -ExecutionTimeLimit ([TimeSpan]::Zero) -RestartCount 10 -RestartInterval (New-TimeSpan -Minutes 1) -MultipleInstances IgnoreNew -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -StartWhenAvailable
Register-ScheduledTask -TaskName $task -Action $action -Trigger $trigger -Principal $principal -Settings $options -Description 'WDTECH ngrok OAuth; inicia no logon do usuario' | Out-Null
Start-ScheduledTask -TaskName $task
Write-Host "Tarefa criada. URL: $PublicUrl"
Write-Host "Verifique com: & '$runner' -Mode Status"
Write-Host "Log: $log"
Write-Host 'Abertura externa e bloqueio de conta nao autorizada ainda precisam ser validados.'
