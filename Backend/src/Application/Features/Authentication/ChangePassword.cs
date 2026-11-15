using PermissionApp.Application.Features.Authorization;
using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using PermissionApp.Application.Common;
using PermissionApp.Application.Features.Users;
using PermissionApp.Domain.Entities;

namespace PermissionApp.Application.Features.Authentication;

/// <summary>Claim names this app adds to access tokens.</summary>
public static class AuthClaims
{
    /// <summary>
    /// Present while the user still has a temporary password. The API then only allows
    /// reading /me, changing the password and signing out.
    /// </summary>
    public const string MustChangePassword = "pwd_change";

    /// <summary>
    /// Present until the user has set up an authenticator app. The API then only allows
    /// reading /me, the 2FA setup endpoints and signing out.
    /// </summary>
    public const string TwoFactorSetupRequired = "mfa_setup";
}

/// <summary>Rules for passwords users choose. They match Frontend/src/features/auth/password.ts.</summary>
public static class PasswordRules
{
    public const int MinLength = 12;
    public const int MaxLength = 128;

    public static IRuleBuilderOptions<T, string> StrongPassword<T>(this IRuleBuilder<T, string> rule) => rule
        .NotEmpty().WithMessage("Enter a new password")
        .MinimumLength(MinLength).WithMessage($"Use at least {MinLength} characters")
        .MaximumLength(MaxLength).WithMessage($"Use at most {MaxLength} characters")
        .Matches("[a-z]").WithMessage("Include a lowercase letter")
        .Matches("[A-Z]").WithMessage("Include an uppercase letter")
        .Matches("[0-9]").WithMessage("Include a number")
        .Matches("[^A-Za-z0-9]").WithMessage("Include a symbol, like ! or #");
}

/// <summary>Body of POST /api/v1/me/password.</summary>
public sealed record ChangePasswordBody(string CurrentPassword, string NewPassword);

public sealed class ChangePasswordBodyValidator : AbstractValidator<ChangePasswordBody>
{
    public ChangePasswordBodyValidator()
    {
        RuleFor(x => x.CurrentPassword).NotEmpty().WithMessage("Enter your current password");
        RuleFor(x => x.NewPassword).StrongPassword();
    }
}

public sealed record ChangePasswordRequest(Guid UserId, Guid? TenantId, string CurrentPassword, string NewPassword)
    : IRequest<LoginResult>;

/// <summary>
/// The signed-in user replaces their password. Every other session is signed out; this one
/// gets fresh tokens. Wrong current passwords count towards the sign-in lockout, and
/// reaching it signs the user out everywhere.
/// </summary>
public sealed class ChangePasswordHandler : IRequestHandler<ChangePasswordRequest, LoginResult>
{
    public const string SignedOutMessage = "Too many wrong passwords. You have been signed out.";

    private readonly IUserRepository _users;
    private readonly IRefreshTokenRepository _refreshTokens;
    private readonly IEffectivePermissionsResolver _permissions;
    private readonly IPasswordHasher<User> _passwordHasher;
    private readonly IJwtTokenGenerator _jwt;
    private readonly AccountAccess _accountAccess;
    private readonly ITransactionRunner _transaction;
    private readonly IAuditLog _audit;
    private readonly TimeProvider _time;
    private readonly JwtSettings _jwtSettings;

    public ChangePasswordHandler(
        IUserRepository users,
        IRefreshTokenRepository refreshTokens,
        IEffectivePermissionsResolver permissions,
        IPasswordHasher<User> passwordHasher,
        IJwtTokenGenerator jwt,
        AccountAccess accountAccess,
        ITransactionRunner transaction,
        IAuditLog audit,
        TimeProvider time,
        IOptions<JwtSettings> jwtOptions)
    {
        _users = users;
        _refreshTokens = refreshTokens;
        _permissions = permissions;
        _passwordHasher = passwordHasher;
        _jwt = jwt;
        _accountAccess = accountAccess;
        _transaction = transaction;
        _audit = audit;
        _time = time;
        _jwtSettings = jwtOptions.Value;
    }

    public async Task<LoginResult> Handle(ChangePasswordRequest request, CancellationToken cancellationToken)
    {
        var now = _time.GetUtcNow().UtcDateTime;
        var user = await _users.GetByIdAsync(request.UserId, cancellationToken);
        if (user is null || !await _accountAccess.CanSignInAsync(user, request.TenantId, cancellationToken))
        {
            throw new UnauthorizedAccessException("Your session has ended. Please sign in again.");
        }

        if (user.IsLockedAt(now))
        {
            await _refreshTokens.RevokeAllActiveForUserAsync(user.Id, cancellationToken);
            throw new UnauthorizedAccessException(SignedOutMessage);
        }

        if (_passwordHasher.VerifyHashedPassword(user, user.PasswordHash, request.CurrentPassword) == PasswordVerificationResult.Failed)
        {
            user.RecordFailedLogin(now);
            await _users.UpdateAsync(user, cancellationToken);
            if (user.IsLockedAt(now))
            {
                await _refreshTokens.RevokeAllActiveForUserAsync(user.Id, cancellationToken);
                throw new UnauthorizedAccessException(SignedOutMessage);
            }
            throw new FieldErrorsException("currentPassword", "Current password is incorrect");
        }

        if (_passwordHasher.VerifyHashedPassword(user, user.PasswordHash, request.NewPassword) != PasswordVerificationResult.Failed)
        {
            throw new FieldErrorsException("newPassword", "Choose a password different from your current one");
        }

        var roleCodes = await _permissions.ResolveRoleCodesAsync(user.Id, request.TenantId, cancellationToken);

        return await _transaction.RunAsync(async () =>
        {
            user.ChangePassword(_passwordHasher.HashPassword(user, request.NewPassword));
            user.RecordSuccessfulLogin(now);
            await _users.UpdateAsync(user, cancellationToken);

            // Sign out every other device, then start a new session for this one
            await _refreshTokens.RevokeAllActiveForUserAsync(user.Id, cancellationToken);
            var rawRefreshToken = RefreshTokens.Generate();
            var refreshToken = new RefreshToken(
                user.Id,
                RefreshTokens.Hash(rawRefreshToken),
                now.AddDays(_jwtSettings.RefreshTokenExpirationDays),
                request.TenantId);
            await _refreshTokens.AddAsync(refreshToken, cancellationToken);

            await _audit.WriteAsync(user.Id, "user.password_changed", "User", user.Id, new { user.Username }, cancellationToken);

            var accessToken = _jwt.GenerateAccessToken(user, request.TenantId, refreshToken.Id, roleCodes);
            return new LoginResult(accessToken, rawRefreshToken, now.AddMinutes(_jwtSettings.AccessTokenExpirationMinutes), user.Id, request.TenantId);
        }, cancellationToken);
    }
}
