using Microsoft.Extensions.Options;
using PermissionApp.Domain.Entities;

namespace PermissionApp.Application.Features.Authentication;

/// <summary>Starts a new session: stores a refresh token (hash only) and signs an access token.</summary>
public sealed class SessionIssuer
{
    private readonly IRefreshTokenRepository _refreshTokens;
    private readonly IJwtTokenGenerator _jwt;
    private readonly JwtSettings _jwtSettings;

    public SessionIssuer(IRefreshTokenRepository refreshTokens, IJwtTokenGenerator jwt, IOptions<JwtSettings> jwtOptions)
    {
        _refreshTokens = refreshTokens;
        _jwt = jwt;
        _jwtSettings = jwtOptions.Value;
    }

    /// <param name="twoFactorVerified">The user has just proved 2FA (code at sign-in, or setting it up): changes are allowed for a while.</param>
    public async Task<LoginResult> IssueAsync(
        User user, Guid? tenantId, IReadOnlyList<string> roleCodes, DateTime utcNow, CancellationToken cancellationToken,
        bool twoFactorVerified = false)
    {
        var rawRefreshToken = RefreshTokens.Generate();
        var refreshToken = new RefreshToken(
            user.Id,
            RefreshTokens.Hash(rawRefreshToken),
            utcNow.AddDays(_jwtSettings.RefreshTokenExpirationDays),
            tenantId);
        if (twoFactorVerified)
        {
            refreshToken.MarkTwoFactorVerified(utcNow);
        }
        await _refreshTokens.AddAsync(refreshToken, cancellationToken);

        var accessToken = _jwt.GenerateAccessToken(user, tenantId, refreshToken.Id, roleCodes);
        return new LoginResult(
            accessToken, rawRefreshToken, utcNow.AddMinutes(_jwtSettings.AccessTokenExpirationMinutes), user.Id, tenantId);
    }
}
