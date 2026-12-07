using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WdtechForcaVendas.Api.Data;
using WdtechForcaVendas.Api.Models;

namespace WdtechForcaVendas.Api.Controllers;

[ApiController]
[Route("api/visitas")]
[Authorize]
public sealed class VisitasController(LocalOperationalDb localDb) : ControllerBase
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

    [HttpGet]
    public ActionResult<IReadOnlyList<VisitaComercialDto>> Listar(
        [FromQuery] long? idCli = null,
        [FromQuery] string? status = null,
        [FromQuery] int limit = 100)
    {
        var (idEmp, idVen, isPriv, _, _) = GetContext();
        return Ok(localDb.ListVisitas(idEmp, isPriv, idVen, idCli, status, limit));
    }

    [HttpPost]
    public ActionResult<VisitaComercialDto> Criar([FromBody] CreateVisitaRequest request)
    {
        if (request.IdCli <= 0 || string.IsNullOrWhiteSpace(request.ClienteNome))
            return BadRequest(new { message = "Selecione um cliente válido para registrar a visita." });

        var (idEmp, idVen, _, username, role) = GetContext();
        var created = localDb.CreateVisita(idEmp, idVen, request);
        localDb.AddAudit(username, role, idEmp, idVen, "VISIT_CREATED", $"visita:{created.Id}", $"Cliente={created.IdCli}");
        return Ok(created);
    }

    [HttpPost("{id:long}/checkin")]
    public ActionResult<VisitaComercialDto> CheckIn(long id, [FromBody] CheckInOutVisitaRequest request)
    {
        var (idEmp, idVen, isPriv, username, role) = GetContext();
        var updated = localDb.CheckInVisita(id, idEmp, isPriv, idVen, request);
        if (updated is null)
            return NotFound(new { message = "Visita comercial não encontrada." });
        localDb.AddAudit(username, role, idEmp, idVen, "VISIT_CHECKIN", $"visita:{id}", $"GPS={(request.Latitude.HasValue ? "SIM" : "NAO")}");
        return Ok(updated);
    }

    [HttpPost("{id:long}/checkout")]
    public ActionResult<VisitaComercialDto> CheckOut(long id, [FromBody] CheckInOutVisitaRequest request)
    {
        var (idEmp, idVen, isPriv, username, role) = GetContext();
        var updated = localDb.CheckOutVisita(id, idEmp, isPriv, idVen, request);
        if (updated is null)
            return NotFound(new { message = "Visita comercial não encontrada." });
        localDb.AddAudit(username, role, idEmp, idVen, "VISIT_CHECKOUT", $"visita:{id}", $"Pedido={request.PedidoUuid ?? "nenhum"}");
        return Ok(updated);
    }
}
