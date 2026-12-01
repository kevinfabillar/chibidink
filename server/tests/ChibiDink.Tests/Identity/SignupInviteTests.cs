using ChibiDink.Infrastructure.Identity;

namespace ChibiDink.Tests.Identity;

/// <summary>Sign-up links: one account each, 7 days, and an admin can turn one off.</summary>
public sealed class SignupInviteTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_new_link_works_for_seven_days()
    {
        var invite = SignupInvite.Create(Guid.NewGuid(), Now);

        Assert.Equal(22, invite.Code.Length);
        Assert.True(invite.CanBeUsedBy(null, Now.AddDays(6)));
        Assert.False(invite.CanBeUsedBy(null, Now.AddDays(7)));
    }

    [Fact]
    public void A_used_link_makes_no_more_accounts_but_its_own_account_can_retry()
    {
        var invite = SignupInvite.Create(Guid.NewGuid(), Now);
        var account = Guid.NewGuid();
        invite.MarkUsed(account, Now);

        Assert.False(invite.CanBeUsedBy(null, Now));
        Assert.False(invite.CanBeUsedBy(Guid.NewGuid(), Now));
        Assert.True(invite.CanBeUsedBy(account, Now)); // same person signing up again before verifying
    }

    [Fact]
    public void A_revoked_link_stops_working()
    {
        var invite = SignupInvite.Create(Guid.NewGuid(), Now);
        invite.Revoke(Now);

        Assert.False(invite.CanBeUsedBy(null, Now));
    }

    [Fact]
    public void Every_link_is_different()
    {
        var codes = Enumerable.Range(0, 100).Select(_ => SignupInvite.Create(Guid.NewGuid(), Now).Code).ToHashSet();
        Assert.Equal(100, codes.Count);
    }
}

/// <summary>Managers: the member limit an admin sets stays within sensible bounds.</summary>
public sealed class ManagerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_manager_gets_the_limit_the_admin_sets()
    {
        var manager = Manager.Create(Guid.NewGuid(), Manager.DefaultMemberLimit, Now);
        Assert.Equal(100, manager.MemberLimit);

        manager.SetMemberLimit(250);
        Assert.Equal(250, manager.MemberLimit);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(-5, 1)]
    [InlineData(1_000_000, Manager.MaxMemberLimit)]
    public void The_limit_stays_within_bounds(int asked, int expected) =>
        Assert.Equal(expected, Manager.Create(Guid.NewGuid(), asked, Now).MemberLimit);
}
