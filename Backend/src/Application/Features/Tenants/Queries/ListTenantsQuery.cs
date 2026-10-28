using MediatR;

namespace PermissionApp.Application.Features.Tenants;

public sealed record ListTenantsQuery : IRequest<IReadOnlyList<TenantResponse>>;
