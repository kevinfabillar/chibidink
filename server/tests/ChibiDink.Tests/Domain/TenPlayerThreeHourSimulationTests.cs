using ChibiDink.Domain.Common;
using ChibiDink.Domain.Matchmaking;
using ChibiDink.Domain.Sessions;
using Xunit.Abstractions;

namespace ChibiDink.Tests.Domain;

/// <summary>
/// A 3-hour night on 2 courts for 4 Beginners and 6 Intermediates through the real matchmaker, optionally with an
/// 11th player who arrives late. Games take 10–17 minutes; no new game starts after the 3 hours are up. A late
/// arrival starts level with whoever has the fewest games (as <see cref="PlaySession.CheckIn"/> does).
/// </summary>
public sealed class TenPlayerThreeHourSimulationTests(ITestOutputHelper output)
{
    private const int Beginners = 4, Intermediates = 6, Courts = 2;
    private static readonly TimeSpan Length = TimeSpan.FromHours(3);

    private sealed record Night(
        int[] Games, int[] Tier, int Late, int LateCredit, int TotalGames, int MaxGapDuring, int MixedGames, int UnevenTeams,
        double LongestWaitMin, List<double> Waits, int MaxSitOutsInARow, int SitTwice, int RepeatPartnerGames, List<string> Log);

    /// <param name="lateTier">0 for no late player; 1 (Beginner) or 2 (Intermediate) for an 11th player.</param>
    private static Night Play(QueueMode mode, int seed, int lateTier, int lateMinutes)
    {
        var rng = new Random(seed);
        var tier = Enumerable.Repeat(1, Beginners).Concat(Enumerable.Repeat(2, Intermediates))
            .Concat(lateTier > 0 ? [lateTier] : Array.Empty<int>()).ToArray();
        var players = tier.Length;
        var late = lateTier > 0 ? players - 1 : -1;
        string Name(int i) => i == late ? $"L{(tier[i] == 1 ? "B" : "I")}" : (tier[i] == 1 ? $"B{i + 1}" : $"I{i - Beginners + 1}");
        var ids = Enumerable.Range(0, players).Select(_ => { var b = new byte[16]; rng.NextBytes(b); return new Guid(b); }).ToArray();
        var games = new int[players];
        var credit = new int[players];
        var playing = new bool[players];
        var waitingSince = ids.Select(_ => TestData.Now.AddSeconds(rng.Next(0, 300))).ToArray();
        var lateAt = TestData.Now.AddMinutes(lateMinutes);
        if (late >= 0) waitingSince[late] = lateAt;
        var arrived = Enumerable.Range(0, players).Select(i => i != late).ToArray();
        var sitOutsInARow = new int[players];
        var history = new GameLog();
        var matchmaker = new FairRotationMatchmaker();
        var end = TestData.Now.Add(Length);
        var freeAt = Enumerable.Repeat(TestData.Now.AddMinutes(5), Courts).ToArray();
        var onCourt = new List<int>?[Courts];
        var partners = new Dictionary<(int, int), int>();
        var log = new List<string>();
        int sitTwice = 0, total = 0, mixed = 0, uneven = 0, maxGap = 0, maxSitRow = 0, repeatPartner = 0;
        double longestWait = 0;
        var waits = new List<double>();

        while (true)
        {
            var c = Array.IndexOf(freeAt, freeAt.Min());
            var now = freeAt[c];
            if (onCourt[c] is { } done)
            {
                foreach (var i in done) { playing[i] = false; games[i]++; waitingSince[i] = now; }
                onCourt[c] = null;
            }
            if (late >= 0 && !arrived[late] && now >= lateAt)
            {
                arrived[late] = true;
                credit[late] = Enumerable.Range(0, players).Where(i => i != late).Min(i => games[i] + credit[i]);
                log.Add($"{lateMinutes,5}m  {Name(late)} arrives late, starts level at {credit[late]} games in the queue");
            }
            if (now >= end) { freeAt[c] = DateTimeOffset.MaxValue; if (freeAt.All(f => f == DateTimeOffset.MaxValue)) break; continue; }

            var candidates = Enumerable.Range(0, players).Where(i => arrived[i] && !playing[i])
                .Select(i => new QueueCandidate(ids[i], tier[i], games[i] + credit[i], waitingSince[i])).ToList();
            var lineup = matchmaker.FindLineups(new MatchmakingRequest(MatchFormat.Doubles, 1, candidates, history, now, 1.0, TimeSpan.FromMinutes(20), mode)).SingleOrDefault();
            if (lineup is null) { freeAt[c] = now.AddMinutes(1); continue; }

            var a = lineup.TeamA.Select(id => Array.IndexOf(ids, id)).ToArray();
            var b = lineup.TeamB.Select(id => Array.IndexOf(ids, id)).ToArray();
            var four = a.Concat(b).ToList();
            foreach (var i in four)
            {
                playing[i] = true;
                longestWait = Math.Max(longestWait, (now - waitingSince[i]).TotalMinutes);
                if (games[i] > 0) waits.Add((now - waitingSince[i]).TotalMinutes);
            }
            foreach (var i in Enumerable.Range(0, players).Where(i => arrived[i] && !playing[i])) maxSitRow = Math.Max(maxSitRow, ++sitOutsInARow[i]);
            foreach (var i in four) { if (sitOutsInARow[i] >= 2) sitTwice++; sitOutsInARow[i] = 0; }

            if (four.Select(i => tier[i]).Distinct().Count() > 1) mixed++;
            if (a.Sum(i => tier[i]) != b.Sum(i => tier[i])) uneven++;
            foreach (var team in new[] { a, b })
            {
                var key = (Math.Min(team[0], team[1]), Math.Max(team[0], team[1]));
                partners[key] = partners.GetValueOrDefault(key) + 1;
                if (partners[key] > 1) repeatPartner++;
            }
            history.AddMatch(lineup.TeamA, lineup.TeamB);
            onCourt[c] = four;
            var minutes = rng.Next(10, 18);
            freeAt[c] = now.AddMinutes(minutes);
            total++;
            var resting = string.Join(" ", Enumerable.Range(0, players).Where(i => arrived[i] && !playing[i]).Select(Name));
            log.Add($"{(now - TestData.Now).TotalMinutes,5:0}m  Court {c + 1}  {string.Join("+", a.Select(Name)),-7} vs {string.Join("+", b.Select(Name)),-7} ({minutes}m)  resting: {resting}");

            // Fairness gap in queue terms (games + late credit, counting games in progress), among those present.
            var counts = Enumerable.Range(0, players).Where(i => arrived[i]).Select(i => games[i] + credit[i] + (playing[i] ? 1 : 0)).ToList();
            maxGap = Math.Max(maxGap, counts.Max() - counts.Min());
        }
        log.Add("Games played: " + string.Join("  ", Enumerable.Range(0, players).Select(i => $"{Name(i)}={games[i]}")));
        return new Night(games, tier, late, late >= 0 ? credit[late] : 0, total, maxGap, mixed, uneven, longestWait, waits, maxSitRow, sitTwice, repeatPartner, log);
    }

    [Theory]
    [InlineData(QueueMode.SkillBased, 0)]
    [InlineData(QueueMode.SkillBased, 1)]
    [InlineData(QueueMode.SkillBased, 2)]
    [InlineData(QueueMode.FairMatch, 0)]
    [InlineData(QueueMode.FairMatch, 1)]
    [InlineData(QueueMode.FairMatch, 2)]
    public void Four_beginners_six_intermediates_two_courts_three_hours(QueueMode mode, int lateTier)
    {
        const int lateMinutes = 45;
        var nights = Enumerable.Range(1, 100).Select(seed => Play(mode, seed, lateTier, lateMinutes)).ToList();
        IEnumerable<int> OnTime(Night n) => Enumerable.Range(0, n.Games.Length).Where(i => i != n.Late);
        double PerTier(int t) => nights.Average(n => OnTime(n).Where(i => n.Tier[i] == t).Average(i => n.Games[i]));
        var gaps = nights.Select(n => OnTime(n).Max(i => n.Games[i]) - OnTime(n).Min(i => n.Games[i])).ToList();
        var lateLabel = lateTier switch { 0 => "no late player", 1 => $"+ late Beginner at {lateMinutes}m", _ => $"+ late Intermediate at {lateMinutes}m" };

        output.WriteLine($"SUMMARY|{mode}|{lateLabel}");
        output.WriteLine($"  games per night {nights.Average(n => n.TotalGames):0.0}; on-time players {nights.Average(n => OnTime(n).Min(i => n.Games[i])):0.0}–{nights.Average(n => OnTime(n).Max(i => n.Games[i])):0.0} games");
        output.WriteLine($"  beginner avg {PerTier(1):0.0}, intermediate avg {PerTier(2):0.0}");
        if (lateTier > 0)
            output.WriteLine($"  late player: {nights.Average(n => n.Games[n.Late]):0.0} games avg (min {nights.Min(n => n.Games[n.Late])}, max {nights.Max(n => n.Games[n.Late])}), queue credit on arrival {nights.Average(n => n.LateCredit):0.0}");
        output.WriteLine($"  final spread (on-time) <=1 game in {gaps.Count(g => g <= 1)}/100 nights, worst {gaps.Max()}; worst mid-night queue gap {nights.Max(n => n.MaxGapDuring)}");
        output.WriteLine($"  mixed-level courts {nights.Average(n => (double)n.MixedGames / n.TotalGames):P0}; uneven teams {nights.Average(n => (double)n.UnevenTeams / n.TotalGames):P0}");
        output.WriteLine($"  longest wait {nights.Average(n => n.LongestWaitMin):0}m avg, {nights.Max(n => n.LongestWaitMin):0}m worst; max sit-outs in a row {nights.Max(n => n.MaxSitOutsInARow)}");
        var allWaits = nights.SelectMany(n => n.Waits).OrderBy(w => w).ToList();
        output.WriteLine($"  wait between games: avg {allWaits.Average():0.0}m, 90% under {allWaits[(int)(allWaits.Count * 0.9)]:0}m, over 15m {allWaits.Count(w => w > 15) / (double)allWaits.Count:P1}; sat out 2+ games in a row {nights.Average(n => n.SitTwice):0.0}/night");
        output.WriteLine($"  repeat-partner teams {nights.Average(n => (double)n.RepeatPartnerGames / (2 * n.TotalGames)):P0}");
        if (Environment.GetEnvironmentVariable("SIM_LOG") == "1") foreach (var line in nights[0].Log) output.WriteLine("LOG|" + line);

        // Everyone plays, and a late arrival never catches up past the on-time players: they wait their turn
        // like everyone else instead of playing game after game.
        Assert.All(nights, n => Assert.True(n.Games.Min() > 0));
        Assert.All(nights.Where(n => n.Late >= 0), n => Assert.True(n.Games[n.Late] <= OnTime(n).Max(i => n.Games[i]),
            $"late player played {n.Games[n.Late]}, on-time most {OnTime(n).Max(i => n.Games[i])}"));
    }
}
