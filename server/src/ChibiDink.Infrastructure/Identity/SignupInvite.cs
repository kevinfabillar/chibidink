using System.Security.Cryptography;

namespace ChibiDink.Infrastructure.Identity;

/// <summary>
/// A sign-up link made by an admin: creating an account needs one. Each link makes one account, then stops
/// working; an unused link expires after <see cref="Lifetime"/>. If the account it made never confirms its email
/// and is removed by the cleanup, the link works again (until it expires).
/// </summary>
public sealed class SignupInvite
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(7);

    private SignupInvite() { }

    /// <summary>The secret in the link (22 URL-safe characters).</summary>
    public string Code { get; private set; } = "";
    public Guid CreatedById { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public DateTimeOffset? RevokedAt { get; private set; }
    /// <summary>The account this link made (null while unused, or after that account was removed).</summary>
    public Guid? UsedById { get; private set; }
    public DateTimeOffset? UsedAt { get; private set; }

    public static SignupInvite Create(Guid adminId, DateTimeOffset now) => new()
    {
        Code = Convert.ToBase64String(RandomNumberGenerator.GetBytes(16)).TrimEnd('=').Replace('+', '-').Replace('/', '_'),
        CreatedById = adminId,
        CreatedAt = now,
        ExpiresAt = now + Lifetime,
    };

    /// <summary>Can make an account now (or is already the one this account was made with, for a retry before verifying).</summary>
    public bool CanBeUsedBy(Guid? existingAccount, DateTimeOffset now) =>
        RevokedAt is null && (UsedById is null ? ExpiresAt > now : UsedById == existingAccount);

    public void MarkUsed(Guid userId, DateTimeOffset now)
    {
        UsedById = userId;
        UsedAt = now;
    }

    public void Revoke(DateTimeOffset now) => RevokedAt ??= now;
}
