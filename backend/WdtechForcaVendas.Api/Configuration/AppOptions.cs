namespace WdtechForcaVendas.Api.Configuration;

public sealed class AppOptions
{
    public bool ErpWriteEnabled { get; set; } = false;
    public string LocalDatabasePath { get; set; } = "local-data/wdtech_local.db";
    public string JwtIssuer { get; set; } = "WDTECH.ForcaVendas";
    public string JwtAudience { get; set; } = "WDTECH.ForcaVendas.Client";
    public string JwtSecret { get; set; } = string.Empty;
    public int JwtExpirationMinutes { get; set; } = 480;
    public string ConfigEncryptionKey { get; set; } = string.Empty;
    public string NereusIntermediaryBaseUrl { get; set; } = string.Empty;
    public string NereusOrderPath { get; set; } = "/datasnap/rest/TDynamicServerModuleSession/%22CallMethodOnServerJSON%22/PRV_TB_PDV/ProcPedido/";
    public string NereusDataSnapUsername { get; set; } = string.Empty;
    public string NereusDataSnapPassword { get; set; } = string.Empty;
    public string NereusAuthToken { get; set; } = string.Empty;
    public int NereusTimeoutSeconds { get; set; } = 15;
    public int NereusMaxRetries { get; set; } = 2;
    /// <summary>
    /// Somente true quando a idempotência no serviço intermediário Nereus for formalmente comprovada.
    /// Enquanto false, falhas com resultado desconhecido (timeout/rede/5xx) NUNCA são repetidas automaticamente.
    /// </summary>
    public bool NereusIdempotencyVerified { get; set; } = false;
    public string AppVersion { get; set; } = "1.0.0-rc.1";
    public DateTime StartedAtUtc { get; set; } = DateTime.UtcNow;
    public bool AllowDevSeed { get; set; } = false;
    public bool SwaggerEnabled { get; set; } = false;
    public string BackupRootPath { get; set; } = @"C:\WDTECH\ForcaVendas\Backups";
}

public sealed class ErpConnectionConfig
{
    public string Host { get; set; } = "localhost";
    public int Port { get; set; } = 5432;
    public string Database { get; set; } = "ansg";
    public string Username { get; set; } = "wdtech_ro";
    public string Password { get; set; } = string.Empty;
    public long EmpresaId { get; set; } = 1;
    public long? EstacaoId { get; set; }
    public long? PdvSelecionadoId { get; set; }
}
