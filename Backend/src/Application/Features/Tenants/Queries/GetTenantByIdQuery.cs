using MediatR;

namespace PermissionApp.Application.Features.Tenants;

public sealed record GetTenantByIdQuery(Guid Id) : IRequest<TenantResponse?>;
