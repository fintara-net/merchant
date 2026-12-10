using PermissionApp.Application.Features.Authorization;
using MediatR;
using Microsoft.AspNetCore.Identity;
using PermissionApp.Application.Features.Users;
using PermissionApp.Application.Features.Authentication.TwoFactor;
using PermissionApp.Domain.Entities;

namespace PermissionApp.Application.Features.Authentication;

public sealed class LoginHandler : IRequestHandler<LoginRequest, LoginOutcome>
{
    // Every failure gives the same message, so the response never reveals whether an
    // account exists, is locked, or is inactive.
    public const string InvalidCredentialsMessage = "Invalid email/username or password.";

    /// <summary>How long the user has to type their code after the password step.</summary>
    public static readonly TimeSpan TwoFactorTicketLifetime = TimeSpan.FromMinutes(5);

    private readonly IUserRepository _userRepository;
    private readonly IUserTenantRepository _userTenantRepository;
    private readonly IEffectivePermissionsResolver _effectivePermissionsResolver;
    private readonly SessionIssuer _sessions;
    private readonly IPasswordHasher<User> _passwordHasher;
    private readonly IJwtTokenGenerator _jwtTokenGenerator;
    private readonly AccountAccess _accountAccess;
    private readonly TwoFactorPolicy _twoFactor;
    private readonly TimeProvider _timeProvider;

    public LoginHandler(
        IUserRepository userRepository,
        IUserTenantRepository userTenantRepository,
        IEffectivePermissionsResolver effectivePermissionsResolver,
        SessionIssuer sessions,
        IPasswordHasher<User> passwordHasher,
        IJwtTokenGenerator jwtTokenGenerator,
        AccountAccess accountAccess,
        TwoFactorPolicy twoFactor,
        TimeProvider timeProvider)
    {
        _userRepository = userRepository;
        _userTenantRepository = userTenantRepository;
        _effectivePermissionsResolver = effectivePermissionsResolver;
        _sessions = sessions;
        _passwordHasher = passwordHasher;
        _jwtTokenGenerator = jwtTokenGenerator;
        _accountAccess = accountAccess;
        _twoFactor = twoFactor;
        _timeProvider = timeProvider;
    }

    public async Task<LoginOutcome> Handle(LoginRequest request, CancellationToken cancellationToken)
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

        // Only users who set up 2FA, and only while it's switched on (TwoFactor:Enabled)
        if (_twoFactor.AsksCodeAtSignIn(user))
        {
            // The failed-attempt count is left alone: it only resets after the code too,
            // so knowing the password doesn't buy unlimited guesses at the code.
            var expiresAt = now.Add(TwoFactorTicketLifetime);
            return LoginOutcome.NeedsCode(new TwoFactorChallenge(
                _jwtTokenGenerator.GenerateTwoFactorTicket(user.Id, tenantId, expiresAt), expiresAt));
        }

        user.RecordSuccessfulLogin(now);
        await _userRepository.UpdateAsync(user, cancellationToken);

        return LoginOutcome.SignedIn(await _sessions.IssueAsync(user, tenantId, roleCodes, now, cancellationToken));
    }

    private static readonly User DummyUser = new("dummy", "dummy@invalid", "x", "x", "x", null, Domain.Enums.UserType.SuperAdmin, null);
    private static readonly string DummyHash = new PasswordHasher<User>().HashPassword(DummyUser, "dummy-password");
}
