using ChibiDink.Domain.Common;
using ChibiDink.Domain.Matchmaking;
using ChibiDink.Domain.Sessions;
using Xunit.Abstractions;

namespace ChibiDink.Tests.Domain;

/// <summary>
/// Temporary probe: 2 hours left on 2 courts. 4 Beginners and 6 Intermediates already have 5 games each; 2 latecomers
/// (a Beginner and an Intermediate) check in as the 2 hours start, level with the fewest games (5). Games take 10–17
/// minutes; no new game starts after the 2 hours.
/// </summary>
public sealed class TwoHoursLeftLateComersProbe(ITestOutputHelper output)
{
    private sealed record Night(int[] Played, double[] LongestWait, int[] FirstGameAfterMin, int[] SatTwice, int UnevenTeams, int Games, List<string> Log);

    private static Night Play(QueueMode mode, int seed)
    {
        var rng = new Random(seed);
        int[] tier = [1, 1, 1, 1, 2, 2, 2, 2, 2, 2, 1, 2];
        var n = tier.Length;
        bool IsLate(int i) => i >= 10;
        string Name(int i) => i switch { 10 => "LateB", 11 => "LateI", < 4 => $"B{i + 1}", _ => $"I{i - 3}" };
        var ids = Enumerable.Range(0, n).Select(_ => { var b = new byte[16]; rng.NextBytes(b); return new Guid(b); }).ToArray();
        var start = TestData.Now;
        var end = start.AddHours(2);
        var queueGames = Enumerable.Repeat(5, n).ToArray(); // latecomers start level with the fewest (5)
        var played = new int[n];
        var playing = new bool[n];
        // On-time players were mid-rotation: some just finished, some have waited a few minutes.
        var waitingSince = Enumerable.Range(0, n).Select(i => IsLate(i) ? start : start.AddMinutes(-rng.Next(0, 8))).ToArray();
        var longest = new double[n];
        var firstGame = Enumerable.Repeat(-1, n).ToArray();
        var sitRow = new int[n];
        var satTwice = new int[n];
        var history = new GameLog();
        var freeAt = new[] { start, start.AddMinutes(rng.Next(3, 9)) }; // the other court is mid-game
        var onCourt = new List<int>?[2];
        // Court 2 is busy at the start with four on-time players.
        var busy = Enumerable.Range(0, 10).OrderBy(_ => rng.Next()).Take(4).ToList();
        foreach (var i in busy) playing[i] = true;
        onCourt[1] = busy;
        int uneven = 0, games = 0;
        var log = new List<string>();

        while (true)
        {
            var c = freeAt[0] <= freeAt[1] ? 0 : 1;
            var now = freeAt[c];
            if (now == DateTimeOffset.MaxValue) break;
            if (onCourt[c] is { } done)
            {
                foreach (var i in done) { playing[i] = false; waitingSince[i] = now; }
                onCourt[c] = null;
            }
            if (now >= end) { freeAt[c] = DateTimeOffset.MaxValue; continue; }

            var candidates = Enumerable.Range(0, n).Where(i => !playing[i])
                .Select(i => new QueueCandidate(ids[i], tier[i], queueGames[i], waitingSince[i])).ToList();
            var lineup = new FairRotationMatchmaker().FindLineups(new MatchmakingRequest(MatchFormat.Doubles, 1, candidates, history, now, 1.0,
                TimeSpan.FromMinutes(20), mode, FewestGames: queueGames.Min())).SingleOrDefault();
            if (lineup is null) { freeAt[c] = now.AddMinutes(1); continue; }
            var a = lineup.TeamA.Select(id => Array.IndexOf(ids, id)).ToArray();
            var b = lineup.TeamB.Select(id => Array.IndexOf(ids, id)).ToArray();
            var four = a.Concat(b).ToList();
            foreach (var i in four)
            {
                longest[i] = Math.Max(longest[i], (now - waitingSince[i]).TotalMinutes);
                if (firstGame[i] < 0) firstGame[i] = (int)(now - start).TotalMinutes;
                if (sitRow[i] >= 2) satTwice[i]++;
                sitRow[i] = 0;
                playing[i] = true; played[i]++; queueGames[i]++;
            }
            foreach (var i in Enumerable.Range(0, n).Where(i => !playing[i])) sitRow[i]++;
            if (a.Sum(i => tier[i]) != b.Sum(i => tier[i])) uneven++;
            history.AddMatch(lineup.TeamA, lineup.TeamB);
            onCourt[c] = four;
            var minutes = rng.Next(10, 18);
            freeAt[c] = now.AddMinutes(minutes);
            games++;
            log.Add($"{(now - start).TotalMinutes,4:0}m  Court {c + 1}  {string.Join("+", a.Select(Name)),-11} vs {string.Join("+", b.Select(Name)),-11} resting: {string.Join(" ", Enumerable.Range(0, n).Where(i => !playing[i]).Select(i => $"{Name(i)}({(now - waitingSince[i]).TotalMinutes:0}m)"))}");
        }
        log.Add("Games in the 2 hours: " + string.Join("  ", Enumerable.Range(0, n).Select(i => $"{Name(i)}={played[i]}")));
        return new Night(played, longest, firstGame, satTwice, uneven, games, log);
    }

    [Theory]
    [InlineData(QueueMode.SkillBased)]
    [InlineData(QueueMode.FairMatch)]
    public void Two_hours_left_with_two_latecomers(QueueMode mode)
    {
        var nights = Enumerable.Range(1, 100).Select(seed => Play(mode, seed)).ToList();
        var onTime = Enumerable.Range(0, 10).ToArray();
        var late = new[] { 10, 11 };
        double Avg(Func<Night, IEnumerable<double>> f) => nights.Average(x => f(x).Average());

        output.WriteLine($"SUMMARY|{mode}");
        output.WriteLine($"  games per session {nights.Average(x => x.Games):0.0}");
        output.WriteLine($"  on-time players: {Avg(x => onTime.Select(i => (double)x.Played[i])):0.0} games (fewest {nights.Average(x => onTime.Min(i => x.Played[i])):0.0}, most {nights.Average(x => onTime.Max(i => x.Played[i])):0.0}); totals {5 + Avg(x => onTime.Select(i => (double)x.Played[i])):0.0}");
        output.WriteLine($"  latecomers: {Avg(x => late.Select(i => (double)x.Played[i])):0.0} games (range {nights.Min(x => late.Min(i => x.Played[i]))}–{nights.Max(x => late.Max(i => x.Played[i]))})");
        output.WriteLine($"  first game for latecomers after {Avg(x => late.Select(i => (double)x.FirstGameAfterMin[i])):0}m avg, {nights.Max(x => late.Max(i => x.FirstGameAfterMin[i]))}m worst");
        output.WriteLine($"  longest wait: on-time {Avg(x => onTime.Select(i => x.LongestWait[i])):0}m avg / {nights.Max(x => onTime.Max(i => x.LongestWait[i])):0}m worst; latecomers {Avg(x => late.Select(i => x.LongestWait[i])):0}m avg / {nights.Max(x => late.Max(i => x.LongestWait[i])):0}m worst");
        output.WriteLine($"  sat out 2+ in a row per player: on-time {Avg(x => onTime.Select(i => (double)x.SatTwice[i])):0.00}, latecomers {Avg(x => late.Select(i => (double)x.SatTwice[i])):0.00}");
        var spreads = nights.Select(x => Enumerable.Range(0, 12).Max(i => x.Played[i]) - Enumerable.Range(0, 12).Min(i => x.Played[i])).ToList();
        output.WriteLine($"  everyone (incl. latecomers) within 1 game in {spreads.Count(s => s <= 1)}/100 sessions, worst spread {spreads.Max()}");
        output.WriteLine($"  uneven teams {nights.Average(x => (double)x.UnevenTeams / x.Games):P0}");
        foreach (var line in nights[0].Log) output.WriteLine("LOG|" + line);
    }
}
