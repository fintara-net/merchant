using MediatR;

namespace PermissionApp.Application.Features.Users;

public sealed record CreateUserCommand(
    string Username,
    string Email,
    string Password,
    string FirstName,
    string LastName,
    string? PhoneNumber) : IRequest<Guid>;
