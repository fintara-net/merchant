using MediatR;
using PermissionApp.Application.Features.Authorization;
using PermissionApp.Domain.Enums;

namespace PermissionApp.Application.Features.Users;

public sealed class ChangeUserStatusHandler : IRequestHandler<ChangeUserStatusCommand, bool>
{
    private readonly IUserRepository _userRepository;
    private readonly ISuperAdminGuard _superAdminGuard;

    public ChangeUserStatusHandler(IUserRepository userRepository, ISuperAdminGuard superAdminGuard)
    {
        _userRepository = userRepository;
        _superAdminGuard = superAdminGuard;
    }

    public async Task<bool> Handle(ChangeUserStatusCommand request, CancellationToken cancellationToken)
    {
        var user = await _userRepository.GetByIdAsync(request.Id, cancellationToken);
        if (user is null)
        {
            return false;
        }

        if (await _superAdminGuard.IsProtectedSuperAdminAsync(request.Id, cancellationToken))
        {
            throw new InvalidOperationException("The super-admin account's status cannot be changed.");
        }

        if (request.NewStatus is UserStatus.Suspended or UserStatus.Deactivated && request.Id == request.CallerId)
        {
            throw new InvalidOperationException("You cannot suspend or deactivate your own account.");
        }

        switch (request.NewStatus)
        {
            case UserStatus.Active:
                user.Activate();
                break;
            case UserStatus.Suspended:
                user.Suspend();
                break;
            case UserStatus.Deactivated:
                user.Deactivate();
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(request), request.NewStatus, "Unsupported user status transition.");
        }

        await _userRepository.UpdateAsync(user, cancellationToken);
        return true;
    }
}
