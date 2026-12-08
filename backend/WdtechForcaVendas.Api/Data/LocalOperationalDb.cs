using System.Text.Json;
using Microsoft.Data.Sqlite;
using WdtechForcaVendas.Api.Configuration;
using WdtechForcaVendas.Api.Models;
using WdtechForcaVendas.Api.Security;

namespace WdtechForcaVendas.Api.Data;

public sealed class LocalOperationalDb
{
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);
    private readonly string _connectionString;
    private readonly CredentialProtector _protector;
    private readonly ErpConnectionConfig _initialEnvConfig;
    private readonly AppOptions _options;

    public LocalOperationalDb(AppOptions options, CredentialProtector protector, ErpConnectionConfig initialEnvConfig)
    {
        _options = options;
        _protector = protector;
        _initialEnvConfig = initialEnvConfig;

        var fullPath = Path.GetFullPath(options.LocalDatabasePath);
        var dir = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrWhiteSpace(dir))
            Directory.CreateDirectory(dir);

        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = fullPath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Shared
        }.ToString();

        InitializeSchema();
    }

    private SqliteConnection OpenConnection()
    {
        var conn = new SqliteConnection(_connectionString);
        conn.Open();
        return conn;
    }

    private void InitializeSchema()
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            PRAGMA journal_mode = WAL;

            CREATE TABLE IF NOT EXISTS erp_config (
                id INTEGER PRIMARY KEY CHECK (id = 1),
                host TEXT NOT NULL,
                port INTEGER NOT NULL,
                database_name TEXT NOT NULL,
                username TEXT NOT NULL,
                password_enc TEXT NOT NULL,
                empresa_id INTEGER NOT NULL,
                updated_at_utc TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS nereus_datasnap_config (
                id INTEGER PRIMARY KEY CHECK (id = 1),
                base_url TEXT NOT NULL,
                order_path TEXT NOT NULL,
                username TEXT NOT NULL,
                password_enc TEXT NOT NULL,
                auth_token_enc TEXT NOT NULL,
                updated_at_utc TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS app_users (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                username TEXT NOT NULL UNIQUE,
                password_hash TEXT NOT NULL,
                nome TEXT NOT NULL,
                role TEXT NOT NULL,
                id_ven INTEGER NOT NULL,
                id_emp INTEGER NOT NULL,
                ativo INTEGER NOT NULL DEFAULT 1
            );

            CREATE TABLE IF NOT EXISTS local_orders (
                operation_uuid TEXT PRIMARY KEY,
                id_emp INTEGER NOT NULL,
                id_ven INTEGER NOT NULL,
                id_cli INTEGER NOT NULL,
                cliente_nome TEXT NOT NULL,
                tipo TEXT NOT NULL,
                status TEXT NOT NULL,
                id_pgto INTEGER NULL,
                pgto_descricao TEXT NULL,
                parcelas INTEGER NOT NULL DEFAULT 1,
                observacoes TEXT NULL,
                subtotal REAL NOT NULL,
                vr_desconto REAL NOT NULL,
                per_desconto REAL NOT NULL,
                vr_total REAL NOT NULL,
                items_json TEXT NOT NULL,
                revalidation_json TEXT NULL,
                erp_pedido_id TEXT NULL,
                erp_mensagem TEXT NULL,
                erp_integrado INTEGER NOT NULL DEFAULT 0,
                created_at_utc TEXT NOT NULL,
                updated_at_utc TEXT NOT NULL,
                synced_at_utc TEXT NULL,
                sync_in_flight_at_utc TEXT NULL
            );

            CREATE INDEX IF NOT EXISTS idx_local_orders_emp_ven ON local_orders(id_emp, id_ven, status);

            CREATE TABLE IF NOT EXISTS sync_error_log (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                operation_uuid TEXT NOT NULL,
                attempted_at_utc TEXT NOT NULL,
                error_code TEXT NOT NULL,
                error_message TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS audit_log (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                timestamp_utc TEXT NOT NULL,
                username TEXT NOT NULL,
                role TEXT NOT NULL,
                id_emp INTEGER NOT NULL,
                id_ven INTEGER NOT NULL,
                action TEXT NOT NULL,
                resource TEXT NOT NULL,
                details TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS discount_approvals (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                operation_uuid TEXT NOT NULL,
                id_emp INTEGER NOT NULL,
                requested_by_ven INTEGER NOT NULL,
                approved_by_username TEXT NOT NULL,
                approved_by_nome TEXT NOT NULL,
                max_approved_discount_pct REAL NOT NULL,
                reason TEXT NOT NULL,
                created_at_utc TEXT NOT NULL,
                expires_at_utc TEXT NOT NULL,
                consumed_at_utc TEXT NULL
            );

            CREATE INDEX IF NOT EXISTS idx_discount_approvals_lookup
                ON discount_approvals(operation_uuid, id_emp, requested_by_ven);

            CREATE TABLE IF NOT EXISTS integration_attempts (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                operation_uuid TEXT NOT NULL,
                id_emp INTEGER NOT NULL,
                id_ven INTEGER NOT NULL,
                attempts_made INTEGER NOT NULL,
                attempted_at_utc TEXT NOT NULL,
                duration_ms INTEGER NOT NULL,
                http_status_code INTEGER NULL,
                outcome TEXT NOT NULL,
                code TEXT NOT NULL,
                erp_pedido_id TEXT NULL,
                message TEXT NOT NULL
            );

            CREATE INDEX IF NOT EXISTS idx_integration_attempts_emp
                ON integration_attempts(id_emp, id DESC);

            CREATE TABLE IF NOT EXISTS commercial_visits (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                operation_uuid TEXT NOT NULL UNIQUE,
                id_emp INTEGER NOT NULL,
                id_ven INTEGER NOT NULL,
                id_cli INTEGER NOT NULL,
                cliente_nome TEXT NOT NULL,
                status TEXT NOT NULL DEFAULT 'agendada',
                agendada_para_utc TEXT NULL,
                checkin_at_utc TEXT NULL,
                checkin_lat REAL NULL,
                checkin_lng REAL NULL,
                checkout_at_utc TEXT NULL,
                checkout_lat REAL NULL,
                checkout_lng REAL NULL,
                observacoes TEXT NULL,
                pedido_uuid TEXT NULL,
                created_at_utc TEXT NOT NULL,
                updated_at_utc TEXT NOT NULL
            );

            CREATE INDEX IF NOT EXISTS idx_commercial_visits_scope
                ON commercial_visits(id_emp, id_ven, id DESC);
            """;
        cmd.ExecuteNonQuery();

        // Migração segura caso o banco local já exista sem as colunas novas
        foreach (var alterSql in new[]
        {
            "ALTER TABLE discount_approvals ADD COLUMN consumed_at_utc TEXT NULL;",
            "ALTER TABLE local_orders ADD COLUMN sync_in_flight_at_utc TEXT NULL;",
            "ALTER TABLE erp_config ADD COLUMN estacao_id INTEGER NULL;",
            "ALTER TABLE erp_config ADD COLUMN pdv_selecionado_id INTEGER NULL;",
            "ALTER TABLE local_orders ADD COLUMN payments_json TEXT NULL;",
            "ALTER TABLE local_orders ADD COLUMN id_ope INTEGER NULL;"
        })
        {
            try
            {
                using var alter = conn.CreateCommand();
                alter.CommandText = alterSql;
                alter.ExecuteNonQuery();
            }
            catch (SqliteException)
            {
                // Coluna já existe
            }
        }

        // Proteção contra duplicidade após reinicialização/crash da API:
        // Qualquer pedido interrompido em trânsito (sync_in_flight_at_utc != NULL) passa a 'resultado_desconhecido'
        RecoverInterruptedInFlightOrders(conn);

        SeedDefaultUsers(conn);
        SeedInitialErpConfig(conn);
    }

    private void SeedDefaultUsers(SqliteConnection conn)
    {
        using var check = conn.CreateCommand();
        check.CommandText = "SELECT COUNT(1) FROM app_users;";
        var count = Convert.ToInt64(check.ExecuteScalar());
        if (count > 0) return;

        if (_options.AllowDevSeed)
        {
            var devSeeds = new[]
            {
                ("admin", "Admin@2026", "Administrador WDTECH", "Admin", 1L, _initialEnvConfig.EmpresaId),
                ("gerente", "Gerente@2026", "Gerente Comercial", "Gerente", 1L, _initialEnvConfig.EmpresaId),
                ("vendedor", "Vendas@2026", "Vendedor Externo", "Vendedor", 1L, _initialEnvConfig.EmpresaId),
            };

            foreach (var (username, pass, nome, role, idVen, idEmp) in devSeeds)
            {
                InsertUser(conn, username, pass, nome, role, idVen, idEmp);
            }
            return;
        }

        // Produção: elimina credenciais padrão estáticas; gera senha aleatória forte gravada apenas em local-data/
        var adminUser = Environment.GetEnvironmentVariable("WDTECH_BOOTSTRAP_ADMIN_USER") ?? "wdtech_admin";
        var adminPass = Environment.GetEnvironmentVariable("WDTECH_BOOTSTRAP_ADMIN_PASSWORD");
        if (string.IsNullOrWhiteSpace(adminPass) || adminPass.Length < 12)
        {
            var bytes = System.Security.Cryptography.RandomNumberGenerator.GetBytes(18);
            adminPass = Convert.ToBase64String(bytes).Replace('+', 'A').Replace('/', '9').Replace("=", "") + "!W9";
            var dbDir = Path.GetDirectoryName(Path.GetFullPath(_options.LocalDatabasePath)) ?? Directory.GetCurrentDirectory();
            var credFile = Path.Combine(dbDir, "initial_admin_credentials.txt");
            File.WriteAllText(credFile,
                $"Usuario={adminUser}{Environment.NewLine}SenhaInicial={adminPass}{Environment.NewLine}GeradoEmUtc={DateTime.UtcNow:O}{Environment.NewLine}Altere esta senha apos o primeiro acesso e remova este arquivo.{Environment.NewLine}");
        }

        InsertUser(conn, adminUser, adminPass, "Administrador WDTECH", "Admin", 1L, _initialEnvConfig.EmpresaId);
    }

    private static void InsertUser(SqliteConnection conn, string username, string pass, string nome, string role, long idVen, long idEmp)
    {
        using var ins = conn.CreateCommand();
        ins.CommandText = """
            INSERT INTO app_users (username, password_hash, nome, role, id_ven, id_emp, ativo)
            VALUES ($u, $p, $n, $r, $v, $e, 1);
            """;
        ins.Parameters.AddWithValue("$u", username);
        ins.Parameters.AddWithValue("$p", CredentialProtector.HashPassword(pass));
        ins.Parameters.AddWithValue("$n", nome);
        ins.Parameters.AddWithValue("$r", role);
        ins.Parameters.AddWithValue("$v", idVen);
        ins.Parameters.AddWithValue("$e", idEmp);
        ins.ExecuteNonQuery();
    }

    public int CountActiveUsers()
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(1) FROM app_users WHERE ativo = 1;";
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    private void SeedInitialErpConfig(SqliteConnection conn)
    {
        using var check = conn.CreateCommand();
        check.CommandText = "SELECT COUNT(1) FROM erp_config WHERE id = 1;";
        var count = Convert.ToInt64(check.ExecuteScalar());
        if (count > 0) return;

        using var ins = conn.CreateCommand();
        ins.CommandText = """
            INSERT INTO erp_config (id, host, port, database_name, username, password_enc, empresa_id, updated_at_utc)
            VALUES (1, $h, $p, $d, $u, $pw, $e, $ts);
            """;
        ins.Parameters.AddWithValue("$h", _initialEnvConfig.Host);
        ins.Parameters.AddWithValue("$p", _initialEnvConfig.Port);
        ins.Parameters.AddWithValue("$d", _initialEnvConfig.Database);
        ins.Parameters.AddWithValue("$u", _initialEnvConfig.Username);
        ins.Parameters.AddWithValue("$pw", _protector.Encrypt(_initialEnvConfig.Password));
        ins.Parameters.AddWithValue("$e", _initialEnvConfig.EmpresaId);
        ins.Parameters.AddWithValue("$ts", DateTime.UtcNow.ToString("O"));
        ins.ExecuteNonQuery();
    }

    public ErpConnectionConfig GetErpConfig()
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT host, port, database_name, username, password_enc, empresa_id, estacao_id, pdv_selecionado_id FROM erp_config WHERE id = 1;";
        using var reader = cmd.ExecuteReader();
        if (!reader.Read())
            return _initialEnvConfig;

        return new ErpConnectionConfig
        {
            Host = reader.GetString(0),
            Port = reader.GetInt32(1),
            Database = reader.GetString(2),
            Username = reader.GetString(3),
            Password = _protector.Decrypt(reader.GetString(4)),
            EmpresaId = reader.GetInt64(5),
            EstacaoId = reader.IsDBNull(6) ? null : reader.GetInt64(6),
            PdvSelecionadoId = reader.IsDBNull(7) ? null : reader.GetInt64(7)
        };
    }

    public void SaveErpConfig(UpdateErpConfigRequest req)
    {
        var current = GetErpConfig();
        var effectivePassword = string.IsNullOrEmpty(req.Password) ? current.Password : req.Password;
        var effectiveEstacao = req.EstacaoId ?? current.EstacaoId;
        var effectivePdvSelecionado = req.PdvSelecionadoId;

        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            UPDATE erp_config
               SET host = $h,
                   port = $p,
                   database_name = $d,
                   username = $u,
                   password_enc = $pw,
                   empresa_id = $e,
                   estacao_id = $est,
                   pdv_selecionado_id = $pdvSel,
                   updated_at_utc = $ts
             WHERE id = 1;
            """;
        cmd.Parameters.AddWithValue("$h", req.Host.Trim());
        cmd.Parameters.AddWithValue("$p", req.Port);
        cmd.Parameters.AddWithValue("$d", req.Database.Trim());
        cmd.Parameters.AddWithValue("$u", req.Username.Trim());
        cmd.Parameters.AddWithValue("$pw", _protector.Encrypt(effectivePassword));
        cmd.Parameters.AddWithValue("$e", req.EmpresaId);
        cmd.Parameters.AddWithValue("$est", (object?)effectiveEstacao ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$pdvSel", (object?)effectivePdvSelecionado ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$ts", DateTime.UtcNow.ToString("O"));
        cmd.ExecuteNonQuery();
    }

    public NereusDataSnapConfig GetNereusDataSnapConfig()
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT base_url, order_path, username, password_enc, auth_token_enc FROM nereus_datasnap_config WHERE id = 1;";
        using var r = cmd.ExecuteReader();
        if (!r.Read())
        {
            return new NereusDataSnapConfig
            {
                BaseUrl = _options.NereusIntermediaryBaseUrl,
                OrderPath = _options.NereusOrderPath,
                Username = _options.NereusDataSnapUsername,
                Password = _options.NereusDataSnapPassword,
                AuthToken = _options.NereusAuthToken
            };
        }

        var passEnc = r.GetString(3);
        var tokEnc = r.GetString(4);
        return new NereusDataSnapConfig
        {
            BaseUrl = r.GetString(0),
            OrderPath = r.GetString(1),
            Username = r.GetString(2),
            Password = string.IsNullOrEmpty(passEnc) ? string.Empty : _protector.Decrypt(passEnc),
            AuthToken = string.IsNullOrEmpty(tokEnc) ? string.Empty : _protector.Decrypt(tokEnc)
        };
    }

    public void SaveNereusDataSnapConfig(UpdateNereusConfigRequest req)
    {
        var current = GetNereusDataSnapConfig();
        var effectivePass = string.IsNullOrEmpty(req.Password) ? current.Password : req.Password;
        var effectiveToken = string.IsNullOrEmpty(req.AuthToken) ? current.AuthToken : req.AuthToken;
        var effectivePath = string.IsNullOrWhiteSpace(req.OrderPath)
            ? "/datasnap/rest/TDynamicServerModuleSession/%22CallMethodOnServerJSON%22/PRV_TB_PDV/ProcPedido/"
            : req.OrderPath.Trim();

        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO nereus_datasnap_config (id, base_url, order_path, username, password_enc, auth_token_enc, updated_at_utc)
            VALUES (1, $u, $p, $usr, $pw, $tk, $ts)
            ON CONFLICT(id) DO UPDATE SET
                base_url = excluded.base_url,
                order_path = excluded.order_path,
                username = excluded.username,
                password_enc = excluded.password_enc,
                auth_token_enc = excluded.auth_token_enc,
                updated_at_utc = excluded.updated_at_utc;
            """;
        cmd.Parameters.AddWithValue("$u", req.BaseUrl.Trim());
        cmd.Parameters.AddWithValue("$p", effectivePath);
        cmd.Parameters.AddWithValue("$usr", (req.Username ?? string.Empty).Trim());
        cmd.Parameters.AddWithValue("$pw", string.IsNullOrEmpty(effectivePass) ? string.Empty : _protector.Encrypt(effectivePass));
        cmd.Parameters.AddWithValue("$tk", string.IsNullOrEmpty(effectiveToken) ? string.Empty : _protector.Encrypt(effectiveToken));
        cmd.Parameters.AddWithValue("$ts", DateTime.UtcNow.ToString("O"));
        cmd.ExecuteNonQuery();
    }

    public string? GetRawDataSnapPasswordCiphertext()
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT password_enc FROM nereus_datasnap_config WHERE id = 1;";
        return cmd.ExecuteScalar() as string;
    }

    public AppUserRecord? FindUserByUsername(string username)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, username, password_hash, nome, role, id_ven, id_emp, ativo
              FROM app_users
             WHERE lower(username) = lower($u) AND ativo = 1;
            """;
        cmd.Parameters.AddWithValue("$u", username.Trim());
        using var r = cmd.ExecuteReader();
        if (!r.Read()) return null;

        return new AppUserRecord(
            r.GetInt64(0),
            r.GetString(1),
            r.GetString(2),
            r.GetString(3),
            r.GetString(4),
            r.GetInt64(5),
            r.GetInt64(6),
            r.GetInt32(7) == 1);
    }

    // Credential management is confined to the application's SQLite database.
    public AppUserRecord? FindActiveUserById(long id)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, username, password_hash, nome, role, id_ven, id_emp, ativo
              FROM app_users WHERE id = $id AND ativo = 1;
            """;
        cmd.Parameters.AddWithValue("$id", id);
        using var r = cmd.ExecuteReader();
        if (!r.Read()) return null;
        return new AppUserRecord(r.GetInt64(0), r.GetString(1), r.GetString(2),
            r.GetString(3), r.GetString(4), r.GetInt64(5), r.GetInt64(6), r.GetInt32(7) == 1);
    }

    public IReadOnlyList<UserProfileDto> ListActiveUsers()
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, username, nome, role, id_ven, id_emp
              FROM app_users WHERE ativo = 1 ORDER BY nome, username;
            """;
        using var r = cmd.ExecuteReader();
        var users = new List<UserProfileDto>();
        while (r.Read())
            users.Add(new UserProfileDto(r.GetInt64(0), r.GetString(1), r.GetString(2),
                r.GetString(3), r.GetInt64(4), r.GetInt64(5)));
        return users;
    }

    public bool TryCreateSellerUser(AppUserRecord actor, string username, string passwordHash, long idVen, string sellerName)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO app_users (username, password_hash, nome, role, id_ven, id_emp, ativo)
            SELECT $name, $hash, $seller, 'Vendedor', $ven, a.id_emp, 1
              FROM app_users a
             WHERE a.id = $actor AND a.ativo = 1 AND a.role = 'Admin'
               AND a.username = $actorName AND a.password_hash = $actorHash
               AND NOT EXISTS (SELECT 1 FROM app_users u WHERE lower(u.username) = lower($name))
               AND NOT EXISTS (SELECT 1 FROM app_users u WHERE u.id_emp = a.id_emp
                   AND u.id_ven = $ven AND u.role = 'Vendedor' AND u.ativo = 1);
            """;
        cmd.Parameters.AddWithValue("$name", username);
        cmd.Parameters.AddWithValue("$hash", passwordHash);
        cmd.Parameters.AddWithValue("$seller", sellerName);
        cmd.Parameters.AddWithValue("$ven", idVen);
        cmd.Parameters.AddWithValue("$actor", actor.Id);
        cmd.Parameters.AddWithValue("$actorName", actor.Username);
        cmd.Parameters.AddWithValue("$actorHash", actor.PasswordHash);
        return cmd.ExecuteNonQuery() == 1;
    }

    public bool TryChangeUserCredentials(AppUserRecord actor, AppUserRecord target, string newUsername, string newPasswordHash)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        // Atomic compare-and-swap: reject concurrent changes and case-insensitive duplicates.
        // The actor must still be active and its credentials unchanged.
        cmd.CommandText = """
            UPDATE app_users SET username = $new, password_hash = $newHash
             WHERE id = $id AND ativo = 1 AND username = $old AND password_hash = $oldHash
               AND EXISTS (SELECT 1 FROM app_users a WHERE a.id = $actor
                   AND a.ativo = 1 AND a.username = $actorName AND a.password_hash = $actorHash
                   AND (a.id = $id OR a.role = 'Admin'))
               AND NOT EXISTS (SELECT 1 FROM app_users u
                   WHERE u.id <> $id AND lower(u.username) = lower($new));
            """;
        cmd.Parameters.AddWithValue("$new", newUsername);
        cmd.Parameters.AddWithValue("$newHash", newPasswordHash);
        cmd.Parameters.AddWithValue("$id", target.Id);
        cmd.Parameters.AddWithValue("$old", target.Username);
        cmd.Parameters.AddWithValue("$oldHash", target.PasswordHash);
        cmd.Parameters.AddWithValue("$actor", actor.Id);
        cmd.Parameters.AddWithValue("$actorName", actor.Username);
        cmd.Parameters.AddWithValue("$actorHash", actor.PasswordHash);
        return cmd.ExecuteNonQuery() == 1;
    }

    public DiscountApprovalRecord SaveDiscountApproval(
        string operationUuid,
        long idEmp,
        long requestedByVen,
        string approvedByUsername,
        string approvedByNome,
        decimal maxApprovedDiscountPct,
        string reason)
    {
        var now = DateTime.UtcNow;
        var expires = now.AddHours(2);

        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO discount_approvals (
                operation_uuid, id_emp, requested_by_ven,
                approved_by_username, approved_by_nome,
                max_approved_discount_pct, reason,
                created_at_utc, expires_at_utc
            ) VALUES ($uuid, $emp, $ven, $au, $an, $maxd, $reason, $now, $exp);
            SELECT last_insert_rowid();
            """;
        cmd.Parameters.AddWithValue("$uuid", operationUuid.Trim());
        cmd.Parameters.AddWithValue("$emp", idEmp);
        cmd.Parameters.AddWithValue("$ven", requestedByVen);
        cmd.Parameters.AddWithValue("$au", approvedByUsername);
        cmd.Parameters.AddWithValue("$an", approvedByNome);
        cmd.Parameters.AddWithValue("$maxd", (double)maxApprovedDiscountPct);
        cmd.Parameters.AddWithValue("$reason", reason.Trim());
        cmd.Parameters.AddWithValue("$now", now.ToString("O"));
        cmd.Parameters.AddWithValue("$exp", expires.ToString("O"));
        var id = Convert.ToInt64(cmd.ExecuteScalar());

        return new DiscountApprovalRecord(
            id, operationUuid.Trim(), idEmp, requestedByVen,
            approvedByUsername, approvedByNome, maxApprovedDiscountPct,
            reason.Trim(), now, expires);
    }

    public DiscountApprovalRecord? GetValidDiscountApproval(
        string operationUuid,
        long idEmp,
        long requestedByVen,
        bool allowConsumedForSameOrder = false)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = allowConsumedForSameOrder
            ? """
              SELECT id, operation_uuid, id_emp, requested_by_ven,
                     approved_by_username, approved_by_nome,
                     max_approved_discount_pct, reason, created_at_utc, expires_at_utc
                FROM discount_approvals
               WHERE operation_uuid = $uuid
                 AND id_emp = $emp
                 AND requested_by_ven = $ven
                 AND expires_at_utc >= $now
               ORDER BY id DESC
               LIMIT 1;
              """
            : """
              SELECT id, operation_uuid, id_emp, requested_by_ven,
                     approved_by_username, approved_by_nome,
                     max_approved_discount_pct, reason, created_at_utc, expires_at_utc
                FROM discount_approvals
               WHERE operation_uuid = $uuid
                 AND id_emp = $emp
                 AND requested_by_ven = $ven
                 AND consumed_at_utc IS NULL
                 AND expires_at_utc >= $now
               ORDER BY id DESC
               LIMIT 1;
              """;
        cmd.Parameters.AddWithValue("$uuid", operationUuid.Trim());
        cmd.Parameters.AddWithValue("$emp", idEmp);
        cmd.Parameters.AddWithValue("$ven", requestedByVen);
        cmd.Parameters.AddWithValue("$now", DateTime.UtcNow.ToString("O"));

        using var r = cmd.ExecuteReader();
        if (!r.Read()) return null;

        return new DiscountApprovalRecord(
            r.GetInt64(0),
            r.GetString(1),
            r.GetInt64(2),
            r.GetInt64(3),
            r.GetString(4),
            r.GetString(5),
            Convert.ToDecimal(r.GetDouble(6)),
            r.GetString(7),
            DateTime.Parse(r.GetString(8)).ToUniversalTime(),
            DateTime.Parse(r.GetString(9)).ToUniversalTime());
    }

    public bool ConsumeDiscountApproval(long approvalId, string operationUuid)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            UPDATE discount_approvals
               SET consumed_at_utc = $now
             WHERE id = $id
               AND operation_uuid = $uuid
               AND consumed_at_utc IS NULL;
            """;
        cmd.Parameters.AddWithValue("$now", DateTime.UtcNow.ToString("O"));
        cmd.Parameters.AddWithValue("$id", approvalId);
        cmd.Parameters.AddWithValue("$uuid", operationUuid.Trim());
        return cmd.ExecuteNonQuery() > 0;
    }

    public (LocalOrderDto Order, bool WasDuplicate) UpsertLocalOrder(
        CreateLocalOrderRequest req,
        long idEmp,
        long idVen,
        OrderRevalidationResultDto revalidation,
        long? idOpe = null)
    {
        using var conn = OpenConnection();
        using (var begin = conn.CreateCommand())
        {
            begin.CommandText = "BEGIN IMMEDIATE;";
            begin.ExecuteNonQuery();
        }

        try
        {
            string? existingStatus = null;
            using (var checkCmd = conn.CreateCommand())
            {
                checkCmd.CommandText = "SELECT status FROM local_orders WHERE operation_uuid = $uuid;";
                checkCmd.Parameters.AddWithValue("$uuid", req.OperationUuid.Trim());
                var obj = checkCmd.ExecuteScalar();
                if (obj is not null && obj != DBNull.Value)
                    existingStatus = Convert.ToString(obj);
            }

            if (existingStatus is not null && !req.SalvarComoRascunho && existingStatus != "rascunho" && existingStatus != "rejeitado")
            {
                using var commitDup = conn.CreateCommand();
                commitDup.CommandText = "COMMIT;";
                commitDup.ExecuteNonQuery();
                var dupOrder = GetLocalOrder(req.OperationUuid.Trim(), idEmp, isPrivileged: true, idVen: idVen)!;
                return (dupOrder, true);
            }

            var now = DateTime.UtcNow;
            var subtotal = revalidation.SubtotalRecalculado;
            var vrDesconto = revalidation.DescontoTotal;
            var vrTotal = revalidation.TotalRecalculado;
            var perDesconto = subtotal > 0 ? Math.Round((vrDesconto / subtotal) * 100m, 2) : 0m;
            var status = req.SalvarComoRascunho
                ? "rascunho"
                : (revalidation.IsValid ? "pendente" : "rejeitado");

            var itemsJson = JsonSerializer.Serialize(req.Itens, JsonOpts);
            var normalizedPgtos = WdtechForcaVendas.Api.Integration.OrderPaymentValidator.NormalizePayments(
                req.Pagamentos, req.IdPgto, req.PgtoDescricao, req.Parcelas, vrTotal);
            var paymentsJson = normalizedPgtos.Count > 0 ? JsonSerializer.Serialize(normalizedPgtos, JsonOpts) : null;
            var primaryPgto = normalizedPgtos.FirstOrDefault();
            var effectiveIdPgto = primaryPgto?.IdPgto ?? req.IdPgto;
            var effectivePgtoDesc = normalizedPgtos.Count > 1
                ? string.Join(" + ", normalizedPgtos.Select(p => p.Descricao ?? $"#{p.IdPgto}"))
                : (primaryPgto?.Descricao ?? req.PgtoDescricao);
            var effectiveParcelas = Math.Max(1, primaryPgto?.Parcelas ?? req.Parcelas);
            var revalJson = JsonSerializer.Serialize(revalidation, JsonOpts);
            var errSummary = string.Join(" ", revalidation.Issues.Where(i => i.Severity == "ERROR").Select(i => i.Message));
            var erpMsg = status == "pendente"
                ? "Pedido validado e pronto para envio ao Nereus."
                : status == "rejeitado"
                    ? (string.IsNullOrWhiteSpace(errSummary) ? "Pedido pendente de ajuste comercial." : errSummary)
                    : "Rascunho salvo localmente.";

            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO local_orders (
                    operation_uuid, id_emp, id_ven, id_ope, id_cli, cliente_nome, tipo, status,
                    id_pgto, pgto_descricao, parcelas, observacoes,
                    subtotal, vr_desconto, per_desconto, vr_total,
                    items_json, revalidation_json, erp_pedido_id, erp_mensagem, erp_integrado,
                    created_at_utc, updated_at_utc, synced_at_utc, payments_json
                ) VALUES (
                    $uuid, $emp, $ven, $ope, $cli, $clinome, $tipo, $status,
                    $pgto, $pgtodesc, $parc, $obs,
                    $sub, $desc, $pdesc, $tot,
                    $items, $reval, NULL, $msg, 0,
                    $now, $now, NULL, $pgtosJson
                )
                ON CONFLICT(operation_uuid) DO UPDATE SET
                    id_ven = excluded.id_ven,
                    id_ope = excluded.id_ope,
                    id_cli = excluded.id_cli,
                    cliente_nome = excluded.cliente_nome,
                    tipo = excluded.tipo,
                    status = excluded.status,
                    id_pgto = excluded.id_pgto,
                    pgto_descricao = excluded.pgto_descricao,
                    parcelas = excluded.parcelas,
                    observacoes = excluded.observacoes,
                    subtotal = excluded.subtotal,
                    vr_desconto = excluded.vr_desconto,
                    per_desconto = excluded.per_desconto,
                    vr_total = excluded.vr_total,
                    items_json = excluded.items_json,
                    revalidation_json = excluded.revalidation_json,
                    erp_mensagem = excluded.erp_mensagem,
                    updated_at_utc = excluded.updated_at_utc,
                    payments_json = excluded.payments_json;
                """;
            cmd.Parameters.AddWithValue("$uuid", req.OperationUuid.Trim());
            cmd.Parameters.AddWithValue("$emp", idEmp);
            cmd.Parameters.AddWithValue("$ven", idVen);
            cmd.Parameters.AddWithValue("$ope", (object?)(idOpe ?? req.IdOpe) ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$cli", req.IdCli);
            cmd.Parameters.AddWithValue("$clinome", req.ClienteNome);
            cmd.Parameters.AddWithValue("$tipo", string.IsNullOrWhiteSpace(req.Tipo) ? "" : req.Tipo.Trim().ToUpperInvariant());
            cmd.Parameters.AddWithValue("$status", status);
            cmd.Parameters.AddWithValue("$pgto", (object?)effectiveIdPgto ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$pgtodesc", (object?)effectivePgtoDesc ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$parc", effectiveParcelas);
            cmd.Parameters.AddWithValue("$obs", (object?)req.Observacoes ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$sub", (double)subtotal);
            cmd.Parameters.AddWithValue("$desc", (double)vrDesconto);
            cmd.Parameters.AddWithValue("$pdesc", (double)perDesconto);
            cmd.Parameters.AddWithValue("$tot", (double)vrTotal);
            cmd.Parameters.AddWithValue("$items", itemsJson);
            cmd.Parameters.AddWithValue("$reval", revalJson);
            cmd.Parameters.AddWithValue("$msg", erpMsg);
            cmd.Parameters.AddWithValue("$now", now.ToString("O"));
            cmd.Parameters.AddWithValue("$pgtosJson", (object?)paymentsJson ?? DBNull.Value);
            cmd.ExecuteNonQuery();

            using var commit = conn.CreateCommand();
            commit.CommandText = "COMMIT;";
            commit.ExecuteNonQuery();
        }
        catch
        {
            using var rollback = conn.CreateCommand();
            rollback.CommandText = "ROLLBACK;";
            rollback.ExecuteNonQuery();
            throw;
        }

        var saved = GetLocalOrder(req.OperationUuid.Trim(), idEmp, true, idVen)!;
        return (saved, false);
    }

    public LocalOrderDto? GetLocalOrder(string operationUuid, long idEmp, bool isPrivileged, long idVen)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = isPrivileged
            ? "SELECT * FROM local_orders WHERE operation_uuid = $uuid AND id_emp = $emp;"
            : "SELECT * FROM local_orders WHERE operation_uuid = $uuid AND id_emp = $emp AND id_ven = $ven;";
        cmd.Parameters.AddWithValue("$uuid", operationUuid);
        cmd.Parameters.AddWithValue("$emp", idEmp);
        if (!isPrivileged) cmd.Parameters.AddWithValue("$ven", idVen);

        using var r = cmd.ExecuteReader();
        return r.Read() ? ReadOrder(r) : null;
    }

    public IReadOnlyList<LocalOrderDto> ListLocalOrders(long idEmp, bool isPrivileged, long idVen, string? status = null)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        var sql = "SELECT * FROM local_orders WHERE id_emp = $emp";
        if (!isPrivileged) sql += " AND id_ven = $ven";
        if (!string.IsNullOrWhiteSpace(status)) sql += " AND status = $status";
        sql += " ORDER BY updated_at_utc DESC LIMIT 200;";

        cmd.CommandText = sql;
        cmd.Parameters.AddWithValue("$emp", idEmp);
        if (!isPrivileged) cmd.Parameters.AddWithValue("$ven", idVen);
        if (!string.IsNullOrWhiteSpace(status)) cmd.Parameters.AddWithValue("$status", status);

        var list = new List<LocalOrderDto>();
        using var r = cmd.ExecuteReader();
        while (r.Read()) list.Add(ReadOrder(r));
        return list;
    }

    public (int PendingCount, int RejectedCount) GetLocalOrderCounts(long idEmp, bool isPrivileged, long idVen)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = isPrivileged
            ? """
              SELECT
                SUM(CASE WHEN status = 'pendente' THEN 1 ELSE 0 END),
                SUM(CASE WHEN status = 'rejeitado' THEN 1 ELSE 0 END)
              FROM local_orders WHERE id_emp = $emp;
              """
            : """
              SELECT
                SUM(CASE WHEN status = 'pendente' THEN 1 ELSE 0 END),
                SUM(CASE WHEN status = 'rejeitado' THEN 1 ELSE 0 END)
              FROM local_orders WHERE id_emp = $emp AND id_ven = $ven;
              """;
        cmd.Parameters.AddWithValue("$emp", idEmp);
        if (!isPrivileged) cmd.Parameters.AddWithValue("$ven", idVen);

        using var r = cmd.ExecuteReader();
        if (!r.Read()) return (0, 0);
        return (
            r.IsDBNull(0) ? 0 : r.GetInt32(0),
            r.IsDBNull(1) ? 0 : r.GetInt32(1));
    }

    private static void RecoverInterruptedInFlightOrders(SqliteConnection conn)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            UPDATE local_orders
               SET status = 'resultado_desconhecido',
                   sync_in_flight_at_utc = NULL,
                   erp_mensagem = 'Transmissão interrompida por reinicialização da API. Reenvio bloqueado até reconciliação no ERP Nereus.',
                   updated_at_utc = $now
             WHERE sync_in_flight_at_utc IS NOT NULL
               AND erp_integrado = 0
               AND status <> 'confirmado';
            """;
        cmd.Parameters.AddWithValue("$now", DateTime.UtcNow.ToString("O"));
        cmd.ExecuteNonQuery();
    }

    public bool TryMarkOrderInFlight(string operationUuid)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            UPDATE local_orders
               SET sync_in_flight_at_utc = $now,
                   updated_at_utc = $now
             WHERE operation_uuid = $uuid
               AND sync_in_flight_at_utc IS NULL
               AND erp_integrado = 0
               AND status IN ('pendente', 'rascunho', 'rejeitado');
            """;
        cmd.Parameters.AddWithValue("$now", DateTime.UtcNow.ToString("O"));
        cmd.Parameters.AddWithValue("$uuid", operationUuid.Trim());
        return cmd.ExecuteNonQuery() == 1;
    }

    public void ClearOrderInFlight(string operationUuid)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            UPDATE local_orders
               SET sync_in_flight_at_utc = NULL,
                   updated_at_utc = $now
             WHERE operation_uuid = $uuid;
            """;
        cmd.Parameters.AddWithValue("$now", DateTime.UtcNow.ToString("O"));
        cmd.Parameters.AddWithValue("$uuid", operationUuid.Trim());
        cmd.ExecuteNonQuery();
    }

    public void UpdateOrderIntegrationState(
        string operationUuid,
        string status,
        string? erpPedidoId,
        string erpMensagem,
        bool erpIntegrado,
        OrderRevalidationResultDto? revalidation = null)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            UPDATE local_orders
               SET status = $st,
                   erp_pedido_id = COALESCE($erpid, erp_pedido_id),
                   erp_mensagem = $msg,
                   erp_integrado = $int,
                   sync_in_flight_at_utc = NULL,
                   revalidation_json = COALESCE($reval, revalidation_json),
                   updated_at_utc = $now,
                   synced_at_utc = CASE WHEN $int = 1 THEN $now ELSE synced_at_utc END
             WHERE operation_uuid = $uuid;
            """;
        cmd.Parameters.AddWithValue("$st", status);
        cmd.Parameters.AddWithValue("$erpid", (object?)erpPedidoId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$msg", erpMensagem);
        cmd.Parameters.AddWithValue("$int", erpIntegrado ? 1 : 0);
        cmd.Parameters.AddWithValue("$reval", revalidation is null ? DBNull.Value : JsonSerializer.Serialize(revalidation, JsonOpts));
        cmd.Parameters.AddWithValue("$now", DateTime.UtcNow.ToString("O"));
        cmd.Parameters.AddWithValue("$uuid", operationUuid);
        cmd.ExecuteNonQuery();
    }

    public void LogSyncError(string operationUuid, string errorCode, string errorMessage)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO sync_error_log (operation_uuid, attempted_at_utc, error_code, error_message)
            VALUES ($uuid, $ts, $code, $msg);
            """;
        cmd.Parameters.AddWithValue("$uuid", operationUuid);
        cmd.Parameters.AddWithValue("$ts", DateTime.UtcNow.ToString("O"));
        cmd.Parameters.AddWithValue("$code", errorCode);
        cmd.Parameters.AddWithValue("$msg", errorMessage);
        cmd.ExecuteNonQuery();
    }

    public IReadOnlyList<SyncErrorLogDto> ListSyncErrors(long idEmp, bool isPrivileged, long idVen, int limit = 50)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = isPrivileged
            ? """
              SELECT e.id, e.operation_uuid, e.attempted_at_utc, e.error_code, e.error_message
                FROM sync_error_log e
                INNER JOIN local_orders o ON o.operation_uuid = e.operation_uuid
               WHERE o.id_emp = $emp
               ORDER BY e.id DESC
               LIMIT $lim;
              """
            : """
              SELECT e.id, e.operation_uuid, e.attempted_at_utc, e.error_code, e.error_message
                FROM sync_error_log e
                INNER JOIN local_orders o ON o.operation_uuid = e.operation_uuid
               WHERE o.id_emp = $emp AND o.id_ven = $ven
               ORDER BY e.id DESC
               LIMIT $lim;
              """;
        cmd.Parameters.AddWithValue("$emp", idEmp);
        if (!isPrivileged) cmd.Parameters.AddWithValue("$ven", idVen);
        cmd.Parameters.AddWithValue("$lim", limit);
        var list = new List<SyncErrorLogDto>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            list.Add(new SyncErrorLogDto(
                r.GetInt64(0),
                r.GetString(1),
                DateTime.Parse(r.GetString(2)).ToUniversalTime(),
                r.GetString(3),
                r.GetString(4)));
        }
        return list;
    }

    public void RecordIntegrationAttempt(
        string operationUuid,
        long idEmp,
        long idVen,
        int attemptsMade,
        long durationMs,
        int? httpStatusCode,
        string outcome,
        string code,
        string? erpPedidoId,
        string message)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO integration_attempts (
                operation_uuid, id_emp, id_ven, attempts_made, attempted_at_utc,
                duration_ms, http_status_code, outcome, code, erp_pedido_id, message
            ) VALUES ($uuid, $emp, $ven, $att, $ts, $dur, $http, $out, $code, $erpid, $msg);
            """;
        cmd.Parameters.AddWithValue("$uuid", operationUuid.Trim());
        cmd.Parameters.AddWithValue("$emp", idEmp);
        cmd.Parameters.AddWithValue("$ven", idVen);
        cmd.Parameters.AddWithValue("$att", attemptsMade);
        cmd.Parameters.AddWithValue("$ts", DateTime.UtcNow.ToString("O"));
        cmd.Parameters.AddWithValue("$dur", durationMs);
        cmd.Parameters.AddWithValue("$http", (object?)httpStatusCode ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$out", outcome);
        cmd.Parameters.AddWithValue("$code", code);
        cmd.Parameters.AddWithValue("$erpid", (object?)erpPedidoId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$msg", message);
        cmd.ExecuteNonQuery();
    }

    public IReadOnlyList<IntegrationAttemptDto> ListIntegrationAttempts(long idEmp, bool includeAllCompanies, int limit = 100)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = includeAllCompanies
            ? """
              SELECT id, operation_uuid, id_emp, id_ven, attempts_made, attempted_at_utc,
                     duration_ms, http_status_code, outcome, code, erp_pedido_id, message
                FROM integration_attempts
               ORDER BY id DESC
               LIMIT $lim;
              """
            : """
              SELECT id, operation_uuid, id_emp, id_ven, attempts_made, attempted_at_utc,
                     duration_ms, http_status_code, outcome, code, erp_pedido_id, message
                FROM integration_attempts
               WHERE id_emp = $emp
               ORDER BY id DESC
               LIMIT $lim;
              """;
        if (!includeAllCompanies) cmd.Parameters.AddWithValue("$emp", idEmp);
        cmd.Parameters.AddWithValue("$lim", limit);

        var list = new List<IntegrationAttemptDto>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            list.Add(new IntegrationAttemptDto(
                r.GetInt64(0),
                r.GetString(1),
                r.GetInt64(2),
                r.GetInt64(3),
                r.GetInt32(4),
                DateTime.Parse(r.GetString(5)).ToUniversalTime(),
                r.GetInt64(6),
                r.IsDBNull(7) ? null : r.GetInt32(7),
                r.GetString(8),
                r.GetString(9),
                r.IsDBNull(10) ? null : r.GetString(10),
                r.GetString(11)));
        }
        return list;
    }

    public IntegrationMonitorSummaryDto GetIntegrationMonitorSummary(
        long idEmp,
        bool includeAllCompanies,
        AppOptions appOptions)
    {
        using var conn = OpenConnection();
        int totalOrd = 0, rasc = 0, pend = 0, conf = 0, rej = 0, unk = 0;
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = includeAllCompanies
                ? """
                  SELECT COUNT(*),
                         COALESCE(SUM(CASE WHEN status='rascunho' THEN 1 ELSE 0 END), 0),
                         COALESCE(SUM(CASE WHEN status='pendente' THEN 1 ELSE 0 END), 0),
                         COALESCE(SUM(CASE WHEN status='confirmado' THEN 1 ELSE 0 END), 0),
                         COALESCE(SUM(CASE WHEN status='rejeitado' THEN 1 ELSE 0 END), 0),
                         COALESCE(SUM(CASE WHEN status='resultado_desconhecido' THEN 1 ELSE 0 END), 0)
                    FROM local_orders;
                  """
                : """
                  SELECT COUNT(*),
                         COALESCE(SUM(CASE WHEN status='rascunho' THEN 1 ELSE 0 END), 0),
                         COALESCE(SUM(CASE WHEN status='pendente' THEN 1 ELSE 0 END), 0),
                         COALESCE(SUM(CASE WHEN status='confirmado' THEN 1 ELSE 0 END), 0),
                         COALESCE(SUM(CASE WHEN status='rejeitado' THEN 1 ELSE 0 END), 0),
                         COALESCE(SUM(CASE WHEN status='resultado_desconhecido' THEN 1 ELSE 0 END), 0)
                    FROM local_orders
                   WHERE id_emp = $emp;
                  """;
            if (!includeAllCompanies) cmd.Parameters.AddWithValue("$emp", idEmp);
            using var r = cmd.ExecuteReader();
            if (r.Read())
            {
                totalOrd = r.GetInt32(0);
                rasc = r.GetInt32(1);
                pend = r.GetInt32(2);
                conf = r.GetInt32(3);
                rej = r.GetInt32(4);
                unk = r.GetInt32(5);
            }
        }

        int totalAtt = 0, blocked = 0, confirmedAtt = 0, failedAtt = 0;
        DateTime? lastAtt = null;
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = includeAllCompanies
                ? """
                  SELECT COUNT(*),
                         COALESCE(SUM(CASE WHEN outcome='BLOCKED_SAFETY' THEN 1 ELSE 0 END), 0),
                         COALESCE(SUM(CASE WHEN outcome IN ('CONFIRMED','DUPLICATE_RECONCILED') THEN 1 ELSE 0 END), 0),
                         COALESCE(SUM(CASE WHEN outcome NOT IN ('BLOCKED_SAFETY','CONFIRMED','DUPLICATE_RECONCILED') THEN 1 ELSE 0 END), 0),
                         MAX(attempted_at_utc)
                    FROM integration_attempts;
                  """
                : """
                  SELECT COUNT(*),
                         COALESCE(SUM(CASE WHEN outcome='BLOCKED_SAFETY' THEN 1 ELSE 0 END), 0),
                         COALESCE(SUM(CASE WHEN outcome IN ('CONFIRMED','DUPLICATE_RECONCILED') THEN 1 ELSE 0 END), 0),
                         COALESCE(SUM(CASE WHEN outcome NOT IN ('BLOCKED_SAFETY','CONFIRMED','DUPLICATE_RECONCILED') THEN 1 ELSE 0 END), 0),
                         MAX(attempted_at_utc)
                    FROM integration_attempts
                   WHERE id_emp = $emp;
                  """;
            if (!includeAllCompanies) cmd.Parameters.AddWithValue("$emp", idEmp);
            using var r = cmd.ExecuteReader();
            if (r.Read())
            {
                totalAtt = r.GetInt32(0);
                blocked = r.GetInt32(1);
                confirmedAtt = r.GetInt32(2);
                failedAtt = r.GetInt32(3);
                if (!r.IsDBNull(4))
                    lastAtt = DateTime.Parse(r.GetString(4)).ToUniversalTime();
            }
        }

        var dsCfg = GetNereusDataSnapConfig();
        var effectiveBaseUrl = !string.IsNullOrWhiteSpace(dsCfg.BaseUrl)
            ? dsCfg.BaseUrl
            : appOptions.NereusIntermediaryBaseUrl;
        var effectivePath = !string.IsNullOrWhiteSpace(dsCfg.OrderPath)
            ? dsCfg.OrderPath
            : appOptions.NereusOrderPath;

        var endpointConfigured = !string.IsNullOrWhiteSpace(effectiveBaseUrl)
            && !string.IsNullOrWhiteSpace(effectivePath);
        var protocolStatus = !appOptions.ErpWriteEnabled
            ? "BLOQUEADO_SEGURANCA (ERP_WRITE_ENABLED=false)"
            : endpointConfigured
                ? "INTEGRACAO_ATIVA_NEREUS"
                : "SERVIDOR_NEREUS_NAO_CONFIGURADO";

        return new IntegrationMonitorSummaryDto(
            ErpWriteEnabled: appOptions.ErpWriteEnabled,
            NereusEndpointConfigured: endpointConfigured,
            NereusIntermediaryBaseUrl: effectiveBaseUrl,
            ProtocolStatus: protocolStatus,
            TotalPedidosLocais: totalOrd,
            Rascunhos: rasc,
            Pendentes: pend,
            Confirmados: conf,
            Rejeitados: rej,
            ResultadosDesconhecidos: unk,
            TotalTentativas: totalAtt,
            TentativasBloqueadas: blocked,
            TentativasConfirmadas: confirmedAtt,
            TentativasFalhas: failedAtt,
            UltimaTentativaUtc: lastAtt);
    }

    public void AddAudit(string username, string role, long idEmp, long idVen, string action, string resource, string details)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO audit_log (timestamp_utc, username, role, id_emp, id_ven, action, resource, details)
            VALUES ($ts, $u, $r, $emp, $ven, $act, $res, $det);
            """;
        cmd.Parameters.AddWithValue("$ts", DateTime.UtcNow.ToString("O"));
        cmd.Parameters.AddWithValue("$u", username);
        cmd.Parameters.AddWithValue("$r", role);
        cmd.Parameters.AddWithValue("$emp", idEmp);
        cmd.Parameters.AddWithValue("$ven", idVen);
        cmd.Parameters.AddWithValue("$act", action);
        cmd.Parameters.AddWithValue("$res", resource);
        cmd.Parameters.AddWithValue("$det", details);
        cmd.ExecuteNonQuery();
    }

    public IReadOnlyList<AuditLogDto> ListAuditLogs(long idEmp, bool includeAllCompanies, int limit = 100)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = includeAllCompanies
            ? """
              SELECT id, timestamp_utc, username, role, id_emp, id_ven, action, resource, details
                FROM audit_log
               ORDER BY id DESC
               LIMIT $lim;
              """
            : """
              SELECT id, timestamp_utc, username, role, id_emp, id_ven, action, resource, details
                FROM audit_log
               WHERE id_emp = $emp
               ORDER BY id DESC
               LIMIT $lim;
              """;
        if (!includeAllCompanies) cmd.Parameters.AddWithValue("$emp", idEmp);
        cmd.Parameters.AddWithValue("$lim", limit);
        var list = new List<AuditLogDto>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            list.Add(new AuditLogDto(
                r.GetInt64(0),
                DateTime.Parse(r.GetString(1)).ToUniversalTime(),
                r.GetString(2),
                r.GetString(3),
                r.GetInt64(4),
                r.GetInt64(5),
                r.GetString(6),
                r.GetString(7),
                r.GetString(8)));
        }
        return list;
    }

    private static LocalOrderDto ReadOrder(SqliteDataReader r)
    {
        var items = JsonSerializer.Deserialize<List<OrderItemInputDto>>(r.GetString(15), JsonOpts) ?? [];
        OrderRevalidationResultDto? reval = null;
        if (!r.IsDBNull(16))
            reval = JsonSerializer.Deserialize<OrderRevalidationResultDto>(r.GetString(16), JsonOpts);

        IReadOnlyList<OrderPaymentInputDto>? payments = null;
        var payOrd = -1;
        try { payOrd = r.GetOrdinal("payments_json"); } catch { }
        if (payOrd >= 0 && !r.IsDBNull(payOrd))
            payments = JsonSerializer.Deserialize<List<OrderPaymentInputDto>>(r.GetString(payOrd), JsonOpts);

        long? idOpe = null;
        var opeOrd = -1;
        try { opeOrd = r.GetOrdinal("id_ope"); } catch { }
        if (opeOrd >= 0 && !r.IsDBNull(opeOrd))
            idOpe = r.GetInt64(opeOrd);

        return new LocalOrderDto(
            OperationUuid: r.GetString(0),
            IdEmp: r.GetInt64(1),
            IdVen: r.GetInt64(2),
            IdCli: r.GetInt64(3),
            ClienteNome: r.GetString(4),
            Tipo: r.GetString(5),
            Status: r.GetString(6),
            IdPgto: r.IsDBNull(7) ? null : r.GetInt64(7),
            PgtoDescricao: r.IsDBNull(8) ? null : r.GetString(8),
            Parcelas: r.GetInt32(9),
            Observacoes: r.IsDBNull(10) ? null : r.GetString(10),
            Subtotal: Convert.ToDecimal(r.GetDouble(11)),
            VrDesconto: Convert.ToDecimal(r.GetDouble(12)),
            PerDesconto: Convert.ToDecimal(r.GetDouble(13)),
            VrTotal: Convert.ToDecimal(r.GetDouble(14)),
            Itens: items,
            UltimaRevalidacao: reval,
            ErpPedidoId: r.IsDBNull(17) ? null : r.GetString(17),
            ErpMensagem: r.IsDBNull(18) ? null : r.GetString(18),
            ErpIntegrado: r.GetInt32(19) == 1,
            CreatedAtUtc: DateTime.Parse(r.GetString(20)).ToUniversalTime(),
            UpdatedAtUtc: DateTime.Parse(r.GetString(21)).ToUniversalTime(),
            SyncedAtUtc: r.IsDBNull(22) ? null : DateTime.Parse(r.GetString(22)).ToUniversalTime(),
            Pagamentos: payments,
            IdOpe: idOpe);
    }

    public IReadOnlyList<VisitaComercialDto> ListVisitas(
        long idEmp,
        bool isPrivileged,
        long idVen,
        long? idCliFilter = null,
        string? statusFilter = null,
        int limit = 100)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        var clauses = new List<string> { "id_emp = $emp" };
        cmd.Parameters.AddWithValue("$emp", idEmp);
        if (!isPrivileged)
        {
            clauses.Add("id_ven = $ven");
            cmd.Parameters.AddWithValue("$ven", idVen);
        }
        if (idCliFilter.HasValue && idCliFilter.Value > 0)
        {
            clauses.Add("id_cli = $cli");
            cmd.Parameters.AddWithValue("$cli", idCliFilter.Value);
        }
        if (!string.IsNullOrWhiteSpace(statusFilter))
        {
            clauses.Add("status = $st");
            cmd.Parameters.AddWithValue("$st", statusFilter.Trim().ToLowerInvariant());
        }
        cmd.CommandText = $"""
            SELECT id, operation_uuid, id_emp, id_ven, id_cli, cliente_nome, status,
                   agendada_para_utc, checkin_at_utc, checkin_lat, checkin_lng,
                   checkout_at_utc, checkout_lat, checkout_lng, observacoes, pedido_uuid,
                   created_at_utc, updated_at_utc
              FROM commercial_visits
             WHERE {string.Join(" AND ", clauses)}
             ORDER BY COALESCE(checkin_at_utc, agendada_para_utc, created_at_utc) DESC
             LIMIT $lim;
            """;
        cmd.Parameters.AddWithValue("$lim", Math.Clamp(limit, 1, 200));
        var list = new List<VisitaComercialDto>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
            list.Add(MapVisita(r));
        return list;
    }

    public VisitaComercialDto CreateVisita(long idEmp, long idVen, CreateVisitaRequest req)
    {
        var now = DateTime.UtcNow.ToString("O");
        var uuid = string.IsNullOrWhiteSpace(req.OperationUuid) ? Guid.NewGuid().ToString() : req.OperationUuid.Trim();
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO commercial_visits (
                operation_uuid, id_emp, id_ven, id_cli, cliente_nome, status,
                agendada_para_utc, observacoes, created_at_utc, updated_at_utc
            ) VALUES (
                $uuid, $emp, $ven, $cli, $nome, 'agendada',
                $agend, $obs, $now, $now
            )
            ON CONFLICT(operation_uuid) DO UPDATE SET
                observacoes = COALESCE(excluded.observacoes, commercial_visits.observacoes),
                updated_at_utc = excluded.updated_at_utc;
            SELECT id, operation_uuid, id_emp, id_ven, id_cli, cliente_nome, status,
                   agendada_para_utc, checkin_at_utc, checkin_lat, checkin_lng,
                   checkout_at_utc, checkout_lat, checkout_lng, observacoes, pedido_uuid,
                   created_at_utc, updated_at_utc
              FROM commercial_visits WHERE operation_uuid = $uuid LIMIT 1;
            """;
        cmd.Parameters.AddWithValue("$uuid", uuid);
        cmd.Parameters.AddWithValue("$emp", idEmp);
        cmd.Parameters.AddWithValue("$ven", idVen);
        cmd.Parameters.AddWithValue("$cli", req.IdCli);
        cmd.Parameters.AddWithValue("$nome", req.ClienteNome.Trim());
        cmd.Parameters.AddWithValue("$agend", req.AgendadaParaUtc.HasValue ? req.AgendadaParaUtc.Value.ToUniversalTime().ToString("O") : DBNull.Value);
        cmd.Parameters.AddWithValue("$obs", (object?)req.Observacoes ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$now", now);
        using var r = cmd.ExecuteReader();
        r.Read();
        return MapVisita(r);
    }

    public VisitaComercialDto? CheckInVisita(long id, long idEmp, bool isPrivileged, long idVen, CheckInOutVisitaRequest req)
    {
        var now = DateTime.UtcNow.ToString("O");
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"""
            UPDATE commercial_visits
               SET status = 'em_atendimento',
                   checkin_at_utc = COALESCE(checkin_at_utc, $now),
                   checkin_lat = COALESCE($lat, checkin_lat),
                   checkin_lng = COALESCE($lng, checkin_lng),
                   observacoes = COALESCE($obs, observacoes),
                   updated_at_utc = $now
             WHERE id = $id AND id_emp = $emp {(isPrivileged ? "" : "AND id_ven = $ven")};
            SELECT id, operation_uuid, id_emp, id_ven, id_cli, cliente_nome, status,
                   agendada_para_utc, checkin_at_utc, checkin_lat, checkin_lng,
                   checkout_at_utc, checkout_lat, checkout_lng, observacoes, pedido_uuid,
                   created_at_utc, updated_at_utc
              FROM commercial_visits
             WHERE id = $id AND id_emp = $emp {(isPrivileged ? "" : "AND id_ven = $ven")}
             LIMIT 1;
            """;
        cmd.Parameters.AddWithValue("$id", id);
        cmd.Parameters.AddWithValue("$emp", idEmp);
        if (!isPrivileged) cmd.Parameters.AddWithValue("$ven", idVen);
        cmd.Parameters.AddWithValue("$now", now);
        cmd.Parameters.AddWithValue("$lat", req.Latitude.HasValue ? req.Latitude.Value : DBNull.Value);
        cmd.Parameters.AddWithValue("$lng", req.Longitude.HasValue ? req.Longitude.Value : DBNull.Value);
        cmd.Parameters.AddWithValue("$obs", string.IsNullOrWhiteSpace(req.Observacoes) ? DBNull.Value : req.Observacoes.Trim());
        using var r = cmd.ExecuteReader();
        return r.Read() ? MapVisita(r) : null;
    }

    public VisitaComercialDto? CheckOutVisita(long id, long idEmp, bool isPrivileged, long idVen, CheckInOutVisitaRequest req)
    {
        var now = DateTime.UtcNow.ToString("O");
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"""
            UPDATE commercial_visits
               SET status = 'concluida',
                   checkin_at_utc = COALESCE(checkin_at_utc, $now),
                   checkout_at_utc = $now,
                   checkout_lat = COALESCE($lat, checkout_lat),
                   checkout_lng = COALESCE($lng, checkout_lng),
                   observacoes = COALESCE($obs, observacoes),
                   pedido_uuid = COALESCE($ped, pedido_uuid),
                   updated_at_utc = $now
             WHERE id = $id AND id_emp = $emp {(isPrivileged ? "" : "AND id_ven = $ven")};
            SELECT id, operation_uuid, id_emp, id_ven, id_cli, cliente_nome, status,
                   agendada_para_utc, checkin_at_utc, checkin_lat, checkin_lng,
                   checkout_at_utc, checkout_lat, checkout_lng, observacoes, pedido_uuid,
                   created_at_utc, updated_at_utc
              FROM commercial_visits
             WHERE id = $id AND id_emp = $emp {(isPrivileged ? "" : "AND id_ven = $ven")}
             LIMIT 1;
            """;
        cmd.Parameters.AddWithValue("$id", id);
        cmd.Parameters.AddWithValue("$emp", idEmp);
        if (!isPrivileged) cmd.Parameters.AddWithValue("$ven", idVen);
        cmd.Parameters.AddWithValue("$now", now);
        cmd.Parameters.AddWithValue("$lat", req.Latitude.HasValue ? req.Latitude.Value : DBNull.Value);
        cmd.Parameters.AddWithValue("$lng", req.Longitude.HasValue ? req.Longitude.Value : DBNull.Value);
        cmd.Parameters.AddWithValue("$obs", string.IsNullOrWhiteSpace(req.Observacoes) ? DBNull.Value : req.Observacoes.Trim());
        cmd.Parameters.AddWithValue("$ped", string.IsNullOrWhiteSpace(req.PedidoUuid) ? DBNull.Value : req.PedidoUuid.Trim());
        using var r = cmd.ExecuteReader();
        return r.Read() ? MapVisita(r) : null;
    }

    private static VisitaComercialDto MapVisita(SqliteDataReader r) => new(
        Id: r.GetInt64(0),
        OperationUuid: r.GetString(1),
        IdEmp: r.GetInt64(2),
        IdVen: r.GetInt64(3),
        IdCli: r.GetInt64(4),
        ClienteNome: r.GetString(5),
        Status: r.GetString(6),
        AgendadaParaUtc: r.IsDBNull(7) ? null : DateTime.Parse(r.GetString(7)).ToUniversalTime(),
        CheckinAtUtc: r.IsDBNull(8) ? null : DateTime.Parse(r.GetString(8)).ToUniversalTime(),
        CheckinLat: r.IsDBNull(9) ? null : r.GetDouble(9),
        CheckinLng: r.IsDBNull(10) ? null : r.GetDouble(10),
        CheckoutAtUtc: r.IsDBNull(11) ? null : DateTime.Parse(r.GetString(11)).ToUniversalTime(),
        CheckoutLat: r.IsDBNull(12) ? null : r.GetDouble(12),
        CheckoutLng: r.IsDBNull(13) ? null : r.GetDouble(13),
        Observacoes: r.IsDBNull(14) ? null : r.GetString(14),
        PedidoUuid: r.IsDBNull(15) ? null : r.GetString(15),
        CreatedAtUtc: DateTime.Parse(r.GetString(16)).ToUniversalTime(),
        UpdatedAtUtc: DateTime.Parse(r.GetString(17)).ToUniversalTime());
}
