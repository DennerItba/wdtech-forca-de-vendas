using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Npgsql;
using NpgsqlTypes;
using WdtechForcaVendas.Api.Configuration;
using WdtechForcaVendas.Api.Models;

namespace WdtechForcaVendas.Api.Data;

/// <summary>
/// Serviço de manutenção de clientes integrado ao Nereus/ANSG:
/// - Consulta completa em transação READ ONLY (public.fn_pes, fn_pes_end, fn_pes_tipo, tb_municipio, tb_uf, tb_tipo_situacao).
/// - Novo cliente prioriza a rotina nativa DataSnap PRV_FN_PES.AdicionaPessoa (rastreada em balcao1111.apk -> CadClienteActivity.java).
/// - Edição e adição da classificação CLI executam em transação ACID parametrizada, preservando todas as classificações anteriores (FOR, FUN, TRA, etc.) e mantendo todas as triggers nativas do Nereus ativas.
/// </summary>
public sealed class AnsgClienteMaintenanceService(
    LocalOperationalDb localDb,
    IHttpClientFactory httpClientFactory,
    AppOptions appOptions,
    ILogger<AnsgClienteMaintenanceService> logger)
{
    public const string NativeAddPessoaPath = "/datasnap/rest/TDynamicServerModuleSession/%22CallMethodOnServerJSON%22/PRV_FN_PES/AdicionaPessoa/";

    private NpgsqlConnection BuildConnection()
    {
        var cfg = localDb.GetErpConfig();
        var csb = new NpgsqlConnectionStringBuilder
        {
            Host = cfg.Host,
            Port = cfg.Port,
            Database = cfg.Database,
            Username = cfg.Username,
            Password = cfg.Password,
            Timeout = 8,
            CommandTimeout = 20,
            ApplicationName = "WDTECH_ForcaVendas_Clientes"
        };
        return new NpgsqlConnection(csb.ToString());
    }

    public static ClientePermissoesDto ResolvePermissions(string role) =>
        role switch
        {
            "Admin" or "Gerente" => new ClientePermissoesDto(true, true, true, true),
            "Vendedor" => new ClientePermissoesDto(true, true, true, true),
            _ => new ClientePermissoesDto(true, false, false, false)
        };

    public async Task<IReadOnlyList<MunicipioOptionDto>> SearchMunicipiosAsync(
        string? query,
        string? uf,
        CancellationToken ct)
    {
        await using var conn = BuildConnection();
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        await using (var ro = new NpgsqlCommand("SET TRANSACTION READ ONLY;", conn, tx))
            await ro.ExecuteNonQueryAsync(ct);

        var qLike = string.IsNullOrWhiteSpace(query) ? null : $"%{query.Trim()}%";
        var ufClean = string.IsNullOrWhiteSpace(uf) ? null : uf.Trim().ToUpperInvariant();

        const string sql = """
            SELECT m.id_municipio, TRIM(m.municipio), TRIM(u.uf)
              FROM public.tb_municipio m
              JOIN public.tb_uf u ON u.id_uf = m.id_uf
             WHERE (@qLike IS NULL OR m.municipio ILIKE @qLike)
               AND (@uf IS NULL OR UPPER(TRIM(u.uf)) = @uf)
             ORDER BY u.uf, m.municipio
             LIMIT 60;
            """;

        var list = new List<MunicipioOptionDto>();
        await using (var cmd = new NpgsqlCommand(sql, conn, tx))
        {
            AddNullableText(cmd, "@qLike", qLike);
            AddNullableText(cmd, "@uf", ufClean);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                list.Add(new MunicipioOptionDto(r.GetInt64(0), r.GetString(1), r.GetString(2)));
            }
        }
        await tx.CommitAsync(ct);
        return list;
    }

    public async Task<ClienteCadastroDto?> GetClienteCadastroAsync(long idPes, CancellationToken ct)
    {
        await using var conn = BuildConnection();
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        await using (var ro = new NpgsqlCommand("SET TRANSACTION READ ONLY;", conn, tx))
            await ro.ExecuteNonQueryAsync(ct);

        var dto = await ReadClienteCadastroInternalAsync(conn, tx, idPes, ct);
        await tx.CommitAsync(ct);
        return dto;
    }

    public async Task<ClienteMaintenanceResultDto> CriarClienteAsync(
        UpsertClienteRequest req,
        string username,
        string role,
        long idEmp,
        long idVen,
        CancellationToken ct)
    {
        ValidateRequest(req);

        var tipoFj = NormalizeTipoFj(req.TipoFj);
        var cpfDigits = DigitsOnly(req.Cpf);
        var cnpjDigits = DigitsOnly(req.Cnpj);
        var cepDigits = DigitsOnly(req.Cep);
        var foneClean = (req.Telefone ?? req.WhatsApp ?? string.Empty).Trim();

        // 1. Prioriza rotina nativa DataSnap PRV_FN_PES.AdicionaPessoa (balcao1111.apk -> CadClienteActivity.java)
        var dsCfg = localDb.GetNereusDataSnapConfig();
        var baseUrl = !string.IsNullOrWhiteSpace(dsCfg.BaseUrl)
            ? dsCfg.BaseUrl
            : !string.IsNullOrWhiteSpace(appOptions.NereusIntermediaryBaseUrl)
                ? appOptions.NereusIntermediaryBaseUrl
                : "http://127.0.0.1:8888";

        var payload = new Dictionary<string, object?>
        {
            ["CRT"] = "5",
            ["TIPO"] = tipoFj,
            ["CPF"] = tipoFj == "F" ? cpfDigits : "",
            ["RG"] = tipoFj == "F" ? (req.InscricaoEstadual?.Trim() ?? "") : "",
            ["NASCIMENTO"] = "",
            ["UFEMISSAO"] = tipoFj == "F" ? (req.Uf?.Trim().ToUpperInvariant() ?? "") : "",
            ["INSC"] = tipoFj == "J" ? (req.InscricaoEstadual?.Trim() ?? "") : "",
            ["FANTASIA"] = tipoFj == "J" ? RemoveAcentos(req.Fantasia?.Trim() ?? req.Razao.Trim()) : "",
            ["CNPJ"] = tipoFj == "J" ? cnpjDigits : "",
            ["NOME"] = RemoveAcentos(req.Razao.Trim()),
            ["EMAIL"] = RemoveAcentos(req.Email?.Trim() ?? ""),
            ["RUA"] = RemoveAcentos(req.Endereco?.Trim() ?? ""),
            ["CIDADE"] = RemoveAcentos(req.Municipio?.Trim() ?? ""),
            ["ID_MUNICIPIO"] = req.IdMunicipio?.ToString(CultureInfo.InvariantCulture) ?? "",
            ["NRO"] = req.Numero?.Trim() ?? "",
            ["BAIRRO"] = RemoveAcentos(req.Bairro?.Trim() ?? ""),
            ["UF"] = req.Uf?.Trim().ToUpperInvariant() ?? "",
            ["CEP"] = cepDigits,
            ["FONE"] = foneClean,
            ["PES_TIPO_TRANSPORTADORA"] = "NAO"
        };

        var jsonBody = JsonSerializer.Serialize(payload);
        var targetUrl = $"{baseUrl.TrimEnd('/')}{NativeAddPessoaPath}";

        var client = httpClientFactory.CreateClient("NereusIntermediary");
        using var httpReq = new HttpRequestMessage(HttpMethod.Post, targetUrl)
        {
            Content = new StringContent(jsonBody, Encoding.UTF8, "text/plain")
        };
        httpReq.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        AttachDataSnapAuth(httpReq, dsCfg);

        using var resp = await client.SendAsync(httpReq, ct);
        var rawResp = await resp.Content.ReadAsStringAsync(ct);

        if (!resp.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"Rotina nativa PRV_FN_PES.AdicionaPessoa recusou o cadastro (HTTP {(int)resp.StatusCode}).");
        }

        var newIdPes = ExtractNewIdPes(rawResp);
        if (!newIdPes.HasValue || newIdPes.Value <= 0)
        {
            throw new InvalidOperationException("O Nereus não retornou o código do novo cliente cadastrado (ID_PES).");
        }

        // Complementa WhatsApp / Fantasia PF / Observações / Situação e garante CLI em transação ACID sem desabilitar triggers
        await ComplementarCamposPosCadastroAsync(newIdPes.Value, req, ct);

        var saved = await GetClienteCadastroAsync(newIdPes.Value, ct)
            ?? throw new InvalidOperationException($"Cadastro #{newIdPes.Value} criado no Nereus, mas não foi possível recarregá-lo.");

        var estacaoId = localDb.GetErpConfig().EstacaoId;
        localDb.AddAudit(
            username,
            role,
            idEmp,
            idVen,
            "CLIENT_CREATED_NEREUS",
            $"cliente:{saved.IdPes}",
            $"Estacao={estacaoId?.ToString() ?? "-"}; Via=PRV_FN_PES.AdicionaPessoa; Novo={JsonSerializer.Serialize(saved)}");

        return new ClienteMaintenanceResultDto(
            Success: true,
            Via: "PRV_FN_PES.AdicionaPessoa",
            Message: $"Cliente #{saved.IdPes} ({saved.Razao}) cadastrado com sucesso no Nereus!",
            Cliente: saved);
    }

    public async Task<ClienteMaintenanceResultDto> AtualizarClienteAsync(
        long idPes,
        UpsertClienteRequest req,
        bool podeAlterarClassificacao,
        string username,
        string role,
        long idEmp,
        long idVen,
        CancellationToken ct)
    {
        ValidateRequest(req);

        await using var conn = BuildConnection();
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        var antes = await ReadClienteCadastroInternalAsync(conn, tx, idPes, ct);
        if (antes is null)
            throw new KeyNotFoundException($"Cadastro #{idPes} não encontrado em public.fn_pes no ANSG.");

        var tipoFj = NormalizeTipoFj(req.TipoFj);
        var cpfDigits = tipoFj == "F" ? DigitsOnly(req.Cpf) : "";
        var cnpjDigits = tipoFj == "J" ? DigitsOnly(req.Cnpj) : "";
        var cepDigits = DigitsOnly(req.Cep);
        var idSituacao = req.IdTipoSituacao is 4 or 5 or 6 or 7 ? req.IdTipoSituacao.Value : antes.IdTipoSituacao;

        // 1. Atualiza dados principais em public.fn_pes (triggers nativas permanecem ativas)
        const string updPesSql = """
            UPDATE public.fn_pes
               SET razao = @razao,
                   fantasia = @fantasia,
                   tipo_fj = @tipoFj,
                   cpf = @cpf,
                   cnpj = @cnpj,
                   insc = @insc,
                   email = @email,
                   id_tipo_situacao = @situacao,
                   obs_v = @obs
             WHERE id_pes = @idPes;
            """;

        await using (var cmd = new NpgsqlCommand(updPesSql, conn, tx))
        {
            cmd.Parameters.AddWithValue("@idPes", idPes);
            cmd.Parameters.AddWithValue("@razao", req.Razao.Trim());
            AddNullableText(cmd, "@fantasia", string.IsNullOrWhiteSpace(req.Fantasia) ? null : req.Fantasia.Trim());
            cmd.Parameters.AddWithValue("@tipoFj", tipoFj);
            cmd.Parameters.AddWithValue("@cpf", cpfDigits);
            cmd.Parameters.AddWithValue("@cnpj", cnpjDigits);
            AddNullableText(cmd, "@insc", string.IsNullOrWhiteSpace(req.InscricaoEstadual) ? null : req.InscricaoEstadual.Trim());
            AddNullableText(cmd, "@email", string.IsNullOrWhiteSpace(req.Email) ? null : req.Email.Trim());
            cmd.Parameters.AddWithValue("@situacao", idSituacao);
            AddNullableText(cmd, "@obs", string.IsNullOrWhiteSpace(req.Observacoes) ? null : req.Observacoes.Trim());
            await cmd.ExecuteNonQueryAsync(ct);
        }

        // 2. Atualiza ou insere endereço principal em public.fn_pes_end
        long? existingEndId = null;
        await using (var chkEnd = new NpgsqlCommand("SELECT id_pes_end FROM public.fn_pes_end WHERE id_pes = @idPes ORDER BY id_pes_end LIMIT 1;", conn, tx))
        {
            chkEnd.Parameters.AddWithValue("@idPes", idPes);
            var obj = await chkEnd.ExecuteScalarAsync(ct);
            if (obj is not null and not DBNull)
                existingEndId = Convert.ToInt64(obj);
        }

        if (existingEndId.HasValue)
        {
            const string updEndSql = """
                UPDATE public.fn_pes_end
                   SET n_endereco = @end,
                       n_nro_endereco = @nro,
                       n_bairro = @bairro,
                       n_cep = @cep,
                       n_fone = @fone,
                       n_celular = @whats,
                       id_n_municipio = COALESCE(@idMun, id_n_municipio)
                 WHERE id_pes_end = @idEnd;
                """;
            await using var cmd = new NpgsqlCommand(updEndSql, conn, tx);
            cmd.Parameters.AddWithValue("@idEnd", existingEndId.Value);
            AddNullableText(cmd, "@end", string.IsNullOrWhiteSpace(req.Endereco) ? null : req.Endereco.Trim());
            AddNullableText(cmd, "@nro", string.IsNullOrWhiteSpace(req.Numero) ? null : req.Numero.Trim());
            AddNullableText(cmd, "@bairro", string.IsNullOrWhiteSpace(req.Bairro) ? null : req.Bairro.Trim());
            AddNullableText(cmd, "@cep", string.IsNullOrWhiteSpace(cepDigits) ? null : cepDigits);
            AddNullableText(cmd, "@fone", string.IsNullOrWhiteSpace(req.Telefone) ? null : req.Telefone.Trim());
            AddNullableText(cmd, "@whats", string.IsNullOrWhiteSpace(req.WhatsApp) ? null : req.WhatsApp.Trim());
            AddNullableBigInt(cmd, "@idMun", req.IdMunicipio);
            await cmd.ExecuteNonQueryAsync(ct);
        }
        else if (!string.IsNullOrWhiteSpace(req.Endereco) || !string.IsNullOrWhiteSpace(req.Telefone) || !string.IsNullOrWhiteSpace(req.WhatsApp))
        {
            await using (var lk = new NpgsqlCommand("SELECT pg_advisory_xact_lock(772001);", conn, tx))
                await lk.ExecuteNonQueryAsync(ct);

            long nextEndId;
            await using (var maxCmd = new NpgsqlCommand("SELECT COALESCE(MAX(id_pes_end), 0) + 1 FROM public.fn_pes_end;", conn, tx))
                nextEndId = Convert.ToInt64(await maxCmd.ExecuteScalarAsync(ct));

            const string insEndSql = """
                INSERT INTO public.fn_pes_end (id_pes_end, id_pes, n_endereco, n_nro_endereco, n_bairro, n_cep, n_fone, n_celular, id_n_municipio)
                VALUES (@idEnd, @idPes, @end, @nro, @bairro, @cep, @fone, @whats, @idMun);
                """;
            await using var cmd = new NpgsqlCommand(insEndSql, conn, tx);
            cmd.Parameters.AddWithValue("@idEnd", nextEndId);
            cmd.Parameters.AddWithValue("@idPes", idPes);
            AddNullableText(cmd, "@end", string.IsNullOrWhiteSpace(req.Endereco) ? null : req.Endereco.Trim());
            AddNullableText(cmd, "@nro", string.IsNullOrWhiteSpace(req.Numero) ? null : req.Numero.Trim());
            AddNullableText(cmd, "@bairro", string.IsNullOrWhiteSpace(req.Bairro) ? null : req.Bairro.Trim());
            AddNullableText(cmd, "@cep", string.IsNullOrWhiteSpace(cepDigits) ? null : cepDigits);
            AddNullableText(cmd, "@fone", string.IsNullOrWhiteSpace(req.Telefone) ? null : req.Telefone.Trim());
            AddNullableText(cmd, "@whats", string.IsNullOrWhiteSpace(req.WhatsApp) ? null : req.WhatsApp.Trim());
            AddNullableBigInt(cmd, "@idMun", req.IdMunicipio);
            await cmd.ExecuteNonQueryAsync(ct);
        }

        // 3. Adiciona classificação CLI quando solicitado explicitamente, PRESERVANDO integralmente todas as classificações anteriores (FOR, FUN, TRA, etc.)
        if (req.AdicionarCli && !antes.PossuiCli)
        {
            if (!podeAlterarClassificacao)
                throw new UnauthorizedAccessException("Usuário não possui permissão para alterar a classificação do cadastro.");

            await using (var lk = new NpgsqlCommand("SELECT pg_advisory_xact_lock(772002);", conn, tx))
                await lk.ExecuteNonQueryAsync(ct);

            long nextTipoId;
            await using (var maxCmd = new NpgsqlCommand("SELECT COALESCE(MAX(id_pes_tipo), 0) + 1 FROM public.fn_pes_tipo;", conn, tx))
                nextTipoId = Convert.ToInt64(await maxCmd.ExecuteScalarAsync(ct));

            const string insTipoSql = """
                INSERT INTO public.fn_pes_tipo (id_pes_tipo, id_pes, tipo)
                SELECT @idTipo, @idPes, 'CLI'
                 WHERE NOT EXISTS (
                    SELECT 1 FROM public.fn_pes_tipo WHERE id_pes = @idPes AND tipo = 'CLI'
                 );
                """;
            await using var cmd = new NpgsqlCommand(insTipoSql, conn, tx);
            cmd.Parameters.AddWithValue("@idTipo", nextTipoId);
            cmd.Parameters.AddWithValue("@idPes", idPes);
            await cmd.ExecuteNonQueryAsync(ct);
        }

        var depois = await ReadClienteCadastroInternalAsync(conn, tx, idPes, ct)
            ?? throw new InvalidOperationException($"Falha ao recarregar cadastro #{idPes} após atualização.");

        await tx.CommitAsync(ct);

        var estacaoId = localDb.GetErpConfig().EstacaoId;
        var acao = (req.AdicionarCli && !antes.PossuiCli) ? "CLIENT_UPDATED_AND_CLASSIFIED_CLI" : "CLIENT_UPDATED";
        localDb.AddAudit(
            username,
            role,
            idEmp,
            idVen,
            acao,
            $"cliente:{idPes}",
            $"Estacao={estacaoId?.ToString() ?? "-"}; Antes={JsonSerializer.Serialize(antes)}; Depois={JsonSerializer.Serialize(depois)}");

        logger.LogInformation("Cadastro #{IdPes} atualizado no ANSG por {User} (Estacao={Estacao}, CLI={Cli}).", idPes, username, estacaoId, depois.PossuiCli);

        var msg = (req.AdicionarCli && !antes.PossuiCli)
            ? $"Cadastro #{idPes} atualizado e classificado como Cliente (CLI) no Nereus, preservando as classificações anteriores."
            : $"Cadastro #{idPes} atualizado com sucesso no Nereus!";

        return new ClienteMaintenanceResultDto(
            Success: true,
            Via: "ANSG_TRANSACTION_PARAMETRIZED",
            Message: msg,
            Cliente: depois);
    }

    private async Task ComplementarCamposPosCadastroAsync(long idPes, UpsertClienteRequest req, CancellationToken ct)
    {
        await using var conn = BuildConnection();
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        if (!string.IsNullOrWhiteSpace(req.WhatsApp))
        {
            await using var cmd = new NpgsqlCommand(
                "UPDATE public.fn_pes_end SET n_celular = @whats WHERE id_pes = @idPes;", conn, tx);
            cmd.Parameters.AddWithValue("@idPes", idPes);
            cmd.Parameters.AddWithValue("@whats", req.WhatsApp.Trim());
            await cmd.ExecuteNonQueryAsync(ct);
        }

        if (!string.IsNullOrWhiteSpace(req.Observacoes) || !string.IsNullOrWhiteSpace(req.Fantasia))
        {
            await using var cmd = new NpgsqlCommand(
                """
                UPDATE public.fn_pes
                   SET fantasia = COALESCE(NULLIF(@fantasia, ''), fantasia),
                       obs_v = COALESCE(NULLIF(@obs, ''), obs_v)
                 WHERE id_pes = @idPes;
                """, conn, tx);
            cmd.Parameters.AddWithValue("@idPes", idPes);
            cmd.Parameters.AddWithValue("@fantasia", req.Fantasia?.Trim() ?? "");
            cmd.Parameters.AddWithValue("@obs", req.Observacoes?.Trim() ?? "");
            await cmd.ExecuteNonQueryAsync(ct);
        }

        // Garante classificação CLI se a rotina nativa ainda não inseriu
        await using (var lk = new NpgsqlCommand("SELECT pg_advisory_xact_lock(772002);", conn, tx))
            await lk.ExecuteNonQueryAsync(ct);

        long nextTipoId;
        await using (var maxCmd = new NpgsqlCommand("SELECT COALESCE(MAX(id_pes_tipo), 0) + 1 FROM public.fn_pes_tipo;", conn, tx))
            nextTipoId = Convert.ToInt64(await maxCmd.ExecuteScalarAsync(ct));

        await using (var insTipo = new NpgsqlCommand(
            """
            INSERT INTO public.fn_pes_tipo (id_pes_tipo, id_pes, tipo)
            SELECT @idTipo, @idPes, 'CLI'
             WHERE NOT EXISTS (SELECT 1 FROM public.fn_pes_tipo WHERE id_pes = @idPes AND tipo = 'CLI');
            """, conn, tx))
        {
            insTipo.Parameters.AddWithValue("@idTipo", nextTipoId);
            insTipo.Parameters.AddWithValue("@idPes", idPes);
            await insTipo.ExecuteNonQueryAsync(ct);
        }

        await tx.CommitAsync(ct);
    }

    private static async Task<ClienteCadastroDto?> ReadClienteCadastroInternalAsync(
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        long idPes,
        CancellationToken ct)
    {
        const string sql = """
            SELECT
                p.id_pes,
                COALESCE(p.razao, ''),
                p.fantasia,
                COALESCE(NULLIF(TRIM(p.tipo_fj), ''), 'F'),
                p.cpf,
                p.cnpj,
                p.insc,
                e.n_fone,
                e.n_celular,
                p.email,
                e.n_endereco,
                e.n_nro_endereco,
                e.n_bairro,
                e.n_cep,
                e.id_n_municipio,
                TRIM(m.municipio),
                TRIM(u.uf),
                COALESCE(p.id_tipo_situacao, 4),
                COALESCE(s.descricao, 'ATIVO'),
                p.obs_v
              FROM public.fn_pes p
              LEFT JOIN LATERAL (
                  SELECT id_n_municipio, n_endereco, n_nro_endereco, n_bairro, n_cep, n_fone, n_celular
                    FROM public.fn_pes_end
                   WHERE id_pes = p.id_pes
                   ORDER BY id_pes_end
                   LIMIT 1
              ) e ON TRUE
              LEFT JOIN public.tb_municipio m ON m.id_municipio = e.id_n_municipio
              LEFT JOIN public.tb_uf u ON u.id_uf = m.id_uf
              LEFT JOIN public.tb_tipo_situacao s ON s.id_tipo_situacao = p.id_tipo_situacao
             WHERE p.id_pes = @idPes
             LIMIT 1;
            """;

        ClienteCadastroDto? dto = null;
        await using (var cmd = new NpgsqlCommand(sql, conn, tx))
        {
            cmd.Parameters.AddWithValue("@idPes", idPes);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct))
                return null;

            dto = new ClienteCadastroDto(
                IdPes: r.GetInt64(0),
                Razao: r.GetString(1).Trim(),
                Fantasia: r.IsDBNull(2) ? null : r.GetString(2).Trim(),
                TipoFj: r.GetString(3).Trim().ToUpperInvariant(),
                Cpf: r.IsDBNull(4) ? null : r.GetString(4).Trim(),
                Cnpj: r.IsDBNull(5) ? null : r.GetString(5).Trim(),
                InscricaoEstadual: r.IsDBNull(6) ? null : r.GetString(6).Trim(),
                Telefone: r.IsDBNull(7) ? null : r.GetString(7).Trim(),
                WhatsApp: r.IsDBNull(8) ? null : r.GetString(8).Trim(),
                Email: r.IsDBNull(9) ? null : r.GetString(9).Trim(),
                Endereco: r.IsDBNull(10) ? null : r.GetString(10).Trim(),
                Numero: r.IsDBNull(11) ? null : r.GetString(11).Trim(),
                Bairro: r.IsDBNull(12) ? null : r.GetString(12).Trim(),
                Cep: r.IsDBNull(13) ? null : r.GetString(13).Trim(),
                IdMunicipio: r.IsDBNull(14) ? null : r.GetInt64(14),
                Municipio: r.IsDBNull(15) ? null : r.GetString(15).Trim(),
                Uf: r.IsDBNull(16) ? null : r.GetString(16).Trim(),
                Classificacoes: [],
                PossuiCli: false,
                IdTipoSituacao: r.GetInt64(17),
                SituacaoDescricao: r.GetString(18).Trim(),
                Observacoes: r.IsDBNull(19) ? null : r.GetString(19).Trim());
        }

        var tipos = new List<string>();
        await using (var tCmd = new NpgsqlCommand("SELECT DISTINCT TRIM(tipo) FROM public.fn_pes_tipo WHERE id_pes = @idPes ORDER BY 1;", conn, tx))
        {
            tCmd.Parameters.AddWithValue("@idPes", idPes);
            await using var r = await tCmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                if (!r.IsDBNull(0))
                    tipos.Add(r.GetString(0).Trim().ToUpperInvariant());
            }
        }

        return dto with
        {
            Classificacoes = tipos,
            PossuiCli = tipos.Contains("CLI", StringComparer.OrdinalIgnoreCase)
        };
    }

    private static void ValidateRequest(UpsertClienteRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Razao) || req.Razao.Trim().Length < 2)
            throw new ArgumentException("Razão social / Nome é obrigatório (mínimo 2 caracteres).");

        var tipoFj = NormalizeTipoFj(req.TipoFj);
        var cpf = DigitsOnly(req.Cpf);
        var cnpj = DigitsOnly(req.Cnpj);

        if (tipoFj == "F" && !string.IsNullOrEmpty(cpf) && cpf.Length != 11)
            throw new ArgumentException("CPF deve conter 11 dígitos.");
        if (tipoFj == "J" && !string.IsNullOrEmpty(cnpj) && cnpj.Length != 14)
            throw new ArgumentException("CNPJ deve conter 14 dígitos.");
    }

    private static string NormalizeTipoFj(string? tipo) =>
        string.Equals(tipo?.Trim(), "J", StringComparison.OrdinalIgnoreCase)
        || string.Equals(tipo?.Trim(), "JURIDICA", StringComparison.OrdinalIgnoreCase)
            ? "J"
            : "F";

    private static string DigitsOnly(string? value) =>
        string.IsNullOrWhiteSpace(value) ? "" : new string(value.Where(char.IsDigit).ToArray());

    private static string RemoveAcentos(string text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var normalized = text.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(normalized.Length);
        foreach (var ch in normalized)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
                sb.Append(ch);
        }
        return sb.ToString().Normalize(NormalizationForm.FormC);
    }

    private static void AttachDataSnapAuth(HttpRequestMessage req, NereusDataSnapConfig dsCfg)
    {
        if (!string.IsNullOrWhiteSpace(dsCfg.Username))
        {
            var basic = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{dsCfg.Username}:{dsCfg.Password}"));
            req.Headers.Authorization = new AuthenticationHeaderValue("Basic", basic);
        }
        else if (!string.IsNullOrWhiteSpace(dsCfg.AuthToken))
        {
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", dsCfg.AuthToken);
        }
        else
        {
            req.Headers.Authorization = new AuthenticationHeaderValue("Basic", "Og==");
        }
    }

    private static long? ExtractNewIdPes(string rawJson)
    {
        try
        {
            using var doc = JsonDocument.Parse(rawJson);
            var root = doc.RootElement;
            if (root.TryGetProperty("error", out var err))
                throw new InvalidOperationException($"Nereus retornou erro: {err.GetString()}");

            var target = root;
            if (root.TryGetProperty("result", out var arr) && arr.ValueKind == JsonValueKind.Array && arr.GetArrayLength() > 0)
                target = arr[0];

            if (target.ValueKind == JsonValueKind.Object)
            {
                foreach (var prop in target.EnumerateObject())
                {
                    if (prop.Name.Equals("Result", StringComparison.OrdinalIgnoreCase)
                        || prop.Name.Equals("ID_PES", StringComparison.OrdinalIgnoreCase))
                    {
                        var txt = prop.Value.ValueKind == JsonValueKind.String ? prop.Value.GetString() : prop.Value.GetRawText();
                        if (long.TryParse(txt?.Trim(), out var id) && id > 0)
                            return id;
                    }
                }
            }
            else if (target.ValueKind == JsonValueKind.Number && target.TryGetInt64(out var n) && n > 0)
            {
                return n;
            }
            else if (target.ValueKind == JsonValueKind.String && long.TryParse(target.GetString()?.Trim(), out var s) && s > 0)
            {
                return s;
            }
        }
        catch (InvalidOperationException)
        {
            throw;
        }
        catch
        {
            // formato inválido
        }
        return null;
    }

    private static void AddNullableText(NpgsqlCommand cmd, string name, string? value)
    {
        var p = cmd.Parameters.Add(name, NpgsqlDbType.Text);
        p.Value = value is null ? DBNull.Value : value;
    }

    private static void AddNullableBigInt(NpgsqlCommand cmd, string name, long? value)
    {
        var p = cmd.Parameters.Add(name, NpgsqlDbType.Bigint);
        p.Value = value.HasValue ? value.Value : DBNull.Value;
    }
}
