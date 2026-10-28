using MediatR;

namespace PermissionApp.Application.Features.Tenants;

public sealed record UpdateTenantCommand(Guid Id, string Name, string Code, string? Description) : IRequest<bool>;
