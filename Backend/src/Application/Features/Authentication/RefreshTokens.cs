using System.Security.Cryptography;
using System.Text;

namespace PermissionApp.Application.Features.Authentication;

/// <summary>Creates refresh tokens and hashes them. Only the hash is ever stored.</summary>
public static class RefreshTokens
{
    public static string Generate() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));

    public static string Hash(string rawToken) =>
        Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(rawToken)));
}
