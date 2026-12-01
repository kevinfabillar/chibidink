using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ChibiDink.Api.Infrastructure;
using ChibiDink.Infrastructure.Identity;
using ChibiDink.Infrastructure.Persistence;

namespace ChibiDink.Api.Controllers;

/// <summary>
/// Sign-up links (creating an account needs one) and managers. Admins make links without a limit and choose the
/// managers; a manager makes links for up to their member limit (members plus open links).
/// </summary>
[ApiController]
[Route("api/admin")]
public sealed class AdminController(AdminAccess access, AppDbContext db, UserManager<AppUser> users) : ControllerBase
{
    public sealed record LinkStatusDto(bool IsAdmin, bool IsManager, int? MemberLimit, int Members, int OpenLinks);

    public sealed record SignupInviteDto(
        string Code, DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt, string Status,
        string? UsedByName, DateTimeOffset? UsedAt, string? MadeByName, bool Mine);

    public sealed record ManagerDto(Guid UserId, string Name, string Email, int MemberLimit, int Members, int OpenLinks);

    public sealed record AddManagerRequest(string Email, int? MemberLimit);
    public sealed record UpdateManagerRequest(int MemberLimit);

    /// <summary>What the signed-in player may do (the app shows the link tools only to admins and managers).</summary>
    [HttpGet("status")]
    public async Task<LinkStatusDto> Status(CancellationToken ct)
    {
        var me = await access.GetAsync(User, ct);
        if (me is null) return new(false, false, null, 0, 0);
        var (members, open) = await CountsAsync(me.UserId, ct);
        return new(me.IsAdmin, me.IsManager, me.MemberLimit, members, open);
    }

    // ---- Sign-up links ------------------------------------------------------------------------

    /// <summary>Recent links, newest first: every link for admins, their own for managers.</summary>
    [HttpGet("invites")]
    public async Task<ActionResult<IReadOnlyList<SignupInviteDto>>> List(CancellationToken ct)
    {
        if (await access.GetAsync(User, ct) is not { CanMakeLinks: true } me) return Forbid();
        var now = DateTimeOffset.UtcNow;
        var rows = await (
            from i in db.SignupInvites
            where me.IsAdmin || i.CreatedById == me.UserId
            join u in db.PlayerProfiles on i.UsedById equals u.UserId into used
            from u in used.DefaultIfEmpty()
            join m in db.PlayerProfiles on i.CreatedById equals m.UserId into made
            from m in made.DefaultIfEmpty()
            orderby i.CreatedAt descending
            select new { Invite = i, UsedByName = u == null ? null : u.DisplayName, MadeByName = m == null ? null : m.DisplayName }
        ).Take(me.IsAdmin ? 100 : Manager.MaxMemberLimit).ToListAsync(ct);
        return rows.Select(r => ToDto(r.Invite, r.UsedByName, r.MadeByName, me.UserId, now)).ToList();
    }

    /// <summary>Makes a new one-account sign-up link (valid 7 days). A manager at their limit gets a 409.</summary>
    [HttpPost("invites")]
    public async Task<ActionResult<SignupInviteDto>> Create(CancellationToken ct)
    {
        if (await access.GetAsync(User, ct) is not { CanMakeLinks: true } me) return Forbid();
        if (me.MemberLimit is { } limit)
        {
            var (members, open) = await CountsAsync(me.UserId, ct);
            if (members + open >= limit)
                return Problem(statusCode: StatusCodes.Status409Conflict, title: "Member limit reached",
                    detail: open > 0
                        ? $"You have {members} members and {open} open links, which uses all {limit} of your spots. Turn off an unused link, or ask an admin for more."
                        : $"You have {members} of {limit} members. Ask an admin to raise your limit.");
        }
        var now = DateTimeOffset.UtcNow;
        var invite = SignupInvite.Create(me.UserId, now);
        db.SignupInvites.Add(invite);
        await db.SaveChangesAsync(ct);
        return ToDto(invite, null, null, me.UserId, now);
    }

    /// <summary>Turns off an unused link (admins: any link; managers: their own).</summary>
    [HttpDelete("invites/{code}")]
    public async Task<IActionResult> Revoke(string code, CancellationToken ct)
    {
        if (await access.GetAsync(User, ct) is not { CanMakeLinks: true } me) return Forbid();
        var invite = await db.SignupInvites.FirstOrDefaultAsync(i => i.Code == code && (me.IsAdmin || i.CreatedById == me.UserId), ct);
        if (invite is null) return NotFound();
        invite.Revoke(DateTimeOffset.UtcNow);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    // ---- Managers (admins only) ---------------------------------------------------------------

    [HttpGet("managers")]
    public async Task<ActionResult<IReadOnlyList<ManagerDto>>> Managers(CancellationToken ct)
    {
        if (await access.GetAsync(User, ct) is not { IsAdmin: true }) return Forbid();
        var now = DateTimeOffset.UtcNow;
        var rows = await (
            from m in db.Managers
            join p in db.PlayerProfiles on m.UserId equals p.UserId
            join u in db.Users on m.UserId equals u.Id
            orderby p.DisplayName
            select new
            {
                m.UserId, p.DisplayName, u.Email, m.MemberLimit,
                Members = db.SignupInvites.Count(i => i.CreatedById == m.UserId && i.UsedById != null),
                Open = db.SignupInvites.Count(i => i.CreatedById == m.UserId && i.UsedById == null && i.RevokedAt == null && i.ExpiresAt > now),
            }).ToListAsync(ct);
        return rows.Select(r => new ManagerDto(r.UserId, r.DisplayName, r.Email ?? "", r.MemberLimit, r.Members, r.Open)).ToList();
    }

    /// <summary>Makes a player a manager by their account email (or changes the limit if they already are one).</summary>
    [HttpPost("managers")]
    public async Task<IActionResult> AddManager(AddManagerRequest request, CancellationToken ct)
    {
        if (await access.GetAsync(User, ct) is not { IsAdmin: true }) return Forbid();
        var user = string.IsNullOrWhiteSpace(request.Email) ? null : await users.FindByEmailAsync(request.Email.Trim());
        if (user is not { EmailConfirmed: true } || await users.IsInRoleAsync(user, AppUser.Roles.Guest))
            return Problem(statusCode: StatusCodes.Status404NotFound, title: "Player not found",
                detail: "No player has signed up with that email (and confirmed it) yet.");
        if (access.IsAdminEmail(user.Email))
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: "Already an admin",
                detail: "That player is an admin, so they can already make links without a limit.");

        var limit = request.MemberLimit ?? Manager.DefaultMemberLimit;
        var existing = await db.Managers.FirstOrDefaultAsync(m => m.UserId == user.Id, ct);
        if (existing is null) db.Managers.Add(Manager.Create(user.Id, limit, DateTimeOffset.UtcNow));
        else existing.SetMemberLimit(limit);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    /// <summary>Changes a manager's member limit.</summary>
    [HttpPut("managers/{userId:guid}")]
    public async Task<IActionResult> UpdateManager(Guid userId, UpdateManagerRequest request, CancellationToken ct)
    {
        if (await access.GetAsync(User, ct) is not { IsAdmin: true }) return Forbid();
        var manager = await db.Managers.FirstOrDefaultAsync(m => m.UserId == userId, ct);
        if (manager is null) return NotFound();
        manager.SetMemberLimit(request.MemberLimit);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    /// <summary>Stops a player being a manager. Their members keep their accounts; their unused links are turned off.</summary>
    [HttpDelete("managers/{userId:guid}")]
    public async Task<IActionResult> RemoveManager(Guid userId, CancellationToken ct)
    {
        if (await access.GetAsync(User, ct) is not { IsAdmin: true }) return Forbid();
        var manager = await db.Managers.FirstOrDefaultAsync(m => m.UserId == userId, ct);
        if (manager is null) return NotFound();
        var now = DateTimeOffset.UtcNow;
        var open = await db.SignupInvites.Where(i => i.CreatedById == userId && i.UsedById == null && i.RevokedAt == null).ToListAsync(ct);
        foreach (var invite in open) invite.Revoke(now);
        db.Managers.Remove(manager);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    /// <summary>Accounts made with this player's links, and their links that can still be used.</summary>
    private async Task<(int Members, int Open)> CountsAsync(Guid userId, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var members = await db.SignupInvites.CountAsync(i => i.CreatedById == userId && i.UsedById != null, ct);
        var open = await db.SignupInvites.CountAsync(i => i.CreatedById == userId && i.UsedById == null && i.RevokedAt == null && i.ExpiresAt > now, ct);
        return (members, open);
    }

    private static SignupInviteDto ToDto(SignupInvite i, string? usedByName, string? madeByName, Guid me, DateTimeOffset now) => new(
        i.Code, i.CreatedAt, i.ExpiresAt,
        i.UsedById is not null ? "Used" : i.RevokedAt is not null ? "Revoked" : i.ExpiresAt <= now ? "Expired" : "Open",
        usedByName, i.UsedById is null ? null : i.UsedAt, madeByName, i.CreatedById == me);
}
