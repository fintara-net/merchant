using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using PermissionApp.Application.Features.Authentication;
using PermissionApp.Domain.Entities;

namespace PermissionApp.Infrastructure.Authentication;

public sealed class JwtTokenGenerator : IJwtTokenGenerator
{
    private readonly JwtSettings _jwtSettings;
    private readonly DemoAccounts _demoAccounts;

    public JwtTokenGenerator(IOptions<JwtSettings> options, DemoAccounts demoAccounts)
    {
        _jwtSettings = options.Value;
        _demoAccounts = demoAccounts;
    }

    public string GenerateAccessToken(User user, Guid? tenantId, Guid sessionId, IReadOnlyList<string> roleCodes)
    {
        var claims = new List<Claim>
        {
            new Claim("userid", user.Id.ToString()),
            new Claim("session_id", sessionId.ToString())
        };

        if (tenantId is not null)
        {
            claims.Add(new Claim("tenant_id", tenantId.Value.ToString()));
        }

        if (user.MustChangePassword)
        {
            claims.Add(new Claim(AuthClaims.MustChangePassword, "true"));
        }

        // Everyone must use 2FA (demo accounts excepted): until it is set up, the session can only set it up
        if (!user.TwoFactorEnabled && _demoAccounts.RequiresTwoFactor(user))
        {
            claims.Add(new Claim(AuthClaims.TwoFactorSetupRequired, "true"));
        }

        foreach (var roleCode in roleCodes)
        {
            claims.Add(new Claim("role", roleCode));
        }

        var token = new JwtSecurityToken(
            issuer: _jwtSettings.Issuer,
            audience: _jwtSettings.Audience,
            claims: claims,
            expires: DateTime.UtcNow.AddMinutes(_jwtSettings.AccessTokenExpirationMinutes),
            signingCredentials: Credentials());

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private const string TicketPurposeClaim = "purpose";
    private const string TicketPurpose = "2fa";
    private string TicketAudience => $"{_jwtSettings.Audience}:2fa";

    public string GenerateTwoFactorTicket(Guid userId, Guid? tenantId, DateTime expiresAt)
    {
        var claims = new List<Claim>
        {
            new("userid", userId.ToString()),
            new(TicketPurposeClaim, TicketPurpose)
        };
        if (tenantId is not null)
        {
            claims.Add(new Claim("tenant_id", tenantId.Value.ToString()));
        }

        var token = new JwtSecurityToken(
            issuer: _jwtSettings.Issuer,
            audience: TicketAudience,
            claims: claims,
            expires: expiresAt,
            signingCredentials: Credentials());
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    public TwoFactorTicket? ReadTwoFactorTicket(string ticket, DateTime utcNow)
    {
        if (string.IsNullOrWhiteSpace(ticket))
        {
            return null;
        }

        var handler = new JwtSecurityTokenHandler { MapInboundClaims = false };
        try
        {
            var principal = handler.ValidateToken(ticket, new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = _jwtSettings.Issuer,
                ValidateAudience = true,
                ValidAudience = TicketAudience,
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = SigningKey(),
                ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                // Checked below against the app's clock, with no grace period
                ValidateLifetime = false,
                RequireExpirationTime = true
            }, out var validated);

            if (validated.ValidTo <= utcNow
                || principal.FindFirst(TicketPurposeClaim)?.Value != TicketPurpose
                || !Guid.TryParse(principal.FindFirst("userid")?.Value, out var userId))
            {
                return null;
            }

            var tenantClaim = principal.FindFirst("tenant_id")?.Value;
            Guid? tenantId = Guid.TryParse(tenantClaim, out var parsed) ? parsed : null;
            return new TwoFactorTicket(userId, tenantId);
        }
        catch (Exception e) when (e is SecurityTokenException or ArgumentException)
        {
            return null;
        }
    }

    private SymmetricSecurityKey SigningKey() => new(Encoding.UTF8.GetBytes(_jwtSettings.SecretKey));

    private SigningCredentials Credentials() => new(SigningKey(), SecurityAlgorithms.HmacSha256);
}
