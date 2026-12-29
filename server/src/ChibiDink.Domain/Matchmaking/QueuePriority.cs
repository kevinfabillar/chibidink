namespace ChibiDink.Domain.Matchmaking;

/// <summary>The single definition of "who is next", shared by the matchmaker and the queue screen.</summary>
public static class QueuePriority
{
    /// <summary>
    /// Longest wait first; nothing else. Games played don't count, so arriving late never moves anyone ahead or
    /// behind: a late arrival joins the back of the line like anyone coming off court.
    /// </summary>
    public static IEnumerable<QueueCandidate> Order(IEnumerable<QueueCandidate> candidates, DateTimeOffset now, TimeSpan waitProtection) =>
        candidates
            .OrderByDescending(c => now - c.WaitingSince >= waitProtection)
            .ThenBy(c => c.WaitingSince)
            .ThenBy(c => c.UserId);
}
