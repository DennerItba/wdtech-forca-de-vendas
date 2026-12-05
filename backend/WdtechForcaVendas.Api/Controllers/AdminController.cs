using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WdtechForcaVendas.Api.Configuration;
using WdtechForcaVendas.Api.Data;
using WdtechForcaVendas.Api.Models;

namespace WdtechForcaVendas.Api.Controllers;

[ApiController]
[Route("api/admin")]
[Authorize(Roles = "Admin,Gerente")]
public sealed class AdminController(
    LocalOperationalDb localDb,
    AnsgReadOnlyRepository ansgRepo,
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
}
