using PermissionApp.Application.Features.Authorization;
using FluentValidation;
using MediatR;
using PermissionApp.Application.Common;
using PermissionApp.Application.Features.Users;

namespace PermissionApp.Application.Features.Authentication.TwoFactor;

/// <summary>Body of POST /api/v1/auth/login/2fa: the ticket from the password step and one code.</summary>
public sealed record TwoFactorLoginRequest(string Ticket, string? Code, string? RecoveryCode) : IRequest<LoginResult>;

public sealed class TwoFactorLoginRequestValidator : AbstractValidator<TwoFactorLoginRequest>
{
    public TwoFactorLoginRequestValidator()
    {
        RuleFor(x => x.Ticket).NotEmpty().MaximumLength(2000);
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

/// <summary>
/// Second step of sign-in for users with 2FA. A wrong code counts towards the same lockout
/// as wrong passwords; a code (or recovery code) works only once.
/// </summary>
public sealed class TwoFactorLoginHandler : IRequestHandler<TwoFactorLoginRequest, LoginResult>
{
    public const string TicketExpiredMessage = "Your sign-in timed out. Please sign in again.";
    public const string TooManyAttemptsMessage = "Too many wrong codes. Please try again in 15 minutes.";
    public const string WrongCodeMessage = "That code isn't right. Check your app and try again.";
    public const string WrongRecoveryCodeMessage = "That recovery code isn't right or has already been used.";

    private readonly IJwtTokenGenerator _jwt;
    private readonly IUserRepository _users;
    private readonly IRecoveryCodeRepository _recoveryCodes;
    private readonly IEffectivePermissionsResolver _permissions;
    private readonly ISecretProtector _protector;
    private readonly AccountAccess _accountAccess;
    private readonly SessionIssuer _sessions;
    private readonly ITransactionRunner _transaction;
    private readonly IAuditLog _audit;
    private readonly TwoFactorPolicy _policy;
    private readonly TimeProvider _time;

    public TwoFactorLoginHandler(
        IJwtTokenGenerator jwt,
        IUserRepository users,
        IRecoveryCodeRepository recoveryCodes,
        IEffectivePermissionsResolver permissions,
        ISecretProtector protector,
        AccountAccess accountAccess,
        SessionIssuer sessions,
        ITransactionRunner transaction,
        IAuditLog audit,
        TwoFactorPolicy policy,
        TimeProvider time)
    {
        _policy = policy;
        _jwt = jwt;
        _users = users;
        _recoveryCodes = recoveryCodes;
        _permissions = permissions;
        _protector = protector;
        _accountAccess = accountAccess;
        _sessions = sessions;
        _transaction = transaction;
        _audit = audit;
        _time = time;
    }

    public async Task<LoginResult> Handle(TwoFactorLoginRequest request, CancellationToken cancellationToken)
    {
        var now = _time.GetUtcNow().UtcDateTime;
        var ticket = _jwt.ReadTwoFactorTicket(request.Ticket, now)
            ?? throw new UnauthorizedAccessException(TicketExpiredMessage);

        var user = await _users.GetByIdAsync(ticket.UserId, cancellationToken);
        // 2FA reset by an admin, or switched off, since the password step: start again
        if (user is null || !_policy.AsksCodeAtSignIn(user))
        {
            throw new UnauthorizedAccessException(TicketExpiredMessage);
        }
        if (user.IsLockedAt(now))
        {
            throw new UnauthorizedAccessException(TooManyAttemptsMessage);
        }
        if (!await _accountAccess.CanSignInAsync(user, ticket.TenantId, cancellationToken))
        {
            throw new UnauthorizedAccessException(LoginHandler.InvalidCredentialsMessage);
        }

        var usingRecoveryCode = string.IsNullOrWhiteSpace(request.Code);
        Domain.Entities.RecoveryCode? recoveryCode = null;
        bool accepted;
        if (usingRecoveryCode)
        {
            recoveryCode = await _recoveryCodes.GetUnusedAsync(
                user.Id, RecoveryCodes.Hash(request.RecoveryCode ?? ""), cancellationToken);
            accepted = recoveryCode is not null;
        }
        else
        {
            var secret = _protector.Unprotect(user.TwoFactorSecret!, user.Id);
            var step = Totp.Verify(secret, request.Code, _time.GetUtcNow());
            accepted = step is not null && user.TryUseTwoFactorStep(step.Value);
        }

        if (!accepted)
        {
            user.RecordFailedLogin(now);
            await _users.UpdateAsync(user, cancellationToken);
            if (user.IsLockedAt(now))
            {
                throw new UnauthorizedAccessException(TooManyAttemptsMessage);
            }
            throw usingRecoveryCode
                ? new FieldErrorsException("recoveryCode", WrongRecoveryCodeMessage)
                : new FieldErrorsException("code", WrongCodeMessage);
        }

        var roleCodes = await _permissions.ResolveRoleCodesAsync(user.Id, ticket.TenantId, cancellationToken);
        if (ticket.TenantId is null && roleCodes.Count == 0)
        {
            throw new UnauthorizedAccessException(LoginHandler.InvalidCredentialsMessage);
        }

        return await _transaction.RunAsync(async () =>
        {
            user.RecordSuccessfulLogin(now);
            await _users.UpdateAsync(user, cancellationToken);

            if (recoveryCode is not null)
            {
                recoveryCode.MarkUsed(now);
                await _recoveryCodes.SaveAsync(cancellationToken);
                var left = await _recoveryCodes.CountUnusedAsync(user.Id, cancellationToken);
                await _audit.WriteAsync(user.Id, "user.2fa_recovery_code_used", "User", user.Id,
                    new { user.Username, recoveryCodesLeft = left }, cancellationToken);
            }

            // The code counts as the first 2FA check of this sign-in
            return await _sessions.IssueAsync(user, ticket.TenantId, roleCodes, now, cancellationToken, twoFactorVerified: true);
        }, cancellationToken);
    }
}
