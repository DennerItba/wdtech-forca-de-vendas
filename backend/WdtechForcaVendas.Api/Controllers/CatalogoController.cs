using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WdtechForcaVendas.Api.Data;
using WdtechForcaVendas.Api.Models;

namespace WdtechForcaVendas.Api.Controllers;

[ApiController]
[Route("api")]
[Authorize]
public sealed class CatalogoController(AnsgReadOnlyRepository ansgRepo, LocalOperationalDb localDb) : ControllerBase
{
    private (long IdEmp, long IdVen, bool IsPrivileged) GetScope()
    {
        var cfg = localDb.GetErpConfig();
        var idEmp = long.TryParse(User.FindFirstValue("id_emp"), out var e) && e > 0 ? e : cfg.EmpresaId;
        var idVen = long.TryParse(User.FindFirstValue("id_ven"), out var v) ? v : 0;
        var role = User.FindFirstValue(ClaimTypes.Role) ?? "Vendedor";
        return (idEmp, idVen, role is "Admin" or "Gerente");
    }

    [HttpGet("contexto-comercial")]
    public async Task<ActionResult<ContextoComercialDto>> GetContextoComercial(CancellationToken ct)
    {
        var (idEmp, idVen, _) = GetScope();
        var nomeFallback = User.FindFirstValue("nome") ?? User.Identity?.Name ?? "Vendedor";
        var role = User.FindFirstValue(ClaimTypes.Role) ?? "Vendedor";
        return Ok(await ansgRepo.GetContextoComercialAsync(idEmp, idVen, nomeFallback, role, ct));
    }

    [HttpGet("categorias")]
    public async Task<ActionResult<IReadOnlyList<CategoriaProdutoDto>>> GetCategorias(CancellationToken ct)
    {
        var (idEmp, _, _) = GetScope();
        return Ok(await ansgRepo.GetCategoriasAsync(idEmp, ct));
    }

    [HttpGet("subgrupos")]
    public async Task<ActionResult<IReadOnlyList<CategoriaProdutoDto>>> GetSubgrupos(
        [FromQuery] long? idPai = null,
        CancellationToken ct = default)
    {
        var (idEmp, _, _) = GetScope();
        return Ok(await ansgRepo.GetSubgruposAsync(idEmp, idPai, ct));
    }

    [HttpGet("clientes/cidades")]
    public async Task<ActionResult<IReadOnlyList<string>>> GetCidadesClientes(CancellationToken ct)
    {
        var (idEmp, idVen, isPriv) = GetScope();
        return Ok(await ansgRepo.GetCidadesClientesAsync(idEmp, isPriv ? null : idVen, ct));
    }

    [HttpGet("dashboard")]
    public async Task<ActionResult<DashboardDto>> GetDashboard(CancellationToken ct)
    {
        var (idEmp, idVen, isPriv) = GetScope();
        var (pending, rejected) = localDb.GetLocalOrderCounts(idEmp, isPriv, idVen);
        var dto = await ansgRepo.GetDashboardAsync(idEmp, isPriv ? null : idVen, pending, rejected, ct);
        return Ok(dto);
    }

    [HttpGet("empresas")]
    public async Task<ActionResult<IReadOnlyList<EmpresaDto>>> GetEmpresas(CancellationToken ct)
    {
        var (idEmp, _, isPriv) = GetScope();
        var all = await ansgRepo.GetEmpresasAsync(ct);
        return Ok(isPriv ? all : all.Where(e => e.IdEmp == idEmp).ToList());
    }

    [HttpGet("vendedores")]
    public async Task<ActionResult<IReadOnlyList<VendedorDto>>> GetVendedores(
        [FromQuery] string? q = null,
        CancellationToken ct = default)
    {
        var (_, idVen, isPriv) = GetScope();
        var all = await ansgRepo.GetVendedoresAsync(ct, q);
        return Ok(isPriv ? all : all.Where(v => v.IdVen == idVen).ToList());
    }

    [HttpGet("clientes")]
    public async Task<ActionResult<PagedResult<ClienteDto>>> SearchClientes(
        [FromQuery] string? q,
        [FromQuery] bool onlyCarteira = false,
        [FromQuery] string? cidade = null,
        [FromQuery] string? sort = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 25,
        CancellationToken ct = default)
    {
        var (idEmp, idVen, isPriv) = GetScope();
        // Segregação obrigatória: Vendedor enxerga EXCLUSIVAMENTE sua própria carteira (id_pes_ven = id_ven)
        var effectiveOnlyCarteira = !isPriv || onlyCarteira;
        var effectiveVenFilter = effectiveOnlyCarteira ? idVen : (long?)null;
        var result = await ansgRepo.SearchClientesAsync(idEmp, effectiveVenFilter, q, effectiveOnlyCarteira, page, pageSize, ct, cidade, sort);
        return Ok(result);
    }

    [HttpGet("clientes/{idCli:long}/historico")]
    public async Task<ActionResult<IReadOnlyList<ClienteHistoricoPedidoDto>>> GetClienteHistorico(
        long idCli,
        [FromQuery] int limit = 15,
        CancellationToken ct = default)
    {
        var (idEmp, idVen, isPriv) = GetScope();
        if (!isPriv)
        {
            var pertence = await ansgRepo.ClientePertenceCarteiraAsync(idEmp, idCli, idVen, ct);
            if (!pertence)
            {
                localDb.AddAudit(
                    User.Identity?.Name ?? "vendedor",
                    User.FindFirstValue(ClaimTypes.Role) ?? "Vendedor",
                    idEmp, idVen,
                    "UNAUTHORIZED_CLIENT_HISTORY_ACCESS",
                    $"cliente:{idCli}",
                    "Tentativa de acesso ao histórico de cliente fora da carteira do vendedor.");
                return Forbid();
            }
        }
        return Ok(await ansgRepo.GetClienteHistoricoAsync(idEmp, idCli, limit, ct));
    }

    [HttpGet("produtos")]
    public async Task<ActionResult<PagedResult<ProdutoDto>>> SearchProdutos(
        [FromQuery] string? q,
        [FromQuery] string? ean,
        [FromQuery] bool onlyPromocao = false,
        [FromQuery] bool onlyEmEstoque = false,
        [FromQuery] long? idCategoria = null,
        [FromQuery] long? idSubgrupo = null,
        [FromQuery] string? sort = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 24,
        CancellationToken ct = default)
    {
        var (idEmp, _, _) = GetScope();
        var result = await ansgRepo.SearchProdutosAsync(idEmp, q, ean, onlyPromocao, onlyEmEstoque, page, pageSize, ct, idCategoria, idSubgrupo, sort);
        return Ok(result);
    }

    [HttpGet("pagamentos")]
    public async Task<ActionResult<IReadOnlyList<FormaPagamentoDto>>> GetPagamentos(
        [FromQuery] long? idPdv = null,
        CancellationToken ct = default)
    {
        var effectivePdv = idPdv ?? localDb.GetErpConfig().EstacaoId;
        return Ok(await ansgRepo.GetFormasPagamentoAsync(ct, effectivePdv));
    }

    [HttpGet("saldo-flex")]
    public async Task<ActionResult<SaldoFlexStatusDto>> GetSaldoFlex(CancellationToken ct = default)
    {
        var (idEmp, _, _) = GetScope();
        return Ok(await ansgRepo.GetSaldoFlexStatusAsync(idEmp, ct));
    }
}
