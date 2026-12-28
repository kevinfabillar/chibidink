namespace ChibiDink.Domain.Matchmaking;

/// <summary>The single definition of "who is next", shared by the matchmaker and the queue screen.</summary>
public static class QueuePriority
{
    /// <summary>
    /// Someone this many games ahead of a waiting player goes behind everyone else, however long they've waited:
    /// game counts stay within about two of each other.
    /// </summary>
    public const int MaxGamesAhead = 2;

    /// <summary>
    /// Longest wait first (protected, long-waiting players are the longest waiting anyway); games only count to
    /// stop anyone getting <see cref="MaxGamesAhead"/> games ahead. Late arrivals start level with the fewest games
    /// (see PlaySession.CheckIn), so arriving late never puts anyone ahead in line.
    /// </summary>
    /// <param name="fewestGames">Fewest games of anyone in the session, on court too; null = of these candidates.</param>
    public static IEnumerable<QueueCandidate> Order(IEnumerable<QueueCandidate> candidates, DateTimeOffset now, TimeSpan waitProtection,
        int? fewestGames = null)
    {
        var list = candidates.ToList();
        var fewest = Fewest(list, fewestGames);
        return list
            .OrderBy(c => IsTooFarAhead(c, fewest))
            .ThenByDescending(c => now - c.WaitingSince >= waitProtection)
            .ThenBy(c => c.WaitingSince)
            .ThenBy(c => c.UserId);
    }

    /// <summary>The count the 2-game cap measures from: the session's fewest, or the candidates' when it isn't known.</summary>
    public static int Fewest(IReadOnlyCollection<QueueCandidate> candidates, int? fewestGames)
    {
        var waiting = candidates.Count == 0 ? int.MaxValue : candidates.Min(c => c.CompletedGames);
        var fewest = Math.Min(waiting, fewestGames ?? int.MaxValue);
        return fewest == int.MaxValue ? 0 : fewest;
    }

    public static bool IsTooFarAhead(QueueCandidate candidate, int fewestGames) => candidate.CompletedGames - fewestGames >= MaxGamesAhead;
}
