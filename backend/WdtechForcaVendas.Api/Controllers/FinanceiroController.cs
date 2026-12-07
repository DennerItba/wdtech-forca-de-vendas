using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WdtechForcaVendas.Api.Data;
using WdtechForcaVendas.Api.Models;

namespace WdtechForcaVendas.Api.Controllers;

[ApiController]
[Route("api/financeiro")]
[Authorize]
public sealed class FinanceiroController(
    LocalOperationalDb localDb,
    AnsgReadOnlyRepository ansgRepo) : ControllerBase
{
    private (long IdEmp, long IdVen, bool IsPrivileged) GetContext()
    {
        var cfg = localDb.GetErpConfig();
        var idEmp = long.TryParse(User.FindFirstValue("id_emp"), out var e) && e > 0 ? e : cfg.EmpresaId;
        var idVen = long.TryParse(User.FindFirstValue("id_ven"), out var v) ? v : 0;
        var role = User.FindFirstValue(ClaimTypes.Role) ?? "Vendedor";
        return (idEmp, idVen, role is "Admin" or "Gerente");
    }

    [HttpGet("carteira")]
    public async Task<ActionResult<ResumoFinanceiroCarteiraDto>> Carteira(
        [FromQuery] string? q = null,
        [FromQuery] string? situacao = null,
        [FromQuery] int limit = 100,
        CancellationToken ct = default)
    {
        var (idEmp, idVen, isPriv) = GetContext();
        var res = await ansgRepo.GetFinanceiroCarteiraAsync(
            idEmp,
            isPriv ? null : idVen,
            idCliFilter: null,
            search: q,
            statusFilter: situacao,
            limit: limit,
            ct: ct);
        return Ok(res);
    }

    [HttpGet("cliente/{idCli:long}")]
    public async Task<ActionResult<ResumoFinanceiroCarteiraDto>> PorCliente(
        long idCli,
        CancellationToken ct = default)
    {
        var (idEmp, idVen, isPriv) = GetContext();
        var res = await ansgRepo.GetFinanceiroCarteiraAsync(
            idEmp,
            isPriv ? null : idVen,
            idCliFilter: idCli,
            search: null,
            statusFilter: null,
            limit: 100,
            ct: ct);
        return Ok(res);
    }

    [HttpGet("documentos-pedido/{idPedido}")]
    public async Task<ActionResult<IReadOnlyList<DocumentoFiscalPedidoDto>>> DocumentosPedido(
        string idPedido,
        CancellationToken ct = default)
    {
        var (idEmp, _, _) = GetContext();
        var docs = await ansgRepo.GetDocumentosFiscaisPedidoAsync(idEmp, idPedido, ct);
        return Ok(docs);
    }
}
