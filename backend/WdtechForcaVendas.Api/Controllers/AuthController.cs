using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WdtechForcaVendas.Api.Data;
using WdtechForcaVendas.Api.Models;
using WdtechForcaVendas.Api.Security;

namespace WdtechForcaVendas.Api.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class AuthController(
    LocalOperationalDb localDb,
    JwtTokenService jwtService,
    LoginRateLimiter rateLimiter,
    AnsgReadOnlyRepository? ansgRepo = null) : ControllerBase
{
    private string GetClientIp()
        => HttpContext.Connection.RemoteIpAddress?.ToString() ?? "local";

    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<ActionResult<LoginResponse>> Login([FromBody] LoginRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Username) || string.IsNullOrWhiteSpace(request.Password))
            return BadRequest(new { message = "Usuário e senha são obrigatórios." });

        var rateKey = $"login:{GetClientIp()}:{request.Username.Trim().ToLowerInvariant()}";
        var (allowed, retryAfter) = rateLimiter.Check(rateKey);
        if (!allowed)
        {
            Response.Headers.RetryAfter = retryAfter.ToString();
            localDb.AddAudit(request.Username, "Anonymous", 0, 0, "LOGIN_RATE_LIMITED", "auth",
                $"Bloqueio temporário por excesso de tentativas ({retryAfter}s restantes).");
            return StatusCode(StatusCodes.Status429TooManyRequests, new
            {
                message = $"Muitas tentativas de login inválidas. Aguarde {retryAfter} segundos antes de tentar novamente.",
                retryAfterSeconds = retryAfter
            });
        }

        var user = localDb.FindUserByUsername(request.Username);
        if (user is null || !CredentialProtector.VerifyPassword(request.Password, user.PasswordHash))
        {
            var (lockedNow, lockSeconds) = rateLimiter.RecordFailure(rateKey);
            localDb.AddAudit(request.Username, "Anonymous", 0, 0, "LOGIN_FAILED", "auth",
                lockedNow ? $"Credenciais inválidas (conta/IP bloqueado por {lockSeconds}s)" : "Credenciais inválidas");
            return Unauthorized(new { message = "Usuário ou senha inválidos." });
        }

        var isPrivileged = user.Role is "Admin" or "Gerente";
        var effectiveNome = user.Nome;
        if (!isPrivileged && ansgRepo is not null)
        {
            var (checkedErp, isActiveSeller, activeSellerName) = await ansgRepo.ValidateActiveSellerAsync(user.IdVen, ct);
            if (user.IdVen <= 0 || (checkedErp && !isActiveSeller))
            {
                localDb.AddAudit(user.Username, user.Role, user.IdEmp, user.IdVen, "LOGIN_INACTIVE_SELLER", "auth",
                    "Login bloqueado: vendedor inativo ou sem vínculo ativo no Nereus (ID_TIPO_SITUACAO = 4).");
                return StatusCode(StatusCodes.Status403Forbidden, new
                {
                    message = "Vendedor inativo ou sem vínculo ativo no Nereus. Contate o administrador."
                });
            }
            if (checkedErp && isActiveSeller && !string.IsNullOrWhiteSpace(activeSellerName))
                effectiveNome = activeSellerName;
        }

        rateLimiter.Reset(rateKey);
        var effectiveUser = effectiveNome == user.Nome ? user : user with { Nome = effectiveNome };
        var (token, expiresAt) = jwtService.GenerateToken(effectiveUser);
        localDb.AddAudit(user.Username, user.Role, user.IdEmp, user.IdVen, "LOGIN_SUCCESS", "auth", "Sessão iniciada");

        return Ok(new LoginResponse(
            token,
            expiresAt,
            new UserProfileDto(user.Id, user.Username, effectiveNome, user.Role, user.IdVen, user.IdEmp)));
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

        var rateKey = $"override:{GetClientIp()}:{req.Username.Trim().ToLowerInvariant()}";
        var (allowed, retryAfter) = rateLimiter.Check(rateKey);
        if (!allowed)
        {
            Response.Headers.RetryAfter = retryAfter.ToString();
            return StatusCode(StatusCodes.Status429TooManyRequests, new
            {
                message = $"Muitas tentativas inválidas de liberação gerencial. Aguarde {retryAfter} segundos.",
                retryAfterSeconds = retryAfter
            });
        }

        var manager = localDb.FindUserByUsername(req.Username);
        if (manager is null
            || !CredentialProtector.VerifyPassword(req.Password, manager.PasswordHash)
            || manager.Role is not ("Admin" or "Gerente"))
        {
            rateLimiter.RecordFailure(rateKey);
            return Unauthorized(new { message = "Credenciais gerenciais inválidas para liberação de desconto." });
        }

        rateLimiter.Reset(rateKey);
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
