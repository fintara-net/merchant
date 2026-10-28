namespace PermissionApp.Application.Features.Users;

public sealed record UpdateUserRequest(string Email, string FirstName, string LastName, string? PhoneNumber);
