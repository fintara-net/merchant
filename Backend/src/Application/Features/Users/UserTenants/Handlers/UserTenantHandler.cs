using MediatR;
using PermissionApp.Application.Logging;
using PermissionApp.Domain.Entities;

namespace PermissionApp.Application.Features.Users;

public sealed class UserTenantHandler :
    IRequestHandler<AssignTenantToUserCommand>,
    IRequestHandler<RemoveTenantFromUserCommand, bool>,
    IRequestHandler<GetUserTenantsQuery, IReadOnlyList<Guid>>
{
    private readonly IUserTenantRepository _userTenantRepository;
    private readonly ILoggerHelper _loggerHelper;

    public UserTenantHandler(IUserTenantRepository userTenantRepository, ILoggerHelper loggerHelper)
    {
        _userTenantRepository = userTenantRepository;
        _loggerHelper = loggerHelper;
    }

    public async Task Handle(AssignTenantToUserCommand request, CancellationToken cancellationToken)
    {
        var existing = await _userTenantRepository.GetAsync(request.UserId, request.TenantId, cancellationToken);
        if (existing is not null)
        {
            throw new InvalidOperationException("This tenant is already assigned to the user.");
        }

        // A user's very first tenant assignment must be their default, regardless of what the
        // caller passed - otherwise a login with no explicit tenantId has nothing to fall back
        // to (GetDefaultTenantIdAsync finds nothing), even though a tenant genuinely is assigned.
        var existingTenantIds = await _userTenantRepository.GetTenantIdsAsync(request.UserId, cancellationToken);
        var isDefault = request.IsDefault || existingTenantIds.Count == 0;

        _loggerHelper.LogDetail(request, "IsDefaultComputed", new
        {
            request.UserId,
            request.TenantId,
            requestedIsDefault = request.IsDefault,
            existingTenantCount = existingTenantIds.Count,
            resolvedIsDefault = isDefault
        });

        // At most one default per user is enforced by a DB constraint now - but a bare
        // constraint would just turn "make a different tenant the default" into a unique-
        // violation 409 instead of the clean swap it should be. Clear the old default first.
        if (isDefault)
        {
            var currentDefault = await _userTenantRepository.GetDefaultAsync(request.UserId, cancellationToken);
            if (currentDefault is not null)
            {
                currentDefault.ClearDefault();
                await _userTenantRepository.UpdateAsync(currentDefault, cancellationToken);

                _loggerHelper.LogDetail(request, "PreviousDefaultCleared", new
                {
                    request.UserId,
                    previousDefaultTenantId = currentDefault.TenantId,
                    newDefaultTenantId = request.TenantId
                });
            }
        }

        var userTenant = new UserTenant(request.UserId, request.TenantId, isDefault, isActive: true);
        await _userTenantRepository.AddAsync(userTenant, cancellationToken);
    }

    public async Task<bool> Handle(RemoveTenantFromUserCommand request, CancellationToken cancellationToken)
    {
        var existing = await _userTenantRepository.GetAsync(request.UserId, request.TenantId, cancellationToken);
        if (existing is null)
        {
            return false;
        }

        await _userTenantRepository.RemoveAsync(existing, cancellationToken);
        return true;
    }

    public async Task<IReadOnlyList<Guid>> Handle(GetUserTenantsQuery request, CancellationToken cancellationToken)
    {
        var tenantIds = await _userTenantRepository.GetTenantIdsAsync(request.UserId, cancellationToken);

        if (request.CallerTenantId is not null)
        {
            return tenantIds.Where(t => t == request.CallerTenantId).ToList();
        }

        return tenantIds;
    }
}
