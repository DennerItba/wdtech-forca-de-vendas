using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WdtechForcaVendas.Api.Data;
using WdtechForcaVendas.Api.Models;

namespace WdtechForcaVendas.Api.Controllers;

[ApiController]
[Route("api/clientes")]
[Authorize]
public sealed class ClientesController(
    AnsgClienteMaintenanceService clienteService,
    LocalOperationalDb localDb) : ControllerBase
{
    private (long IdEmp, long IdVen, string Username, string Role, ClientePermissoesDto Perms) GetUserContext()
    {
        var cfg = localDb.GetErpConfig();
        var idEmp = long.TryParse(User.FindFirstValue("id_emp"), out var e) && e > 0 ? e : cfg.EmpresaId;
        var idVen = long.TryParse(User.FindFirstValue("id_ven"), out var v) ? v : 0;
        var role = User.FindFirstValue(ClaimTypes.Role) ?? "Vendedor";
        var username = User.Identity?.Name ?? "usuario";
        var perms = AnsgClienteMaintenanceService.ResolvePermissions(role);
        return (idEmp, idVen, username, role, perms);
    }

    [HttpGet("permissoes")]
    public ActionResult<ClientePermissoesDto> GetPermissoes()
    {
        var (_, _, _, _, perms) = GetUserContext();
        return Ok(perms);
    }

    [HttpGet("municipios")]
    public async Task<ActionResult<IReadOnlyList<MunicipioOptionDto>>> SearchMunicipios(
        [FromQuery] string? q = null,
        [FromQuery] string? uf = null,
        CancellationToken ct = default)
        => Ok(await clienteService.SearchMunicipiosAsync(q, uf, ct));

    [HttpGet("{idPes:long}/cadastro")]
    public async Task<ActionResult<ClienteCadastroDto>> GetCadastro(long idPes, CancellationToken ct)
    {
        var (_, _, _, _, perms) = GetUserContext();
        if (!perms.PodeConsultar)
            return Forbid();

        var dto = await clienteService.GetClienteCadastroAsync(idPes, ct);
        if (dto is null)
            return NotFound(new { message = $"Cadastro #{idPes} não encontrado no Nereus." });

        return Ok(dto);
    }

    [HttpPost]
    public async Task<ActionResult<ClienteMaintenanceResultDto>> CriarCliente(
        [FromBody] UpsertClienteRequest request,
        CancellationToken ct)
    {
        var (idEmp, idVen, username, role, perms) = GetUserContext();
        if (!perms.PodeCadastrar)
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Seu perfil não possui permissão para cadastrar novos clientes." });

        try
        {
            var res = await clienteService.CriarClienteAsync(request, username, role, idEmp, idVen, ct);
            return Ok(res);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return StatusCode(StatusCodes.Status502BadGateway, new { message = ex.Message });
        }
    }

    [HttpPut("{idPes:long}")]
    public async Task<ActionResult<ClienteMaintenanceResultDto>> AtualizarCliente(
        long idPes,
        [FromBody] UpsertClienteRequest request,
        CancellationToken ct)
    {
        var (idEmp, idVen, username, role, perms) = GetUserContext();
        if (!perms.PodeEditar)
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Seu perfil não possui permissão para editar clientes." });

        try
        {
            var res = await clienteService.AtualizarClienteAsync(
                idPes,
                request,
                perms.PodeAlterarClassificacao,
                username,
                role,
                idEmp,
                idVen,
                ct);
            return Ok(res);
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
        catch (UnauthorizedAccessException ex)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { message = ex.Message });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }
}
