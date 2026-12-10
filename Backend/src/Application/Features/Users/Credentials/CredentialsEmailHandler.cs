using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PermissionApp.Application.Common;
using PermissionApp.Application.Common.Email;
using PermissionApp.Application.Common.Outbox;
using PermissionApp.Application.Features.Authentication;
using PermissionApp.Domain.Entities;
using PermissionApp.Domain.Enums;

namespace PermissionApp.Application.Features.Users.Credentials;

/// <summary>
/// Emails a user a new temporary password (outbox kind "user.credentials").
/// The password is made at the moment of sending and only its hash is saved, so it is never
/// stored anywhere else. Each attempt makes a new one: a password from a failed attempt never works.
/// </summary>
public sealed class CredentialsEmailHandler : IOutboxHandler
{
    public const string Kind = "user.credentials";

    /// <summary>Audit entries written by the worker, not by a person</summary>
    public static readonly Guid SystemActor = Guid.Empty;

    private readonly IUserRepository _users;
    private readonly IRefreshTokenRepository _refreshTokens;
    private readonly IPasswordHasher<User> _passwordHasher;
    private readonly ITransactionRunner _transaction;
    private readonly IAuditLog _audit;
    private readonly IEmailSender _email;
    private readonly CredentialsEmailSettings _settings;
    private readonly TimeProvider _time;
    private readonly ILogger<CredentialsEmailHandler> _logger;

    public CredentialsEmailHandler(
        IUserRepository users,
        IRefreshTokenRepository refreshTokens,
        IPasswordHasher<User> passwordHasher,
        ITransactionRunner transaction,
        IAuditLog audit,
        IEmailSender email,
        IOptions<CredentialsEmailSettings> settings,
        TimeProvider time,
        ILogger<CredentialsEmailHandler> logger)
    {
        _users = users;
        _refreshTokens = refreshTokens;
        _passwordHasher = passwordHasher;
        _transaction = transaction;
        _audit = audit;
        _email = email;
        _settings = settings.Value;
        _time = time;
        _logger = logger;
    }

    string IOutboxHandler.Kind => Kind;

    public async Task HandleAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await _users.GetByIdAsync(userId, cancellationToken);
        // Gone, or already handled (e.g. an older queued email after a resend was delivered)
        if (user is null || user.CredentialDelivery != CredentialDelivery.Pending)
        {
            return;
        }
        if (!_settings.HasLoginUrl)
        {
            throw new OutboxRetryException("Email:LoginUrl is not set");
        }

        // Saved before sending: if the email then fails, this password is simply never known
        var temporaryPassword = TemporaryPassword.Generate();
        await _transaction.RunAsync(async () =>
        {
            user.SetTemporaryPassword(_passwordHasher.HashPassword(user, temporaryPassword));
            var now = _time.GetUtcNow().UtcDateTime;
            if (!user.IsLockedByAdmin && user.IsLockedAt(now))
            {
                user.Unlock(now);
            }
            await _users.UpdateAsync(user, cancellationToken);
            await _refreshTokens.RevokeAllActiveForUserAsync(user.Id, cancellationToken);
            return true;
        }, cancellationToken);

        try
        {
            await _email.SendAsync(
                CredentialsEmail.Build(user.Email, user.Username, temporaryPassword, _settings.LoginUrl!), cancellationToken);
        }
        catch (EmailDeliveryException ex)
        {
            throw new OutboxRetryException(ex.Message);
        }

        await _transaction.RunAsync(async () =>
        {
            user.CredentialsDelivered();
            await _users.UpdateAsync(user, cancellationToken);
            await _audit.WriteAsync(SystemActor, "user.credentials_emailed", "User", user.Id, new { user.Username }, cancellationToken);
            return true;
        }, cancellationToken);
        _logger.LogInformation("Credentials emailed to user {UserId}", user.Id);
    }

    public async Task OnGaveUpAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await _users.GetByIdAsync(userId, cancellationToken);
        if (user is null || user.CredentialDelivery != CredentialDelivery.Pending)
        {
            return;
        }
        await _transaction.RunAsync(async () =>
        {
            user.CredentialsNotDelivered();
            await _users.UpdateAsync(user, cancellationToken);
            await _audit.WriteAsync(SystemActor, "user.credentials_not_delivered", "User", user.Id, new { user.Username }, cancellationToken);
            return true;
        }, cancellationToken);
        _logger.LogWarning("Credentials could not be emailed to user {UserId}; marked not delivered", user.Id);
    }
}
