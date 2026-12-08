using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using QRCoder;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WdtechForcaVendas.Api.Configuration;
using WdtechForcaVendas.Api.Data;
using WdtechForcaVendas.Api.Integration;
using WdtechForcaVendas.Api.Models;
using WdtechForcaVendas.Api.Security;

namespace WdtechForcaVendas.Api.Controllers;

[ApiController]
[Route("api/admin")]
[Authorize(Roles = "Admin,Gerente")]
public sealed class AdminController(
    LocalOperationalDb localDb,
    AnsgReadOnlyRepository ansgRepo,
    INereusIntegrationAdapter nereusAdapter,
    OrderConcurrencyGuard concurrencyGuard,
    IWebHostEnvironment hostEnv,
    AppOptions appOptions) : ControllerBase
{
    [HttpGet("erp-config")]
    public ActionResult<AdminErpConfigViewDto> GetConfig()
    {
        var cfg = localDb.GetErpConfig();
        // Senha NUNCA é retornada ao frontend
        return Ok(new AdminErpConfigViewDto(
            cfg.Host,
            cfg.Port,
            cfg.Database,
            cfg.Username,
            HasPassword: !string.IsNullOrEmpty(cfg.Password),
            cfg.EmpresaId,
            appOptions.ErpWriteEnabled,
            appOptions.NereusIntermediaryBaseUrl,
            cfg.EstacaoId,
            cfg.PdvSelecionadoId));
    }

    [HttpGet("estacoes")]
    public async Task<ActionResult<IReadOnlyList<EstacaoNereusDto>>> GetEstacoes(
        [FromQuery] long? idEmp = null,
        CancellationToken ct = default)
    {
        var targetEmp = idEmp.HasValue && idEmp.Value > 0 ? idEmp.Value : localDb.GetErpConfig().EmpresaId;
        return Ok(await ansgRepo.GetEstacoesAsync(targetEmp, ct));
    }

    [HttpGet("estacoes/{idPdv:long}/pagamentos")]
    public async Task<ActionResult<IReadOnlyList<FormaPagamentoDto>>> GetEstacaoPagamentos(
        long idPdv,
        CancellationToken ct = default)
        => Ok(await ansgRepo.GetFormasPagamentoAsync(ct, idPdv));

    [HttpPut("erp-config")]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<AdminErpConfigViewDto>> SaveConfig(
        [FromBody] UpdateErpConfigRequest req,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.Host) || req.Port <= 0 || req.Port > 65535
            || string.IsNullOrWhiteSpace(req.Database) || string.IsNullOrWhiteSpace(req.Username))
        {
            return BadRequest(new { message = "Parâmetros de conexão PostgreSQL inválidos." });
        }

        if (req.EstacaoId.HasValue || req.PdvSelecionadoId.HasValue)
        {
            var estacoes = await ansgRepo.GetEstacoesAsync(req.EmpresaId, ct);
            if (req.EstacaoId.HasValue && !estacoes.Any(e => e.IdPdv == req.EstacaoId.Value))
            {
                return BadRequest(new { message = $"Estação/PDV de origem #{req.EstacaoId.Value} não encontrada ou não vinculada à empresa #{req.EmpresaId} em public.tb_pdv." });
            }
            if (req.PdvSelecionadoId.HasValue && !estacoes.Any(e => e.IdPdv == req.PdvSelecionadoId.Value))
            {
                return BadRequest(new { message = $"PDV selecionado #{req.PdvSelecionadoId.Value} não encontrado ou não vinculado à empresa #{req.EmpresaId} em public.tb_pdv." });
            }
        }

        localDb.SaveErpConfig(req);
        localDb.AddAudit(
            User.Identity?.Name ?? "admin",
            User.FindFirstValue(ClaimTypes.Role) ?? "Admin",
            req.EmpresaId,
            0,
            "ERP_CONFIG_UPDATED",
            "admin/erp-config",
            $"Host={req.Host}, Port={req.Port}, DB={req.Database}, Empresa={req.EmpresaId}, EstacaoId={req.EstacaoId?.ToString() ?? "null"}, PdvSelecionadoId={req.PdvSelecionadoId?.ToString() ?? "null"}");

        return GetConfig();
    }

    [HttpGet("nereus-config")]
    public ActionResult<AdminNereusConfigViewDto> GetNereusConfig()
    {
        var cfg = localDb.GetNereusDataSnapConfig();
        // Senha e token DataSnap NUNCA são retornados em texto simples
        return Ok(new AdminNereusConfigViewDto(
            cfg.BaseUrl,
            cfg.OrderPath,
            cfg.Username,
            HasPassword: !string.IsNullOrEmpty(cfg.Password),
            HasAuthToken: !string.IsNullOrEmpty(cfg.AuthToken),
            ErpWriteEnabled: appOptions.ErpWriteEnabled,
            EncryptedAtRest: true));
    }

    [HttpPut("nereus-config")]
    [Authorize(Roles = "Admin")]
    public ActionResult<AdminNereusConfigViewDto> SaveNereusConfig([FromBody] UpdateNereusConfigRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.BaseUrl) || !Uri.TryCreate(req.BaseUrl.Trim(), UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            return BadRequest(new { message = "URL base do serviço DataSnap anServer inválida." });
        }

        localDb.SaveNereusDataSnapConfig(req);
        localDb.AddAudit(
            User.Identity?.Name ?? "admin",
            User.FindFirstValue(ClaimTypes.Role) ?? "Admin",
            localDb.GetErpConfig().EmpresaId,
            0,
            "NEREUS_DATASNAP_CONFIG_UPDATED",
            "admin/nereus-config",
            $"BaseUrl={req.BaseUrl.Trim()}, Username={req.Username ?? ""}, EncryptedAtRest=AES-256-GCM");

        return GetNereusConfig();
    }

    [HttpPost("erp-config/testar")]
    public async Task<ActionResult<ErpDiagnosticsDto>> TestConnection(
        [FromBody] UpdateErpConfigRequest? req,
        CancellationToken ct)
    {
        ErpConnectionConfig? overrideCfg = null;
        if (req is not null)
        {
            var current = localDb.GetErpConfig();
            overrideCfg = new ErpConnectionConfig
            {
                Host = req.Host,
                Port = req.Port,
                Database = req.Database,
                Username = req.Username,
                Password = string.IsNullOrEmpty(req.Password) ? current.Password : req.Password,
                EmpresaId = req.EmpresaId > 0 ? req.EmpresaId : current.EmpresaId
            };
        }

        var diag = await ansgRepo.GetDiagnosticsAsync(ct, overrideCfg);
        return Ok(diag);
    }

    [HttpGet("diagnostico")]
    public async Task<ActionResult<ErpDiagnosticsDto>> GetDiagnostics(CancellationToken ct)
        => Ok(await ansgRepo.GetDiagnosticsAsync(ct));

    [HttpGet("diagnostico/pessoa/{idPes:long}")]
    public async Task<ActionResult<object>> GetPessoaDiagnostics(long idPes, CancellationToken ct)
        => Ok(await ansgRepo.GetPessoaDiagnosticoReadOnlyAsync(idPes, ct));

    [HttpGet("painel")]
    public async Task<ActionResult<object>> GetSystemPanel(CancellationToken ct)
    {
        var idEmp = long.TryParse(User.FindFirstValue("id_emp"), out var e) && e > 0 ? e : localDb.GetErpConfig().EmpresaId;
        var isAdmin = User.IsInRole("Admin");

        var diag = await ansgRepo.GetDiagnosticsAsync(ct);
        var summary = localDb.GetIntegrationMonitorSummary(idEmp, includeAllCompanies: isAdmin, appOptions);
        var activeUsers = localDb.CountActiveUsers();

        var nereusDetected = Process.GetProcessesByName("anServer").Length > 0;
        var netbird = await ReadNetBirdAsync(ct);
        var nereusReachable = await CheckNereusPortAsync(localDb.GetNereusDataSnapConfig().BaseUrl, ct);
        var accessUrl = ResolveAccessUrl(netbird.Connected ? netbird.Ip : null);
        string? accessQrPng = null;
        if (accessUrl is not null)
        {
            using var generator = new QRCodeGenerator();
            using var data = generator.CreateQrCode(accessUrl, QRCodeGenerator.ECCLevel.M);
            using var qr = new PngByteQRCode(data);
            accessQrPng = Convert.ToBase64String(qr.GetGraphic(5));
        }

        DateTime? lastBackupUtc = null;
        bool lastBackupEncrypted = false;
        string? lastBackupName = null;
        if (Directory.Exists(appOptions.BackupRootPath))
        {
            var latestDir = new DirectoryInfo(appOptions.BackupRootPath)
                .GetDirectories()
                .OrderByDescending(d => d.CreationTimeUtc)
                .FirstOrDefault();
            if (latestDir is not null)
            {
                lastBackupUtc = latestDir.CreationTimeUtc;
                lastBackupName = latestDir.Name;
                lastBackupEncrypted = latestDir.GetFiles("*.enc").Length > 0;
            }
        }

        return Ok(new
        {
            ApiStatus = "ONLINE",
            AppVersion = appOptions.AppVersion,
            UptimeSeconds = Math.Max(0, (long)(DateTime.UtcNow - appOptions.StartedAtUtc).TotalSeconds),
            EnvironmentName = hostEnv.EnvironmentName,
            ErpWriteEnabled = appOptions.ErpWriteEnabled,
            SwaggerEnabled = appOptions.SwaggerEnabled,
            PostgresConnected = diag.Connected,
            PostgresUser = diag.ConnectedDatabaseUser,
            PostgresUsingSuperuser = diag.UsingSuperuser,
            PostgresLatencyMs = diag.LatencyMs,
            NereusServiceDetected = nereusDetected,
            NereusProtocol = "DataSnap REST (anServer :8888 / ProcPedido)",
            NetbirdInstalled = netbird.Installed,
            NetbirdConnected = netbird.Connected,
            NetbirdStatus = netbird.Status,
            NetbirdIp = netbird.Ip,
            NetbirdFqdn = netbird.Fqdn,
            AccessUrl = accessUrl,
            AccessQrPng = accessQrPng,
            NereusReachable = nereusReachable,
            LastBackupUtc = lastBackupUtc,
            LastBackupEncrypted = lastBackupEncrypted,
            LastBackupName = lastBackupName,
            PedidosPendentes = summary.Pendentes,
            PedidosConfirmados = summary.Confirmados,
            PedidosRejeitados = summary.Rejeitados,
            PedidosReconciliacao = summary.ResultadosDesconhecidos,
            FalhasIntegracao = summary.TentativasFalhas,
            UsuariosAtivos = activeUsers
        });
    }

    private sealed record NetBirdStatus(bool Installed, bool Connected, string Status, string? Ip, string? Fqdn);

    private static async Task<NetBirdStatus> ReadNetBirdAsync(CancellationToken ct)
    {
        var exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "NetBird", "netbird.exe");
        if (!OperatingSystem.IsWindows() || !System.IO.File.Exists(exe))
            return new(false, false, "Não detectado", null, null);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(4));
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo(exe, "status")
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true
            }
        };
        try
        {
            if (!process.Start()) return new(true, false, "Status indisponível", null, null);
            var stdout = process.StandardOutput.ReadToEndAsync(timeout.Token);
            var stderr = process.StandardError.ReadToEndAsync(timeout.Token);
            await process.WaitForExitAsync(timeout.Token);
            var output = await stdout;
            await stderr;
            if (process.ExitCode != 0) return new(true, false, "Status indisponível", null, null);
            string? Read(string key) => output.Split('\n')
                .Select(line => line.Trim())
                .FirstOrDefault(line => line.StartsWith(key + ":", StringComparison.OrdinalIgnoreCase))
                ?.Substring(key.Length + 1).Trim();
            var connected = string.Equals(Read("Management"), "Connected", StringComparison.OrdinalIgnoreCase)
                && string.Equals(Read("Signal"), "Connected", StringComparison.OrdinalIgnoreCase);
            var rawIp = Read("NetBird IP")?.Split('/')[0];
            var ip = IPAddress.TryParse(rawIp, out var parsed) && parsed.AddressFamily == AddressFamily.InterNetwork
                ? parsed.ToString() : null;
            return new(true, connected, connected ? "Conectado" : "Desconectado", ip, Read("FQDN"));
        }
        catch
        {
            try { if (!process.HasExited) process.Kill(true); } catch { }
            return new(true, false, "Status indisponível", null, null);
        }
    }

    private static async Task<bool> CheckNereusPortAsync(string? baseUrl, CancellationToken ct)
    {
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri) ||
            (uri.Scheme != "http" && uri.Scheme != "https")) return false;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(2));
        using var client = new TcpClient();
        try { await client.ConnectAsync(uri.Host, uri.Port, timeout.Token); return client.Connected; }
        catch { return false; }
    }

    private static string? ResolveAccessUrl(string? netbirdIp)
    {
        // Per-installation URL, never inferred from an untrusted HTTP Host header.
        var configured = Environment.GetEnvironmentVariable("WDTECH_ACCESS_URL");
        if (Uri.TryCreate(configured, UriKind.Absolute, out var uri)
            && (uri.Scheme == "https" || uri.Scheme == "http")
            && string.IsNullOrEmpty(uri.UserInfo) && string.IsNullOrEmpty(uri.Query)
            && string.IsNullOrEmpty(uri.Fragment) && uri.AbsolutePath == "/")
            return uri.AbsoluteUri;
        if (netbirdIp is null) return null;
        // Current Windows installer uses 5080. Override via WDTECH_ACCESS_URL for custom ports.
        return $"http://{netbirdIp}:5080/";
    }

    [HttpGet("auditoria")]
    public ActionResult<IReadOnlyList<AuditLogDto>> GetAuditLogs([FromQuery] int limit = 100)
    {
        var idEmp = long.TryParse(User.FindFirstValue("id_emp"), out var e) && e > 0 ? e : localDb.GetErpConfig().EmpresaId;
        var isAdmin = User.IsInRole("Admin");
        return Ok(localDb.ListAuditLogs(idEmp, includeAllCompanies: isAdmin, Math.Clamp(limit, 1, 200)));
    }

    [HttpGet("integracoes/resumo")]
    public ActionResult<IntegrationMonitorSummaryDto> GetIntegrationSummary()
    {
        var idEmp = long.TryParse(User.FindFirstValue("id_emp"), out var e) && e > 0 ? e : localDb.GetErpConfig().EmpresaId;
        var isAdmin = User.IsInRole("Admin");
        return Ok(localDb.GetIntegrationMonitorSummary(idEmp, includeAllCompanies: isAdmin, appOptions));
    }

    [HttpGet("integracoes/tentativas")]
    public ActionResult<IReadOnlyList<IntegrationAttemptDto>> GetIntegrationAttempts([FromQuery] int limit = 100)
    {
        var idEmp = long.TryParse(User.FindFirstValue("id_emp"), out var e) && e > 0 ? e : localDb.GetErpConfig().EmpresaId;
        var isAdmin = User.IsInRole("Admin");
        return Ok(localDb.ListIntegrationAttempts(idEmp, includeAllCompanies: isAdmin, Math.Clamp(limit, 1, 200)));
    }

    [HttpPost("integracoes/reprocessar-pendentes")]
    public async Task<ActionResult<object>> ReprocessPendingOrders(CancellationToken ct)
    {
        var idEmp = long.TryParse(User.FindFirstValue("id_emp"), out var e) && e > 0 ? e : localDb.GetErpConfig().EmpresaId;
        var pending = localDb.ListLocalOrders(idEmp, isPrivileged: true, idVen: 0, status: "pendente");

        int processed = 0, confirmed = 0, blocked = 0, rejected = 0, failed = 0, skippedAlreadyConfirmed = 0;
        foreach (var snapshot in pending)
        {
            using var _lock = await concurrencyGuard.AcquireAsync(snapshot.OperationUuid, ct);

            // Regra Sprint 4 (Item 6): Re-consultar estado atual do pedido APÓS adquirir o lock de concorrência
            var fresh = localDb.GetLocalOrder(snapshot.OperationUuid, idEmp, isPrivileged: true, idVen: 0);
            if (fresh is null || fresh.ErpIntegrado || fresh.Status == "confirmado")
            {
                skippedAlreadyConfirmed++;
                continue;
            }

            if (fresh.Status != "pendente")
                continue;

            // Regra Sprint 4 (Item 5): Executar obrigatoriamente revalidação comercial antes de cada envio
            var approval = localDb.GetValidDiscountApproval(
                fresh.OperationUuid,
                fresh.IdEmp,
                fresh.IdVen,
                allowConsumedForSameOrder: true);

            var revalReq = new CreateLocalOrderRequest(
                fresh.OperationUuid,
                fresh.IdCli,
                fresh.ClienteNome,
                fresh.Tipo,
                fresh.IdPgto,
                fresh.PgtoDescricao,
                fresh.Parcelas,
                fresh.Observacoes,
                SalvarComoRascunho: false,
                GerenteAprovador: null,
                MotivoLiberacaoDesconto: null,
                Itens: fresh.Itens);

            var reval = await ansgRepo.RevalidateOrderAsync(
                fresh.IdEmp,
                revalReq,
                ct,
                idVenStrictScope: null,
                verifiedApproval: approval);

            if (!reval.IsValid)
            {
                rejected++;
                var reason = string.Join("; ", reval.Issues.Where(i => i.Severity == "ERROR").Select(i => i.Message));
                const string rejMsg = "Pedido rejeitado na revalidação comercial durante o reprocessamento administrativo.";
                localDb.UpdateOrderIntegrationState(fresh.OperationUuid, "rejeitado", null, $"{rejMsg} {reason}", false, reval);
                localDb.LogSyncError(fresh.OperationUuid, "COMMERCIAL_REVALIDATION_FAILED", reason);
                localDb.RecordIntegrationAttempt(
                    fresh.OperationUuid, fresh.IdEmp, fresh.IdVen, 0, 0,
                    StatusCodes.Status422UnprocessableEntity, "REJECTED_BUSINESS", "COMMERCIAL_REVALIDATION_FAILED", null, reason);
                continue;
            }

            if (!localDb.TryMarkOrderInFlight(fresh.OperationUuid))
                continue;

            var result = await nereusAdapter.SendOrderAsync(fresh, ct);
            processed++;

            localDb.RecordIntegrationAttempt(
                fresh.OperationUuid,
                fresh.IdEmp,
                fresh.IdVen,
                result.AttemptsMade,
                result.DurationMs,
                result.HttpStatusCode,
                result.Outcome,
                result.Code,
                result.ErpPedidoId,
                result.Message);

            if (result.Accepted)
            {
                confirmed++;
                localDb.UpdateOrderIntegrationState(fresh.OperationUuid, "confirmado", result.ErpPedidoId, result.Message, true, reval);
            }
            else if (result.BlockedBySafetyFlag)
            {
                blocked++;
                localDb.UpdateOrderIntegrationState(fresh.OperationUuid, "pendente", null, result.Message, false, reval);
                localDb.LogSyncError(fresh.OperationUuid, result.Code, result.Message);
            }
            else if (result.Outcome is "OUTCOME_UNKNOWN_NO_RETRY" or "TIMEOUT")
            {
                failed++;
                localDb.UpdateOrderIntegrationState(fresh.OperationUuid, "resultado_desconhecido", null, result.Message, false, reval);
                localDb.LogSyncError(fresh.OperationUuid, result.Code, result.Message);
            }
            else
            {
                failed++;
                var st = result.Outcome == "REJECTED_BUSINESS" ? "rejeitado" : "pendente";
                localDb.UpdateOrderIntegrationState(fresh.OperationUuid, st, null, result.Message, false, reval);
                localDb.LogSyncError(fresh.OperationUuid, result.Code, result.Message);
            }
        }

        localDb.AddAudit(
            User.Identity?.Name ?? "admin",
            User.FindFirstValue(ClaimTypes.Role) ?? "Admin",
            idEmp, 0,
            "INTEGRATION_BATCH_REPROCESS",
            "admin/integracoes",
            $"Processados={processed}, Confirmados={confirmed}, Bloqueados={blocked}, Rejeitados={rejected}, Falhas={failed}, JaConfirmadosIgnorados={skippedAlreadyConfirmed}");

        return Ok(new
        {
            erpWriteEnabled = appOptions.ErpWriteEnabled,
            processed,
            confirmed,
            blocked,
            rejected,
            failed,
            skippedAlreadyConfirmed,
            message = appOptions.ErpWriteEnabled
                ? $"Reprocessamento concluído: {confirmed} confirmado(s), {rejected} rejeitado(s) na revalidação, {failed} falha(s)."
                : $"Reprocessamento bloqueado pela trava de segurança (ERP_WRITE_ENABLED=false). {blocked} pedido(s) preservados na fila local, {rejected} rejeitado(s) na revalidação."
        });
    }

    [HttpPost("integracoes/{operationUuid}/reconciliar")]
    public async Task<ActionResult<object>> ReconcileUnknownOrder(
        string operationUuid,
        [FromBody] ReconcileOrderRequest req,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.Motivo))
            return BadRequest(new { message = "Informe o motivo da reconciliação para fins de auditoria." });

        using var _lock = await concurrencyGuard.AcquireAsync(operationUuid, ct);

        var idEmp = long.TryParse(User.FindFirstValue("id_emp"), out var e) && e > 0 ? e : localDb.GetErpConfig().EmpresaId;
        var order = localDb.GetLocalOrder(operationUuid, idEmp, isPrivileged: true, idVen: 0);
        if (order is null)
            return NotFound(new { message = "Pedido não encontrado para esta empresa." });

        if (order.Status != "resultado_desconhecido")
            return BadRequest(new { message = $"Somente pedidos em 'resultado_desconhecido' exigem reconciliação (status atual: {order.Status})." });

        var username = User.Identity?.Name ?? "admin";
        var role = User.FindFirstValue(ClaimTypes.Role) ?? "Admin";

        if (string.Equals(req.Acao, "CONFIRMAR_ERP", StringComparison.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(req.ErpPedidoId))
                return BadRequest(new { message = "Informe o identificador real do pedido no ERP Nereus (ErpPedidoId)." });

            var msg = $"Reconciliado manualmente por {username}: confirmado no Nereus sob ID {req.ErpPedidoId.Trim()}. Motivo: {req.Motivo}";
            localDb.UpdateOrderIntegrationState(order.OperationUuid, "confirmado", req.ErpPedidoId.Trim(), msg, erpIntegrado: true);
            localDb.AddAudit(username, role, idEmp, order.IdVen, "ORDER_RECONCILED_CONFIRMED", $"pedido:{order.OperationUuid}", msg);
        }
        else if (string.Equals(req.Acao, "LIBERAR_REENVIO", StringComparison.OrdinalIgnoreCase))
        {
            var msg = $"Reconciliado manualmente por {username}: confirmado ausente no Nereus e liberado para fila pendente. Motivo: {req.Motivo}";
            localDb.UpdateOrderIntegrationState(order.OperationUuid, "pendente", null, msg, erpIntegrado: false);
            localDb.AddAudit(username, role, idEmp, order.IdVen, "ORDER_RECONCILED_RETRY_ALLOWED", $"pedido:{order.OperationUuid}", msg);
        }
        else
        {
            return BadRequest(new { message = "Ação inválida. Use CONFIRMAR_ERP ou LIBERAR_REENVIO." });
        }

        var updated = localDb.GetLocalOrder(order.OperationUuid, idEmp, isPrivileged: true, idVen: 0)!;
        return Ok(new { order = updated, message = updated.ErpMensagem });
    }
}
