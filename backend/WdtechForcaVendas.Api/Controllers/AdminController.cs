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
            appOptions.NereusIntermediaryBaseUrl));
    }

    [HttpPut("erp-config")]
    [Authorize(Roles = "Admin")]
    public ActionResult<AdminErpConfigViewDto> SaveConfig([FromBody] UpdateErpConfigRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Host) || req.Port <= 0 || req.Port > 65535
            || string.IsNullOrWhiteSpace(req.Database) || string.IsNullOrWhiteSpace(req.Username))
        {
            return BadRequest(new { message = "Parâmetros de conexão PostgreSQL inválidos." });
        }

        localDb.SaveErpConfig(req);
        localDb.AddAudit(
            User.Identity?.Name ?? "admin",
            User.FindFirstValue(ClaimTypes.Role) ?? "Admin",
            req.EmpresaId,
            0,
            "ERP_CONFIG_UPDATED",
            "admin/erp-config",
            $"Host={req.Host}, Port={req.Port}, DB={req.Database}, Empresa={req.EmpresaId}");

        return GetConfig();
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
                localDb.LogSyncError(fresh.OperationUuid, result.Code, result.Message);
            }
            else
            {
                failed++;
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
}
