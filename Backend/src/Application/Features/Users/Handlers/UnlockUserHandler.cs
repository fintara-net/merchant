using MediatR;

namespace PermissionApp.Application.Features.Users;

public sealed class UnlockUserHandler : IRequestHandler<UnlockUserCommand, bool>
{
    private readonly IUserRepository _userRepository;

    public UnlockUserHandler(IUserRepository userRepository)
    {
        _userRepository = userRepository;
    }

    public async Task<bool> Handle(UnlockUserCommand request, CancellationToken cancellationToken)
    {
        var user = await _userRepository.GetByIdAsync(request.Id, cancellationToken);
        if (user is null)
        {
            return false;
        }

        user.Unlock();
        await _userRepository.UpdateAsync(user, cancellationToken);
        return true;
    }
}
