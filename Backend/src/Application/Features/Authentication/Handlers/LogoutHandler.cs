using MediatR;

namespace PermissionApp.Application.Features.Authentication;

/// <summary>Ends the session behind a refresh token. Unknown or already-ended tokens are ignored.</summary>
public sealed class LogoutHandler : IRequestHandler<LogoutRequest>
{
    private readonly IRefreshTokenRepository _refreshTokenRepository;

    public LogoutHandler(IRefreshTokenRepository refreshTokenRepository)
    {
        _refreshTokenRepository = refreshTokenRepository;
    }

    public async Task Handle(LogoutRequest request, CancellationToken cancellationToken)
    {
        var existingToken = await _refreshTokenRepository.GetByTokenHashAsync(RefreshTokens.Hash(request.RawToken), cancellationToken);

        if (existingToken is { IsRevoked: false })
        {
            existingToken.Revoke();
            await _refreshTokenRepository.UpdateAsync(existingToken, cancellationToken);
        }
    }
}
