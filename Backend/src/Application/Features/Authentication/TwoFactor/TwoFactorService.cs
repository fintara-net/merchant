using PermissionApp.Application.Features.Authorization;
using FluentValidation;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using PermissionApp.Application.Common;
using PermissionApp.Application.Features.Users;
using PermissionApp.Domain.Entities;

namespace PermissionApp.Application.Features.Authentication.TwoFactor;

public sealed record TwoFactorStatus(bool Enabled, DateTime? EnabledAt, int RecoveryCodesLeft);

/// <summary>
/// Shown once, while setting up. <see cref="Secret"/> is the base32 key for typing in by
/// hand; <see cref="OtpAuthUri"/> is what the QR code holds.
/// </summary>
public sealed record TwoFactorSetupResponse(string Secret, string OtpAuthUri, string Issuer, string AccountName);

public sealed record ConfirmTwoFactorBody(string Code);

public sealed record RegenerateRecoveryCodesBody(string Password, string Code);

public sealed record TwoFactorEnabledResult(LoginResult Session, IReadOnlyList<string> RecoveryCodes);

/// <summary>Body of POST /api/v1/me/2fa/verify: a code from the app, or a recovery code.</summary>
public sealed record VerifyTwoFactorBody(string? Code, string? RecoveryCode);

/// <summary>Changes are allowed until this time without another code.</summary>
public sealed record TwoFactorVerified(DateTime VerifiedUntil);

public sealed class VerifyTwoFactorBodyValidator : AbstractValidator<VerifyTwoFactorBody>
{
    public VerifyTwoFactorBodyValidator()
    {
        RuleFor(x => x.Code)
            .NotEmpty().WithMessage("Enter the 6-digit code from your authenticator app")
            .MaximumLength(20)
            .When(x => string.IsNullOrWhiteSpace(x.RecoveryCode));
        RuleFor(x => x.RecoveryCode).MaximumLength(40);
        RuleFor(x => x)
            .Must(x => string.IsNullOrWhiteSpace(x.Code) || string.IsNullOrWhiteSpace(x.RecoveryCode))
            .OverridePropertyName("code")
            .WithMessage("Send a code or a recovery code, not both");
    }
}

public sealed class ConfirmTwoFactorBodyValidator : AbstractValidator<ConfirmTwoFactorBody>
{
    public ConfirmTwoFactorBodyValidator()
    {
        RuleFor(x => x.Code).NotEmpty().WithMessage("Enter the 6-digit code from your authenticator app").MaximumLength(20);
    }
}

public sealed class RegenerateRecoveryCodesBodyValidator : AbstractValidator<RegenerateRecoveryCodesBody>
{
    public RegenerateRecoveryCodesBodyValidator()
    {
        RuleFor(x => x.Password).NotEmpty().WithMessage("Enter your password").MaximumLength(PasswordRules.MaxLength);
        RuleFor(x => x.Code).NotEmpty().WithMessage("Enter the 6-digit code from your authenticator app").MaximumLength(20);
    }
}

/// <summary>The signed-in user's own 2FA: set it up, see its status, get new recovery codes.</summary>
public sealed class TwoFactorService
{
    public const string SessionEndedMessage = "Your session has ended. Please sign in again.";
    public const string SignedOutMessage = "Too many wrong attempts. You have been signed out.";
    public const string WrongSetupCodeMessage = "That code isn't right. Check that the time on your phone is set automatically, then try the newest code.";

    private readonly IUserRepository _users;
    private readonly IRecoveryCodeRepository _recoveryCodes;
    private readonly IRefreshTokenRepository _refreshTokens;
    private readonly IEffectivePermissionsResolver _permissions;
    private readonly ISecretProtector _protector;
    private readonly IPasswordHasher<User> _passwordHasher;
    private readonly AccountAccess _accountAccess;
    private readonly SessionIssuer _sessions;
    private readonly ITransactionRunner _transaction;
    private readonly IAuditLog _audit;
    private readonly TimeProvider _time;
    private readonly TwoFactorSettings _settings;
    private readonly TwoFactorPolicy _policy;

    public TwoFactorService(
        IUserRepository users,
        IRecoveryCodeRepository recoveryCodes,
        IRefreshTokenRepository refreshTokens,
        IEffectivePermissionsResolver permissions,
        ISecretProtector protector,
        IPasswordHasher<User> passwordHasher,
        AccountAccess accountAccess,
        SessionIssuer sessions,
        ITransactionRunner transaction,
        IAuditLog audit,
        TimeProvider time,
        IOptions<TwoFactorSettings> settings,
        TwoFactorPolicy policy)
    {
        _policy = policy;
        _users = users;
        _recoveryCodes = recoveryCodes;
        _refreshTokens = refreshTokens;
        _permissions = permissions;
        _protector = protector;
        _passwordHasher = passwordHasher;
        _accountAccess = accountAccess;
        _sessions = sessions;
        _transaction = transaction;
        _audit = audit;
        _time = time;
        _settings = settings.Value;
    }

    public async Task<TwoFactorStatus> GetStatusAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await _users.GetByIdAsync(userId, cancellationToken)
            ?? throw new UnauthorizedAccessException(SessionEndedMessage);
        var left = user.TwoFactorEnabled ? await _recoveryCodes.CountUnusedAsync(user.Id, cancellationToken) : 0;
        return new TwoFactorStatus(user.TwoFactorEnabled, user.TwoFactorEnabledAt, left);
    }

    /// <summary>
    /// Makes a new secret for the user to add to their app. It only takes effect once they
    /// confirm a code, and asking again replaces it (for example after scanning failed).
    /// </summary>
    public async Task<TwoFactorSetupResponse> BeginSetupAsync(Guid userId, Guid? tenantId, CancellationToken cancellationToken)
    {
        RefuseWhenOff();
        var user = await GetSignedInUserAsync(userId, tenantId, cancellationToken);
        if (user.TwoFactorEnabled)
        {
            throw new ConflictException("Two-factor authentication is already on.");
        }

        var secret = Totp.GenerateSecret();
        user.BeginTwoFactorSetup(_protector.Protect(secret, user.Id));
        await _users.UpdateAsync(user, cancellationToken);

        return new TwoFactorSetupResponse(
            Base32.Encode(secret), Totp.OtpAuthUri(_settings.Issuer, user.Username, secret), _settings.Issuer, user.Username);
    }

    /// <summary>
    /// The first correct code turns 2FA on. Every other session is signed out, this one gets
    /// fresh tokens without the setup limit, and the recovery codes are returned once.
    /// </summary>
    public async Task<TwoFactorEnabledResult> ConfirmSetupAsync(
        Guid userId, Guid? tenantId, string code, CancellationToken cancellationToken)
    {
        RefuseWhenOff();
        var user = await GetSignedInUserAsync(userId, tenantId, cancellationToken);
        if (user.TwoFactorEnabled)
        {
            throw new ConflictException("Two-factor authentication is already on.");
        }
        if (user.TwoFactorPendingSecret is null)
        {
            throw new FieldErrorsException("code", "Setup has expired. Start again to get a new QR code.");
        }

        var secret = _protector.Unprotect(user.TwoFactorPendingSecret, user.Id);
        var step = Totp.Verify(secret, code, _time.GetUtcNow())
            ?? throw new FieldErrorsException("code", WrongSetupCodeMessage);

        var now = _time.GetUtcNow().UtcDateTime;
        var roleCodes = await _permissions.ResolveRoleCodesAsync(user.Id, tenantId, cancellationToken);
        var (codes, rows) = RecoveryCodes.CreateSet(user.Id, now);

        var session = await _transaction.RunAsync(async () =>
        {
            user.EnableTwoFactor(now, step);
            await _users.UpdateAsync(user, cancellationToken);
            await _recoveryCodes.ReplaceAllAsync(user.Id, rows, cancellationToken);

            // Sessions started before 2FA was on are signed out
            await _refreshTokens.RevokeAllActiveForUserAsync(user.Id, cancellationToken);
            await _audit.WriteAsync(user.Id, "user.2fa_enabled", "User", user.Id, new { user.Username }, cancellationToken);
            // The code just typed counts as this sign-in's 2FA check
            return await _sessions.IssueAsync(user, tenantId, roleCodes, now, cancellationToken, twoFactorVerified: true);
        }, cancellationToken);

        return new TwoFactorEnabledResult(session, codes);
    }

    /// <summary>
    /// Replaces all recovery codes. Needs the password and a current code; wrong ones count
    /// towards the sign-in lockout, and reaching it signs the user out everywhere.
    /// </summary>
    public async Task<IReadOnlyList<string>> RegenerateRecoveryCodesAsync(
        Guid userId, Guid? tenantId, RegenerateRecoveryCodesBody body, CancellationToken cancellationToken)
    {
        var user = await GetSignedInUserAsync(userId, tenantId, cancellationToken);
        if (!user.TwoFactorEnabled)
        {
            throw new ConflictException("Set up two-factor authentication first.");
        }

        var now = _time.GetUtcNow().UtcDateTime;
        if (_passwordHasher.VerifyHashedPassword(user, user.PasswordHash, body.Password) == PasswordVerificationResult.Failed)
        {
            await FailAsync(user, now, "password", "Password is incorrect", cancellationToken);
        }

        var step = Totp.Verify(_protector.Unprotect(user.TwoFactorSecret!, user.Id), body.Code, _time.GetUtcNow());
        if (step is null || !user.TryUseTwoFactorStep(step.Value))
        {
            await FailAsync(user, now, "code", TwoFactorLoginHandler.WrongCodeMessage, cancellationToken);
        }

        var (codes, rows) = RecoveryCodes.CreateSet(user.Id, now);
        await _transaction.RunAsync(async () =>
        {
            await _users.UpdateAsync(user, cancellationToken);
            await _recoveryCodes.ReplaceAllAsync(user.Id, rows, cancellationToken);
            await _audit.WriteAsync(user.Id, "user.2fa_recovery_codes_replaced", "User", user.Id, new { user.Username }, cancellationToken);
            return true;
        }, cancellationToken);
        return codes;
    }

    /// <summary>
    /// The check before a change: a code (or recovery code) allows changes in this sign-in, all
    /// its tabs included, for <see cref="TwoFactorPolicy.StepUpWindow"/>. Wrong codes count
    /// towards the sign-in lockout, and reaching it signs the user out everywhere.
    /// </summary>
    public async Task<TwoFactorVerified> VerifyAsync(
        Guid userId, Guid? tenantId, Guid sessionId, VerifyTwoFactorBody body, CancellationToken cancellationToken)
    {
        RefuseWhenOff();
        var user = await GetSignedInUserAsync(userId, tenantId, cancellationToken);
        if (!user.TwoFactorEnabled)
        {
            throw new ConflictException("Set up two-factor authentication first.");
        }

        var now = _time.GetUtcNow().UtcDateTime;
        var session = await _refreshTokens.GetByIdAsync(sessionId, cancellationToken);
        if (session is null || session.UserId != user.Id
            || !await _refreshTokens.IsFamilyActiveAsync(session.FamilyId, now, cancellationToken))
        {
            throw new UnauthorizedAccessException(SessionEndedMessage);
        }

        var usingRecoveryCode = string.IsNullOrWhiteSpace(body.Code);
        Domain.Entities.RecoveryCode? recoveryCode = null;
        if (usingRecoveryCode)
        {
            recoveryCode = await _recoveryCodes.GetUnusedAsync(user.Id, RecoveryCodes.Hash(body.RecoveryCode ?? ""), cancellationToken);
            if (recoveryCode is null)
            {
                await FailAsync(user, now, "recoveryCode", TwoFactorLoginHandler.WrongRecoveryCodeMessage, cancellationToken);
            }
        }
        else
        {
            // A code works once: the one typed at sign-in can't be replayed here
            var step = Totp.Verify(_protector.Unprotect(user.TwoFactorSecret!, user.Id), body.Code, _time.GetUtcNow());
            if (step is null || !user.TryUseTwoFactorStep(step.Value))
            {
                await FailAsync(user, now, "code", TwoFactorLoginHandler.WrongCodeMessage, cancellationToken);
            }
        }

        await _transaction.RunAsync(async () =>
        {
            user.ResetFailedAttempts();
            await _users.UpdateAsync(user, cancellationToken);
            if (recoveryCode is not null)
            {
                recoveryCode.MarkUsed(now);
                await _recoveryCodes.SaveAsync(cancellationToken);
            }
            await _refreshTokens.MarkFamilyTwoFactorVerifiedAsync(session.FamilyId, now, cancellationToken);
            await _audit.WriteAsync(user.Id, "user.2fa_verified", "User", user.Id,
                new { user.Username, Method = usingRecoveryCode ? "recovery_code" : "code" }, cancellationToken);
            return true;
        }, cancellationToken);

        return new TwoFactorVerified(now + _policy.StepUpWindow);
    }

    private void RefuseWhenOff()
    {
        if (!_policy.Enabled)
        {
            throw new ConflictException(TwoFactorPolicy.DisabledMessage);
        }
    }

    private async Task<User> GetSignedInUserAsync(Guid userId, Guid? tenantId, CancellationToken cancellationToken)
    {
        var user = await _users.GetByIdAsync(userId, cancellationToken);
        if (user is null || !await _accountAccess.CanSignInAsync(user, tenantId, cancellationToken))
        {
            throw new UnauthorizedAccessException(SessionEndedMessage);
        }
        if (user.IsLockedAt(_time.GetUtcNow().UtcDateTime))
        {
            await _refreshTokens.RevokeAllActiveForUserAsync(user.Id, cancellationToken);
            throw new UnauthorizedAccessException(SignedOutMessage);
        }
        return user;
    }

    private async Task FailAsync(User user, DateTime now, string field, string message, CancellationToken cancellationToken)
    {
        user.RecordFailedLogin(now);
        await _users.UpdateAsync(user, cancellationToken);
        if (user.IsLockedAt(now))
        {
            await _refreshTokens.RevokeAllActiveForUserAsync(user.Id, cancellationToken);
            throw new UnauthorizedAccessException(SignedOutMessage);
        }
        throw new FieldErrorsException(field, message);
    }
}
