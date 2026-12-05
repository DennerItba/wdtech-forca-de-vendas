<#
.SYNOPSIS
    Cria ou atualiza um usuário PostgreSQL exclusivo para leitura (wdtech_ro) no banco ANSG.
.DESCRIPTION
    Elimina o uso do superusuário 'postgres' pela API WDTECH Força de Vendas.
    Concede apenas CONNECT, USAGE no schema public e SELECT em todas as tabelas/views,
    com default_transaction_read_only = on no próprio papel do PostgreSQL.
#>
[CmdletBinding()]
param(
    [string]$ReadOnlyRole = "wdtech_ro",
    [string]$ReadOnlyPassword = "",
    [string]$Database = "ansg",
    [string]$WorkspaceDir = ""
)

$ErrorActionPreference = "Stop"
if ([string]::IsNullOrWhiteSpace($WorkspaceDir)) {
    $WorkspaceDir = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
}

# Carrega credenciais administrativas do .env.local no processo (sem exibir)
$envFile = Join-Path $WorkspaceDir ".env.local"
if (Test-Path $envFile) {
    Get-Content $envFile | Where-Object { $_ -and -not $_.StartsWith("#") } | ForEach-Object {
        $parts = $_ -split "=", 2
        if ($parts.Length -eq 2) {
            [Environment]::SetEnvironmentVariable($parts[0].Trim(), $parts[1].Trim(), "Process")
        }
    }
}

if ([string]::IsNullOrWhiteSpace($ReadOnlyPassword)) {
    $bytes = New-Object byte[] 24
    [System.Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
    $ReadOnlyPassword = [Convert]::ToBase64String($bytes) -replace '[^a-zA-Z0-9]', ''
    $ReadOnlyPassword = $ReadOnlyPassword.Substring(0, 24)
}

$psql = Get-ChildItem "C:\Program Files\PostgreSQL\*\bin\psql.exe" -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $psql) { throw "psql.exe não encontrado em C:\Program Files\PostgreSQL." }

$safePass = $ReadOnlyPassword.Replace("'", "''")
$sql = @"
DO `$`$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = '$ReadOnlyRole') THEN
        CREATE ROLE $ReadOnlyRole LOGIN PASSWORD '$safePass' NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT;
    ELSE
        ALTER ROLE $ReadOnlyRole WITH LOGIN PASSWORD '$safePass' NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT;
    END IF;
END
`$`$;

ALTER ROLE $ReadOnlyRole SET default_transaction_read_only = on;
REVOKE ALL ON DATABASE $Database FROM $ReadOnlyRole;
REVOKE CREATE ON SCHEMA public FROM $ReadOnlyRole;
GRANT CONNECT ON DATABASE $Database TO $ReadOnlyRole;
GRANT USAGE ON SCHEMA public TO $ReadOnlyRole;
GRANT SELECT ON ALL TABLES IN SCHEMA public TO $ReadOnlyRole;
ALTER DEFAULT PRIVILEGES IN SCHEMA public GRANT SELECT ON TABLES TO $ReadOnlyRole;
"@

& $psql.FullName -v ON_ERROR_STOP=1 -d $Database -c $sql | Out-Null
if ($LASTEXITCODE -ne 0) { throw "Falha ao provisionar role $ReadOnlyRole." }

Write-Host "[WDTECH Security] Role '$ReadOnlyRole' provisionada com sucesso em '$Database' (somente leitura, NOSUPERUSER)."
Write-Host "[WDTECH Security] Atualize PGUSER=$ReadOnlyRole e a senha correspondente na tela Admin ou em .env.local."
