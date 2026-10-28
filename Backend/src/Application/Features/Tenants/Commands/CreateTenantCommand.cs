using MediatR;

namespace PermissionApp.Application.Features.Tenants;

public sealed record CreateTenantCommand(string Name, string Code, string? Description) : IRequest<Guid>;
