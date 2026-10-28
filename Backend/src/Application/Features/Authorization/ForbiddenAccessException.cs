namespace PermissionApp.Application.Features.Authorization;

/// <summary>
/// Thrown when a caller is properly authenticated and holds the right permission,
/// but is trying to act on a specific resource outside their tenant scope.
/// Maps to 403 Forbidden at the controller, distinct from UnauthorizedAccessException (401).
/// </summary>
public sealed class ForbiddenAccessException : Exception
{
    public ForbiddenAccessException(string message) : base(message)
    {
    }
}
