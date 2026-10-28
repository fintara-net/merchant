using MediatR;
using PermissionApp.Application.Features.Authorization;

namespace PermissionApp.Application.Features.Users;

public sealed class DeleteUserHandler : IRequestHandler<DeleteUserCommand, bool>
{
    private readonly IUserRepository _userRepository;
    private readonly ISuperAdminGuard _superAdminGuard;

    public DeleteUserHandler(IUserRepository userRepository, ISuperAdminGuard superAdminGuard)
    {
        _userRepository = userRepository;
        _superAdminGuard = superAdminGuard;
    }

    public async Task<bool> Handle(DeleteUserCommand request, CancellationToken cancellationToken)
    {
        var user = await _userRepository.GetByIdAsync(request.Id, cancellationToken);
        if (user is null)
        {
            return false;
        }

        if (await _superAdminGuard.IsProtectedSuperAdminAsync(request.Id, cancellationToken))
        {
            throw new InvalidOperationException("The super-admin account cannot be deleted.");
        }

        if (request.Id == request.CallerId)
        {
            throw new InvalidOperationException("You cannot delete your own account.");
        }

        await _userRepository.DeleteAsync(user, cancellationToken);
        return true;
    }
}
