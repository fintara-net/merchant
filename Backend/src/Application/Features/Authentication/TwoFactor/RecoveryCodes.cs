using System.Security.Cryptography;
using System.Text;
using PermissionApp.Domain.Entities;

namespace PermissionApp.Application.Features.Authentication.TwoFactor;

/// <summary>
/// One-time recovery codes like "K7QM2-XR4TD". 10 characters from 30 easy-to-read ones is
/// about 49 bits each: far too many to guess, so a fast SHA-256 hash is enough to store them.
/// </summary>
public static class RecoveryCodes
{
    public const int Count = 10;

    // No 0/O, 1/I/L or U, so codes are easy to read back and type
    private const string Alphabet = "ABCDEFGHJKMNPQRSTVWXYZ23456789";
    private const int GroupLength = 5;

    public static string Generate()
    {
        var chars = new char[GroupLength * 2];
        for (var i = 0; i < chars.Length; i++)
        {
            chars[i] = Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)];
        }
        return $"{new string(chars, 0, GroupLength)}-{new string(chars, GroupLength, GroupLength)}";
    }

    /// <summary>Ignores case, spaces and dashes, so the code can be typed any way.</summary>
    public static string Hash(string code)
    {
        var normalized = new string(code.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
        return Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)));
    }

    /// <summary>A fresh set: the plain codes to show once, and the rows to store.</summary>
    public static (IReadOnlyList<string> Codes, IReadOnlyList<RecoveryCode> Rows) CreateSet(Guid userId, DateTime utcNow)
    {
        var codes = Enumerable.Range(0, Count).Select(_ => Generate()).ToList();
        var rows = codes.Select(c => new RecoveryCode(userId, Hash(c), utcNow)).ToList();
        return (codes, rows);
    }
}

public interface IRecoveryCodeRepository
{
    /// <summary>Replaces all of the user's codes with a new set.</summary>
    Task ReplaceAllAsync(Guid userId, IReadOnlyList<RecoveryCode> codes, CancellationToken cancellationToken = default);

    Task<RecoveryCode?> GetUnusedAsync(Guid userId, string codeHash, CancellationToken cancellationToken = default);

    Task<int> CountUnusedAsync(Guid userId, CancellationToken cancellationToken = default);

    Task DeleteAllAsync(Guid userId, CancellationToken cancellationToken = default);

    Task SaveAsync(CancellationToken cancellationToken = default);
}
