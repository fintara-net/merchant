using PermissionApp.Application.Features.Authorization;
using MediatR;
using Microsoft.Extensions.Options;
using PermissionApp.Application.Features.Users;
using PermissionApp.Domain.Entities;

namespace PermissionApp.Application.Features.Authentication;

public sealed class RefreshTokenHandler : IRequestHandler<RefreshTokenRequest, LoginResult>
{
    public const string InvalidTokenMessage = "Invalid or expired refresh token.";

    // Two browser tabs can refresh at the same moment with the same cookie. A token reused
    // this soon after it was swapped is treated as that race, not as theft.
    public static readonly TimeSpan ReuseGracePeriod = TimeSpan.FromSeconds(30);

    private readonly IRefreshTokenRepository _refreshTokenRepository;
    private readonly IUserRepository _userRepository;
    private readonly IEffectivePermissionsResolver _effectivePermissionsResolver;
    private readonly IJwtTokenGenerator _jwtTokenGenerator;
    private readonly AccountAccess _accountAccess;
    private readonly TimeProvider _timeProvider;
    private readonly JwtSettings _jwtSettings;

    public RefreshTokenHandler(
        IRefreshTokenRepository refreshTokenRepository,
        IUserRepository userRepository,
        IEffectivePermissionsResolver effectivePermissionsResolver,
        IJwtTokenGenerator jwtTokenGenerator,
        AccountAccess accountAccess,
        TimeProvider timeProvider,
        IOptions<JwtSettings> jwtOptions)
    {
        _refreshTokenRepository = refreshTokenRepository;
        _userRepository = userRepository;
        _effectivePermissionsResolver = effectivePermissionsResolver;
        _jwtTokenGenerator = jwtTokenGenerator;
        _accountAccess = accountAccess;
        _timeProvider = timeProvider;
        _jwtSettings = jwtOptions.Value;
    }

    public async Task<LoginResult> Handle(RefreshTokenRequest request, CancellationToken cancellationToken)
    {
        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var existingToken = await _refreshTokenRepository.GetByTokenHashAsync(RefreshTokens.Hash(request.RawToken), cancellationToken);

        if (existingToken is null || existingToken.IsExpired)
        {
            throw new UnauthorizedAccessException(InvalidTokenMessage);
        }

        if (existingToken.IsRevoked)
        {
            // A used token coming back later means someone else may hold a copy of it.
            // Sign the user out everywhere to be safe.
            if (existingToken.RevokedAt < now - ReuseGracePeriod)
            {
                await _refreshTokenRepository.RevokeAllActiveForUserAsync(existingToken.UserId, cancellationToken);
            }
            throw new UnauthorizedAccessException(InvalidTokenMessage);
        }

        existingToken.Revoke();
        await _refreshTokenRepository.UpdateAsync(existingToken, cancellationToken);

        var user = await _userRepository.GetByIdAsync(existingToken.UserId, cancellationToken);

        // The active tenant lives on the session, so it doesn't silently change on refresh.
        var tenantId = existingToken.TenantId;
        if (user is null || !await _accountAccess.CanSignInAsync(user, tenantId, cancellationToken))
        {
            throw new UnauthorizedAccessException(InvalidTokenMessage);
        }

        var roleCodes = await _effectivePermissionsResolver.ResolveRoleCodesAsync(user.Id, tenantId, cancellationToken);
        if (tenantId is null && roleCodes.Count == 0)
        {
            throw new UnauthorizedAccessException(InvalidTokenMessage);
        }

        var rawRefreshToken = RefreshTokens.Generate();
        // Same sign-in: it keeps its family and its last 2FA check
        var newRefreshToken = new RefreshToken(
            user.Id,
            RefreshTokens.Hash(rawRefreshToken),
            now.AddDays(_jwtSettings.RefreshTokenExpirationDays),
            tenantId,
            familyId: existingToken.FamilyId);
        newRefreshToken.MarkTwoFactorVerified(existingToken.TwoFactorVerifiedAt);
        await _refreshTokenRepository.AddAsync(newRefreshToken, cancellationToken);

        var accessToken = _jwtTokenGenerator.GenerateAccessToken(user, tenantId, newRefreshToken.Id, roleCodes);
        var accessTokenExpiresAt = now.AddMinutes(_jwtSettings.AccessTokenExpirationMinutes);

        return new LoginResult(accessToken, rawRefreshToken, accessTokenExpiresAt, user.Id, tenantId);
    }
}
