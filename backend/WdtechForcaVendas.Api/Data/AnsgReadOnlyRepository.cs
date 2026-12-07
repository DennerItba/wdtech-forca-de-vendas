using System.Diagnostics;
using Npgsql;
using NpgsqlTypes;
using WdtechForcaVendas.Api.Configuration;
using WdtechForcaVendas.Api.Integration;
using WdtechForcaVendas.Api.Models;

namespace WdtechForcaVendas.Api.Data;

/// <summary>
/// Repositório estritamente SOMENTE LEITURA para o banco PostgreSQL ANSG (Nereus).
/// Todas as conexões abrem transação READ ONLY e utilizam exclusivamente consultas SQL parametrizadas
/// baseadas nos campos reais identificados nos relatórios locais do ANSG.
/// </summary>
public sealed class AnsgReadOnlyRepository(LocalOperationalDb localDb, AppOptions appOptions)
    : IErpOrderConfirmationLookup
{
    private static void AddNullableText(NpgsqlCommand cmd, string name, string? value)
        => cmd.Parameters.Add(name, NpgsqlDbType.Text).Value = (object?)value ?? DBNull.Value;

    private static void AddNullableBigInt(NpgsqlCommand cmd, string name, long? value)
        => cmd.Parameters.Add(name, NpgsqlDbType.Bigint).Value = (object?)value ?? DBNull.Value;

    private string BuildConnectionString(ErpConnectionConfig? overrideConfig = null)
    {
        var cfg = overrideConfig ?? localDb.GetErpConfig();
        var builder = new NpgsqlConnectionStringBuilder
        {
            Host = cfg.Host,
            Port = cfg.Port,
            Database = cfg.Database,
            Username = cfg.Username,
            Password = cfg.Password,
            Timeout = 8,
            CommandTimeout = 20,
            ApplicationName = "WDTECH_ForcaVendas_ReadOnly"
        };
        return builder.ConnectionString;
    }

    private async Task<(NpgsqlConnection Conn, NpgsqlTransaction Tx)> OpenReadOnlyAsync(
        CancellationToken ct,
        ErpConnectionConfig? overrideConfig = null)
    {
        var conn = new NpgsqlConnection(BuildConnectionString(overrideConfig));
        await conn.OpenAsync(ct);

        await using (var roCmd = new NpgsqlCommand("SET SESSION CHARACTERISTICS AS TRANSACTION READ ONLY;", conn))
        {
            await roCmd.ExecuteNonQueryAsync(ct);
        }

        var tx = await conn.BeginTransactionAsync(ct);
        return (conn, tx);
    }

    public async Task<ErpDiagnosticsDto> GetDiagnosticsAsync(CancellationToken ct, ErpConnectionConfig? overrideConfig = null)
    {
        var cfg = overrideConfig ?? localDb.GetErpConfig();
        var sw = Stopwatch.StartNew();
        try
        {
            await using var conn = new NpgsqlConnection(BuildConnectionString(cfg));
            await conn.OpenAsync(ct);
            await using (var roCmd = new NpgsqlCommand("SET SESSION CHARACTERISTICS AS TRANSACTION READ ONLY;", conn))
                await roCmd.ExecuteNonQueryAsync(ct);
            await using var tx = await conn.BeginTransactionAsync(ct);

            string? pgVersion = null;
            string? dbUser = null;
            bool usingSuperuser = false;
            await using (var cmd = new NpgsqlCommand("SELECT version(), current_user, current_setting('is_superuser') = 'on';", conn, tx))
            await using (var r = await cmd.ExecuteReaderAsync(ct))
            {
                if (await r.ReadAsync(ct))
                {
                    pgVersion = r.IsDBNull(0) ? null : r.GetString(0);
                    dbUser = r.IsDBNull(1) ? null : r.GetString(1);
                    usingSuperuser = !r.IsDBNull(2) && r.GetBoolean(2);
                }
            }

            long empresas = 0, clientes = 0, vendedores = 0, produtos = 0, pgtos = 0, pedidos = 0;
            const string countsSql = """
                SELECT
                    (SELECT COUNT(*) FROM public.cg_emp WHERE ativo = 'SIM'),
                    (SELECT COUNT(*) FROM public.fn_pes p WHERE EXISTS (SELECT 1 FROM public.fn_pes_tipo pt WHERE pt.id_pes = p.id_pes AND pt.tipo = 'CLI')),
                    (SELECT COUNT(*) FROM public.fn_pes p WHERE p.id_tipo_situacao = 4 AND (p.dt_demissao IS NULL OR p.dt_demissao > CURRENT_DATE) AND (UPPER(p.vendedor) = 'SIM' OR EXISTS (SELECT 1 FROM public.fn_pes_tipo pt WHERE pt.id_pes = p.id_pes AND pt.tipo = 'VEN')) AND EXISTS (SELECT 1 FROM public.seg_usr u WHERE u.id_pes = p.id_pes AND UPPER(COALESCE(u.ativo, 'NAO')) = 'SIM')),
                    (SELECT COUNT(*) FROM public.eq_prod_com WHERE id_emp = @idEmp),
                    (SELECT COUNT(*) FROM public.fn_pgto WHERE ativo = 'SIM'),
                    (SELECT COUNT(*) FROM public.vnd_pedido WHERE id_emp = @idEmp);
                """;
            await using (var cmd = new NpgsqlCommand(countsSql, conn, tx))
            {
                cmd.Parameters.AddWithValue("@idEmp", cfg.EmpresaId);
                await using var r = await cmd.ExecuteReaderAsync(ct);
                if (await r.ReadAsync(ct))
                {
                    empresas = r.GetInt64(0);
                    clientes = r.GetInt64(1);
                    vendedores = r.GetInt64(2);
                    produtos = r.GetInt64(3);
                    pgtos = r.GetInt64(4);
                    pedidos = r.GetInt64(5);
                }
            }

            await tx.CommitAsync(ct);
            sw.Stop();

            return new ErpDiagnosticsDto(
                Connected: true,
                LatencyMs: sw.ElapsedMilliseconds,
                PostgresVersion: pgVersion,
                ReadOnlyEnforced: true,
                ErpWriteEnabled: appOptions.ErpWriteEnabled,
                ConnectedDatabaseUser: dbUser,
                UsingSuperuser: usingSuperuser,
                EmpresasAtivas: empresas,
                ClientesTotal: clientes,
                VendedoresAtivos: vendedores,
                ProdutosEmpresa: produtos,
                FormasPagamentoAtivas: pgtos,
                PedidosHistorico: pedidos,
                ErrorMessage: null);
        }
        catch (PostgresException pgEx)
        {
            sw.Stop();
            var friendlyMsg = pgEx.SqlState switch
            {
                "28P01" or "28000" => $"Falha de autenticação no PostgreSQL ANSG ({pgEx.SqlState}): usuário ou senha do banco inválidos.",
                "3D000" => $"Banco de dados PostgreSQL ANSG '{cfg.Database}' não encontrado no servidor {cfg.Host}:{cfg.Port}.",
                "42501" => $"Permissão insuficiente do usuário '{cfg.Username}' no PostgreSQL ANSG ({pgEx.MessageText}).",
                _ => $"Erro PostgreSQL ANSG ({pgEx.SqlState}): {pgEx.MessageText}"
            };
            return new ErpDiagnosticsDto(
                Connected: false,
                LatencyMs: sw.ElapsedMilliseconds,
                PostgresVersion: null,
                ReadOnlyEnforced: true,
                ErpWriteEnabled: appOptions.ErpWriteEnabled,
                ConnectedDatabaseUser: null,
                UsingSuperuser: false,
                EmpresasAtivas: 0,
                ClientesTotal: 0,
                VendedoresAtivos: 0,
                ProdutosEmpresa: 0,
                FormasPagamentoAtivas: 0,
                PedidosHistorico: 0,
                ErrorMessage: friendlyMsg);
        }
        catch (Exception ex)
        {
            sw.Stop();
            return new ErpDiagnosticsDto(
                Connected: false,
                LatencyMs: sw.ElapsedMilliseconds,
                PostgresVersion: null,
                ReadOnlyEnforced: true,
                ErpWriteEnabled: appOptions.ErpWriteEnabled,
                ConnectedDatabaseUser: null,
                UsingSuperuser: false,
                EmpresasAtivas: 0,
                ClientesTotal: 0,
                VendedoresAtivos: 0,
                ProdutosEmpresa: 0,
                FormasPagamentoAtivas: 0,
                PedidosHistorico: 0,
                ErrorMessage: $"Falha de conexão com o servidor PostgreSQL ANSG ({cfg.Host}:{cfg.Port}): {ex.Message}");
        }
    }

    public async Task<IReadOnlyList<EmpresaDto>> GetEmpresasAsync(CancellationToken ct)
    {
        var (conn, tx) = await OpenReadOnlyAsync(ct);
        await using var _c = conn;
        await using var _t = tx;

        const string sql = """
            SELECT id_emp, COALESCE(razao, ''), COALESCE(fantasia, ''), cnpj,
                   TRIM(BOTH ' ' FROM COALESCE(endereco, '') || ' ' || COALESCE(nro_endereco, '')),
                   bairro, fone1
              FROM public.cg_emp
             WHERE ativo = 'SIM'
             ORDER BY id_emp;
            """;

        var list = new List<EmpresaDto>();
        await using (var cmd = new NpgsqlCommand(sql, conn, tx))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
        {
            while (await r.ReadAsync(ct))
            {
                list.Add(new EmpresaDto(
                    r.GetInt64(0),
                    r.GetString(1),
                    r.GetString(2),
                    r.IsDBNull(3) ? null : r.GetString(3),
                    r.IsDBNull(4) ? null : r.GetString(4),
                    r.IsDBNull(5) ? null : r.GetString(5),
                    r.IsDBNull(6) ? null : r.GetString(6)));
            }
        }
        await tx.CommitAsync(ct);
        return list;
    }

    public async Task<IReadOnlyList<VendedorDto>> GetVendedoresAsync(CancellationToken ct, string? search = null)
    {
        var (conn, tx) = await OpenReadOnlyAsync(ct);
        await using var _c = conn;
        await using var _t = tx;

        var q = string.IsNullOrWhiteSpace(search) ? null : search.Trim();
        var qLike = q is null ? null : $"%{q}%";

        const string sql = """
            SELECT p.id_pes, COALESCE(p.razao, ''), p.fantasia, p.email
              FROM public.fn_pes p
             WHERE p.id_tipo_situacao = 4
               AND (p.dt_demissao IS NULL OR p.dt_demissao > CURRENT_DATE)
               AND (
                    COALESCE(UPPER(p.vendedor), 'NAO') = 'SIM'
                    OR EXISTS (
                        SELECT 1
                          FROM public.fn_pes_tipo pt
                         WHERE pt.id_pes = p.id_pes
                           AND pt.tipo = 'VEN'
                    )
               )
               AND EXISTS (
                    SELECT 1
                      FROM public.seg_usr u
                     WHERE u.id_pes = p.id_pes
                       AND UPPER(COALESCE(u.ativo, 'NAO')) = 'SIM'
               )
               AND (
                    @q IS NULL
                    OR p.id_pes::text = @q
                    OR p.id_pes::text LIKE @qLike
                    OR p.razao ILIKE @qLike
                    OR COALESCE(p.fantasia, '') ILIKE @qLike
               )
             ORDER BY UPPER(TRIM(COALESCE(p.razao, '')));
            """;

        var list = new List<VendedorDto>();
        await using (var cmd = new NpgsqlCommand(sql, conn, tx))
        {
            AddNullableText(cmd, "@q", q);
            AddNullableText(cmd, "@qLike", qLike);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                list.Add(new VendedorDto(
                    r.GetInt64(0),
                    r.GetString(1),
                    r.IsDBNull(2) ? null : r.GetString(2),
                    r.IsDBNull(3) ? null : r.GetString(3)));
            }
        }
        await tx.CommitAsync(ct);
        return list;
    }

    public async Task<(bool Checked, bool IsActive, string? ActiveName)> ValidateActiveSellerAsync(long idVen, CancellationToken ct)
    {
        if (idVen <= 0)
            return (true, false, null);

        try
        {
            var (conn, tx) = await OpenReadOnlyAsync(ct);
            await using var _c = conn;
            await using var _t = tx;

            const string sql = """
                SELECT COALESCE(NULLIF(TRIM(p.razao), ''), TRIM(p.fantasia))
                  FROM public.fn_pes p
                 WHERE p.id_pes = @idVen
                   AND p.id_tipo_situacao = 4
                   AND (p.dt_demissao IS NULL OR p.dt_demissao > CURRENT_DATE)
                   AND (
                        COALESCE(UPPER(p.vendedor), 'NAO') = 'SIM'
                        OR EXISTS (
                            SELECT 1
                              FROM public.fn_pes_tipo pt
                             WHERE pt.id_pes = p.id_pes
                               AND pt.tipo = 'VEN'
                        )
                   )
                   AND EXISTS (
                        SELECT 1
                          FROM public.seg_usr u
                         WHERE u.id_pes = p.id_pes
                           AND UPPER(COALESCE(u.ativo, 'NAO')) = 'SIM'
                   )
                 LIMIT 1;
                """;

            await using var cmd = new NpgsqlCommand(sql, conn, tx);
            cmd.Parameters.AddWithValue("@idVen", idVen);
            var val = await cmd.ExecuteScalarAsync(ct) as string;
            await tx.CommitAsync(ct);
            return string.IsNullOrWhiteSpace(val)
                ? (true, false, null)
                : (true, true, val.Trim());
        }
        catch
        {
            return (false, false, null);
        }
    }

    /// <summary>
    /// Resolve o operador (ID_OPE) exclusivamente no backend, sem aceitar identificadores arbitrários do frontend.
    /// Utiliza o vínculo ativo do usuário autenticado em public.fn_pes quando válido; caso contrário, o vendedor ativo validado do pedido.
    /// </summary>
    public async Task<long> ResolveActiveOperatorIdAsync(long? userIdVen, long fallbackSellerId, CancellationToken ct)
    {
        if (!userIdVen.HasValue || userIdVen.Value <= 0)
            return fallbackSellerId;

        try
        {
            var (conn, tx) = await OpenReadOnlyAsync(ct);
            await using var _c = conn;
            await using var _t = tx;

            const string sql = """
                SELECT 1
                  FROM public.fn_pes p
                 WHERE p.id_pes = @idOpe
                   AND p.id_tipo_situacao = 4
                   AND (p.dt_demissao IS NULL OR p.dt_demissao > CURRENT_DATE)
                   AND (
                        COALESCE(UPPER(p.vendedor), 'NAO') = 'SIM'
                        OR EXISTS (
                            SELECT 1 FROM public.fn_pes_tipo pt
                             WHERE pt.id_pes = p.id_pes AND pt.tipo = 'VEN'
                        )
                   )
                   AND EXISTS (
                        SELECT 1 FROM public.seg_usr u
                         WHERE u.id_pes = p.id_pes AND UPPER(COALESCE(u.ativo, 'NAO')) = 'SIM'
                   )
                 LIMIT 1;
                """;
            await using var cmd = new NpgsqlCommand(sql, conn, tx);
            cmd.Parameters.AddWithValue("@idOpe", userIdVen.Value);
            var exists = await cmd.ExecuteScalarAsync(ct);
            await tx.CommitAsync(ct);
            return exists is not null and not DBNull ? userIdVen.Value : fallbackSellerId;
        }
        catch
        {
            return fallbackSellerId;
        }
    }

    public async Task<ContextoComercialDto> GetContextoComercialAsync(
        long idEmp,
        long idVen,
        string fallbackVendedorNome,
        string role,
        CancellationToken ct)
    {
        try
        {
            var (conn, tx) = await OpenReadOnlyAsync(ct);
            await using var _c = conn;
            await using var _t = tx;

            string empFantasia = $"Empresa #{idEmp}";
            string empRazao = empFantasia;
            const string empSql = "SELECT COALESCE(NULLIF(TRIM(fantasia), ''), razao), COALESCE(razao, '') FROM public.cg_emp WHERE id_emp = @idEmp LIMIT 1;";
            await using (var cmd = new NpgsqlCommand(empSql, conn, tx))
            {
                cmd.Parameters.AddWithValue("@idEmp", idEmp);
                await using var r = await cmd.ExecuteReaderAsync(ct);
                if (await r.ReadAsync(ct))
                {
                    empFantasia = r.IsDBNull(0) ? empFantasia : r.GetString(0).Trim();
                    empRazao = r.IsDBNull(1) ? empFantasia : r.GetString(1).Trim();
                }
            }

            string venNome = fallbackVendedorNome;
            if (idVen > 0)
            {
                const string venSql = """
                    SELECT COALESCE(NULLIF(TRIM(p.razao), ''), TRIM(p.fantasia))
                      FROM public.fn_pes p
                     WHERE p.id_pes = @idVen
                       AND p.id_tipo_situacao = 4
                       AND (p.dt_demissao IS NULL OR p.dt_demissao > CURRENT_DATE)
                       AND (
                            COALESCE(UPPER(p.vendedor), 'NAO') = 'SIM'
                            OR EXISTS (
                                SELECT 1 FROM public.fn_pes_tipo pt
                                 WHERE pt.id_pes = p.id_pes AND pt.tipo = 'VEN'
                            )
                       )
                       AND EXISTS (
                            SELECT 1 FROM public.seg_usr u
                             WHERE u.id_pes = p.id_pes AND UPPER(COALESCE(u.ativo, 'NAO')) = 'SIM'
                       )
                     LIMIT 1;
                    """;
                await using var cmd = new NpgsqlCommand(venSql, conn, tx);
                cmd.Parameters.AddWithValue("@idVen", idVen);
                var val = await cmd.ExecuteScalarAsync(ct) as string;
                if (!string.IsNullOrWhiteSpace(val))
                    venNome = val.Trim();
            }

            var configuredEstacaoId = localDb.GetErpConfig().EstacaoId;
            long? estacaoId = null;
            long? estacaoNro = null;
            string? estacaoNome = null;
            string? estacaoTipo = null;

            if (configuredEstacaoId.HasValue)
            {
                const string estSql = """
                    SELECT id_pdv, nro, COALESCE(NULLIF(TRIM(ecf_nome_pc), ''), 'Estação #' || nro), COALESCE(TRIM(tipo), 'DAV')
                      FROM public.tb_pdv
                     WHERE id_pdv = @idPdv AND id_emp = @idEmp
                     LIMIT 1;
                    """;
                await using var cmd = new NpgsqlCommand(estSql, conn, tx);
                cmd.Parameters.AddWithValue("@idPdv", configuredEstacaoId.Value);
                cmd.Parameters.AddWithValue("@idEmp", idEmp);
                await using var r = await cmd.ExecuteReaderAsync(ct);
                if (await r.ReadAsync(ct))
                {
                    estacaoId = r.GetInt64(0);
                    estacaoNro = r.IsDBNull(1) ? null : r.GetInt64(1);
                    estacaoNome = r.IsDBNull(2) ? null : r.GetString(2);
                    estacaoTipo = r.IsDBNull(3) ? null : r.GetString(3);
                }
            }

            await tx.CommitAsync(ct);
            return new ContextoComercialDto(idEmp, empFantasia, empRazao, idVen, venNome, role, estacaoId, estacaoNro, estacaoNome, estacaoTipo);
        }
        catch
        {
            return new ContextoComercialDto(idEmp, $"Empresa #{idEmp}", $"Empresa #{idEmp}", idVen, fallbackVendedorNome, role);
        }
    }

    public async Task<IReadOnlyList<EstacaoNereusDto>> GetEstacoesAsync(long idEmp, CancellationToken ct)
    {
        var (conn, tx) = await OpenReadOnlyAsync(ct);
        await using var _c = conn;
        await using var _t = tx;

        const string sql = """
            SELECT
                id_pdv,
                id_emp,
                COALESCE(nro, id_pdv),
                COALESCE(NULLIF(TRIM(tipo), ''), 'DAV'),
                COALESCE(ativo, 'NAO') = 'SIM',
                COALESCE(NULLIF(TRIM(ecf_nome_pc), ''), 'Estação #' || COALESCE(nro, id_pdv)),
                NULLIF(TRIM(ecf_nro_ip), ''),
                COALESCE(proc_pgto_ped, 'NAO') = 'SIM',
                COALESCE(prevalece_prc_especial, 'NAO') = 'SIM',
                COALESCE(solicitar_vendedor_inicio_venda, 'NAO') = 'SIM',
                COALESCE(qtde_multiempresa, 'NAO') = 'SIM'
            FROM public.tb_pdv
            WHERE id_emp = @idEmp
            ORDER BY (COALESCE(ativo, 'NAO') = 'SIM') DESC,
                     CASE WHEN COALESCE(tipo, '') = 'DAV' THEN 0 ELSE 1 END,
                     COALESCE(nro, id_pdv) ASC;
            """;

        var list = new List<EstacaoNereusDto>();
        await using (var cmd = new NpgsqlCommand(sql, conn, tx))
        {
            cmd.Parameters.AddWithValue("@idEmp", idEmp);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                list.Add(new EstacaoNereusDto(
                    IdPdv: r.GetInt64(0),
                    IdEmp: r.GetInt64(1),
                    Nro: r.GetInt64(2),
                    Tipo: r.GetString(3),
                    Ativo: r.GetBoolean(4),
                    NomePc: r.GetString(5),
                    Ip: r.IsDBNull(6) ? null : r.GetString(6),
                    ProcPgtoPed: r.GetBoolean(7),
                    PrevalecePrcEspecial: r.GetBoolean(8),
                    SolicitarVendedorInicioVenda: r.GetBoolean(9),
                    QtdeMultiempresa: r.GetBoolean(10)));
            }
        }
        await tx.CommitAsync(ct);
        return list;
    }

    public async Task<IReadOnlyList<CategoriaProdutoDto>> GetCategoriasAsync(long idEmp, CancellationToken ct)
    {
        var (conn, tx) = await OpenReadOnlyAsync(ct);
        await using var _c = conn;
        await using var _t = tx;

        const string sql = """
            SELECT d.id_dpto, COALESCE(NULLIF(TRIM(d.descricao), ''), 'OUTROS') AS nome, COUNT(DISTINCT pr.id_prod) AS total
              FROM public.eq_prod pr
              INNER JOIN public.eq_prod_com pc ON pc.id_prod = pr.id_prod AND pc.id_emp = @idEmp
              INNER JOIN public.eq_dpto d ON d.id_dpto = pr.id_dpto_d
             WHERE pc.vr_venda_atual > 0
             GROUP BY d.id_dpto, d.descricao
             ORDER BY total DESC, nome ASC
             LIMIT 30;
            """;

        var list = new List<CategoriaProdutoDto>();
        await using (var cmd = new NpgsqlCommand(sql, conn, tx))
        {
            cmd.Parameters.AddWithValue("@idEmp", idEmp);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                list.Add(new CategoriaProdutoDto(r.GetInt64(0), r.GetString(1), r.GetInt64(2)));
            }
        }
        await tx.CommitAsync(ct);
        return list;
    }

    public async Task<IReadOnlyList<CategoriaProdutoDto>> GetSubgruposAsync(long idEmp, long? idGrupoPai, CancellationToken ct)
    {
        var (conn, tx) = await OpenReadOnlyAsync(ct);
        await using var _c = conn;
        await using var _t = tx;

        const string sql = """
            SELECT d.id_dpto, COALESCE(NULLIF(TRIM(d.descricao), ''), 'OUTROS') AS nome, COUNT(DISTINCT pr.id_prod) AS total
              FROM public.eq_prod pr
              INNER JOIN public.eq_prod_com pc ON pc.id_prod = pr.id_prod AND pc.id_emp = @idEmp
              INNER JOIN public.eq_dpto d ON (d.id_dpto = pr.id_dpto_g OR d.id_dpto = pr.id_dpto_sg)
             WHERE pc.vr_venda_atual > 0
               AND COALESCE(pc.id_tipo_situacao, 4) = 4
               AND (@idPai IS NULL OR d.id_dpto_p = @idPai OR pr.id_dpto_d = @idPai)
             GROUP BY d.id_dpto, d.descricao
             ORDER BY nome ASC
             LIMIT 60;
            """;

        var list = new List<CategoriaProdutoDto>();
        await using (var cmd = new NpgsqlCommand(sql, conn, tx))
        {
            cmd.Parameters.AddWithValue("@idEmp", idEmp);
            AddNullableBigInt(cmd, "@idPai", idGrupoPai);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                list.Add(new CategoriaProdutoDto(r.GetInt64(0), r.GetString(1), r.GetInt64(2)));
            }
        }
        await tx.CommitAsync(ct);
        return list;
    }

    public async Task<IReadOnlyList<string>> GetCidadesClientesAsync(long idEmp, long? idVenFilter, CancellationToken ct)
    {
        var (conn, tx) = await OpenReadOnlyAsync(ct);
        await using var _c = conn;
        await using var _t = tx;

        const string sql = """
            SELECT DISTINCT
                CASE
                    WHEN m.municipio IS NOT NULL AND u.uf IS NOT NULL THEN TRIM(m.municipio) || ' - ' || TRIM(u.uf)
                    ELSE TRIM(m.municipio)
                END AS cidade
              FROM public.fn_pes p
              INNER JOIN public.fn_pes_end pe ON pe.id_pes = p.id_pes
              INNER JOIN public.tb_municipio m ON m.id_municipio = pe.id_n_municipio
              LEFT JOIN public.tb_uf u ON u.id_uf = m.id_uf
              LEFT JOIN public.fn_pes_fin f ON f.id_pes = p.id_pes AND f.id_emp = @idEmp
             WHERE EXISTS (SELECT 1 FROM public.fn_pes_tipo pt WHERE pt.id_pes = p.id_pes AND pt.tipo = 'CLI')
               AND (@idVen IS NULL OR f.id_pes_ven = @idVen)
               AND NULLIF(TRIM(m.municipio), '') IS NOT NULL
             ORDER BY 1 ASC
             LIMIT 200;
            """;

        var list = new List<string>();
        await using (var cmd = new NpgsqlCommand(sql, conn, tx))
        {
            cmd.Parameters.AddWithValue("@idEmp", idEmp);
            AddNullableBigInt(cmd, "@idVen", idVenFilter);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                if (!r.IsDBNull(0)) list.Add(r.GetString(0));
            }
        }
        await tx.CommitAsync(ct);
        return list;
    }

    public async Task<NereusCompanyCommercialRules> GetCompanyCommercialRulesAsync(long idEmp, CancellationToken ct)
    {
        try
        {
            var (conn, tx) = await OpenReadOnlyAsync(ct);
            await using var _c = conn;
            await using var _t = tx;

            const string sql = """
                SELECT pdv_vnd_prod_negativo_pedido, pdv_vnd_prod_negativo
                  FROM public.cg_emp_par
                 WHERE id_emp = @idEmp
                 LIMIT 1;
                """;
            string? rawPed = null, rawPdv = null;
            bool found = false;
            await using (var cmd = new NpgsqlCommand(sql, conn, tx))
            {
                cmd.Parameters.AddWithValue("@idEmp", idEmp);
                await using var r = await cmd.ExecuteReaderAsync(ct);
                if (await r.ReadAsync(ct))
                {
                    found = true;
                    rawPed = r.IsDBNull(0) ? null : r.GetString(0);
                    rawPdv = r.IsDBNull(1) ? null : r.GetString(1);
                }
            }
            await tx.CommitAsync(ct);
            var policy = found
                ? NereusCommercialRulesEngine.ParseNegativeStockPolicy(rawPed, rawPdv)
                : NegativeStockPolicy.UnknownDefaultBlock;
            return new NereusCompanyCommercialRules(idEmp, rawPed, rawPdv, policy, found);
        }
        catch
        {
            return new NereusCompanyCommercialRules(idEmp, null, null, NegativeStockPolicy.UnknownDefaultBlock, false);
        }
    }

    public async Task<DashboardDto> GetDashboardAsync(
        long idEmp,
        long? idVenFilter,
        int pendingLocal,
        int rejectedLocal,
        CancellationToken ct)
    {
        try
        {
            var (conn, tx) = await OpenReadOnlyAsync(ct);
            await using var _c = conn;
            await using var _t = tx;

            const string salesSql = """
                SELECT
                    COALESCE(SUM(CASE WHEN dt_venda = CURRENT_DATE THEN vr_total ELSE 0 END), 0) AS vendas_dia,
                    COUNT(CASE WHEN dt_venda = CURRENT_DATE THEN 1 END) AS pedidos_dia,
                    COALESCE(SUM(CASE WHEN date_trunc('month', dt_venda) = date_trunc('month', CURRENT_DATE) THEN vr_total ELSE 0 END), 0) AS vendas_mes,
                    COUNT(CASE WHEN date_trunc('month', dt_venda) = date_trunc('month', CURRENT_DATE) THEN 1 END) AS pedidos_mes,
                    COUNT(DISTINCT CASE WHEN date_trunc('month', dt_venda) = date_trunc('month', CURRENT_DATE) THEN id_cli END) AS clientes_mes
                FROM public.vnd_pedido
                WHERE id_emp = @idEmp
                  AND COALESCE(cnc, 'NAO') = 'NAO'
                  AND status IN ('ABERTO', 'FECHADO')
                  AND (@idVen IS NULL OR id_ven = @idVen);
                """;

            decimal vendasDia = 0, vendasMes = 0;
            int pedidosDia = 0, pedidosMes = 0, clientesAtendidosMes = 0;
            await using (var cmd = new NpgsqlCommand(salesSql, conn, tx))
            {
                cmd.Parameters.AddWithValue("@idEmp", idEmp);
                AddNullableBigInt(cmd, "@idVen", idVenFilter);
                await using var r = await cmd.ExecuteReaderAsync(ct);
                if (await r.ReadAsync(ct))
                {
                    vendasDia = r.GetDecimal(0);
                    pedidosDia = Convert.ToInt32(r.GetInt64(1));
                    vendasMes = r.GetDecimal(2);
                    pedidosMes = Convert.ToInt32(r.GetInt64(3));
                    clientesAtendidosMes = Convert.ToInt32(r.GetInt64(4));
                }
            }

            const string metaSql = """
                SELECT COALESCE(SUM(mf.valor), 0)
                  FROM public.vnd_metas_funcionario mf
                  INNER JOIN public.vnd_metas m ON m.id_metas = mf.id_metas
                 WHERE COALESCE(m.ativo, 'SIM') = 'SIM'
                   AND CURRENT_DATE BETWEEN m.dt_inicial AND m.dt_final
                   AND (@idVen IS NULL OR mf.id_pes = @idVen);
                """;
            decimal metaMes = 0;
            await using (var cmd = new NpgsqlCommand(metaSql, conn, tx))
            {
                AddNullableBigInt(cmd, "@idVen", idVenFilter);
                var scalar = await cmd.ExecuteScalarAsync(ct);
                if (scalar is not null && scalar != DBNull.Value)
                    metaMes = Convert.ToDecimal(scalar);
            }

            const string comissaoSql = """
                SELECT COALESCE(SUM(pp.vr_total * COALESCE(pp.per_comissao_ven, pp.per_comissao, 0) / 100.0), 0)
                  FROM public.vnd_pedido_prod pp
                  INNER JOIN public.vnd_pedido p
                          ON p.id_pedido = pp.id_pedido AND p.id_emp = pp.id_emp AND p.id_pdv = pp.id_pdv
                 WHERE p.id_emp = @idEmp
                   AND COALESCE(p.cnc, 'NAO') = 'NAO'
                   AND COALESCE(pp.cnc, 'NAO') = 'NAO'
                   AND p.status IN ('ABERTO', 'FECHADO')
                   AND date_trunc('month', p.dt_venda) = date_trunc('month', CURRENT_DATE)
                   AND (@idVen IS NULL OR p.id_ven = @idVen);
                """;
            decimal comissaoMes = 0;
            await using (var cmd = new NpgsqlCommand(comissaoSql, conn, tx))
            {
                cmd.Parameters.AddWithValue("@idEmp", idEmp);
                AddNullableBigInt(cmd, "@idVen", idVenFilter);
                var scalar = await cmd.ExecuteScalarAsync(ct);
                if (scalar is not null && scalar != DBNull.Value)
                    comissaoMes = Math.Round(Convert.ToDecimal(scalar), 2);
            }

            const string seriesSql = """
                SELECT dt_venda, COALESCE(SUM(vr_total), 0) AS total, COUNT(*) AS qtde
                  FROM public.vnd_pedido
                 WHERE id_emp = @idEmp
                   AND COALESCE(cnc, 'NAO') = 'NAO'
                   AND status IN ('ABERTO', 'FECHADO')
                   AND (@idVen IS NULL OR id_ven = @idVen)
                 GROUP BY dt_venda
                 ORDER BY dt_venda DESC
                 LIMIT 7;
                """;
            var points = new List<DailySalesPointDto>();
            await using (var cmd = new NpgsqlCommand(seriesSql, conn, tx))
            {
                cmd.Parameters.AddWithValue("@idEmp", idEmp);
                AddNullableBigInt(cmd, "@idVen", idVenFilter);
                await using var r = await cmd.ExecuteReaderAsync(ct);
                while (await r.ReadAsync(ct))
                {
                    var d = DateOnly.FromDateTime(r.GetDateTime(0));
                    points.Add(new DailySalesPointDto(d.ToString("dd/MM"), r.GetDecimal(1), Convert.ToInt32(r.GetInt64(2))));
                }
            }
            const string faturadosSql = """
                SELECT COUNT(*)
                  FROM public.vnd_pedido
                 WHERE id_emp = @idEmp
                   AND COALESCE(cnc, 'NAO') = 'NAO'
                   AND status = 'FECHADO'
                   AND date_trunc('month', dt_venda) = date_trunc('month', CURRENT_DATE)
                   AND (@idVen IS NULL OR id_ven = @idVen);
                """;
            int pedidosFaturadosMes = 0;
            await using (var cmd = new NpgsqlCommand(faturadosSql, conn, tx))
            {
                cmd.Parameters.AddWithValue("@idEmp", idEmp);
                AddNullableBigInt(cmd, "@idVen", idVenFilter);
                var scalar = await cmd.ExecuteScalarAsync(ct);
                if (scalar is not null && scalar != DBNull.Value)
                    pedidosFaturadosMes = Convert.ToInt32(scalar);
            }

            const string semCompraSql = """
                SELECT COUNT(*)
                  FROM public.fn_pes p
                  INNER JOIN public.fn_pes_tipo pt ON pt.id_pes = p.id_pes AND pt.tipo = 'CLI'
                  LEFT JOIN public.fn_pes_fin f ON f.id_pes = p.id_pes AND f.id_emp = @idEmp
                 WHERE COALESCE(p.id_tipo_situacao, 4) = 4
                   AND (@idVen IS NULL OR f.id_pes_ven = @idVen)
                   AND NOT EXISTS (
                       SELECT 1
                         FROM public.vnd_pedido vp
                        WHERE vp.id_emp = @idEmp
                          AND vp.id_cli = p.id_pes
                          AND COALESCE(vp.cnc, 'NAO') = 'NAO'
                          AND vp.status IN ('ABERTO', 'FECHADO')
                          AND vp.dt_venda >= CURRENT_DATE - INTERVAL '30 days'
                   );
                """;
            int clientesSemCompraRecente = 0;
            await using (var cmd = new NpgsqlCommand(semCompraSql, conn, tx))
            {
                cmd.Parameters.AddWithValue("@idEmp", idEmp);
                AddNullableBigInt(cmd, "@idVen", idVenFilter);
                var scalar = await cmd.ExecuteScalarAsync(ct);
                if (scalar is not null && scalar != DBNull.Value)
                    clientesSemCompraRecente = Convert.ToInt32(scalar);
            }

            points.Reverse();
            await tx.CommitAsync(ct);

            var pctMeta = metaMes > 0 ? Math.Round((vendasMes / metaMes) * 100m, 1) : 0m;
            var ticketMedio = pedidosMes > 0 ? Math.Round(vendasMes / pedidosMes, 2) : 0m;

            return new DashboardDto(
                VendasDia: vendasDia,
                PedidosDia: pedidosDia,
                VendasMes: vendasMes,
                PedidosMes: pedidosMes,
                MetaMes: metaMes,
                PercentualMeta: pctMeta,
                ComissaoEstimadaMes: comissaoMes,
                PedidosPendentesLocais: pendingLocal,
                PedidosRejeitadosLocais: rejectedLocal,
                TicketMedioMes: ticketMedio,
                NereusConectado: true,
                ErpWriteEnabled: appOptions.ErpWriteEnabled,
                ModoIntegracao: appOptions.ErpWriteEnabled ? "ATIVO" : "SOMENTE_LEITURA_LOCAL",
                SerieUltimos7Dias: points,
                ClientesAtendidosMes: clientesAtendidosMes,
                ClientesSemCompraRecente: clientesSemCompraRecente,
                PedidosFaturadosMes: pedidosFaturadosMes);
        }
        catch
        {
            return new DashboardDto(
                VendasDia: 0,
                PedidosDia: 0,
                VendasMes: 0,
                PedidosMes: 0,
                MetaMes: 0,
                PercentualMeta: 0,
                ComissaoEstimadaMes: 0,
                PedidosPendentesLocais: pendingLocal,
                PedidosRejeitadosLocais: rejectedLocal,
                TicketMedioMes: 0,
                NereusConectado: false,
                ErpWriteEnabled: appOptions.ErpWriteEnabled,
                ModoIntegracao: "OFFLINE_OU_DESCONECTADO",
                SerieUltimos7Dias: []);
        }
    }

    public async Task<PagedResult<ClienteDto>> SearchClientesAsync(
        long idEmp,
        long? idVenFilter,
        string? query,
        bool onlyCarteira,
        int page,
        int pageSize,
        CancellationToken ct,
        string? cidade = null,
        string? sort = null)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var offset = (page - 1) * pageSize;
        var q = string.IsNullOrWhiteSpace(query) ? null : query.Trim();
        var qLike = q is null ? null : $"%{q}%";
        var qDigits = q is null ? null : new string(q.Where(char.IsDigit).ToArray());
        var qDigitsLike = string.IsNullOrEmpty(qDigits) ? null : $"%{qDigits}%";
        var cidadeFilter = string.IsNullOrWhiteSpace(cidade) ? null : cidade.Trim();
        var cidadeLike = cidadeFilter is null ? null : $"%{cidadeFilter}%";

        var orderBySql = (sort ?? "nome_asc").ToLowerInvariant() switch
        {
            "nome_desc" => "ORDER BY p.razao DESC, p.id_pes DESC",
            "cod_asc" => "ORDER BY p.id_pes ASC",
            "cod_desc" => "ORDER BY p.id_pes DESC",
            _ => "ORDER BY CASE WHEN @idVen IS NOT NULL AND f.id_pes_ven = @idVen THEN 0 ELSE 1 END, p.razao ASC, p.id_pes ASC"
        };

        var (conn, tx) = await OpenReadOnlyAsync(ct);
        await using var _c = conn;
        await using var _t = tx;

        const string whereClause = """
            WHERE EXISTS (
                    SELECT 1
                      FROM public.fn_pes_tipo pt
                     WHERE pt.id_pes = p.id_pes
                       AND pt.tipo = 'CLI'
                  )
              AND (
                    @q IS NULL
                    OR p.razao ILIKE @qLike
                    OR COALESCE(p.fantasia, '') ILIKE @qLike
                    OR CAST(p.id_pes AS TEXT) = @q
                    OR COALESCE(p.cod_auxiliar, '') ILIKE @qLike
                    OR (@qDigitsLike IS NOT NULL AND (
                        regexp_replace(COALESCE(p.cpf, ''), '\D', '', 'g') LIKE @qDigitsLike
                        OR regexp_replace(COALESCE(p.cnpj, ''), '\D', '', 'g') LIKE @qDigitsLike
                    ))
                  )
              AND (NOT @onlyCarteira OR (@idVen IS NOT NULL AND f.id_pes_ven = @idVen))
              AND (
                    @cidadeLike IS NULL
                    OR (
                        CASE
                            WHEN e.cidade IS NOT NULL AND e.uf IS NOT NULL THEN TRIM(e.cidade) || ' - ' || TRIM(e.uf)
                            ELSE COALESCE(TRIM(e.cidade), '')
                        END
                    ) ILIKE @cidadeLike
                  )
            """;

        var countSql = $"""
            SELECT COUNT(*)
              FROM public.fn_pes p
              LEFT JOIN LATERAL (
                  SELECT id_pes_ven FROM public.fn_pes_fin
                   WHERE id_pes = p.id_pes AND id_emp = @idEmp
                   LIMIT 1
              ) f ON TRUE
              LEFT JOIN LATERAL (
                  SELECT m.municipio AS cidade, u.uf AS uf
                    FROM public.fn_pes_end pe
                    LEFT JOIN public.tb_municipio m ON m.id_municipio = pe.id_n_municipio
                    LEFT JOIN public.tb_uf u ON u.id_uf = m.id_uf
                   WHERE pe.id_pes = p.id_pes
                   LIMIT 1
              ) e ON TRUE
            {whereClause};
            """;

        long total;
        await using (var countCmd = new NpgsqlCommand(countSql, conn, tx))
        {
            countCmd.Parameters.AddWithValue("@idEmp", idEmp);
            AddNullableText(countCmd, "@q", q);
            AddNullableText(countCmd, "@qLike", qLike);
            AddNullableText(countCmd, "@qDigitsLike", qDigitsLike);
            countCmd.Parameters.AddWithValue("@onlyCarteira", onlyCarteira);
            AddNullableBigInt(countCmd, "@idVen", idVenFilter);
            AddNullableText(countCmd, "@cidadeLike", cidadeLike);
            total = Convert.ToInt64(await countCmd.ExecuteScalarAsync(ct));
        }

        var dataSql = $"""
            SELECT
                p.id_pes,
                COALESCE(p.razao, ''),
                p.fantasia,
                p.cpf,
                p.cnpj,
                p.tipo_fj,
                p.cod_auxiliar,
                p.email,
                p.id_tipo_prc,
                f.id_pes_ven,
                COALESCE(f.vr_credito_conv, 0),
                COALESCE(f.vr_credito_chq, 0),
                COALESCE(f.crediario_liberado, 'NAO') = 'SIM',
                f.qtde_max_parcelas_cv,
                f.vr_min_parcelas_cv,
                f.id_motivo_bloqueio_cli IS NOT NULL,
                TRIM(BOTH ' ' FROM COALESCE(e.n_endereco, '') || ' ' || COALESCE(e.n_nro_endereco, '')),
                e.n_bairro,
                e.n_cep,
                e.n_fone,
                e.n_celular,
                TRIM(BOTH ' ' FROM COALESCE(e.e_endereco, '') || ' ' || COALESCE(e.e_nro_endereco, '')),
                p.obs_v,
                CASE
                    WHEN e.cidade IS NOT NULL AND e.uf IS NOT NULL THEN TRIM(e.cidade) || ' - ' || TRIM(e.uf)
                    ELSE TRIM(e.cidade)
                END,
                uc.ultima_compra
            FROM public.fn_pes p
            LEFT JOIN LATERAL (
                SELECT id_pes_ven, vr_credito_conv, vr_credito_chq, crediario_liberado,
                       qtde_max_parcelas_cv, vr_min_parcelas_cv, id_motivo_bloqueio_cli
                  FROM public.fn_pes_fin
                 WHERE id_pes = p.id_pes AND id_emp = @idEmp
                 LIMIT 1
            ) f ON TRUE
            LEFT JOIN LATERAL (
                SELECT pe.n_endereco, pe.n_nro_endereco, pe.n_bairro, pe.n_cep, pe.n_fone, pe.n_celular,
                       pe.e_endereco, pe.e_nro_endereco, m.municipio AS cidade, u.uf AS uf
                  FROM public.fn_pes_end pe
                  LEFT JOIN public.tb_municipio m ON m.id_municipio = pe.id_n_municipio
                  LEFT JOIN public.tb_uf u ON u.id_uf = m.id_uf
                 WHERE pe.id_pes = p.id_pes
                 LIMIT 1
            ) e ON TRUE
            LEFT JOIN LATERAL (
                SELECT MAX(vp.dt_venda) AS ultima_compra
                  FROM public.vnd_pedido vp
                 WHERE vp.id_emp = @idEmp
                   AND vp.id_cli = p.id_pes
                   AND COALESCE(vp.cnc, 'NAO') = 'NAO'
            ) uc ON TRUE
            {whereClause}
            {orderBySql}
            LIMIT @limit OFFSET @offset;
            """;

        var items = new List<ClienteDto>();
        await using (var cmd = new NpgsqlCommand(dataSql, conn, tx))
        {
            cmd.Parameters.AddWithValue("@idEmp", idEmp);
            AddNullableText(cmd, "@q", q);
            AddNullableText(cmd, "@qLike", qLike);
            AddNullableText(cmd, "@qDigitsLike", qDigitsLike);
            cmd.Parameters.AddWithValue("@onlyCarteira", onlyCarteira);
            AddNullableBigInt(cmd, "@idVen", idVenFilter);
            AddNullableText(cmd, "@cidadeLike", cidadeLike);
            cmd.Parameters.AddWithValue("@limit", pageSize);
            cmd.Parameters.AddWithValue("@offset", offset);

            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                items.Add(new ClienteDto(
                    IdCli: r.GetInt64(0),
                    Razao: r.GetString(1),
                    Fantasia: r.IsDBNull(2) ? null : r.GetString(2),
                    Cpf: r.IsDBNull(3) ? null : r.GetString(3),
                    Cnpj: r.IsDBNull(4) ? null : r.GetString(4),
                    TipoFj: r.IsDBNull(5) ? null : r.GetString(5),
                    CodAuxiliar: r.IsDBNull(6) ? null : r.GetString(6),
                    Email: r.IsDBNull(7) ? null : r.GetString(7),
                    IdTipoPrc: r.IsDBNull(8) ? null : r.GetInt64(8),
                    IdVendedorCarteira: r.IsDBNull(9) ? null : r.GetInt64(9),
                    LimiteCreditoConvenio: r.GetDecimal(10),
                    LimiteCreditoCheque: r.GetDecimal(11),
                    CrediarioLiberado: r.GetBoolean(12),
                    MaxParcelas: r.IsDBNull(13) ? null : r.GetInt64(13),
                    ValorMinParcela: r.IsDBNull(14) ? null : r.GetDecimal(14),
                    Bloqueado: r.GetBoolean(15),
                    Endereco: r.IsDBNull(16) ? null : r.GetString(16),
                    Bairro: r.IsDBNull(17) ? null : r.GetString(17),
                    Cep: r.IsDBNull(18) ? null : r.GetString(18),
                    Telefone: r.IsDBNull(19) ? null : r.GetString(19),
                    Celular: r.IsDBNull(20) ? null : r.GetString(20),
                    EnderecoEntrega: r.IsDBNull(21) ? null : r.GetString(21),
                    Obs: r.IsDBNull(22) ? null : r.GetString(22),
                    Cidade: r.IsDBNull(23) ? null : r.GetString(23),
                    UltimaCompra: r.IsDBNull(24) ? null : DateOnly.FromDateTime(r.GetDateTime(24))));
            }
        }

        await tx.CommitAsync(ct);
        return new PagedResult<ClienteDto>(items, page, pageSize, total);
    }

    public async Task<bool> ClientePertenceCarteiraAsync(long idEmp, long idCli, long idVen, CancellationToken ct)
    {
        var (conn, tx) = await OpenReadOnlyAsync(ct);
        await using var _c = conn;
        await using var _t = tx;

        const string sql = """
            SELECT EXISTS(
                SELECT 1
                  FROM public.fn_pes_fin f
                 WHERE f.id_emp = @idEmp
                   AND f.id_pes = @idCli
                   AND f.id_pes_ven = @idVen
                   AND EXISTS (
                       SELECT 1
                         FROM public.fn_pes_tipo pt
                        WHERE pt.id_pes = f.id_pes
                          AND pt.tipo = 'CLI'
                   )
            );
            """;

        bool allowed;
        await using (var cmd = new NpgsqlCommand(sql, conn, tx))
        {
            cmd.Parameters.AddWithValue("@idEmp", idEmp);
            cmd.Parameters.AddWithValue("@idCli", idCli);
            cmd.Parameters.AddWithValue("@idVen", idVen);
            allowed = Convert.ToBoolean(await cmd.ExecuteScalarAsync(ct));
        }

        await tx.CommitAsync(ct);
        return allowed;
    }

    public async Task<IReadOnlyList<ClienteHistoricoPedidoDto>> GetClienteHistoricoAsync(long idEmp, long idCli, int limit, CancellationToken ct)
    {
        var (conn, tx) = await OpenReadOnlyAsync(ct);
        await using var _c = conn;
        await using var _t = tx;

        const string sql = """
            SELECT vp.id_pedido, vp.nro_pedido, vp.dt_venda, vp.vr_total, vp.vr_desconto, vp.status, vp.tipo
              FROM public.vnd_pedido vp
             WHERE vp.id_emp = @idEmp
               AND vp.id_cli = @idCli
               AND COALESCE(vp.cnc, 'NAO') = 'NAO'
               AND EXISTS (
                   SELECT 1
                     FROM public.fn_pes_tipo pt
                    WHERE pt.id_pes = vp.id_cli
                      AND pt.tipo = 'CLI'
               )
             ORDER BY vp.dt_venda DESC, vp.hr_venda DESC
             LIMIT @limit;
            """;

        var list = new List<ClienteHistoricoPedidoDto>();
        await using (var cmd = new NpgsqlCommand(sql, conn, tx))
        {
            cmd.Parameters.AddWithValue("@idEmp", idEmp);
            cmd.Parameters.AddWithValue("@idCli", idCli);
            cmd.Parameters.AddWithValue("@limit", Math.Clamp(limit, 1, 50));

            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                list.Add(new ClienteHistoricoPedidoDto(
                    r.GetString(0),
                    r.GetString(1),
                    DateOnly.FromDateTime(r.GetDateTime(2)),
                    r.GetDecimal(3),
                    r.GetDecimal(4),
                    r.GetString(5),
                    r.GetString(6)));
            }
        }

        await tx.CommitAsync(ct);
        return list;
    }

    public async Task<PagedResult<ErpPedidoResumoDto>> GetPedidosErpAsync(
        long idEmp,
        long? idVenFilter,
        int page,
        int pageSize,
        CancellationToken ct)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 50);
        var offset = (page - 1) * pageSize;

        var (conn, tx) = await OpenReadOnlyAsync(ct);
        await using var _c = conn;
        await using var _t = tx;

        const string countSql = """
            SELECT COUNT(*)
              FROM public.vnd_pedido vp
             WHERE vp.id_emp = @idEmp
               AND COALESCE(vp.cnc, 'NAO') = 'NAO'
               AND (@idVen IS NULL OR vp.id_ven = @idVen);
            """;

        long total;
        await using (var cmd = new NpgsqlCommand(countSql, conn, tx))
        {
            cmd.Parameters.AddWithValue("@idEmp", idEmp);
            AddNullableBigInt(cmd, "@idVen", idVenFilter);
            total = Convert.ToInt64(await cmd.ExecuteScalarAsync(ct));
        }

        const string sql = """
            SELECT
                vp.id_pedido,
                COALESCE(vp.nro_pedido, ''),
                vp.id_emp,
                COALESCE(NULLIF(TRIM(emp.fantasia), ''), emp.razao, 'Empresa #' || vp.id_emp),
                vp.id_cli,
                COALESCE(NULLIF(TRIM(cli.fantasia), ''), cli.razao, 'Cliente #' || vp.id_cli),
                vp.id_ven,
                COALESCE(NULLIF(TRIM(ven.fantasia), ''), ven.razao, 'Vendedor #' || vp.id_ven),
                vp.dt_venda,
                vp.hr_venda::text,
                COALESCE(vp.tipo, 'DAV'),
                COALESCE(vp.status, 'ABERTO'),
                vp.situacao,
                COALESCE(vp.vr_desconto, 0),
                COALESCE(vp.vr_total, 0),
                COALESCE((SELECT COUNT(*) FROM public.vnd_pedido_prod p WHERE p.id_pedido = vp.id_pedido), 0),
                vp.id_pdv,
                CASE
                    WHEN pdv.id_pdv IS NOT NULL THEN COALESCE(NULLIF(TRIM(pdv.ecf_nome_pc), ''), 'Estação ' || pdv.nro)
                    ELSE NULL
                END AS estacao_nome,
                (SELECT string_agg(DISTINCT COALESCE(NULLIF(TRIM(fp.descricao), ''), 'Pgto #' || pg.id_pgto), ' + ')
                   FROM public.vnd_pedido_pgto pg
                   LEFT JOIN public.fn_pgto fp ON fp.id_pgto = pg.id_pgto
                  WHERE pg.id_pedido = vp.id_pedido) AS pgto_resumo
            FROM public.vnd_pedido vp
            LEFT JOIN public.cg_emp emp ON emp.id_emp = vp.id_emp
            LEFT JOIN public.fn_pes cli ON cli.id_pes = vp.id_cli
            LEFT JOIN public.fn_pes ven ON ven.id_pes = vp.id_ven
            LEFT JOIN public.tb_pdv pdv ON pdv.id_pdv = vp.id_pdv
            WHERE vp.id_emp = @idEmp
              AND COALESCE(vp.cnc, 'NAO') = 'NAO'
              AND (@idVen IS NULL OR vp.id_ven = @idVen)
            ORDER BY vp.dt_venda DESC, vp.hr_venda DESC
            LIMIT @limit OFFSET @offset;
            """;

        var items = new List<ErpPedidoResumoDto>();
        await using (var cmd = new NpgsqlCommand(sql, conn, tx))
        {
            cmd.Parameters.AddWithValue("@idEmp", idEmp);
            AddNullableBigInt(cmd, "@idVen", idVenFilter);
            cmd.Parameters.AddWithValue("@limit", pageSize);
            cmd.Parameters.AddWithValue("@offset", offset);

            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                items.Add(new ErpPedidoResumoDto(
                    IdPedido: r.GetString(0),
                    NroPedido: r.GetString(1),
                    IdEmp: r.GetInt64(2),
                    EmpresaNome: r.GetString(3),
                    IdCli: r.GetInt64(4),
                    ClienteNome: r.GetString(5),
                    IdVen: r.GetInt64(6),
                    VendedorNome: r.GetString(7),
                    DtVenda: DateOnly.FromDateTime(r.GetDateTime(8)),
                    HrVenda: r.IsDBNull(9) ? null : r.GetString(9),
                    Tipo: r.GetString(10),
                    Status: r.GetString(11),
                    Situacao: r.IsDBNull(12) ? null : r.GetString(12),
                    VrDesconto: r.GetDecimal(13),
                    VrTotal: r.GetDecimal(14),
                    QtdeItens: Convert.ToInt32(r.GetInt64(15)),
                    IdPdv: r.IsDBNull(16) ? null : r.GetInt64(16),
                    EstacaoNome: r.IsDBNull(17) ? null : r.GetString(17),
                    PagamentoResumo: r.IsDBNull(18) ? null : r.GetString(18)));
            }
        }

        await tx.CommitAsync(ct);
        return new PagedResult<ErpPedidoResumoDto>(items, page, pageSize, total);
    }

    public async Task<ErpPedidoDetalheDto?> GetPedidoErpDetalheAsync(
        long idEmp,
        long? idVenFilter,
        string idPedido,
        CancellationToken ct)
    {
        var (conn, tx) = await OpenReadOnlyAsync(ct);
        await using var _c = conn;
        await using var _t = tx;

        const string hdrSql = """
            SELECT
                vp.id_pedido,
                COALESCE(vp.nro_pedido, ''),
                vp.id_emp,
                COALESCE(NULLIF(TRIM(emp.fantasia), ''), emp.razao, 'Empresa #' || vp.id_emp),
                vp.id_cli,
                COALESCE(NULLIF(TRIM(cli.fantasia), ''), cli.razao, 'Cliente #' || vp.id_cli),
                vp.id_ven,
                COALESCE(NULLIF(TRIM(ven.fantasia), ''), ven.razao, 'Vendedor #' || vp.id_ven),
                vp.dt_venda,
                vp.hr_venda::text,
                COALESCE(vp.tipo, 'DAV'),
                COALESCE(vp.status, 'ABERTO'),
                vp.situacao,
                COALESCE(vp.vr_desconto, 0),
                COALESCE(vp.vr_total, 0),
                vp.id_pdv,
                CASE
                    WHEN pdv.id_pdv IS NOT NULL THEN COALESCE(NULLIF(TRIM(pdv.ecf_nome_pc), ''), 'Estação ' || pdv.nro)
                    ELSE NULL
                END AS estacao_nome
            FROM public.vnd_pedido vp
            LEFT JOIN public.cg_emp emp ON emp.id_emp = vp.id_emp
            LEFT JOIN public.fn_pes cli ON cli.id_pes = vp.id_cli
            LEFT JOIN public.fn_pes ven ON ven.id_pes = vp.id_ven
            LEFT JOIN public.tb_pdv pdv ON pdv.id_pdv = vp.id_pdv
            WHERE vp.id_pedido = @idPedido
              AND vp.id_emp = @idEmp
              AND (@idVen IS NULL OR vp.id_ven = @idVen)
            LIMIT 1;
            """;

        ErpPedidoResumoDto? header = null;
        await using (var cmd = new NpgsqlCommand(hdrSql, conn, tx))
        {
            cmd.Parameters.AddWithValue("@idPedido", idPedido.Trim());
            cmd.Parameters.AddWithValue("@idEmp", idEmp);
            AddNullableBigInt(cmd, "@idVen", idVenFilter);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (await r.ReadAsync(ct))
            {
                header = new ErpPedidoResumoDto(
                    r.GetString(0), r.GetString(1), r.GetInt64(2), r.GetString(3),
                    r.GetInt64(4), r.GetString(5), r.GetInt64(6), r.GetString(7),
                    DateOnly.FromDateTime(r.GetDateTime(8)), r.IsDBNull(9) ? null : r.GetString(9),
                    r.GetString(10), r.GetString(11), r.IsDBNull(12) ? null : r.GetString(12),
                    r.GetDecimal(13), r.GetDecimal(14), 0,
                    r.IsDBNull(15) ? null : r.GetInt64(15),
                    r.IsDBNull(16) ? null : r.GetString(16));
            }
        }

        if (header is null)
        {
            await tx.CommitAsync(ct);
            return null;
        }

        const string itensSql = """
            SELECT
                COALESCE(pp.sequencia, 0),
                pp.id_prod,
                COALESCE(pr.descricao, 'Produto #' || pp.id_prod),
                COALESCE(u.sigla, 'UN'),
                COALESCE(pp.qtde, 0),
                COALESCE(pp.vr_venda, 0),
                COALESCE(pp.vr_desconto, 0),
                COALESCE(pp.per_desconto, 0),
                COALESCE(pp.vr_total, 0)
            FROM public.vnd_pedido_prod pp
            LEFT JOIN public.eq_prod pr ON pr.id_prod = pp.id_prod
            LEFT JOIN public.tb_unid u ON u.id_unid = pr.id_unid_v
            WHERE pp.id_pedido = @idPedido
            ORDER BY pp.sequencia;
            """;

        var itens = new List<ErpPedidoItemDto>();
        await using (var cmd = new NpgsqlCommand(itensSql, conn, tx))
        {
            cmd.Parameters.AddWithValue("@idPedido", idPedido.Trim());
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                itens.Add(new ErpPedidoItemDto(
                    Convert.ToInt32(r.GetInt64(0)), r.GetInt64(1), r.GetString(2), r.GetString(3),
                    r.GetDecimal(4), r.GetDecimal(5), r.GetDecimal(6), r.GetDecimal(7), r.GetDecimal(8)));
            }
        }

        const string pgtosSql = """
            SELECT
                COALESCE(pg.sequencia, 1),
                pg.id_pgto,
                COALESCE(fp.descricao, 'Pagamento #' || pg.id_pgto),
                COALESCE(pg.vr_pgto, 0)
            FROM public.vnd_pedido_pgto pg
            LEFT JOIN public.fn_pgto fp ON fp.id_pgto = pg.id_pgto
            WHERE pg.id_pedido = @idPedido
            ORDER BY pg.sequencia;
            """;

        var pgtos = new List<ErpPedidoPgtoDto>();
        await using (var cmd = new NpgsqlCommand(pgtosSql, conn, tx))
        {
            cmd.Parameters.AddWithValue("@idPedido", idPedido.Trim());
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                pgtos.Add(new ErpPedidoPgtoDto(
                    Convert.ToInt32(r.GetInt64(0)), r.GetInt64(1), r.GetString(2), r.GetDecimal(3)));
            }
        }

        var docsFiscais = await ReadDocumentosFiscaisInTxAsync(conn, tx, idEmp, idPedido.Trim(), ct);

        await tx.CommitAsync(ct);
        return new ErpPedidoDetalheDto(header with { QtdeItens = itens.Count }, itens, pgtos, docsFiscais);
    }

    public async Task<PagedResult<ProdutoDto>> SearchProdutosAsync(
        long idEmp,
        string? query,
        string? ean,
        bool onlyPromocao,
        bool onlyEmEstoque,
        int page,
        int pageSize,
        CancellationToken ct,
        long? idCategoria = null,
        long? idSubgrupo = null,
        string? sort = null)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var offset = (page - 1) * pageSize;
        var q = string.IsNullOrWhiteSpace(query) ? null : query.Trim();
        var qLike = q is null ? null : $"%{q}%";
        var eanClean = string.IsNullOrWhiteSpace(ean) ? null : ean.Trim();

        var orderBySql = (sort ?? "desc_asc").ToLowerInvariant() switch
        {
            "desc_desc" => "ORDER BY pr.descricao DESC, pr.id_prod DESC",
            "cod_asc" => "ORDER BY pr.id_prod ASC",
            "cod_desc" => "ORDER BY pr.id_prod DESC",
            "ean_asc" => "ORDER BY COALESCE(NULLIF(TRIM(ean.ean13), ''), 'ZZZZZZZZZZZZZZ') ASC, pr.descricao ASC",
            _ => "ORDER BY pr.descricao ASC, pr.id_prod ASC"
        };

        var (conn, tx) = await OpenReadOnlyAsync(ct);
        await using var _c = conn;
        await using var _t = tx;

        const string baseJoins = """
            FROM public.eq_prod pr
            INNER JOIN public.eq_prod_com pc ON pc.id_prod = pr.id_prod AND pc.id_emp = @idEmp
            LEFT JOIN public.tb_unid u ON u.id_unid = pr.id_unid_v
            LEFT JOIN public.eq_dpto dpto ON dpto.id_dpto = pr.id_dpto_d
            LEFT JOIN LATERAL (
                SELECT ean13
                  FROM public.eq_prod_ean
                 WHERE id_prod = pr.id_prod
                 ORDER BY id_prod_ean
                 LIMIT 1
            ) ean ON TRUE
            LEFT JOIN LATERAL (
                SELECT COALESCE(SUM(qtde), 0) AS estoque_total,
                       COALESCE(MAX(qtde_minima), 0) AS estoque_min
                  FROM public.eq_prod_qtde
                 WHERE id_prod = pr.id_prod AND id_emp = @idEmp
            ) est ON TRUE
            LEFT JOIN LATERAL (
                SELECT prc.vr_venda AS preco_atacado
                  FROM public.eq_prod_com_prc prc
                  INNER JOIN public.tb_tipo_prc tp ON tp.id_tipo_prc = prc.id_tipo_prc
                 WHERE prc.id_prod_com = pc.id_prod_com
                   AND COALESCE(prc.ativo, 'SIM') = 'SIM'
                   AND COALESCE(tp.ativo, 'SIM') = 'SIM'
                   AND prc.vr_venda > 0
                 ORDER BY CASE WHEN tp.descricao ILIKE '%ATAC%' THEN 0 ELSE 1 END, prc.vr_venda ASC
                 LIMIT 1
            ) atac ON TRUE
            LEFT JOIN LATERAL (
                SELECT pm.descricao AS promo_desc,
                       CASE
                           WHEN COALESCE(pm.vr_promocao, 0) > 0 THEN pm.vr_promocao
                           WHEN COALESCE(pm.per_promocao, 0) > 0 THEN ROUND(pc.vr_venda_atual * (1 - pm.per_promocao / 100.0), 2)
                           ELSE NULL
                       END AS promo_preco
                  FROM public.eq_promo_prod pp
                  INNER JOIN public.eq_promo pm ON pm.id_promo = pp.id_promo
                 WHERE pp.id_prod = pr.id_prod
                   AND COALESCE(pp.ativo, 'SIM') = 'SIM'
                   AND COALESCE(pm.ativo, 'SIM') = 'SIM'
                   AND CURRENT_DATE BETWEEN pm.dt_inicial AND pm.dt_final
                 ORDER BY promo_preco ASC NULLS LAST
                 LIMIT 1
            ) promo ON TRUE
            WHERE pc.vr_venda_atual > 0
              AND COALESCE(pc.id_tipo_situacao, 4) = 4
              AND (
                    @ean IS NULL
                    OR EXISTS (SELECT 1 FROM public.eq_prod_ean e2 WHERE e2.id_prod = pr.id_prod AND e2.ean13 = @ean)
                  )
              AND (
                    @q IS NULL
                    OR pr.descricao ILIKE @qLike
                    OR COALESCE(pr.descricaor, '') ILIKE @qLike
                    OR COALESCE(pr.cd_auxiliar, '') ILIKE @qLike
                    OR COALESCE(pr.cd_referencia, '') ILIKE @qLike
                    OR CAST(pr.id_prod AS TEXT) = @q
                    OR EXISTS (SELECT 1 FROM public.eq_prod_ean e3 WHERE e3.id_prod = pr.id_prod AND e3.ean13 ILIKE @qLike)
                  )
              AND (NOT @onlyPromocao OR promo.promo_preco IS NOT NULL)
              AND (NOT @onlyEmEstoque OR COALESCE(est.estoque_total, 0) > 0)
              AND (@idCategoria IS NULL OR pr.id_dpto_d = @idCategoria OR pr.id_dpto_g = @idCategoria)
              AND (@idSubgrupo IS NULL OR pr.id_dpto_g = @idSubgrupo OR pr.id_dpto_sg = @idSubgrupo)
            """;

        var countSql = $"SELECT COUNT(*) {baseJoins};";
        long total;
        await using (var countCmd = new NpgsqlCommand(countSql, conn, tx))
        {
            countCmd.Parameters.AddWithValue("@idEmp", idEmp);
            AddNullableText(countCmd, "@q", q);
            AddNullableText(countCmd, "@qLike", qLike);
            AddNullableText(countCmd, "@ean", eanClean);
            countCmd.Parameters.AddWithValue("@onlyPromocao", onlyPromocao);
            countCmd.Parameters.AddWithValue("@onlyEmEstoque", onlyEmEstoque);
            AddNullableBigInt(countCmd, "@idCategoria", idCategoria);
            AddNullableBigInt(countCmd, "@idSubgrupo", idSubgrupo);
            total = Convert.ToInt64(await countCmd.ExecuteScalarAsync(ct));
        }

        var dataSql = $"""
            SELECT
                pr.id_prod,
                COALESCE(pr.descricao, ''),
                pr.descricaor,
                pr.cd_auxiliar,
                pr.cd_referencia,
                ean.ean13,
                COALESCE(u.sigla, 'UN'),
                COALESCE(u.fracionaria, 0) > 0,
                COALESCE(pc.vr_venda_atual, 0),
                atac.preco_atacado,
                pc.vr_venda_pmc,
                promo.promo_preco,
                promo.promo_desc,
                COALESCE(est.estoque_total, 0),
                COALESCE(est.estoque_min, 0),
                COALESCE(pc.per_desc_padrao, 0),
                COALESCE(pc.per_desc_maximo, 0),
                dpto.descricao
            {baseJoins}
            {orderBySql}
            LIMIT @limit OFFSET @offset;
            """;

        var items = new List<ProdutoDto>();
        await using (var cmd = new NpgsqlCommand(dataSql, conn, tx))
        {
            cmd.Parameters.AddWithValue("@idEmp", idEmp);
            AddNullableText(cmd, "@q", q);
            AddNullableText(cmd, "@qLike", qLike);
            AddNullableText(cmd, "@ean", eanClean);
            cmd.Parameters.AddWithValue("@onlyPromocao", onlyPromocao);
            cmd.Parameters.AddWithValue("@onlyEmEstoque", onlyEmEstoque);
            AddNullableBigInt(cmd, "@idCategoria", idCategoria);
            AddNullableBigInt(cmd, "@idSubgrupo", idSubgrupo);
            cmd.Parameters.AddWithValue("@limit", pageSize);
            cmd.Parameters.AddWithValue("@offset", offset);

            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                decimal? promoPreco = r.IsDBNull(11) ? null : r.GetDecimal(11);
                items.Add(new ProdutoDto(
                    IdProd: r.GetInt64(0),
                    Descricao: r.GetString(1),
                    DescricaoResumida: r.IsDBNull(2) ? null : r.GetString(2),
                    CdAuxiliar: r.IsDBNull(3) ? null : r.GetString(3),
                    CdReferencia: r.IsDBNull(4) ? null : r.GetString(4),
                    Ean13: r.IsDBNull(5) ? null : r.GetString(5),
                    Unidade: r.GetString(6),
                    Fracionario: r.GetBoolean(7),
                    PrecoVarejo: r.GetDecimal(8),
                    PrecoAtacado: r.IsDBNull(9) ? null : r.GetDecimal(9),
                    PrecoPmc: r.IsDBNull(10) ? null : r.GetDecimal(10),
                    PrecoPromocional: promoPreco,
                    PromocaoDescricao: r.IsDBNull(12) ? null : r.GetString(12),
                    EstoqueDisponivel: r.GetDecimal(13),
                    EstoqueMinimo: r.GetDecimal(14),
                    DescontoPadraoPct: r.GetDecimal(15),
                    DescontoMaximoPct: r.GetDecimal(16),
                    EmPromocao: promoPreco.HasValue,
                    Categoria: r.IsDBNull(17) ? null : r.GetString(17)));
            }
        }

        await tx.CommitAsync(ct);
        return new PagedResult<ProdutoDto>(items, page, pageSize, total);
    }

    public async Task<IReadOnlyList<FormaPagamentoDto>> GetFormasPagamentoAsync(
        CancellationToken ct,
        long? idPdv = null)
    {
        // Regra nativa comprovada em balcao1111.apk (Atualizacao.inserePGTOLocal / C_MB_FN_PGTO com parâmetro ID_PDV):
        // Formas de pagamento são estritamente vinculadas ao PDV/Estação selecionado.
        // NUNCA faz fallback silencioso liberando todas as formas de public.fn_pgto quando ID_PDV está ausente,
        // quando a consulta retorna vazia ou quando ocorre falha de banco.
        if (!idPdv.HasValue || idPdv.Value <= 0)
        {
            return Array.Empty<FormaPagamentoDto>();
        }

        var (conn, tx) = await OpenReadOnlyAsync(ct);
        await using var _c = conn;
        await using var _t = tx;

        const string pdvSql = """
            SELECT DISTINCT
                p.id_pgto,
                COALESCE(p.descricao, ''),
                p.tipo,
                COALESCE(p.parcela_qtde, 1),
                COALESCE(p.parcela_qtde_default, 1),
                COALESCE(p.parcela_dias, 0),
                COALESCE(p.parcela_intervalo, 30),
                COALESCE(p.per_acrescimo, 0),
                COALESCE(p.per_desconto, 0),
                COALESCE(p.per_desconto_maximo, 0),
                COALESCE(p.per_comissao, 0),
                COALESCE(p.vr_min_parcela, 0)
            FROM public.tb_pdv_pgto pp
            JOIN public.fn_pgto p ON p.id_pgto = pp.id_pgto
            WHERE pp.id_pdv = @idPdv
              AND p.ativo = 'SIM'
            ORDER BY 2;
            """;

        var pdvList = new List<FormaPagamentoDto>();
        await using (var cmd = new NpgsqlCommand(pdvSql, conn, tx))
        {
            cmd.Parameters.AddWithValue("@idPdv", idPdv.Value);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                pdvList.Add(new FormaPagamentoDto(
                    r.GetInt64(0),
                    r.GetString(1),
                    r.IsDBNull(2) ? null : r.GetString(2),
                    Math.Max(1, r.GetInt64(3)),
                    Math.Max(1, r.GetInt64(4)),
                    r.GetInt64(5),
                    r.GetInt64(6),
                    r.GetDecimal(7),
                    r.GetDecimal(8),
                    r.GetDecimal(9),
                    r.GetDecimal(10),
                    r.GetDecimal(11)));
            }
        }
        await tx.CommitAsync(ct);
        return pdvList;
    }

    public async Task<OrderRevalidationResultDto> RevalidateOrderAsync(
        long idEmp,
        CreateLocalOrderRequest req,
        CancellationToken ct,
        long? idVenStrictScope = null,
        DiscountApprovalRecord? verifiedApproval = null,
        long? idVenOrder = null,
        long? idOpeOrder = null)
    {
        var issues = new List<OrderValidationIssueDto>();
        var requiresManager = false;
        decimal subtotal = 0m;
        decimal descontoTotal = 0m;

        if (req.Itens.Count == 0)
        {
            issues.Add(new OrderValidationIssueDto("ERROR", "EMPTY_ITEMS", "O pedido deve conter ao menos um produto."));
            return new OrderRevalidationResultDto(false, false, 0, 0, 0, issues);
        }

        try
        {
            var (conn, tx) = await OpenReadOnlyAsync(ct);
            await using var _c = conn;
            await using var _t = tx;

            // Validação da empresa ativa no Nereus (public.cg_emp)
            if (!req.SalvarComoRascunho)
            {
                const string empCheckSql = """
                    SELECT 1
                      FROM public.cg_emp
                     WHERE id_emp = @idEmp
                       AND COALESCE(UPPER(ativo), 'NAO') = 'SIM'
                     LIMIT 1;
                    """;
                await using var empCmd = new NpgsqlCommand(empCheckSql, conn, tx);
                empCmd.Parameters.AddWithValue("@idEmp", idEmp);
                var empOk = await empCmd.ExecuteScalarAsync(ct);
                if (empOk is null or DBNull)
                {
                    issues.Add(new OrderValidationIssueDto("ERROR", "COMPANY_INACTIVE",
                        $"A empresa #{idEmp} não está ativa no Nereus."));
                }
            }

            // Validação estrita da modalidade nativa (sem conversão silenciosa para PRE)
            var modalidadeValida = DataSnapProtocolMapper.TryResolveNativeOrderType(req.Tipo, out var nativeTipoReq, out var tipoErr);
            if (!modalidadeValida)
            {
                issues.Add(new OrderValidationIssueDto("ERROR", "INVALID_ORDER_TYPE",
                    tipoErr ?? $"Modalidade de pedido '{req.Tipo}' inválida. Utilize DAV, PRE, OS (DAV-OS) ou ORC."));
            }

            // Validação obrigatória do vínculo real do vendedor ativo no Nereus (sem fallback para 1 ou 3771/BALCAO)
            if (!req.SalvarComoRascunho && idVenOrder.HasValue)
            {
                if (idVenOrder.Value <= 0)
                {
                    issues.Add(new OrderValidationIssueDto("ERROR", "SELLER_LINK_REQUIRED",
                        "Selecione um vendedor ativo do Nereus antes de finalizar a venda."));
                }
                else
                {
                    const string sellerSql = """
                        SELECT COALESCE(p.id_tipo_situacao, 0) AS sit,
                               (p.dt_demissao IS NOT NULL AND p.dt_demissao <= CURRENT_DATE) AS demitido,
                               (
                                   COALESCE(UPPER(p.vendedor), 'NAO') = 'SIM'
                                   OR EXISTS (
                                       SELECT 1 FROM public.fn_pes_tipo pt
                                        WHERE pt.id_pes = p.id_pes AND pt.tipo = 'VEN'
                                   )
                               ) AS is_ven,
                               EXISTS (
                                   SELECT 1 FROM public.seg_usr u
                                    WHERE u.id_pes = p.id_pes AND UPPER(COALESCE(u.ativo, 'NAO')) = 'SIM'
                               ) AS usuario_ativo
                          FROM public.fn_pes p
                         WHERE p.id_pes = @idVen
                         LIMIT 1;
                        """;
                    await using var sellerCmd = new NpgsqlCommand(sellerSql, conn, tx);
                    sellerCmd.Parameters.AddWithValue("@idVen", idVenOrder.Value);
                    await using var sr = await sellerCmd.ExecuteReaderAsync(ct);
                    if (!await sr.ReadAsync(ct))
                    {
                        issues.Add(new OrderValidationIssueDto("ERROR", "SELLER_LINK_REQUIRED",
                            $"O vendedor selecionado (#{idVenOrder.Value}) não foi encontrado no cadastro de pessoas do Nereus."));
                    }
                    else
                    {
                        var sit = sr.GetInt64(0);
                        var demitido = !sr.IsDBNull(1) && sr.GetBoolean(1);
                        var isVen = !sr.IsDBNull(2) && sr.GetBoolean(2);
                        var usuarioAtivo = !sr.IsDBNull(3) && sr.GetBoolean(3);
                        if (!isVen)
                        {
                            issues.Add(new OrderValidationIssueDto("ERROR", "SELLER_LINK_REQUIRED",
                                $"A pessoa selecionada (#{idVenOrder.Value}) não está classificada como vendedor no Nereus. Selecione um vendedor ativo válido."));
                        }
                        else if (sit != 4 || demitido || !usuarioAtivo)
                        {
                            issues.Add(new OrderValidationIssueDto("ERROR", "SELLER_INACTIVE",
                                $"O vendedor selecionado (#{idVenOrder.Value}) está inativo no Nereus. Selecione um vendedor ativo antes de finalizar a venda."));
                        }
                    }
                }
            }

            // Validação do operador resolvido no backend (ID_OPE)
            if (!req.SalvarComoRascunho && idOpeOrder.HasValue && idOpeOrder.Value > 0 && idOpeOrder != idVenOrder)
            {
                const string opeSql = """
                    SELECT 1
                      FROM public.fn_pes p
                     WHERE p.id_pes = @idOpe
                       AND p.id_tipo_situacao = 4
                       AND (p.dt_demissao IS NULL OR p.dt_demissao > CURRENT_DATE)
                       AND EXISTS (
                            SELECT 1 FROM public.seg_usr u
                             WHERE u.id_pes = p.id_pes AND UPPER(COALESCE(u.ativo, 'NAO')) = 'SIM'
                       )
                     LIMIT 1;
                    """;
                await using var opeCmd = new NpgsqlCommand(opeSql, conn, tx);
                opeCmd.Parameters.AddWithValue("@idOpe", idOpeOrder.Value);
                var opeOk = await opeCmd.ExecuteScalarAsync(ct);
                if (opeOk is null or DBNull)
                {
                    issues.Add(new OrderValidationIssueDto("ERROR", "OPERATOR_INVALID",
                        $"O operador (#{idOpeOrder.Value}) não está ativo no cadastro de pessoas do Nereus."));
                }
            }

            const string cliSql = """
                SELECT p.id_pes, f.id_motivo_bloqueio_cli, COALESCE(f.vr_credito_conv, 0),
                       COALESCE(f.crediario_liberado, 'NAO'), f.id_pes_ven,
                       EXISTS (
                           SELECT 1
                             FROM public.fn_pes_tipo pt
                            WHERE pt.id_pes = p.id_pes
                              AND pt.tipo = 'CLI'
                       ) AS is_cli,
                       p.cpf,
                       p.cnpj,
                       p.tipo_fj
                  FROM public.fn_pes p
                  LEFT JOIN public.fn_pes_fin f ON f.id_pes = p.id_pes AND f.id_emp = @idEmp
                 WHERE p.id_pes = @idCli
                 LIMIT 1;
                """;
            decimal? limiteCredito = null;
            string? cliCpf = null;
            string? cliCnpj = null;
            await using (var cmd = new NpgsqlCommand(cliSql, conn, tx))
            {
                cmd.Parameters.AddWithValue("@idEmp", idEmp);
                cmd.Parameters.AddWithValue("@idCli", req.IdCli);
                await using var r = await cmd.ExecuteReaderAsync(ct);
                if (!await r.ReadAsync(ct))
                {
                    issues.Add(new OrderValidationIssueDto("ERROR", "CLIENT_NOT_FOUND", $"Cliente #{req.IdCli} não encontrado no ANSG."));
                }
                else
                {
                    var isCli = !r.IsDBNull(5) && r.GetBoolean(5);
                    cliCpf = r.IsDBNull(6) ? null : r.GetString(6);
                    cliCnpj = r.IsDBNull(7) ? null : r.GetString(7);
                    if (!isCli)
                    {
                        issues.Add(new OrderValidationIssueDto("ERROR", "CLIENT_NOT_CLASSIFIED_CLI",
                            $"Este cadastro (#{req.IdCli}) não está classificado como cliente. Deseja atualizar o cadastro?"));
                    }
                    if (!r.IsDBNull(1))
                        issues.Add(new OrderValidationIssueDto("ERROR", "CLIENT_BLOCKED", "Cliente possui bloqueio financeiro/comercial no ANSG."));
                    limiteCredito = r.GetDecimal(2);
                    var idVenCarteira = r.IsDBNull(4) ? (long?)null : r.GetInt64(4);
                    if (idVenStrictScope.HasValue && idVenCarteira != idVenStrictScope.Value)
                    {
                        issues.Add(new OrderValidationIssueDto("ERROR", "CLIENT_OUTSIDE_SELLER_WALLET",
                            $"Cliente #{req.IdCli} não pertence à carteira do vendedor #{idVenStrictScope.Value}."));
                    }
                }
            }

            // Carrega parâmetros comerciais e fiscais nativos da empresa no Nereus (cg_emp_par)
            const string rulesSql = """
                SELECT pdv_vnd_prod_negativo_pedido,
                       pdv_vnd_prod_negativo,
                       COALESCE(pdv_vnd_dcto_total, 0),
                       COALESCE(nfc_vr_max_sem_identificacao, 0),
                       COALESCE(nfc_vr_limite_total, 0)
                  FROM public.cg_emp_par
                 WHERE id_emp = @idEmp
                 LIMIT 1;
                """;
            NereusCompanyCommercialRules companyRules;
            decimal maxDescontoTotalPct = 0m;
            decimal nfcMaxSemIdentificacao = 0m;
            decimal nfcLimiteTotal = 0m;
            await using (var rulesCmd = new NpgsqlCommand(rulesSql, conn, tx))
            {
                rulesCmd.Parameters.AddWithValue("@idEmp", idEmp);
                await using var rr = await rulesCmd.ExecuteReaderAsync(ct);
                if (await rr.ReadAsync(ct))
                {
                    var rawPed = rr.IsDBNull(0) ? null : rr.GetString(0);
                    var rawPdv = rr.IsDBNull(1) ? null : rr.GetString(1);
                    maxDescontoTotalPct = rr.IsDBNull(2) ? 0m : rr.GetDecimal(2);
                    nfcMaxSemIdentificacao = rr.IsDBNull(3) ? 0m : rr.GetDecimal(3);
                    nfcLimiteTotal = rr.IsDBNull(4) ? 0m : rr.GetDecimal(4);
                    var pol = NereusCommercialRulesEngine.ParseNegativeStockPolicy(rawPed, rawPdv);
                    companyRules = new NereusCompanyCommercialRules(idEmp, rawPed, rawPdv, pol, true);
                }
                else
                {
                    companyRules = new NereusCompanyCommercialRules(idEmp, null, null, NegativeStockPolicy.UnknownDefaultBlock, false);
                }
            }

            const string prodSql = """
                SELECT pc.vr_venda_atual,
                       COALESCE(pc.per_desc_maximo, 0),
                       COALESCE((SELECT SUM(q.qtde)
                                   FROM public.eq_prod_qtde q
                                   LEFT JOIN public.tb_tipo_estoque te ON te.id_tipo_estoque = q.id_tipo_estoque
                                  WHERE q.id_prod = pc.id_prod
                                    AND q.id_emp = pc.id_emp
                                    AND COALESCE(te.ativo, 'SIM') = 'SIM'), 0),
                       COALESCE(pc.id_tipo_situacao, 4) = 4 AS prod_ativo,
                       COALESCE(u.fracionaria, 0) > 0 AS permite_fracionado
                  FROM public.eq_prod_com pc
                  INNER JOIN public.eq_prod pr ON pr.id_prod = pc.id_prod
                  LEFT JOIN public.tb_unid u ON u.id_unid = pr.id_unid_v
                 WHERE pc.id_prod = @idProd AND pc.id_emp = @idEmp
                 LIMIT 1;
                """;

            foreach (var item in req.Itens)
            {
                if (item.Quantidade <= 0)
                {
                    issues.Add(new OrderValidationIssueDto("ERROR", "INVALID_QTY", $"Quantidade inválida para o produto {item.Descricao}.", item.IdProd));
                    continue;
                }

                await using var cmd = new NpgsqlCommand(prodSql, conn, tx);
                cmd.Parameters.AddWithValue("@idProd", item.IdProd);
                cmd.Parameters.AddWithValue("@idEmp", idEmp);
                await using var r = await cmd.ExecuteReaderAsync(ct);

                var precoEfetivo = item.PrecoUnitario;
                var maxDesc = item.DescontoMaximoPermitidoPct;

                if (!await r.ReadAsync(ct))
                {
                    issues.Add(new OrderValidationIssueDto("ERROR", "PRODUCT_NOT_FOUND", $"Produto {item.Descricao} (#{item.IdProd}) não está disponível para venda nesta empresa.", item.IdProd));
                }
                else
                {
                    var precoAtual = r.GetDecimal(0);
                    maxDesc = r.GetDecimal(1);
                    var estoque = r.GetDecimal(2);
                    var prodAtivo = !r.IsDBNull(3) && r.GetBoolean(3);
                    var permiteFracionado = !r.IsDBNull(4) && r.GetBoolean(4);

                    if (!prodAtivo)
                    {
                        issues.Add(new OrderValidationIssueDto("ERROR", "PRODUCT_INACTIVE",
                            $"O produto {item.Descricao} está inativo para venda no Nereus.", item.IdProd));
                    }

                    if (!permiteFracionado && item.Quantidade % 1m != 0m)
                    {
                        issues.Add(new OrderValidationIssueDto("ERROR", "FRACTIONAL_QTY_NOT_ALLOWED",
                            $"O produto {item.Descricao} não aceita quantidade fracionada ({item.Quantidade:N2}). Informe quantidade inteira.", item.IdProd));
                    }

                    if (!item.UsaAtacado && Math.Abs(precoAtual - item.PrecoUnitario) > 0.01m)
                    {
                        issues.Add(new OrderValidationIssueDto("WARNING", "PRICE_UPDATED",
                            $"Preço de {item.Descricao} atualizado conforme tabela do Nereus (de R$ {item.PrecoUnitario:N2} para R$ {precoAtual:N2}).", item.IdProd));
                        precoEfetivo = precoAtual;
                    }

                    if (estoque < item.Quantidade)
                    {
                        var hasMgrApproval = verifiedApproval is not null
                            && string.Equals(verifiedApproval.OperationUuid, req.OperationUuid.Trim(), StringComparison.OrdinalIgnoreCase);
                        var stockEval = NereusCommercialRulesEngine.EvaluateStockShortage(
                            companyRules, item.IdProd, item.Descricao, estoque, item.Quantidade, hasMgrApproval);
                        issues.Add(stockEval.Issue);
                        if (stockEval.RequiresManagerApproval)
                            requiresManager = true;
                    }

                    if (item.DescontoPct > maxDesc)
                    {
                        requiresManager = true;
                        var approvalValidForItem = verifiedApproval is not null
                            && string.Equals(verifiedApproval.OperationUuid, req.OperationUuid.Trim(), StringComparison.OrdinalIgnoreCase)
                            && item.DescontoPct <= verifiedApproval.MaxApprovedDiscountPct;

                        if (!approvalValidForItem)
                        {
                            issues.Add(new OrderValidationIssueDto("ERROR", "DISCOUNT_LIMIT_EXCEEDED",
                                $"Desconto de {item.DescontoPct:N2}% excede o máximo permitido ({maxDesc:N2}%) para {item.Descricao}. Requer liberação gerencial vinculada ao UUID deste pedido.", item.IdProd));
                        }
                        else
                        {
                            issues.Add(new OrderValidationIssueDto("WARNING", "DISCOUNT_MANAGER_OVERRIDE",
                                $"Desconto de {item.DescontoPct:N2}% autorizado pela liberação #{verifiedApproval!.Id} ({verifiedApproval.ApprovedByNome}).", item.IdProd));
                        }
                    }
                }

                var bruto = Math.Round(precoEfetivo * item.Quantidade, 2);
                var desc = Math.Round(bruto * (item.DescontoPct / 100m), 2);
                subtotal += bruto;
                descontoTotal += desc;
            }

            var totalLiquido = Math.Max(0m, OrderPaymentValidator.RoundMoney(subtotal - descontoTotal));
            var perDescontoTotal = subtotal > 0m ? Math.Round((descontoTotal / subtotal) * 100m, 2) : 0m;
            if (!req.SalvarComoRascunho && maxDescontoTotalPct > 0m && perDescontoTotal > maxDescontoTotalPct)
            {
                var hasTotalApproval = verifiedApproval is not null
                    && string.Equals(verifiedApproval.OperationUuid, req.OperationUuid.Trim(), StringComparison.OrdinalIgnoreCase)
                    && perDescontoTotal <= verifiedApproval.MaxApprovedDiscountPct;
                if (!hasTotalApproval)
                {
                    requiresManager = true;
                    issues.Add(new OrderValidationIssueDto("ERROR", "ORDER_DISCOUNT_LIMIT_EXCEEDED",
                        $"Desconto total de {perDescontoTotal:N2}% excede o limite máximo da empresa ({maxDescontoTotalPct:N2}%). Solicite liberação gerencial."));
                }
            }

            if (limiteCredito.HasValue && limiteCredito.Value > 0 && totalLiquido > limiteCredito.Value)
            {
                issues.Add(new OrderValidationIssueDto("WARNING", "CREDIT_LIMIT_WARNING",
                    $"Valor do pedido (R$ {totalLiquido:N2}) supera o limite de crédito convênio cadastrado (R$ {limiteCredito.Value:N2})."));
            }

            // Validação de elegibilidade fiscal (NF-e / NFC-e) conforme parâmetros do Nereus
            var docDigits = new string((!string.IsNullOrWhiteSpace(cliCnpj) ? cliCnpj : cliCpf ?? string.Empty).Where(char.IsDigit).ToArray());
            if (!req.SalvarComoRascunho && modalidadeValida && !string.Equals(nativeTipoReq, "ORC", StringComparison.OrdinalIgnoreCase))
            {
                if (nfcMaxSemIdentificacao > 0m && totalLiquido > nfcMaxSemIdentificacao && docDigits.Length == 0)
                {
                    issues.Add(new OrderValidationIssueDto("ERROR", "FISCAL_CLIENT_DOC_REQUIRED",
                        $"Para vendas acima de R$ {nfcMaxSemIdentificacao:N2}, o cliente precisa ter CPF ou CNPJ cadastrado para emissão fiscal (NF-e/NFC-e)."));
                }
                else if (docDigits.Length > 0 && docDigits.Length != 11 && docDigits.Length != 14)
                {
                    issues.Add(new OrderValidationIssueDto("WARNING", "FISCAL_CLIENT_DOC_INVALID",
                        $"Documento fiscal do cliente ({docDigits}) possui quantidade de dígitos fora do padrão CPF (11) ou CNPJ (14). Verifique antes da emissão fiscal."));
                }

                if (nfcLimiteTotal > 0m && totalLiquido > nfcLimiteTotal)
                {
                    issues.Add(new OrderValidationIssueDto("WARNING", "FISCAL_NFCE_LIMIT_EXCEEDED",
                        $"Valor da venda (R$ {totalLiquido:N2}) excede o limite de NFC-e (R$ {nfcLimiteTotal:N2}); importe este pedido como NF-e no Nereus."));
                }
            }

            // Validação obrigatória da estação/PDV ativa para a empresa no Nereus
            var configuredEstacaoId = localDb.GetErpConfig().EstacaoId;
            if (!req.SalvarComoRascunho && configuredEstacaoId.HasValue && configuredEstacaoId.Value > 0)
            {
                const string pdvCheckSql = """
                    SELECT 1
                      FROM public.tb_pdv
                     WHERE id_pdv = @idPdv
                       AND id_emp = @idEmp
                       AND COALESCE(UPPER(ativo), 'NAO') = 'SIM'
                     LIMIT 1;
                    """;
                await using var pdvCmd = new NpgsqlCommand(pdvCheckSql, conn, tx);
                pdvCmd.Parameters.AddWithValue("@idPdv", configuredEstacaoId.Value);
                pdvCmd.Parameters.AddWithValue("@idEmp", idEmp);
                var pdvOk = await pdvCmd.ExecuteScalarAsync(ct);
                if (pdvOk is null or DBNull)
                {
                    issues.Add(new OrderValidationIssueDto("ERROR", "STATION_INVALID_OR_INACTIVE",
                        $"A estação/PDV configurada (#{configuredEstacaoId.Value}) está inativa ou não pertence à empresa #{idEmp}."));
                }
            }

            // Validação obrigatória de fechamento financeiro (somente para VENDA/PEDIDO; ORÇAMENTO e RASCUNHO separados)
            var authorizedPdvPayments = configuredEstacaoId.HasValue && configuredEstacaoId.Value > 0
                ? await GetFormasPagamentoAsync(ct, configuredEstacaoId.Value)
                : Array.Empty<FormaPagamentoDto>();
            var normalizedPgtos = OrderPaymentValidator.NormalizePayments(
                req.Pagamentos, req.IdPgto, req.PgtoDescricao, req.Parcelas, totalLiquido);
            var pgtoValidation = OrderPaymentValidator.Validate(
                req.Tipo, req.SalvarComoRascunho, totalLiquido, configuredEstacaoId, normalizedPgtos, authorizedPdvPayments);
            issues.AddRange(pgtoValidation.Issues);

            await tx.CommitAsync(ct);

            var isValid = !issues.Any(i => i.Severity == "ERROR");
            return new OrderRevalidationResultDto(isValid, requiresManager, subtotal, descontoTotal, totalLiquido, issues);
        }
        catch (Exception ex)
        {
            foreach (var item in req.Itens)
            {
                var bruto = Math.Round(item.PrecoUnitario * item.Quantidade, 2);
                var desc = Math.Round(bruto * (item.DescontoPct / 100m), 2);
                subtotal += bruto;
                descontoTotal += desc;
            }
            issues.Add(new OrderValidationIssueDto("WARNING", "ERP_OFFLINE_REVALIDATION",
                $"Não foi possível revalidar em tempo real no ANSG ({ex.Message}). Pedido mantido na fila local para revalidação posterior."));
            return new OrderRevalidationResultDto(true, requiresManager, subtotal, descontoTotal, Math.Max(0m, subtotal - descontoTotal), issues);
        }
    }

    public async Task<object> GetPessoaDiagnosticoReadOnlyAsync(long idPes, CancellationToken ct)
    {
        var (conn, tx) = await OpenReadOnlyAsync(ct);
        await using var _c = conn;
        await using var _t = tx;

        async Task<List<Dictionary<string, object?>>> QueryRows(string sql, Action<NpgsqlCommand>? bind = null)
        {
            var rows = new List<Dictionary<string, object?>>();
            await using var cmd = new NpgsqlCommand(sql, conn, tx);
            bind?.Invoke(cmd);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                var d = new Dictionary<string, object?>();
                for (var i = 0; i < r.FieldCount; i++)
                    d[r.GetName(i)] = r.IsDBNull(i) ? null : r.GetValue(i);
                rows.Add(d);
            }
            return rows;
        }

        var cols = await QueryRows("""
            SELECT table_name, column_name, data_type, is_nullable, column_default
              FROM information_schema.columns
             WHERE table_schema = 'public'
               AND table_name IN ('fn_pes', 'fn_pes_tipo', 'fn_pes_end')
             ORDER BY table_name, ordinal_position;
            """);

        var triggers = await QueryRows("""
            SELECT event_object_table, trigger_name, action_timing, event_manipulation, action_statement
              FROM information_schema.triggers
             WHERE trigger_schema = 'public'
               AND event_object_table IN ('fn_pes', 'fn_pes_tipo', 'fn_pes_end')
             ORDER BY event_object_table, trigger_name;
            """);

        var pessoa = await QueryRows("SELECT * FROM public.fn_pes WHERE id_pes = @id LIMIT 1;", c => c.Parameters.AddWithValue("@id", idPes));
        var tipos = await QueryRows("SELECT * FROM public.fn_pes_tipo WHERE id_pes = @id;", c => c.Parameters.AddWithValue("@id", idPes));
        var tiposDistintos = await QueryRows("SELECT tipo, COUNT(*) AS qtd FROM public.fn_pes_tipo GROUP BY tipo ORDER BY qtd DESC;");
        var enderecos = await QueryRows("SELECT * FROM public.fn_pes_end WHERE id_pes = @id;", c => c.Parameters.AddWithValue("@id", idPes));
        var situacoes = await QueryRows("SELECT * FROM public.tb_tipo_situacao ORDER BY 1 LIMIT 30;");

        await tx.CommitAsync(ct);
        return new { idPes, pessoa, tipos, tiposDistintos, enderecos, situacoes, triggers, cols };
    }

    public async Task<long?> GetProdDptoIdAsync(long idProd, CancellationToken ct)
    {
        try
        {
            var (conn, tx) = await OpenReadOnlyAsync(ct);
            await using var _c = conn;
            await using var _t = tx;
            const string sql = """
                SELECT COALESCE(
                    (SELECT id_dpto_d FROM public.vnd_pedido_prod WHERE id_prod = @idProd AND id_dpto_d IS NOT NULL LIMIT 1),
                    (SELECT id_dpto FROM public.eq_prod WHERE id_prod = @idProd AND id_dpto IS NOT NULL LIMIT 1),
                    (SELECT id_dpto_d FROM public.vnd_pedido_prod WHERE id_dpto_d IS NOT NULL LIMIT 1),
                    1
                );
                """;
            await using var cmd = new NpgsqlCommand(sql, conn, tx);
            cmd.Parameters.AddWithValue("@idProd", idProd);
            var val = await cmd.ExecuteScalarAsync(ct);
            await tx.CommitAsync(ct);
            return val is null or DBNull ? 1L : Convert.ToInt64(val);
        }
        catch
        {
            return 1L;
        }
    }

    public async Task<long?> GetPgtoAgendaIdAsync(long? idPdv, long idPgto, CancellationToken ct)
    {
        try
        {
            var (conn, tx) = await OpenReadOnlyAsync(ct);
            await using var _c = conn;
            await using var _t = tx;
            const string sql = """
                SELECT id_agenda_vnd
                  FROM public.tb_pdv_pgto
                 WHERE id_pgto = @idPgto
                   AND id_agenda_vnd IS NOT NULL
                   AND COALESCE(UPPER(ativo), 'SIM') = 'SIM'
                   AND (@idPdv IS NULL OR id_pdv = @idPdv)
                 ORDER BY id_pdv_pgto ASC
                 LIMIT 1;
                """;
            await using var cmd = new NpgsqlCommand(sql, conn, tx);
            cmd.Parameters.AddWithValue("@idPgto", idPgto);
            AddNullableBigInt(cmd, "@idPdv", idPdv);
            var val = await cmd.ExecuteScalarAsync(ct);
            await tx.CommitAsync(ct);
            return val is null or DBNull ? null : Convert.ToInt64(val);
        }
        catch
        {
            return null;
        }
    }

    public async Task<long?> GetPdvPgtoIdAsync(long? idPdv, long idPgto, CancellationToken ct)
    {
        try
        {
            var (conn, tx) = await OpenReadOnlyAsync(ct);
            await using var _c = conn;
            await using var _t = tx;
            const string sql = """
                SELECT id_pdv_pgto
                  FROM public.tb_pdv_pgto
                 WHERE id_pgto = @idPgto
                   AND COALESCE(UPPER(ativo), 'SIM') = 'SIM'
                   AND (@idPdv IS NULL OR id_pdv = @idPdv)
                 ORDER BY id_pdv_pgto ASC
                 LIMIT 1;
                """;
            await using var cmd = new NpgsqlCommand(sql, conn, tx);
            cmd.Parameters.AddWithValue("@idPgto", idPgto);
            AddNullableBigInt(cmd, "@idPdv", idPdv);
            var val = await cmd.ExecuteScalarAsync(ct);
            await tx.CommitAsync(ct);
            return val is null or DBNull ? null : Convert.ToInt64(val);
        }
        catch
        {
            return null;
        }
    }

    public async Task<ErpOrderConfirmation> ConfirmOrderExistsAsync(
        long idEmp,
        string operationUuid,
        string? candidateErpPedidoId,
        CancellationToken ct,
        string? expectedNativeTipo = null,
        long? expectedIdVen = null,
        long? expectedIdOpe = null)
    {
        try
        {
            var (conn, tx) = await OpenReadOnlyAsync(ct);
            await using var _c = conn;
            await using var _t = tx;

            const string sql = """
                SELECT vp.id_pedido,
                       vp.nro_pedido,
                       vp.status,
                       COALESCE(NULLIF(TRIM(vp.tipo), ''), ''),
                       vp.situacao,
                       COALESCE(vp.cnc, 'NAO'),
                       COALESCE(vp.vr_total, 0),
                       COALESCE(vp.vr_troco, 0),
                       vp.id_emp,
                       vp.id_pdv,
                       vp.id_ven,
                       (SELECT COUNT(*) FROM public.vnd_pedido_prod vpp WHERE vpp.id_pedido = vp.id_pedido AND vpp.id_emp = vp.id_emp) AS qtd_itens,
                       COALESCE((SELECT SUM(vpp.vr_total) FROM public.vnd_pedido_prod vpp WHERE vpp.id_pedido = vp.id_pedido AND vpp.id_emp = vp.id_emp), 0) AS soma_itens,
                       (SELECT COUNT(*) FROM public.vnd_pedido_pgto vpg WHERE vpg.id_pedido = vp.id_pedido AND vpg.id_emp = vp.id_emp) AS qtd_pgtos,
                       COALESCE((SELECT SUM(vpg.vr_pgto) FROM public.vnd_pedido_pgto vpg WHERE vpg.id_pedido = vp.id_pedido AND vpg.id_emp = vp.id_emp), 0) AS soma_pgtos,
                       vp.id_ope
                  FROM public.vnd_pedido vp
                 WHERE vp.id_emp = @idEmp
                   AND (
                        vp.id_pedido = UPPER(@opUuid)
                        OR vp.codigo_integracao = @opUuid
                        OR (@candidateId IS NOT NULL AND vp.id_pedido = @candidateId)
                       )
                 ORDER BY vp.dt_venda DESC, vp.hr_venda DESC
                 LIMIT 1;
                """;

            await using var cmd = new NpgsqlCommand(sql, conn, tx);
            cmd.Parameters.AddWithValue("@idEmp", idEmp);
            cmd.Parameters.AddWithValue("@opUuid", operationUuid.Trim());
            AddNullableText(cmd, "@candidateId", string.IsNullOrWhiteSpace(candidateErpPedidoId) ? null : candidateErpPedidoId.Trim());

            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (await r.ReadAsync(ct))
            {
                var idPedido = r.GetString(0);
                var nro = r.IsDBNull(1) ? null : r.GetString(1);
                var st = r.IsDBNull(2) ? null : r.GetString(2);
                var tipo = r.IsDBNull(3) ? "" : r.GetString(3).Trim();
                var situacao = r.IsDBNull(4) ? null : r.GetString(4);
                var cnc = r.IsDBNull(5) ? "NAO" : r.GetString(5);
                var headerTotal = r.GetDecimal(6);
                var trocoTotal = r.GetDecimal(7);
                var idEmpRow = r.GetInt64(8);
                var idPdvRow = r.IsDBNull(9) ? 0L : r.GetInt64(9);
                var idVenRow = r.IsDBNull(10) ? 0L : r.GetInt64(10);
                var qtdItens = Convert.ToInt32(r.GetInt64(11));
                var somaItens = r.GetDecimal(12);
                var qtdPgtos = Convert.ToInt32(r.GetInt64(13));
                var somaPgtos = r.GetDecimal(14);
                var idOpeRow = r.IsDBNull(15) ? 0L : r.GetInt64(15);

                var isOrc = string.Equals(tipo, "ORC", StringComparison.OrdinalIgnoreCase);
                var pendenciaFin = !isOrc && qtdPgtos == 0;
                var semNumeracao = !DataSnapProtocolMapper.IsValidCommercialNumber(nro);
                var itensConciliados = qtdItens > 0 && Math.Abs(headerTotal - somaItens) <= 0.05m;
                var pgtosConciliados = isOrc || (qtdPgtos > 0 && somaPgtos + 0.05m >= headerTotal && Math.Abs((somaPgtos - trocoTotal) - headerTotal) <= 0.05m);
                var totaisConciliados = itensConciliados && pgtosConciliados;
                var vinculoComercialValido = idEmpRow == idEmp && idPdvRow > 0 && idVenRow > 0;
                var situacaoCompativel = !string.Equals(cnc, "SIM", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(st, "ABORTADO", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(st, "CANCELADO", StringComparison.OrdinalIgnoreCase)
                    && (string.Equals(situacao, "PROCESSADO", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(situacao, "PRONTO", StringComparison.OrdinalIgnoreCase));
                var tipoCompativel = string.IsNullOrWhiteSpace(expectedNativeTipo)
                    || string.Equals(tipo, expectedNativeTipo.Trim(), StringComparison.OrdinalIgnoreCase);
                var vendedorCompativel = !expectedIdVen.HasValue || expectedIdVen.Value <= 0 || idVenRow == expectedIdVen.Value;
                var operadorCompativel = !expectedIdOpe.HasValue || expectedIdOpe.Value <= 0 || (idOpeRow > 0 && idOpeRow == expectedIdOpe.Value);

                await r.CloseAsync();
                await tx.CommitAsync(ct);
                return new ErpOrderConfirmation(
                    ConfirmedInErp: !semNumeracao && !pendenciaFin && qtdItens > 0 && totaisConciliados && vinculoComercialValido && situacaoCompativel && tipoCompativel && vendedorCompativel && operadorCompativel,
                    ErpPedidoId: idPedido,
                    NroPedido: nro,
                    ErpStatus: st,
                    ItensCount: qtdItens,
                    PagamentosCount: qtdPgtos,
                    PagamentosTotal: somaPgtos,
                    PendenciaFinanceira: pendenciaFin,
                    SemNumeracao: semNumeracao,
                    HeaderTotal: headerTotal,
                    ItemsTotal: somaItens,
                    TrocoTotal: trocoTotal,
                    IdEmp: idEmpRow,
                    IdPdv: idPdvRow,
                    IdVen: idVenRow,
                    Situacao: situacao,
                    Cnc: cnc,
                    TotaisConciliados: totaisConciliados,
                    VinculoComercialValido: vinculoComercialValido,
                    SituacaoCompativel: situacaoCompativel,
                    ErpTipo: tipo,
                    TipoCompativel: tipoCompativel,
                    IdOpe: idOpeRow,
                    VendedorCompativel: vendedorCompativel,
                    OperadorCompativel: operadorCompativel);
            }

            await r.CloseAsync();
            await tx.CommitAsync(ct);
            return new ErpOrderConfirmation(false, null, null, null);
        }
        catch
        {
            return new ErpOrderConfirmation(false, null, null, null);
        }
    }

    private static async Task<IReadOnlyList<DocumentoFiscalPedidoDto>> ReadDocumentosFiscaisInTxAsync(
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        long idEmp,
        string idPedido,
        CancellationToken ct)
    {
        var docs = new List<DocumentoFiscalPedidoDto>();

        const string nfeSql = """
            SELECT COALESCE(d.nro_dcto, ''),
                   d.serie,
                   COALESCE(d.modelo, '55'),
                   d.dt_emissao,
                   COALESCE(NULLIF(d.vr_total_nfe_xml, 0), 0),
                   d.chv_nfe,
                   COALESCE(d.status, 'ABERTO')
              FROM public.mv_ldcto_ref r
              JOIN public.mv_ldcto d ON d.id_ldcto = r.id_ldcto
             WHERE r.id_pedido = @idPedido
               AND d.id_emp = @idEmp
             ORDER BY d.dt_emissao DESC NULLS LAST;
            """;
        await using (var cmd = new NpgsqlCommand(nfeSql, conn, tx))
        {
            cmd.Parameters.AddWithValue("@idPedido", idPedido);
            cmd.Parameters.AddWithValue("@idEmp", idEmp);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                var st = r.GetString(6).ToUpperInvariant();
                var sit = st switch
                {
                    "FECHADO" or "AUTORIZADO" => "Autorizado",
                    "CANCELADO" => "Cancelado",
                    "REJEITADO" => "Rejeitado",
                    _ => "Aguardando faturamento"
                };
                docs.Add(new DocumentoFiscalPedidoDto(
                    TipoDocumento: "NF-e",
                    Numero: r.GetString(0),
                    Serie: r.IsDBNull(1) ? null : r.GetString(1),
                    Modelo: r.IsDBNull(2) ? "55" : r.GetString(2),
                    DataEmissao: r.IsDBNull(3) ? null : DateOnly.FromDateTime(r.GetDateTime(3)),
                    ValorTotal: r.GetDecimal(4),
                    ChaveAcesso: r.IsDBNull(5) ? null : r.GetString(5),
                    SituacaoFiscal: sit));
            }
        }

        const string nfceSql = """
            SELECT COALESCE(c.nro_dcto::text, ''),
                   c.nro_serie,
                   c.dt_venda,
                   COALESCE(c.vr_total, 0),
                   COALESCE(c.status_nfc, ''),
                   COALESCE(c.cnc, 'NAO')
              FROM public.vnd_cupom_pedido cp
              JOIN public.vnd_cupom c ON c.id_cupom = cp.id_cupom
             WHERE cp.id_pedido = @idPedido
               AND c.id_emp = @idEmp
             ORDER BY c.dt_venda DESC NULLS LAST;
            """;
        await using (var cmd = new NpgsqlCommand(nfceSql, conn, tx))
        {
            cmd.Parameters.AddWithValue("@idPedido", idPedido);
            cmd.Parameters.AddWithValue("@idEmp", idEmp);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                var statusNfc = r.GetString(4).ToUpperInvariant();
                var cnc = r.GetString(5).ToUpperInvariant();
                var sit = cnc == "SIM"
                    ? "Cancelado"
                    : statusNfc is "ENVIADO" or "AUTORIZADO"
                        ? "Autorizado"
                        : statusNfc.Contains("REJEIT")
                            ? "Rejeitado"
                            : "Documento disponível";
                docs.Add(new DocumentoFiscalPedidoDto(
                    TipoDocumento: "NFC-e",
                    Numero: r.GetString(0),
                    Serie: r.IsDBNull(1) ? null : r.GetString(1),
                    Modelo: "65",
                    DataEmissao: r.IsDBNull(2) ? null : DateOnly.FromDateTime(r.GetDateTime(2)),
                    ValorTotal: r.GetDecimal(3),
                    ChaveAcesso: null,
                    SituacaoFiscal: sit));
            }
        }

        return docs;
    }

    public async Task<IReadOnlyList<DocumentoFiscalPedidoDto>> GetDocumentosFiscaisPedidoAsync(
        long idEmp,
        string idPedido,
        CancellationToken ct)
    {
        var (conn, tx) = await OpenReadOnlyAsync(ct);
        await using var _c = conn;
        await using var _t = tx;
        var docs = await ReadDocumentosFiscaisInTxAsync(conn, tx, idEmp, idPedido.Trim(), ct);
        await tx.CommitAsync(ct);
        return docs;
    }

    public async Task<ResumoFinanceiroCarteiraDto> GetFinanceiroCarteiraAsync(
        long idEmp,
        long? idVenFilter,
        long? idCliFilter,
        string? search,
        string? statusFilter,
        int limit,
        CancellationToken ct)
    {
        var (conn, tx) = await OpenReadOnlyAsync(ct);
        await using var _c = conn;
        await using var _t = tx;

        const string summarySql = """
            SELECT
                COALESCE(SUM(t.vr_titulo), 0) AS total_receber,
                COALESCE(SUM(CASE WHEN t.dt_vencimento < CURRENT_DATE THEN t.vr_titulo ELSE 0 END), 0) AS total_vencido,
                COALESCE(SUM(CASE WHEN t.dt_vencimento >= CURRENT_DATE OR t.dt_vencimento IS NULL THEN t.vr_titulo ELSE 0 END), 0) AS total_avencer,
                COUNT(DISTINCT CASE WHEN t.dt_vencimento < CURRENT_DATE THEN t.id_pes END) AS cli_inadimplentes,
                COUNT(*) AS total_titulos
            FROM public.fn_titulo t
            LEFT JOIN public.fn_pes p ON p.id_pes = t.id_pes
            LEFT JOIN public.fn_pes_fin f ON f.id_pes = t.id_pes AND f.id_emp = t.id_emp
            WHERE t.id_emp = @idEmp
              AND t.tipo = 'RECEBER'
              AND t.id_tipo_situacao = 1
              AND COALESCE(t.vr_titulo, 0) > 0
              AND (@idVen IS NULL OR COALESCE(t.id_pes_vend, f.id_pes_ven) = @idVen)
              AND (@idCli IS NULL OR t.id_pes = @idCli)
              AND (@q IS NULL OR p.razao ILIKE @q OR COALESCE(p.fantasia, '') ILIKE @q OR COALESCE(t.nro_dcto, '') ILIKE @q);
            """;

        decimal totalAReceber = 0m, totalVencido = 0m, totalAVencer = 0m;
        int clientesInadimplentes = 0, totalTitulos = 0;
        var qParam = string.IsNullOrWhiteSpace(search) ? null : $"%{search.Trim()}%";

        await using (var cmd = new NpgsqlCommand(summarySql, conn, tx))
        {
            cmd.Parameters.AddWithValue("@idEmp", idEmp);
            AddNullableBigInt(cmd, "@idVen", idVenFilter);
            AddNullableBigInt(cmd, "@idCli", idCliFilter);
            AddNullableText(cmd, "@q", qParam);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (await r.ReadAsync(ct))
            {
                totalAReceber = r.GetDecimal(0);
                totalVencido = r.GetDecimal(1);
                totalAVencer = r.GetDecimal(2);
                clientesInadimplentes = Convert.ToInt32(r.GetInt64(3));
                totalTitulos = Convert.ToInt32(r.GetInt64(4));
            }
        }

        const string listSql = """
            SELECT
                t.id_titulo,
                t.id_pes,
                COALESCE(NULLIF(TRIM(p.fantasia), ''), p.razao, 'Cliente #' || t.id_pes) AS cliente_nome,
                t.nro_dcto,
                t.nro_pedido,
                COALESCE(t.parcela_nro, 1),
                COALESCE(t.parcela_qtde, 1),
                t.dt_emissao,
                t.dt_vencimento,
                COALESCE(t.vr_titulo, 0),
                COALESCE(t.vr_desconto, 0),
                t.nosso_numero
            FROM public.fn_titulo t
            LEFT JOIN public.fn_pes p ON p.id_pes = t.id_pes
            LEFT JOIN public.fn_pes_fin f ON f.id_pes = t.id_pes AND f.id_emp = t.id_emp
            WHERE t.id_emp = @idEmp
              AND t.tipo = 'RECEBER'
              AND t.id_tipo_situacao = 1
              AND COALESCE(t.vr_titulo, 0) > 0
              AND (@idVen IS NULL OR COALESCE(t.id_pes_vend, f.id_pes_ven) = @idVen)
              AND (@idCli IS NULL OR t.id_pes = @idCli)
              AND (@q IS NULL OR p.razao ILIKE @q OR COALESCE(p.fantasia, '') ILIKE @q OR COALESCE(t.nro_dcto, '') ILIKE @q)
              AND (@st IS NULL
                   OR (@st = 'VENCIDO' AND t.dt_vencimento < CURRENT_DATE)
                   OR (@st = 'A_VENCER' AND (t.dt_vencimento >= CURRENT_DATE OR t.dt_vencimento IS NULL)))
            ORDER BY t.dt_vencimento ASC NULLS LAST, t.id_titulo DESC
            LIMIT @lim;
            """;

        var titulos = new List<TituloReceberDto>();
        var today = DateOnly.FromDateTime(DateTime.Today);
        var stNorm = string.IsNullOrWhiteSpace(statusFilter) ? null : statusFilter.Trim().ToUpperInvariant();

        await using (var cmd = new NpgsqlCommand(listSql, conn, tx))
        {
            cmd.Parameters.AddWithValue("@idEmp", idEmp);
            AddNullableBigInt(cmd, "@idVen", idVenFilter);
            AddNullableBigInt(cmd, "@idCli", idCliFilter);
            AddNullableText(cmd, "@q", qParam);
            AddNullableText(cmd, "@st", stNorm is "VENCIDO" or "A_VENCER" ? stNorm : null);
            cmd.Parameters.AddWithValue("@lim", Math.Clamp(limit, 1, 200));
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                var dtEmissao = r.IsDBNull(7) ? (DateOnly?)null : DateOnly.FromDateTime(r.GetDateTime(7));
                var dtVenc = r.IsDBNull(8) ? (DateOnly?)null : DateOnly.FromDateTime(r.GetDateTime(8));
                var isVencido = dtVenc.HasValue && dtVenc.Value < today;
                var diasAtraso = isVencido ? Math.Max(0, today.DayNumber - dtVenc!.Value.DayNumber) : 0;
                titulos.Add(new TituloReceberDto(
                    IdTitulo: r.GetInt64(0),
                    IdCli: r.GetInt64(1),
                    ClienteNome: r.GetString(2),
                    NroDocumento: r.IsDBNull(3) ? null : r.GetString(3),
                    NroPedido: r.IsDBNull(4) ? null : r.GetString(4),
                    ParcelaNro: Convert.ToInt32(r.GetInt64(5)),
                    ParcelaQtde: Convert.ToInt32(r.GetInt64(6)),
                    DataEmissao: dtEmissao,
                    DataVencimento: dtVenc,
                    ValorTitulo: r.GetDecimal(9),
                    ValorDesconto: r.GetDecimal(10),
                    NossoNumero: r.IsDBNull(11) ? null : r.GetString(11),
                    Situacao: isVencido ? "VENCIDO" : "A_VENCER",
                    DiasAtraso: diasAtraso));
            }
        }

        await tx.CommitAsync(ct);
        return new ResumoFinanceiroCarteiraDto(
            TotalAReceber: totalAReceber,
            TotalVencido: totalVencido,
            TotalAVencer: totalAVencer,
            ClientesInadimplentes: clientesInadimplentes,
            TotalTitulosAbertos: totalTitulos,
            Titulos: titulos);
    }

    public async Task<SaldoFlexStatusDto> GetSaldoFlexStatusAsync(long idEmp, CancellationToken ct)
    {
        try
        {
            var (conn, tx) = await OpenReadOnlyAsync(ct);
            await using var _c = conn;
            await using var _t = tx;
            const string sql = """
                SELECT COALESCE(SUM(vr_verba), 0), COALESCE(SUM(vr_realizado), 0), COUNT(*)
                  FROM public.fn_verba_desconto
                 WHERE id_emp = @idEmp
                   AND ano = EXTRACT(YEAR FROM CURRENT_DATE)
                   AND mes = EXTRACT(MONTH FROM CURRENT_DATE);
                """;
            await using var cmd = new NpgsqlCommand(sql, conn, tx);
            cmd.Parameters.AddWithValue("@idEmp", idEmp);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (await r.ReadAsync(ct))
            {
                var verba = r.GetDecimal(0);
                var realizado = r.GetDecimal(1);
                var cnt = r.GetInt64(2);
                await r.CloseAsync();
                await tx.CommitAsync(ct);
                if (cnt > 0)
                {
                    return new SaldoFlexStatusDto(
                        Supported: true,
                        SaldoDisponivel: Math.Max(0m, verba - realizado),
                        VerbaTotal: verba,
                        Realizado: realizado,
                        Message: "Saldo Flex ativo conforme verba mensal configurada no Nereus.");
                }
            }
            else
            {
                await r.CloseAsync();
                await tx.CommitAsync(ct);
            }
        }
        catch
        {
            // Mantém indisponível caso a tabela/regra não esteja habilitada
        }

        return new SaldoFlexStatusDto(
            Supported: false,
            SaldoDisponivel: null,
            VerbaTotal: null,
            Realizado: null,
            Message: "Saldo Flex indisponível: nenhuma verba comercial ativa configurada no Nereus para o período atual.");
    }
}
