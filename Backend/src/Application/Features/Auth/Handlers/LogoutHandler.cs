using System.Security.Cryptography;
using System.Text;
using MediatR;

namespace PermissionApp.Application.Features.Auth;

public sealed class LogoutHandler : IRequestHandler<LogoutRequest>
{
    private readonly IRefreshTokenRepository _refreshTokenRepository;

    public LogoutHandler(IRefreshTokenRepository refreshTokenRepository)
    {
        _refreshTokenRepository = refreshTokenRepository;
    }

    public async Task Handle(LogoutRequest request, CancellationToken cancellationToken)
    {
        var tokenHash = HashRefreshToken(request.RawToken);
        var existingToken = await _refreshTokenRepository.GetByTokenHashAsync(tokenHash, cancellationToken);

        if (existingToken is null)
        {
            throw new UnauthorizedAccessException("Invalid refresh token.");
        }

        if (!existingToken.IsRevoked)
        {
            existingToken.Revoke();
            await _refreshTokenRepository.UpdateAsync(existingToken, cancellationToken);
        }
    }

    private static string HashRefreshToken(string rawToken)
    {
        return Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(rawToken)));
    }
}
