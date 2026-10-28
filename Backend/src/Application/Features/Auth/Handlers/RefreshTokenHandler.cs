using System.Security.Cryptography;
using System.Text;
using MediatR;
using Microsoft.Extensions.Options;
using PermissionApp.Application.Features.Users;
using PermissionApp.Domain.Entities;

namespace PermissionApp.Application.Features.Auth;

public sealed class RefreshTokenHandler : IRequestHandler<RefreshTokenRequest, LoginResult>
{
    private readonly IRefreshTokenRepository _refreshTokenRepository;
    private readonly IUserRepository _userRepository;
    private readonly IUserTenantRepository _userTenantRepository;
    private readonly IEffectivePermissionsResolver _effectivePermissionsResolver;
    private readonly IJwtTokenGenerator _jwtTokenGenerator;
    private readonly JwtSettings _jwtSettings;

    public RefreshTokenHandler(
        IRefreshTokenRepository refreshTokenRepository,
        IUserRepository userRepository,
        IUserTenantRepository userTenantRepository,
        IEffectivePermissionsResolver effectivePermissionsResolver,
        IJwtTokenGenerator jwtTokenGenerator,
        IOptions<JwtSettings> jwtOptions)
    {
        _refreshTokenRepository = refreshTokenRepository;
        _userRepository = userRepository;
        _userTenantRepository = userTenantRepository;
        _effectivePermissionsResolver = effectivePermissionsResolver;
        _jwtTokenGenerator = jwtTokenGenerator;
        _jwtSettings = jwtOptions.Value;
    }

    public async Task<LoginResult> Handle(RefreshTokenRequest request, CancellationToken cancellationToken)
    {
        var tokenHash = HashRefreshToken(request.RawToken);
        var existingToken = await _refreshTokenRepository.GetByTokenHashAsync(tokenHash, cancellationToken);

        if (existingToken is null || !existingToken.IsActive)
        {
            throw new UnauthorizedAccessException("Invalid or expired refresh token.");
        }

        existingToken.Revoke();
        await _refreshTokenRepository.UpdateAsync(existingToken, cancellationToken);

        var user = await _userRepository.GetByIdAsync(existingToken.UserId, cancellationToken);
        if (user is null)
        {
            throw new UnauthorizedAccessException("Invalid or expired refresh token.");
        }

        // The active tenant lives on the session (the refresh token), not re-derived from the
        // user's default each time - otherwise a switched tenant would silently revert on refresh.
        var tenantId = existingToken.TenantId;
        if (tenantId is not null)
        {
            var membership = await _userTenantRepository.GetAsync(user.Id, tenantId.Value, cancellationToken);
            if (membership is null || !membership.IsActive)
            {
                throw new UnauthorizedAccessException("Invalid or expired refresh token.");
            }
        }

        var roleCodes = await _effectivePermissionsResolver.ResolveRoleCodesAsync(user.Id, tenantId, cancellationToken);

        if (tenantId is null && roleCodes.Count == 0)
        {
            throw new UnauthorizedAccessException("Invalid or expired refresh token.");
        }

        var rawRefreshToken = GenerateRawRefreshToken();
        var refreshTokenHash = HashRefreshToken(rawRefreshToken);
        var refreshTokenExpiresAt = DateTime.UtcNow.AddDays(_jwtSettings.RefreshTokenExpirationDays);

        var newRefreshToken = new RefreshToken(user.Id, refreshTokenHash, refreshTokenExpiresAt, tenantId);
        await _refreshTokenRepository.AddAsync(newRefreshToken, cancellationToken);

        var accessToken = _jwtTokenGenerator.GenerateAccessToken(user, tenantId, newRefreshToken.Id, roleCodes);
        var accessTokenExpiresAt = DateTime.UtcNow.AddMinutes(_jwtSettings.AccessTokenExpirationMinutes);

        return new LoginResult(accessToken, rawRefreshToken, accessTokenExpiresAt, user.Id, tenantId);
    }

    private static string GenerateRawRefreshToken()
    {
        return Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
    }

    private static string HashRefreshToken(string rawToken)
    {
        return Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(rawToken)));
    }
}
