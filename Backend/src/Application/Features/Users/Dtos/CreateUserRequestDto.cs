namespace PermissionApp.Application.Features.Users;

public sealed record CreateUserRequestDto(
    string Username,
    string Email,
    string Password,
    string FirstName,
    string LastName,
    string? PhoneNumber);
