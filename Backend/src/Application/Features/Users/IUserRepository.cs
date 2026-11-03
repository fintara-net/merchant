using PermissionApp.Domain.Entities;

namespace PermissionApp.Application.Features.Users;

public interface IUserRepository
{
    Task AddAsync(User user, CancellationToken cancellationToken = default);
    Task<User?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<User?> GetByUsernameAsync(string username, CancellationToken cancellationToken = default);

    /// <summary>Finds a user for sign-in by email (when the value contains "@") or username, ignoring case.</summary>
    Task<User?> GetByLoginAsync(string login, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<User>> GetAllAsync(CancellationToken cancellationToken = default);
    Task UpdateAsync(User user, CancellationToken cancellationToken = default);
    Task DeleteAsync(User user, CancellationToken cancellationToken = default);

    Task<bool> IsUsernameTakenAsync(string username, Guid? exceptUserId = null, CancellationToken cancellationToken = default);

    Task<bool> IsEmailTakenAsync(string email, Guid? exceptUserId = null, CancellationToken cancellationToken = default);

    Task<UserSearchResult> SearchAsync(UserSearch search, CancellationToken cancellationToken = default);

    /// <summary>The first login (by creation time) of each given organisation, keyed by organisation id.</summary>
    Task<IReadOnlyDictionary<Guid, string>> GetFirstLoginUsernamesAsync(IReadOnlyCollection<Guid> organisationIds, CancellationToken cancellationToken = default);
}
