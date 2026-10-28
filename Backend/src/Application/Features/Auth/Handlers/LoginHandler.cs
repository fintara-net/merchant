using System.Security.Cryptography;
using System.Text;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using PermissionApp.Application.Features.Authorization;
using PermissionApp.Application.Features.Users;
using PermissionApp.Domain.Entities;

namespace PermissionApp.Application.Features.Auth;

public sealed class LoginHandler : IRequestHandler<LoginRequest, LoginResult>
{
    private readonly IUserRepository _userRepository;
    private readonly IUserTenantRepository _userTenantRepository;
    private readonly IEffectivePermissionsResolver _effectivePermissionsResolver;
    private readonly IRefreshTokenRepository _refreshTokenRepository;
    private readonly IPasswordHasher<User> _passwordHasher;
    private readonly IJwtTokenGenerator _jwtTokenGenerator;
    private readonly JwtSettings _jwtSettings;

    public LoginHandler(
        IUserRepository userRepository,
        IUserTenantRepository userTenantRepository,
        IEffectivePermissionsResolver effectivePermissionsResolver,
        IRefreshTokenRepository refreshTokenRepository,
        IPasswordHasher<User> passwordHasher,
        IJwtTokenGenerator jwtTokenGenerator,
        IOptions<JwtSettings> jwtOptions)
    {
        _userRepository = userRepository;
        _userTenantRepository = userTenantRepository;
        _effectivePermissionsResolver = effectivePermissionsResolver;
        _refreshTokenRepository = refreshTokenRepository;
        _passwordHasher = passwordHasher;
        _jwtTokenGenerator = jwtTokenGenerator;
        _jwtSettings = jwtOptions.Value;
    }

    public async Task<LoginResult> Handle(LoginRequest request, CancellationToken cancellationToken)
    {
        var user = await _userRepository.GetByUsernameAsync(request.Username, cancellationToken);
        if (user is null)
        {
            throw new UnauthorizedAccessException("Invalid username or password.");
        }

        if (user.IsLocked)
        {
            throw new UnauthorizedAccessException("Invalid username or password.");
        }

        var verificationResult = _passwordHasher.VerifyHashedPassword(user, user.PasswordHash, request.Password);
        if (verificationResult == PasswordVerificationResult.Failed)
        {
            user.RecordFailedLogin();
            await _userRepository.UpdateAsync(user, cancellationToken);
            throw new UnauthorizedAccessException("Invalid username or password.");
        }

        user.RecordSuccessfulLogin();
        await _userRepository.UpdateAsync(user, cancellationToken);

        Guid? tenantId;
        if (request.TenantId is not null)
        {
            var membership = await _userTenantRepository.GetAsync(user.Id, request.TenantId.Value, cancellationToken);
            if (membership is null || !membership.IsActive)
            {
                throw new ForbiddenAccessException("You do not have access to the specified tenant.");
            }

            tenantId = request.TenantId;
        }
        else
        {
            tenantId = await _userTenantRepository.GetDefaultTenantIdAsync(user.Id, cancellationToken);
        }

        var roleCodes = await _effectivePermissionsResolver.ResolveRoleCodesAsync(user.Id, tenantId, cancellationToken);

        if (tenantId is null && roleCodes.Count == 0)
        {
            throw new InvalidOperationException("User has no tenant assigned.");
        }

        var rawRefreshToken = GenerateRawRefreshToken();
        var refreshTokenHash = HashRefreshToken(rawRefreshToken);
        var refreshTokenExpiresAt = DateTime.UtcNow.AddDays(_jwtSettings.RefreshTokenExpirationDays);

        var refreshToken = new RefreshToken(user.Id, refreshTokenHash, refreshTokenExpiresAt, tenantId);
        await _refreshTokenRepository.AddAsync(refreshToken, cancellationToken);

        var accessToken = _jwtTokenGenerator.GenerateAccessToken(user, tenantId, refreshToken.Id, roleCodes);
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
