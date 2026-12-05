using System.Security.Cryptography;
using System.Text.Json;

namespace WdtechForcaVendas.Api.Security;

/// <summary>
/// Garante que nenhuma chave criptográfica padrão/estática seja usada.
/// Prioriza variáveis de ambiente fortes (>= 32 caracteres); caso ausentes em execução local,
/// gera chaves aleatórias de 256 bits e persiste exclusivamente em local-data/ (fora do Git).
/// </summary>
public static class LocalSecretKeyStore
{
    private sealed record PersistedKeys(string JwtSecret, string ConfigEncryptionKey, DateTime CreatedAtUtc);

    public static (string JwtSecret, string ConfigEncryptionKey) ResolveOrGenerateKeys(string localDatabasePath)
    {
        var envJwt = Environment.GetEnvironmentVariable("JWT_SECRET");
        var envEnc = Environment.GetEnvironmentVariable("CONFIG_ENCRYPTION_KEY");

        ValidateIfProvided("JWT_SECRET", envJwt);
        ValidateIfProvided("CONFIG_ENCRYPTION_KEY", envEnc);

        if (!string.IsNullOrWhiteSpace(envJwt) && !string.IsNullOrWhiteSpace(envEnc))
            return (envJwt.Trim(), envEnc.Trim());

        var dbFullPath = Path.GetFullPath(localDatabasePath);
        var dir = Path.GetDirectoryName(dbFullPath) ?? Directory.GetCurrentDirectory();
        Directory.CreateDirectory(dir);
        var keyFile = Path.Combine(dir, "wdtech_runtime_keys.json");

        PersistedKeys? persisted = null;
        if (File.Exists(keyFile))
        {
            persisted = JsonSerializer.Deserialize<PersistedKeys>(File.ReadAllText(keyFile));
        }

        if (persisted is null || !IsStrongKey(persisted.JwtSecret) || !IsStrongKey(persisted.ConfigEncryptionKey))
        {
            persisted = new PersistedKeys(
                JwtSecret: Convert.ToBase64String(RandomNumberGenerator.GetBytes(48)),
                ConfigEncryptionKey: Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
                CreatedAtUtc: DateTime.UtcNow);

            File.WriteAllText(keyFile, JsonSerializer.Serialize(persisted, new JsonSerializerOptions { WriteIndented = true }));
        }

        return (
            string.IsNullOrWhiteSpace(envJwt) ? persisted.JwtSecret : envJwt.Trim(),
            string.IsNullOrWhiteSpace(envEnc) ? persisted.ConfigEncryptionKey : envEnc.Trim());
    }

    private static void ValidateIfProvided(string name, string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return;
        if (!IsStrongKey(value))
            throw new InvalidOperationException(
                $"A chave de segurança '{name}' é fraca ou usa valor padrão/placeholder. Configure uma chave forte com pelo menos 32 caracteres.");
    }

    public static bool IsStrongKey(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Trim().Length < 32)
            return false;
        if (value.Contains("CHANGE_IN_PRODUCTION", StringComparison.OrdinalIgnoreCase)
            || value.Contains("WDTECH_DEV_", StringComparison.OrdinalIgnoreCase)
            || value.Contains("ALTERE_AQUI", StringComparison.OrdinalIgnoreCase))
            return false;
        return true;
    }
}
