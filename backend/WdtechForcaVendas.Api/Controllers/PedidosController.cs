using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WdtechForcaVendas.Api.Data;
using WdtechForcaVendas.Api.Integration;
using WdtechForcaVendas.Api.Models;
using WdtechForcaVendas.Api.Security;

namespace WdtechForcaVendas.Api.Controllers;

[ApiController]
[Route("api/pedidos")]
[Authorize]
public sealed class PedidosController(
    LocalOperationalDb localDb,
    AnsgReadOnlyRepository ansgRepo,
    INereusIntegrationAdapter nereusAdapter,
    OrderConcurrencyGuard concurrencyGuard) : ControllerBase
{
    private (long IdEmp, long IdVen, bool IsPrivileged, string Username, string Role) GetContext()
    {
        var cfg = localDb.GetErpConfig();
        var idEmp = long.TryParse(User.FindFirstValue("id_emp"), out var e) && e > 0 ? e : cfg.EmpresaId;
        var idVen = long.TryParse(User.FindFirstValue("id_ven"), out var v) ? v : 0;
        var role = User.FindFirstValue(ClaimTypes.Role) ?? "Vendedor";
        var username = User.Identity?.Name ?? "desconhecido";
        return (idEmp, idVen, role is "Admin" or "Gerente", username, role);
    }

    [HttpPost("revalidar")]
    public async Task<ActionResult<OrderRevalidationResultDto>> Revalidar(
        [FromBody] CreateLocalOrderRequest request,
        CancellationToken ct)
    {
        var (idEmp, idVen, isPriv, _, _) = GetContext();
        var approval = !string.IsNullOrWhiteSpace(request.OperationUuid)
            ? localDb.GetValidDiscountApproval(request.OperationUuid, idEmp, idVen)
            : null;
        var result = await ansgRepo.RevalidateOrderAsync(
            idEmp,
            request,
            ct,
            idVenStrictScope: isPriv ? null : idVen,
            verifiedApproval: approval);
        return Ok(result);
    }

    [HttpPost]
    public async Task<ActionResult<object>> CriarOuAtualizar(
        [FromBody] CreateLocalOrderRequest request,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.OperationUuid) || !Guid.TryParse(request.OperationUuid, out _))
            return BadRequest(new { message = "OperationUuid (UUID v4) é obrigatório para idempotência." });

        using var _lock = await concurrencyGuard.AcquireAsync(request.OperationUuid, ct);

        var (idEmp, idVen, isPriv, username, role) = GetContext();
        var approval = localDb.GetValidDiscountApproval(request.OperationUuid, idEmp, idVen);
        var revalidation = await ansgRepo.RevalidateOrderAsync(
            idEmp,
            request,
            ct,
            idVenStrictScope: isPriv ? null : idVen,
            verifiedApproval: approval);
        var (order, wasDuplicate) = localDb.UpsertLocalOrder(request, idEmp, idVen, revalidation);

        // Consome a liberação gerencial ao finalizar o pedido (impede reutilização indevida)
        if (!request.SalvarComoRascunho && !wasDuplicate && approval is not null && revalidation.IsValid)
        {
            localDb.ConsumeDiscountApproval(approval.Id, order.OperationUuid);
        }

        localDb.AddAudit(username, role, idEmp, idVen,
            wasDuplicate ? "ORDER_DUPLICATE_PREVENTED" : "ORDER_SAVED_LOCAL",
            $"pedido:{order.OperationUuid}",
            $"Tipo={order.Tipo}, Status={order.Status}, Total={order.VrTotal:N2}, Cli={order.IdCli}");

        return Ok(new { order, wasDuplicate });
    }

    [HttpGet]
    public ActionResult<IReadOnlyList<LocalOrderDto>> Listar([FromQuery] string? status = null)
    {
        var (idEmp, idVen, isPriv, _, _) = GetContext();
        return Ok(localDb.ListLocalOrders(idEmp, isPriv, idVen, status));
    }

    [HttpPost("{operationUuid}/sincronizar")]
    public async Task<ActionResult<object>> TentarSincronizar(string operationUuid, CancellationToken ct)
    {
        using var _lock = await concurrencyGuard.AcquireAsync(operationUuid, ct);

        var (idEmp, idVen, isPriv, username, role) = GetContext();
        var order = localDb.GetLocalOrder(operationUuid, idEmp, isPriv, idVen);
        if (order is null)
            return NotFound(new { message = "Pedido local não encontrado para o escopo deste vendedor/empresa." });

        if (order.ErpIntegrado || order.Status == "confirmado")
            return Ok(new { order, integrated = true, wasDuplicate = true, message = $"Pedido já enviado ao Nereus ({order.ErpPedidoId ?? order.OperationUuid})." });

        // Verificação prévia de duplicidade no ANSG antes de transmitir
        var existingInErp = await ansgRepo.ConfirmOrderExistsAsync(order.IdEmp, order.OperationUuid, null, ct);
        if (existingInErp.ConfirmedInErp && !string.IsNullOrWhiteSpace(existingInErp.ErpPedidoId))
        {
            var nro = !string.IsNullOrWhiteSpace(existingInErp.NroPedido) ? existingInErp.NroPedido : existingInErp.ErpPedidoId;
            var dupMsg = $"Pedido enviado com sucesso! Nº Nereus: {nro}.";
            localDb.UpdateOrderIntegrationState(order.OperationUuid, "confirmado", nro, dupMsg, erpIntegrado: true, revalidation: order.UltimaRevalidacao);
            var reconciled = localDb.GetLocalOrder(order.OperationUuid, idEmp, isPriv, idVen)!;
            return Ok(new { order = reconciled, integrated = true, duplicateReconciled = true, erpPedidoId = nro, message = dupMsg });
        }

        // Impedir reenvio enquanto aguarda confirmação/reconciliação com o Nereus
        if (order.Status == "resultado_desconhecido")
        {
            return Conflict(new
            {
                order,
                integrated = false,
                code = "RECONCILIATION_REQUIRED",
                message = "Aguardando confirmação do Nereus."
            });
        }

        var approval = localDb.GetValidDiscountApproval(
            order.OperationUuid,
            idEmp,
            order.IdVen,
            allowConsumedForSameOrder: true);
        var revalReq = new CreateLocalOrderRequest(
            order.OperationUuid,
            order.IdCli,
            order.ClienteNome,
            order.Tipo,
            order.IdPgto,
            order.PgtoDescricao,
            order.Parcelas,
            order.Observacoes,
            SalvarComoRascunho: false,
            GerenteAprovador: null,
            MotivoLiberacaoDesconto: null,
            Itens: order.Itens);

        var reval = await ansgRepo.RevalidateOrderAsync(
            idEmp,
            revalReq,
            ct,
            idVenStrictScope: isPriv ? null : idVen,
            verifiedApproval: approval);
        if (!reval.IsValid)
        {
            var errorDetails = reval.Issues
                .Where(i => i.Severity == "ERROR")
                .Select(i => i.Message)
                .ToList();
            var detailedMsg = errorDetails.Count > 0
                ? $"Pedido não enviado: {string.Join(" ", errorDetails)}"
                : "Pedido não enviado: ajuste comercial necessário antes do envio.";
            localDb.UpdateOrderIntegrationState(order.OperationUuid, "rejeitado", null, detailedMsg, false, reval);
            localDb.LogSyncError(order.OperationUuid, "COMMERCIAL_REVALIDATION_FAILED", detailedMsg);
            var rejected = localDb.GetLocalOrder(order.OperationUuid, idEmp, isPriv, idVen)!;
            return UnprocessableEntity(new
            {
                order = rejected,
                integrated = false,
                code = "COMMERCIAL_REVALIDATION_FAILED",
                issues = reval.Issues,
                message = detailedMsg
            });
        }

        // Marca persistente de envio em trânsito (proteção contra duplicidade em reinicialização da API)
        if (!localDb.TryMarkOrderInFlight(order.OperationUuid))
        {
            return Conflict(new
            {
                order,
                integrated = false,
                code = "SYNC_ALREADY_IN_FLIGHT",
                message = "Aguardando confirmação do Nereus."
            });
        }

        NereusIntegrationResult integrationResult;
        try
        {
            // Aciona adaptador Nereus (respeita ERP_WRITE_ENABLED=false e NUNCA simula confirmação)
            integrationResult = await nereusAdapter.SendOrderAsync(order, ct);
        }
        catch
        {
            localDb.UpdateOrderIntegrationState(
                order.OperationUuid,
                "resultado_desconhecido",
                null,
                "Exceção inesperada durante a transmissão. Reconciliação obrigatória antes de reenviar.",
                erpIntegrado: false,
                revalidation: reval);
            throw;
        }

        localDb.RecordIntegrationAttempt(
            order.OperationUuid,
            order.IdEmp,
            order.IdVen,
            integrationResult.AttemptsMade,
            integrationResult.DurationMs,
            integrationResult.HttpStatusCode,
            integrationResult.Outcome,
            integrationResult.Code,
            integrationResult.ErpPedidoId,
            integrationResult.Message);

        if (!integrationResult.Accepted)
        {
            var nextStatus = integrationResult.Outcome switch
            {
                "REJECTED_BUSINESS" => "rejeitado",
                "OUTCOME_UNKNOWN_NO_RETRY" or "TIMEOUT" => "resultado_desconhecido",
                _ => "pendente"
            };

            localDb.UpdateOrderIntegrationState(
                order.OperationUuid,
                nextStatus,
                null,
                integrationResult.Message,
                erpIntegrado: false,
                revalidation: reval);

            localDb.LogSyncError(order.OperationUuid, integrationResult.Code, integrationResult.Message);
            localDb.AddAudit(username, role, idEmp, idVen, "SYNC_BLOCKED_OR_FAILED",
                $"pedido:{order.OperationUuid}", $"{integrationResult.Code}: {integrationResult.Message}");

            var updated = localDb.GetLocalOrder(order.OperationUuid, idEmp, isPriv, idVen)!;
            var statusCode = integrationResult.BlockedBySafetyFlag
                ? StatusCodes.Status423Locked
                : nextStatus == "resultado_desconhecido"
                    ? StatusCodes.Status409Conflict
                    : integrationResult.Outcome == "REJECTED_BUSINESS"
                        ? StatusCodes.Status422UnprocessableEntity
                        : StatusCodes.Status502BadGateway;

            return StatusCode(statusCode, new
            {
                order = updated,
                integrated = false,
                blockedBySafetyFlag = integrationResult.BlockedBySafetyFlag,
                outcome = integrationResult.Outcome,
                code = integrationResult.Code,
                message = integrationResult.Message
            });
        }

        localDb.UpdateOrderIntegrationState(
            order.OperationUuid,
            "confirmado",
            integrationResult.ErpPedidoId,
            integrationResult.Message,
            erpIntegrado: true,
            revalidation: reval);

        localDb.AddAudit(username, role, idEmp, idVen, "ORDER_ERP_CONFIRMED",
            $"pedido:{order.OperationUuid}", $"Confirmado no ERP Nereus com ID={integrationResult.ErpPedidoId}");

        var confirmed = localDb.GetLocalOrder(order.OperationUuid, idEmp, isPriv, idVen)!;
        return Ok(new
        {
            order = confirmed,
            integrated = true,
            duplicateReconciled = integrationResult.DuplicateReconciled,
            erpPedidoId = integrationResult.ErpPedidoId,
            message = integrationResult.Message
        });
    }

    [HttpGet("erp")]
    public async Task<ActionResult<PagedResult<ErpPedidoResumoDto>>> ListarPedidosErp(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        var (idEmp, idVen, isPriv, _, _) = GetContext();
        var result = await ansgRepo.GetPedidosErpAsync(idEmp, isPriv ? null : idVen, page, pageSize, ct);
        return Ok(result);
    }

    [HttpGet("erp/{idPedido}")]
    public async Task<ActionResult<ErpPedidoDetalheDto>> ObterPedidoErpDetalhe(
        string idPedido,
        CancellationToken ct = default)
    {
        var (idEmp, idVen, isPriv, _, _) = GetContext();
        var detail = await ansgRepo.GetPedidoErpDetalheAsync(idEmp, isPriv ? null : idVen, idPedido, ct);
        if (detail is null)
            return NotFound(new { message = "Pedido não encontrado no Nereus para esta empresa/vendedor." });
        return Ok(detail);
    }

    [HttpGet("erros-sincronizacao")]
    public ActionResult<IReadOnlyList<SyncErrorLogDto>> ListarErros([FromQuery] int limit = 50)
    {
        var (idEmp, idVen, isPriv, _, _) = GetContext();
        return Ok(localDb.ListSyncErrors(idEmp, isPriv, idVen, Math.Clamp(limit, 1, 200)));
    }
}
