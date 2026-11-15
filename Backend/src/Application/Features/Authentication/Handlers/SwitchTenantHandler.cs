using System.Security.Cryptography;
using System.Text;
using MediatR;
using Microsoft.Extensions.Options;
using PermissionApp.Application.Features.Authorization;
using PermissionApp.Application.Features.Users;
using PermissionApp.Domain.Entities;

namespace PermissionApp.Application.Features.Authentication;

public sealed class SwitchTenantHandler : IRequestHandler<SwitchTenantRequest, LoginResult>
{
    private readonly IUserRepository _userRepository;
    private readonly IUserTenantRepository _userTenantRepository;
    private readonly IEffectivePermissionsResolver _effectivePermissionsResolver;
    private readonly IRefreshTokenRepository _refreshTokenRepository;
    private readonly IJwtTokenGenerator _jwtTokenGenerator;
    private readonly JwtSettings _jwtSettings;

    public SwitchTenantHandler(
        IUserRepository userRepository,
        IUserTenantRepository userTenantRepository,
        IEffectivePermissionsResolver effectivePermissionsResolver,
        IRefreshTokenRepository refreshTokenRepository,
        IJwtTokenGenerator jwtTokenGenerator,
        IOptions<JwtSettings> jwtOptions)
    {
        _userRepository = userRepository;
        _userTenantRepository = userTenantRepository;
        _effectivePermissionsResolver = effectivePermissionsResolver;
        _refreshTokenRepository = refreshTokenRepository;
        _jwtTokenGenerator = jwtTokenGenerator;
        _jwtSettings = jwtOptions.Value;
    }

    public async Task<LoginResult> Handle(SwitchTenantRequest request, CancellationToken cancellationToken)
    {
        var tokenHash = HashRefreshToken(request.CurrentRawRefreshToken);
        var existingToken = await _refreshTokenRepository.GetByTokenHashAsync(tokenHash, cancellationToken);
        if (existingToken is null || !existingToken.IsActive || existingToken.UserId != request.UserId)
        {
            throw new UnauthorizedAccessException("Invalid or expired refresh token.");
        }

        var membership = await _userTenantRepository.GetAsync(request.UserId, request.TenantId, cancellationToken);
        if (membership is null || !membership.IsActive)
        {
            throw new ForbiddenAccessException("You do not have access to the specified tenant.");
        }

        var user = await _userRepository.GetByIdAsync(request.UserId, cancellationToken);
        if (user is null)
        {
            throw new UnauthorizedAccessException("Invalid or expired refresh token.");
        }

        existingToken.Revoke();
        await _refreshTokenRepository.UpdateAsync(existingToken, cancellationToken);

        var rawRefreshToken = GenerateRawRefreshToken();
        var refreshTokenHash = HashRefreshToken(rawRefreshToken);
        var refreshTokenExpiresAt = DateTime.UtcNow.AddDays(_jwtSettings.RefreshTokenExpirationDays);

        var newRefreshToken = new RefreshToken(user.Id, refreshTokenHash, refreshTokenExpiresAt, request.TenantId);
        await _refreshTokenRepository.AddAsync(newRefreshToken, cancellationToken);

        var roleCodes = await _effectivePermissionsResolver.ResolveRoleCodesAsync(user.Id, request.TenantId, cancellationToken);
        var accessToken = _jwtTokenGenerator.GenerateAccessToken(user, request.TenantId, newRefreshToken.Id, roleCodes);
        var accessTokenExpiresAt = DateTime.UtcNow.AddMinutes(_jwtSettings.AccessTokenExpirationMinutes);

        return new LoginResult(accessToken, rawRefreshToken, accessTokenExpiresAt, user.Id, request.TenantId);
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
