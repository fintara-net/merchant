using PermissionApp.Domain.Entities;
using PermissionApp.Domain.Enums;

namespace PermissionApp.Tests.Domain;

public class UserTests
{
    private static User NewUser() => new("admin", "admin@fintara.test", "hash", "Super", "Admin", null);

    [Fact]
    public void New_user_is_active_and_unlocked()
    {
        var user = NewUser();

        Assert.Equal(UserStatus.Active, user.Status);
        Assert.False(user.IsLocked);
        Assert.Equal(0, user.FailedLoginAttempts);
    }

    [Fact]
    public void Successful_login_resets_failed_attempts()
    {
        var user = NewUser();
        user.RecordFailedLogin();
        user.RecordFailedLogin();

        user.RecordSuccessfulLogin();

        Assert.Equal(0, user.FailedLoginAttempts);
        Assert.NotNull(user.LastLoginAt);
    }
}
