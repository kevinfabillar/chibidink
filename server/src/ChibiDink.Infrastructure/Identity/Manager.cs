namespace ChibiDink.Infrastructure.Identity;

/// <summary>
/// A player an admin allowed to make sign-up links. Everyone who signs up with their links is one of their
/// members, up to <see cref="MemberLimit"/> (set by the admin). Open links count toward the limit, so a manager
/// can't send out more links than they have spots for.
/// </summary>
public sealed class Manager
{
    public const int DefaultMemberLimit = 100;
    public const int MaxMemberLimit = 10_000;

    private Manager() { }

    public Guid UserId { get; private set; }
    public int MemberLimit { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public static Manager Create(Guid userId, int memberLimit, DateTimeOffset now) =>
        new() { UserId = userId, MemberLimit = Clamp(memberLimit), CreatedAt = now };

    public void SetMemberLimit(int limit) => MemberLimit = Clamp(limit);

    private static int Clamp(int limit) => Math.Clamp(limit, 1, MaxMemberLimit);
}
