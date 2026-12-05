using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WdtechForcaVendas.Api.Data;
using WdtechForcaVendas.Api.Models;
using WdtechForcaVendas.Api.Security;

namespace WdtechForcaVendas.Api.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class AuthController(LocalOperationalDb localDb, JwtTokenService jwtService) : ControllerBase
{
    [HttpPost("login")]
    [AllowAnonymous]
    public ActionResult<LoginResponse> Login([FromBody] LoginRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Username) || string.IsNullOrWhiteSpace(request.Password))
            return BadRequest(new { message = "Usuário e senha são obrigatórios." });

        var user = localDb.FindUserByUsername(request.Username);
        if (user is null || !CredentialProtector.VerifyPassword(request.Password, user.PasswordHash))
        {
            localDb.AddAudit(request.Username, "Anonymous", 0, 0, "LOGIN_FAILED", "auth", "Credenciais inválidas");
            return Unauthorized(new { message = "Usuário ou senha inválidos." });
        }

        var (token, expiresAt) = jwtService.GenerateToken(user);
        localDb.AddAudit(user.Username, user.Role, user.IdEmp, user.IdVen, "LOGIN_SUCCESS", "auth", "Sessão iniciada");

        return Ok(new LoginResponse(
            token,
            expiresAt,
            new UserProfileDto(user.Id, user.Username, user.Nome, user.Role, user.IdVen, user.IdEmp)));
    }

    [HttpGet("me")]
    [Authorize]
    public ActionResult<UserProfileDto> Me()
    {
        return Ok(new UserProfileDto(
            long.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub") ?? "0"),
            User.Identity?.Name ?? string.Empty,
            User.FindFirstValue("nome") ?? string.Empty,
            User.FindFirstValue(ClaimTypes.Role) ?? "Vendedor",
            long.Parse(User.FindFirstValue("id_ven") ?? "0"),
            long.Parse(User.FindFirstValue("id_emp") ?? "1")));
    }

    public sealed record ManagerOverrideRequest(
        string Username,
        string Password,
        string Motivo,
        string OperationUuid,
        decimal MaxDiscountPct);

    [HttpPost("liberar-desconto")]
    [Authorize]
    public ActionResult<object> AuthorizeDiscountOverride([FromBody] ManagerOverrideRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.OperationUuid) || !Guid.TryParse(req.OperationUuid, out _))
            return BadRequest(new { message = "OperationUuid (UUID v4) do pedido é obrigatório para vincular a liberação gerencial." });

        if (req.MaxDiscountPct <= 0 || req.MaxDiscountPct > 99)
            return BadRequest(new { message = "Percentual máximo de desconto inválido." });

        var manager = localDb.FindUserByUsername(req.Username);
        if (manager is null
            || !CredentialProtector.VerifyPassword(req.Password, manager.PasswordHash)
            || manager.Role is not ("Admin" or "Gerente"))
        {
            return Unauthorized(new { message = "Credenciais gerenciais inválidas para liberação de desconto." });
        }

        var requester = User.Identity?.Name ?? "desconhecido";
        var idEmp = long.Parse(User.FindFirstValue("id_emp") ?? "1");
        var idVen = long.Parse(User.FindFirstValue("id_ven") ?? "0");

        var approval = localDb.SaveDiscountApproval(
            req.OperationUuid,
            idEmp,
            idVen,
            manager.Username,
            manager.Nome,
            req.MaxDiscountPct,
            string.IsNullOrWhiteSpace(req.Motivo) ? "Liberação comercial" : req.Motivo);

        localDb.AddAudit(manager.Username, manager.Role, idEmp, idVen, "DISCOUNT_OVERRIDE_BOUND",
            $"pedido:{approval.OperationUuid}",
            $"Liberação #{approval.Id} (até {approval.MaxApprovedDiscountPct:N2}%) concedida para {requester}. Motivo: {approval.Reason}");

        return Ok(new
        {
            approved = true,
            approvalId = approval.Id,
            operationUuid = approval.OperationUuid,
            maxApprovedDiscountPct = approval.MaxApprovedDiscountPct,
            approvedBy = manager.Nome,
            approvedUsername = manager.Username,
            expiresAtUtc = approval.ExpiresAtUtc
        });
    }
}
