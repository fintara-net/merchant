using MediatR;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using PermissionApp.Application.Features.Users;
using PermissionApp.Domain.Entities;

namespace PermissionApp.Application.Features.Auth;

public sealed class LoginHandler : IRequestHandler<LoginRequest, LoginResult>
{
    // Every failure gives the same message, so the response never reveals whether an
    // account exists, is locked, or is inactive.
    public const string InvalidCredentialsMessage = "Invalid email/username or password.";

    private readonly IUserRepository _userRepository;
    private readonly IUserTenantRepository _userTenantRepository;
    private readonly IEffectivePermissionsResolver _effectivePermissionsResolver;
    private readonly IRefreshTokenRepository _refreshTokenRepository;
    private readonly IPasswordHasher<User> _passwordHasher;
    private readonly IJwtTokenGenerator _jwtTokenGenerator;
    private readonly AccountAccess _accountAccess;
    private readonly TimeProvider _timeProvider;
    private readonly JwtSettings _jwtSettings;

    public LoginHandler(
        IUserRepository userRepository,
        IUserTenantRepository userTenantRepository,
        IEffectivePermissionsResolver effectivePermissionsResolver,
        IRefreshTokenRepository refreshTokenRepository,
        IPasswordHasher<User> passwordHasher,
        IJwtTokenGenerator jwtTokenGenerator,
        AccountAccess accountAccess,
        TimeProvider timeProvider,
        IOptions<JwtSettings> jwtOptions)
    {
        _userRepository = userRepository;
        _userTenantRepository = userTenantRepository;
        _effectivePermissionsResolver = effectivePermissionsResolver;
        _refreshTokenRepository = refreshTokenRepository;
        _passwordHasher = passwordHasher;
        _jwtTokenGenerator = jwtTokenGenerator;
        _accountAccess = accountAccess;
        _timeProvider = timeProvider;
        _jwtSettings = jwtOptions.Value;
    }

    public async Task<LoginResult> Handle(LoginRequest request, CancellationToken cancellationToken)
    {
        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var user = await _userRepository.GetByLoginAsync(request.Login, cancellationToken);

        if (user is null)
        {
            // Check a password anyway so an unknown account takes as long to reject as a real one.
            _passwordHasher.VerifyHashedPassword(DummyUser, DummyHash, request.Password);
            throw new UnauthorizedAccessException(InvalidCredentialsMessage);
        }

        if (user.IsLockedAt(now))
        {
            throw new UnauthorizedAccessException(InvalidCredentialsMessage);
        }

        var verificationResult = _passwordHasher.VerifyHashedPassword(user, user.PasswordHash, request.Password);
        if (verificationResult == PasswordVerificationResult.Failed)
        {
            user.RecordFailedLogin(now);
            await _userRepository.UpdateAsync(user, cancellationToken);
            throw new UnauthorizedAccessException(InvalidCredentialsMessage);
        }

        Guid? tenantId = request.TenantId
            ?? await _userTenantRepository.GetDefaultTenantIdAsync(user.Id, cancellationToken);

        if (!await _accountAccess.CanSignInAsync(user, tenantId, cancellationToken))
        {
            throw new UnauthorizedAccessException(InvalidCredentialsMessage);
        }

        var roleCodes = await _effectivePermissionsResolver.ResolveRoleCodesAsync(user.Id, tenantId, cancellationToken);
        if (tenantId is null && roleCodes.Count == 0)
        {
            throw new UnauthorizedAccessException(InvalidCredentialsMessage);
        }

        user.RecordSuccessfulLogin(now);
        await _userRepository.UpdateAsync(user, cancellationToken);

        var rawRefreshToken = RefreshTokens.Generate();
        var refreshToken = new RefreshToken(
            user.Id,
            RefreshTokens.Hash(rawRefreshToken),
            now.AddDays(_jwtSettings.RefreshTokenExpirationDays),
            tenantId);
        await _refreshTokenRepository.AddAsync(refreshToken, cancellationToken);

        var accessToken = _jwtTokenGenerator.GenerateAccessToken(user, tenantId, refreshToken.Id, roleCodes);
        var accessTokenExpiresAt = now.AddMinutes(_jwtSettings.AccessTokenExpirationMinutes);

        return new LoginResult(accessToken, rawRefreshToken, accessTokenExpiresAt, user.Id, tenantId);
    }

    private static readonly User DummyUser = new("dummy", "dummy@invalid", "x", "x", "x", null, Domain.Enums.UserType.SuperAdmin, null);
    private static readonly string DummyHash = new PasswordHasher<User>().HashPassword(DummyUser, "dummy-password");
}
