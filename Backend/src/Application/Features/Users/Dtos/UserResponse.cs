namespace PermissionApp.Application.Features.Users;

public sealed record UserResponse(
    Guid Id,
    string Username,
    string Email,
    string FirstName,
    string LastName,
    string? PhoneNumber,
    string Status,
    DateTime CreatedAt);
