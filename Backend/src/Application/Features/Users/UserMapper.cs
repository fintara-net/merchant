using PermissionApp.Domain.Entities;

namespace PermissionApp.Application.Features.Users;

internal static class UserMapper
{
    public static UserResponse ToResponse(User user) => new(
        user.Id, user.Username, user.Email, user.FirstName, user.LastName, user.PhoneNumber, user.Status.ToString(), user.CreatedAt);
}
