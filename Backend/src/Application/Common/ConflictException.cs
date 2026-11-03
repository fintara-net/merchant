namespace PermissionApp.Application.Common;

/// <summary>
/// A value that must be unique is already in use. <see cref="FieldErrors"/> maps form field
/// names (as the dashboard names them, e.g. "swiftCode" or "login.username") to messages.
/// </summary>
public sealed class ConflictException : Exception
{
    public ConflictException(IReadOnlyDictionary<string, string> fieldErrors)
        : base("Some values are already in use.")
    {
        FieldErrors = fieldErrors;
    }

    public IReadOnlyDictionary<string, string> FieldErrors { get; }
}
