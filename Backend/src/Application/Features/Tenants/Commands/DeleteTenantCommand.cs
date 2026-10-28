using MediatR;

namespace PermissionApp.Application.Features.Tenants;

public sealed record DeleteTenantCommand(Guid Id) : IRequest<bool>;
