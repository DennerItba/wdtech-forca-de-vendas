namespace WdtechForcaVendas.Api.Configuration;

public sealed class AppOptions
{
    public bool ErpWriteEnabled { get; set; } = false;
    public string LocalDatabasePath { get; set; } = "local-data/wdtech_local.db";
    public string JwtIssuer { get; set; } = "WDTECH.ForcaVendas";
    public string JwtAudience { get; set; } = "WDTECH.ForcaVendas.Client";
    public string JwtSecret { get; set; } = "WDTECH_DEV_JWT_SECRET_CHANGE_IN_PRODUCTION_2026_32CHARS_MIN";
    public int JwtExpirationMinutes { get; set; } = 480;
    public string ConfigEncryptionKey { get; set; } = "WDTECH_DEV_AES256_KEY_CHANGE_IN_PRODUCTION_32B";
    public string NereusIntermediaryBaseUrl { get; set; } = string.Empty;
}

public sealed class ErpConnectionConfig
{
    public string Host { get; set; } = "localhost";
    public int Port { get; set; } = 5432;
    public string Database { get; set; } = "ansg";
    public string Username { get; set; } = "postgres";
    public string Password { get; set; } = string.Empty;
    public long EmpresaId { get; set; } = 1;
}
