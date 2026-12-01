using ChibiDink.Domain.Common;
using ChibiDink.Domain.Matches;
using ChibiDink.Domain.Sessions;

namespace ChibiDink.Tests.Domain;

/// <summary>Arriving late (or checking back in) starts a player level with the fewest games, not at 0.</summary>
public sealed class LateArrivalTests
{
    private static readonly DateTimeOffset Now = TestData.Now;

    /// <summary>A doubles session with these players checked in (the organizer sits out, so counts stay simple).</summary>
    private static (PlaySession Session, Guid Organizer, List<Guid> Players) Session(int players)
    {
        var (session, organizer, ids) = TestData.DoublesSession(players: players, courts: 1);
        session.GetParticipant(organizer).Pause();
        return (session, organizer, ids);
    }

    /// <summary>One finished game for these four (organizer reports Team A won).</summary>
    private static void PlayGame(PlaySession session, Guid organizer, IReadOnlyList<Guid> four)
    {
        var match = Match.Propose(session, session.GetCourt(1), [four[0], four[1]], [four[2], four[3]], Now, isManual: false);
        match.Start(Now, byOrganizer: true);
        match.ReportWinner(Team.A, organizer, Now.AddMinutes(12));
        match.Verify(session, organizer, Now.AddMinutes(12));
    }

    [Fact]
    public void A_late_arrival_starts_level_with_the_player_who_has_the_fewest_games()
    {
        var (session, organizer, players) = Session(4);
        PlayGame(session, organizer, players);
        PlayGame(session, organizer, players);

        var late = session.Join(Guid.NewGuid(), new SkillLevel(2), Now);
        session.CheckIn(late, Now);

        Assert.Equal(0, late.CompletedGames); // their record is untouched
        Assert.Equal(2, late.QueueGames);     // the queue treats them as level with the fewest
    }

    [Fact]
    public void Nobody_gets_credit_before_any_games_are_played()
    {
        var (session, _, _) = Session(4);
        var newcomer = session.Join(Guid.NewGuid(), new SkillLevel(2), Now);
        session.CheckIn(newcomer, Now);

        Assert.Equal(0, newcomer.QueueGames);
    }

    [Fact]
    public void Checking_back_in_after_a_break_starts_level_too()
    {
        var (session, organizer, players) = Session(5);
        var away = session.GetParticipant(players[4]);
        away.Pause();
        PlayGame(session, organizer, players[..4]);

        session.CheckIn(away, Now);

        Assert.Equal(1, away.QueueGames);
    }

    [Fact]
    public void Someone_already_waiting_keeps_their_place_when_checked_in_again()
    {
        var (session, organizer, players) = Session(5);
        PlayGame(session, organizer, players[..4]); // players[4] sat out: 0 games, still in line

        var waiting = session.GetParticipant(players[4]);
        session.CheckIn(waiting, Now);

        Assert.Equal(0, waiting.QueueGames); // still owed their game: not a late arrival
    }
}
