using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.Tokens;
using WdtechForcaVendas.Api.Configuration;
using WdtechForcaVendas.Api.Models;

namespace WdtechForcaVendas.Api.Security;

public sealed class JwtTokenService(AppOptions options)
{
    public static string CredentialStamp(AppUserRecord user) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            Encoding.UTF8.GetBytes(user.Username + "\n" + user.PasswordHash)));

    public (string Token, DateTime ExpiresAtUtc) GenerateToken(AppUserRecord user)
    {
        var expires = DateTime.UtcNow.AddMinutes(options.JwtExpirationMinutes);
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new(ClaimTypes.Name, user.Username),
            new(ClaimTypes.Role, user.Role),
            new("credential_stamp", CredentialStamp(user)),
            new("nome", user.Nome),
            new("id_ven", user.IdVen.ToString()),
            new("id_emp", user.IdEmp.ToString()),
        };

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(options.JwtSecret));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            issuer: options.JwtIssuer,
            audience: options.JwtAudience,
            claims: claims,
            expires: expires,
            signingCredentials: creds);

        return (new JwtSecurityTokenHandler().WriteToken(token), expires);
    }
}
