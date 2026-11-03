using PermissionApp.Domain.Entities;
using PermissionApp.Domain.Enums;

namespace PermissionApp.Tests.Domain;

public class UserTests
{
    private static readonly DateTime Now = new(2026, 11, 2, 10, 0, 0, DateTimeKind.Utc);

    private static User NewUser() => new("admin", "admin@fintara.test", "hash", "Super", "Admin", null, UserType.SuperAdmin, null);

    private static void FailTimes(User user, int times, DateTime at)
    {
        for (var i = 0; i < times; i++)
        {
            user.RecordFailedLogin(at);
        }
    }

    [Fact]
    public void New_user_is_active_and_unlocked()
    {
        var user = NewUser();

        Assert.Equal(UserStatus.Active, user.Status);
        Assert.False(user.IsLockedAt(Now));
    }

    [Fact]
    public void Four_wrong_passwords_do_not_lock()
    {
        var user = NewUser();
        FailTimes(user, 4, Now);

        Assert.False(user.IsLockedAt(Now));
    }

    [Fact]
    public void Five_wrong_passwords_lock_for_fifteen_minutes()
    {
        var user = NewUser();
        FailTimes(user, 5, Now);

        Assert.True(user.IsLockedAt(Now));
        Assert.True(user.IsLockedAt(Now.AddMinutes(14)));
        Assert.False(user.IsLockedAt(Now.AddMinutes(15)));
    }

    [Fact]
    public void After_a_lock_runs_out_the_count_starts_again()
    {
        var user = NewUser();
        FailTimes(user, 5, Now);

        var later = Now.AddMinutes(16);
        FailTimes(user, 4, later);

        Assert.False(user.IsLockedAt(later));
    }

    [Fact]
    public void Successful_login_clears_failures()
    {
        var user = NewUser();
        FailTimes(user, 4, Now);

        user.RecordSuccessfulLogin(Now);
        user.RecordFailedLogin(Now);

        Assert.False(user.IsLockedAt(Now));
        Assert.Equal(1, user.FailedLoginAttempts);
        Assert.Equal(Now, user.LastLoginAt);
    }

    [Fact]
    public void Admin_can_unlock_early()
    {
        var user = NewUser();
        FailTimes(user, 5, Now);

        user.Unlock(Now);

        Assert.False(user.IsLockedAt(Now));
    }

    [Fact]
    public void Unlocking_an_unlocked_user_fails()
    {
        Assert.Throws<InvalidOperationException>(() => NewUser().Unlock(Now));
    }
}
