namespace PermissionApp.Application.Common;

/// <summary>Collects "already in use" errors per field, then throws them all at once.</summary>
public sealed class DuplicateCheck
{
    private readonly Dictionary<string, string> _errors = [];

    public async Task<DuplicateCheck> AddIfAsync(Task<bool> isTaken, string field, string message)
    {
        if (await isTaken)
        {
            _errors.TryAdd(field, message);
        }
        return this;
    }

    public void ThrowIfAny()
    {
        if (_errors.Count > 0)
        {
            throw new ConflictException(_errors);
        }
    }
}
