using MediatR;

namespace PermissionApp.Application.Features.Users;

public sealed class UnlockUserHandler : IRequestHandler<UnlockUserCommand, bool>
{
    private readonly IUserRepository _userRepository;
    private readonly TimeProvider _timeProvider;

    public UnlockUserHandler(IUserRepository userRepository, TimeProvider timeProvider)
    {
        _userRepository = userRepository;
        _timeProvider = timeProvider;
    }

    public async Task<bool> Handle(UnlockUserCommand request, CancellationToken cancellationToken)
    {
        var user = await _userRepository.GetByIdAsync(request.Id, cancellationToken);
        if (user is null)
        {
            return false;
        }

        user.Unlock(_timeProvider.GetUtcNow().UtcDateTime);
        await _userRepository.UpdateAsync(user, cancellationToken);
        return true;
    }
}
