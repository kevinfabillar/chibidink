namespace ChibiDink.Domain.Matchmaking;

/// <summary>The single definition of "who is next", shared by the matchmaker and the queue screen.</summary>
public static class QueuePriority
{
    /// <summary>
    /// Longest wait first (protected, long-waiting players are the longest waiting anyway); players who started
    /// waiting at the same moment, like the four off one court, go fewest games first.
    /// </summary>
    public static IEnumerable<QueueCandidate> Order(IEnumerable<QueueCandidate> candidates, DateTimeOffset now, TimeSpan waitProtection) =>
        candidates
            .OrderByDescending(c => now - c.WaitingSince >= waitProtection)
            .ThenBy(c => c.WaitingSince)
            .ThenBy(c => c.CompletedGames)
            .ThenBy(c => c.UserId);
}
