using MediatR;
using PermissionApp.Application.Features.Authorization;

namespace PermissionApp.Application.Features.Users;

public sealed class UserQueryHandler :
    IRequestHandler<GetUserByIdQuery, UserResponse?>,
    IRequestHandler<ListUsersQuery, IReadOnlyList<UserResponse>>
{
    private readonly IUserRepository _userRepository;
    private readonly IUserTenantRepository _userTenantRepository;

    public UserQueryHandler(IUserRepository userRepository, IUserTenantRepository userTenantRepository)
    {
        _userRepository = userRepository;
        _userTenantRepository = userTenantRepository;
    }

    public async Task<UserResponse?> Handle(GetUserByIdQuery request, CancellationToken cancellationToken)
    {
        var user = await _userRepository.GetByIdAsync(request.Id, cancellationToken);
        if (user is null)
        {
            return null;
        }

        if (request.CallerTenantId is not null)
        {
            var tenantIds = await _userTenantRepository.GetTenantIdsAsync(request.Id, cancellationToken);
            if (!tenantIds.Contains(request.CallerTenantId.Value))
            {
                throw new ForbiddenAccessException("You do not have access to this user's data.");
            }
        }

        return UserMapper.ToResponse(user);
    }

    public async Task<IReadOnlyList<UserResponse>> Handle(ListUsersQuery request, CancellationToken cancellationToken)
    {
        var users = await _userRepository.GetAllAsync(cancellationToken);

        if (request.CallerTenantId is not null)
        {
            var tenantUserIds = await _userTenantRepository.GetUserIdsAsync(request.CallerTenantId.Value, cancellationToken);
            users = users.Where(u => tenantUserIds.Contains(u.Id)).ToList();
        }

        return users.Select(UserMapper.ToResponse).ToList();
    }
}
