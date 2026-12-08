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
        if (!isPrivileged)
        {
            if (ansgRepo is null)
                return StatusCode(503, new { message = "Não foi possível validar o vendedor no Nereus. Tente novamente." });
            var (checkedErp, isActiveSeller, activeSellerName) = await ansgRepo.ValidateActiveSellerAsync(user.IdVen, ct);
            if (!checkedErp)
                return StatusCode(503, new { message = "Nereus indisponível para validar seu acesso. Tente novamente." });
            if (user.IdVen <= 0 || !isActiveSeller)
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

    public sealed record ChangeCredentialsRequest(long? UserId, string CurrentPassword, string Username, string? NewPassword);

    [HttpGet("usuarios")]
    [Authorize(Roles = "Admin")]
    public ActionResult<IReadOnlyList<UserProfileDto>> ListUsers() => Ok(localDb.ListActiveUsers());

    public sealed record CreateSellerUserRequest(long IdVen, string Username, string Password, string CurrentPassword);

    [HttpPost("usuarios")]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<object>> CreateSellerUser([FromBody] CreateSellerUserRequest request, CancellationToken ct)
    {
        if (!long.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub"), out var id))
            return Forbid();
        var actor = localDb.FindActiveUserById(id);
        if (actor is null || actor.Role != "Admin") return Forbid();
        var username = request.Username?.Trim() ?? "";
        if (!System.Text.RegularExpressions.Regex.IsMatch(username, @"\A[a-zA-Z0-9][a-zA-Z0-9._@-]{2,63}\z") ||
            string.IsNullOrWhiteSpace(request.Password) || request.Password.Length < 12 || request.Password.Length > 128 ||
            request.Password.Equals(username, StringComparison.OrdinalIgnoreCase))
            return BadRequest(new { message = "Informe um usuário válido e uma senha de 12 a 128 caracteres, diferente do usuário." });
        if (string.IsNullOrEmpty(request.CurrentPassword) || request.CurrentPassword.Length > 512)
            return BadRequest(new { message = "Informe a sua senha atual." });
        var rateKey = $"credentials:{actor.Id}";
        var (allowed, retryAfter) = rateLimiter.Check(rateKey);
        if (!allowed)
        {
            Response.Headers.RetryAfter = retryAfter.ToString();
            return StatusCode(429, new { message = "Muitas tentativas. Tente novamente mais tarde." });
        }
        if (!CredentialProtector.VerifyPassword(request.CurrentPassword, actor.PasswordHash))
        {
            rateLimiter.RecordFailure(rateKey);
            return BadRequest(new { message = "Sua senha atual está incorreta." });
        }
        rateLimiter.Reset(rateKey);
        if (actor.IdEmp != localDb.GetErpConfig().EmpresaId || ansgRepo is null)
            return BadRequest(new { message = "Confira a empresa do administrador e a configuração ANSG." });
        var (verified, active, name) = await ansgRepo.ValidateActiveSellerAsync(request.IdVen, ct);
        if (!verified || !active || string.IsNullOrWhiteSpace(name))
            return BadRequest(new { message = "Não foi possível confirmar um vendedor ativo no Nereus." });
        if (!localDb.TryCreateSellerUser(actor, username, CredentialProtector.HashPassword(request.Password), request.IdVen, name))
            return Conflict(new { message = "Usuário ou vendedor já possui conta ativa, ou as credenciais mudaram." });
        localDb.AddAudit(actor.Username, actor.Role, actor.IdEmp, actor.IdVen, "APP_SELLER_CREATED",
            $"vendedor:{request.IdVen}", "Conta de vendedor cadastrada.");
        return Ok(new { message = "Conta de vendedor criada." });
    }

    [HttpPut("credenciais")]
    [Authorize]
    public ActionResult<object> ChangeCredentials([FromBody] ChangeCredentialsRequest request)
    {
        if (!long.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub"), out var actorId))
            return Forbid();
        var actor = localDb.FindActiveUserById(actorId);
        if (actor is null) return Forbid();
        var targetId = request.UserId ?? actorId;
        if (targetId != actorId && actor.Role != "Admin") return Forbid();

        var username = request.Username?.Trim() ?? "";
        if (!System.Text.RegularExpressions.Regex.IsMatch(username, @"\A[a-zA-Z0-9][a-zA-Z0-9._@-]{2,63}\z"))
            return BadRequest(new { message = "Usuário deve ter 3 a 64 caracteres: letras, números, ponto, hífen, @ ou sublinhado." });
        var password = request.NewPassword;
        if (!string.IsNullOrEmpty(password) && (password.Length < 12 || password.Length > 128 ||
            string.IsNullOrWhiteSpace(password) || password.Equals(username, StringComparison.OrdinalIgnoreCase)))
            return BadRequest(new { message = "Nova senha: use de 12 a 128 caracteres, diferente do usuário." });
        if (string.IsNullOrEmpty(request.CurrentPassword) || request.CurrentPassword.Length > 512)
            return BadRequest(new { message = "Informe a sua senha atual." });

        var rateKey = $"credentials:{actor.Id}";
        var (allowed, retryAfter) = rateLimiter.Check(rateKey);
        if (!allowed)
        {
            Response.Headers.RetryAfter = retryAfter.ToString();
            return StatusCode(429, new { message = "Muitas tentativas. Tente novamente mais tarde." });
        }
        if (!CredentialProtector.VerifyPassword(request.CurrentPassword, actor.PasswordHash))
        {
            rateLimiter.RecordFailure(rateKey);
            return BadRequest(new { message = "Sua senha atual está incorreta." });
        }
        rateLimiter.Reset(rateKey);
        var target = localDb.FindActiveUserById(targetId);
        if (target is null) return NotFound(new { message = "Usuário ativo não encontrado." });
        if (target.Username == username && string.IsNullOrEmpty(password))
            return BadRequest(new { message = "Nenhuma alteração informada." });
        var hash = string.IsNullOrEmpty(password) ? target.PasswordHash : CredentialProtector.HashPassword(password);
        if (!localDb.TryChangeUserCredentials(actor, target, username, hash))
            return Conflict(new { message = "Usuário já utilizado ou dados alterados simultaneamente. Atualize a tela." });
        localDb.AddAudit(actor.Username, actor.Role, actor.IdEmp, actor.IdVen,
            "APP_CREDENTIALS_CHANGED", $"app_user:{target.Id}", "Credenciais alteradas; sessões anteriores invalidadas.");
        return Ok(new { message = "Credenciais atualizadas.", requiresLogin = targetId == actorId });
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
