using MediatR;

namespace PermissionApp.Application.Features.Users;

public sealed record UpdateUserCommand(Guid Id, string Email, string FirstName, string LastName, string? PhoneNumber) : IRequest<bool>;
