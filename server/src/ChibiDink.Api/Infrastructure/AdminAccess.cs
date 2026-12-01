using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ChibiDink.Infrastructure.Identity;
using ChibiDink.Infrastructure.Persistence;

namespace ChibiDink.Api.Infrastructure;

/// <summary>What the signed-in player may do with sign-up links. A manager's <see cref="MemberLimit"/> is null for admins (no limit).</summary>
public sealed record LinkAccess(Guid UserId, bool IsAdmin, bool IsManager, int? MemberLimit)
{
    public bool CanMakeLinks => IsAdmin || IsManager;
}

/// <summary>
/// Admins: the accounts whose email is listed in the Admin:Emails setting (on Render: Admin__Emails, several
/// separated by commas). Managers: players an admin added (the Managers table). Checked on every request, so
/// changes take effect without anyone signing in again.
/// </summary>
public sealed class AdminAccess(UserManager<AppUser> users, AppDbContext db, IConfiguration config)
{
    private HashSet<string> AdminEmails() =>
        (config["Admin:Emails"] ?? "")
        .Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .ToHashSet(StringComparer.OrdinalIgnoreCase);

    public bool IsAdminEmail(string? email) => email is not null && AdminEmails().Contains(email);

    /// <summary>Null for players who can't make links.</summary>
    public async Task<LinkAccess?> GetAsync(ClaimsPrincipal principal, CancellationToken ct)
    {
        if (!Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var id)) return null;
        var user = await users.FindByIdAsync(id.ToString());
        if (user is not { EmailConfirmed: true }) return null;
        if (IsAdminEmail(user.Email)) return new LinkAccess(id, true, false, null);
        var manager = await db.Managers.AsNoTracking().FirstOrDefaultAsync(m => m.UserId == id, ct);
        return manager is null ? null : new LinkAccess(id, false, true, manager.MemberLimit);
    }
}
