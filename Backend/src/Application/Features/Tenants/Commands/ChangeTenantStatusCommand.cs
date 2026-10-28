using MediatR;
using PermissionApp.Domain.Enums;

namespace PermissionApp.Application.Features.Tenants;

public sealed record ChangeTenantStatusCommand(Guid Id, TenantStatus NewStatus) : IRequest<bool>;
