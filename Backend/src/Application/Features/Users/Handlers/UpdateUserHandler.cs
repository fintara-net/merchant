using MediatR;
using PermissionApp.Application.Features.Authorization;

namespace PermissionApp.Application.Features.Users;

public sealed class UpdateUserHandler : IRequestHandler<UpdateUserCommand, bool>
{
    private readonly IUserRepository _userRepository;
    private readonly ISuperAdminGuard _superAdminGuard;

    public UpdateUserHandler(IUserRepository userRepository, ISuperAdminGuard superAdminGuard)
    {
        _userRepository = userRepository;
        _superAdminGuard = superAdminGuard;
    }

    public async Task<bool> Handle(UpdateUserCommand request, CancellationToken cancellationToken)
    {
        var user = await _userRepository.GetByIdAsync(request.Id, cancellationToken);
        if (user is null)
        {
            return false;
        }

        if (await _superAdminGuard.IsProtectedSuperAdminAsync(request.Id, cancellationToken))
        {
            throw new InvalidOperationException("The super-admin account's profile cannot be modified.");
        }

        user.UpdateDetails(request.Email, request.FirstName, request.LastName, request.PhoneNumber);
        await _userRepository.UpdateAsync(user, cancellationToken);
        return true;
    }
}
