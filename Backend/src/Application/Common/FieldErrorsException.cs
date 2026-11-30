namespace PermissionApp.Application.Common;

/// <summary>
/// Submitted values were checked against stored data and rejected (for example a wrong
/// current password). Sent back as 400 with the messages per form field.
/// </summary>
public sealed class FieldErrorsException : Exception
{
    public FieldErrorsException(string field, string message)
        : base("Some fields are not valid.")
    {
        FieldErrors = new Dictionary<string, string> { [field] = message };
    }

    public FieldErrorsException(IReadOnlyDictionary<string, string> fieldErrors)
        : base("Some fields are not valid.")
    {
        FieldErrors = fieldErrors;
    }

    public IReadOnlyDictionary<string, string> FieldErrors { get; }
}
