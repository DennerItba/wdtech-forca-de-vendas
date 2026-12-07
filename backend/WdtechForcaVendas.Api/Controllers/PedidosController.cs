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

    private static (long EffectiveVen, bool UnauthorizedSellerOverride) ResolveOrderSeller(
        CreateLocalOrderRequest request,
        long userIdVen,
        bool isPrivileged)
    {
        if (!isPrivileged && request.IdVen.HasValue && request.IdVen.Value > 0 && request.IdVen.Value != userIdVen)
            return (0, true);

        var effectiveVen = isPrivileged
            ? (request.IdVen.HasValue && request.IdVen.Value > 0 ? request.IdVen.Value : userIdVen)
            : userIdVen;

        return (effectiveVen, false);
    }

    [HttpPost("revalidar")]
    public async Task<ActionResult<OrderRevalidationResultDto>> Revalidar(
        [FromBody] CreateLocalOrderRequest request,
        CancellationToken ct)
    {
        var (idEmp, idVen, isPriv, _, _) = GetContext();
        var (effectiveVen, unauthorizedOverride) = ResolveOrderSeller(request, idVen, isPriv);
        if (unauthorizedOverride)
            return Forbid();

        // Operador (ID_OPE) resolvido exclusivamente no backend — nunca aceita valor arbitrário do frontend
        var effectiveOpe = await ansgRepo.ResolveActiveOperatorIdAsync(idVen, effectiveVen, ct);

        var approval = !string.IsNullOrWhiteSpace(request.OperationUuid)
            ? localDb.GetValidDiscountApproval(request.OperationUuid, idEmp, effectiveVen)
            : null;
        var result = await ansgRepo.RevalidateOrderAsync(
            idEmp,
            request,
            ct,
            idVenStrictScope: isPriv ? null : idVen,
            verifiedApproval: approval,
            idVenOrder: effectiveVen,
            idOpeOrder: effectiveOpe);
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
        var (effectiveVen, unauthorizedOverride) = ResolveOrderSeller(request, idVen, isPriv);
        if (unauthorizedOverride)
            return Forbid();

        // Operador (ID_OPE) resolvido exclusivamente no backend — nunca aceita valor arbitrário do frontend
        var effectiveOpe = await ansgRepo.ResolveActiveOperatorIdAsync(idVen, effectiveVen, ct);

        var approval = localDb.GetValidDiscountApproval(request.OperationUuid, idEmp, effectiveVen);
        var revalidation = await ansgRepo.RevalidateOrderAsync(
            idEmp,
            request,
            ct,
            idVenStrictScope: isPriv ? null : idVen,
            verifiedApproval: approval,
            idVenOrder: effectiveVen,
            idOpeOrder: effectiveOpe);
        var (order, wasDuplicate) = localDb.UpsertLocalOrder(request, idEmp, effectiveVen, revalidation, effectiveOpe);

        // Consome a liberação gerencial ao finalizar o pedido (impede reutilização indevida)
        if (!request.SalvarComoRascunho && !wasDuplicate && approval is not null && revalidation.IsValid)
        {
            localDb.ConsumeDiscountApproval(approval.Id, order.OperationUuid);
        }

        localDb.AddAudit(username, role, idEmp, effectiveVen,
            wasDuplicate ? "ORDER_DUPLICATE_PREVENTED" : "ORDER_SAVED_LOCAL",
            $"pedido:{order.OperationUuid}",
            $"Tipo={order.Tipo}, Status={order.Status}, Total={order.VrTotal:N2}, Cli={order.IdCli}, Ven={effectiveVen}, Ope={effectiveOpe}");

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
        var expectedTipo = DataSnapProtocolMapper.TryResolveNativeOrderType(order.Tipo, out var resolvedTipo, out _)
            ? resolvedTipo
            : null;
        var existingInErp = await ansgRepo.ConfirmOrderExistsAsync(
            order.IdEmp, order.OperationUuid, null, ct,
            expectedNativeTipo: expectedTipo, expectedIdVen: order.IdVen, expectedIdOpe: order.IdOpe);
        if (!string.IsNullOrWhiteSpace(existingInErp.ErpPedidoId)
            && (!existingInErp.TipoCompativel || !existingInErp.VendedorCompativel || !existingInErp.OperadorCompativel))
        {
            var (code, mismatchMsg) = !existingInErp.TipoCompativel
                ? ("ERP_ORDER_TYPE_MISMATCH", $"Modalidade divergente no Nereus: esperado {expectedTipo}, gravado {existingInErp.ErpTipo ?? "desconhecido"}. Retransmissão bloqueada para evitar duplicidade.")
                : !existingInErp.VendedorCompativel
                    ? ("ERP_SELLER_MISMATCH", $"Vendedor divergente no Nereus: esperado #{order.IdVen}, gravado #{existingInErp.IdVen ?? 0}. Retransmissão bloqueada para evitar duplicidade.")
                    : ("ERP_OPERATOR_MISMATCH", $"Operador divergente no Nereus: esperado #{order.IdOpe ?? order.IdVen}, gravado #{existingInErp.IdOpe ?? 0}. Retransmissão bloqueada para evitar duplicidade.");
            localDb.UpdateOrderIntegrationState(order.OperationUuid, "resultado_desconhecido", existingInErp.ErpPedidoId, mismatchMsg, erpIntegrado: false, revalidation: order.UltimaRevalidacao);
            var mismatchOrder = localDb.GetLocalOrder(order.OperationUuid, idEmp, isPriv, idVen)!;
            return Conflict(new { order = mismatchOrder, integrated = false, code, message = mismatchMsg });
        }
        if (existingInErp.PendenciaFinanceira && !string.IsNullOrWhiteSpace(existingInErp.ErpPedidoId))
        {
            var pendMsg = "Pedido localizado no Nereus sem pagamento registrado (pendência financeira). Retransmissão bloqueada para evitar duplicidade.";
            localDb.UpdateOrderIntegrationState(order.OperationUuid, "resultado_desconhecido", existingInErp.ErpPedidoId, pendMsg, erpIntegrado: false, revalidation: order.UltimaRevalidacao);
            var pendOrder = localDb.GetLocalOrder(order.OperationUuid, idEmp, isPriv, idVen)!;
            return Conflict(new { order = pendOrder, integrated = false, code = "ERP_FINANCIAL_PENDING", message = pendMsg });
        }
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
            Itens: order.Itens,
            Pagamentos: order.Pagamentos,
            IdVen: order.IdVen,
            IdOpe: order.IdOpe);

        var resolvedOpeSync = await ansgRepo.ResolveActiveOperatorIdAsync(idVen, order.IdVen, ct);
        var reval = await ansgRepo.RevalidateOrderAsync(
            idEmp,
            revalReq,
            ct,
            idVenStrictScope: isPriv ? null : idVen,
            verifiedApproval: approval,
            idVenOrder: order.IdVen,
            idOpeOrder: resolvedOpeSync);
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
                integrationResult.ReservedNroPedido ?? integrationResult.ErpPedidoId,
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

    /// <summary>
    /// Consulta efetivamente no Nereus (somente leitura, SEM retransmitir) se um pedido local já foi gravado.
    /// Atualiza o status local para "confirmado" (com o número real nro_pedido) caso exista no ANSG,
    /// ou libera "resultado_desconhecido" para diagnóstico/reenvio caso confirmado ausente no ANSG.
    /// </summary>
    [HttpPost("{operationUuid}/consultar-nereus")]
    public async Task<ActionResult<object>> ConsultarNoNereus(string operationUuid, CancellationToken ct)
    {
        using var _lock = await concurrencyGuard.AcquireAsync(operationUuid, ct);
        var (idEmp, idVen, isPriv, username, role) = GetContext();
        var order = localDb.GetLocalOrder(operationUuid, idEmp, isPriv, idVen);
        if (order is null)
            return NotFound(new { message = "Pedido local não encontrado." });

        var expectedTipo = DataSnapProtocolMapper.TryResolveNativeOrderType(order.Tipo, out var resolvedTipo, out _)
            ? resolvedTipo
            : null;
        var confirm = await ansgRepo.ConfirmOrderExistsAsync(
            order.IdEmp, order.OperationUuid, order.ErpPedidoId, ct,
            expectedNativeTipo: expectedTipo, expectedIdVen: order.IdVen, expectedIdOpe: order.IdOpe);
        if (!string.IsNullOrWhiteSpace(confirm.ErpPedidoId)
            && (!confirm.TipoCompativel || !confirm.VendedorCompativel || !confirm.OperadorCompativel))
        {
            var (code, mismatchMsg) = !confirm.TipoCompativel
                ? ("ERP_ORDER_TYPE_MISMATCH", $"Pedido localizado no Nereus com modalidade divergente: esperado {expectedTipo}, gravado {confirm.ErpTipo ?? "desconhecido"}. Não marcado como integrado.")
                : !confirm.VendedorCompativel
                    ? ("ERP_SELLER_MISMATCH", $"Pedido localizado no Nereus com vendedor divergente: esperado #{order.IdVen}, gravado #{confirm.IdVen ?? 0}. Não marcado como integrado.")
                    : ("ERP_OPERATOR_MISMATCH", $"Pedido localizado no Nereus com operador divergente: esperado #{order.IdOpe ?? order.IdVen}, gravado #{confirm.IdOpe ?? 0}. Não marcado como integrado.");
            localDb.UpdateOrderIntegrationState(order.OperationUuid, "resultado_desconhecido", confirm.ErpPedidoId, mismatchMsg, erpIntegrado: false, revalidation: order.UltimaRevalidacao);
            var updatedMismatch = localDb.GetLocalOrder(order.OperationUuid, idEmp, isPriv, idVen)!;
            return Ok(new { found = true, order = updatedMismatch, code, message = mismatchMsg });
        }
        if (confirm.ConfirmedInErp && !string.IsNullOrWhiteSpace(confirm.ErpPedidoId))
        {
            var nroReal = !string.IsNullOrWhiteSpace(confirm.NroPedido) ? confirm.NroPedido : confirm.ErpPedidoId;
            var msg = $"Pedido enviado com sucesso! Nº Nereus: {nroReal}.";
            localDb.UpdateOrderIntegrationState(order.OperationUuid, "confirmado", nroReal, msg, erpIntegrado: true, revalidation: order.UltimaRevalidacao);
            localDb.AddAudit(username, role, idEmp, idVen, "ORDER_CONFIRMED_BY_LOOKUP", $"pedido:{order.OperationUuid}", $"Confirmado no ANSG: id={confirm.ErpPedidoId}, nro={nroReal}, status={confirm.ErpStatus}");
            var updated = localDb.GetLocalOrder(order.OperationUuid, idEmp, isPriv, idVen)!;
            return Ok(new { found = true, order = updated, nroPedido = nroReal, erpStatus = confirm.ErpStatus, message = msg });
        }

        // Não encontrado no ANSG: se estava travado em resultado_desconhecido, libera para pendente com diagnóstico
        // Preserva o número oficial eventualmente reservado (se houver) para reaproveitamento idempotente no reenvio.
        if (order.Status == "resultado_desconhecido")
        {
            var diagMsg = "Pedido não localizado no Nereus. Liberado para reenvio mantendo a mesma identificação.";
            var reservedNro = DataSnapProtocolMapper.IsValidCommercialNumber(order.ErpPedidoId) && !Guid.TryParse(order.ErpPedidoId, out _)
                ? order.ErpPedidoId
                : null;
            localDb.UpdateOrderIntegrationState(order.OperationUuid, "pendente", reservedNro, diagMsg, erpIntegrado: false, revalidation: order.UltimaRevalidacao);
            localDb.AddAudit(username, role, idEmp, idVen, "ORDER_NOT_FOUND_RELEASED", $"pedido:{order.OperationUuid}", diagMsg);
            var released = localDb.GetLocalOrder(order.OperationUuid, idEmp, isPriv, idVen)!;
            return Ok(new { found = false, releasedForRetry = true, order = released, message = diagMsg });
        }

        return Ok(new
        {
            found = false,
            releasedForRetry = false,
            order,
            message = "Pedido ainda não localizado no Nereus (vnd_pedido)."
        });
    }

    /// <summary>
    /// Consulta automaticamente (somente leitura, SEM retransmitir) todos os pedidos pendentes/aguardando confirmação no ANSG.
    /// </summary>
    [HttpPost("consultar-pendentes-nereus")]
    public async Task<ActionResult<object>> ConsultarPendentesNoNereus(CancellationToken ct)
    {
        var (idEmp, idVen, isPriv, username, role) = GetContext();
        var orders = localDb.ListLocalOrders(idEmp, isPriv, idVen, null)
            .Where(o => !o.ErpIntegrado && (o.Status == "pendente" || o.Status == "resultado_desconhecido"))
            .ToList();

        int confirmedCount = 0;
        foreach (var order in orders)
        {
            var expectedTipo = DataSnapProtocolMapper.TryResolveNativeOrderType(order.Tipo, out var resolvedTipo, out _)
                ? resolvedTipo
                : null;
            var confirm = await ansgRepo.ConfirmOrderExistsAsync(
                order.IdEmp, order.OperationUuid, order.ErpPedidoId, ct,
                expectedNativeTipo: expectedTipo, expectedIdVen: order.IdVen, expectedIdOpe: order.IdOpe);
            if (confirm.ConfirmedInErp && !string.IsNullOrWhiteSpace(confirm.ErpPedidoId))
            {
                var nroReal = !string.IsNullOrWhiteSpace(confirm.NroPedido) ? confirm.NroPedido : confirm.ErpPedidoId;
                var msg = $"Pedido enviado com sucesso! Nº Nereus: {nroReal}.";
                localDb.UpdateOrderIntegrationState(order.OperationUuid, "confirmado", nroReal, msg, erpIntegrado: true, revalidation: order.UltimaRevalidacao);
                localDb.AddAudit(username, role, idEmp, idVen, "ORDER_AUTO_CONFIRMED_LOOKUP", $"pedido:{order.OperationUuid}", $"Confirmado automaticamente no ANSG: nro={nroReal}");
                confirmedCount++;
            }
        }

        return Ok(new { checkedCount = orders.Count, confirmedCount });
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
