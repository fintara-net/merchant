using System.Security.Cryptography;

namespace PermissionApp.Application.Common;

/// <summary>
/// A random first password for a new login. It is shown once to the admin who created the
/// user and only its hash is stored.
/// </summary>
public static class TemporaryPassword
{
    // No look-alike characters (0/O, 1/l/I), so it can be read out or typed by hand
    private const string Alphabet = "abcdefghijkmnpqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    public static string Generate(int length = 16) =>
        RandomNumberGenerator.GetString(Alphabet, length);
}
