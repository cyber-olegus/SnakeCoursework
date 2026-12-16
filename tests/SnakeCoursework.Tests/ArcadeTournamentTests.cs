using NUnit.Framework;
using SnakeCoursework.Core;
using SnakeCoursework.Core.Arcade;

namespace SnakeCoursework.Tests;

[TestFixture]
public sealed class ArcadeTournamentTests
{
    private static readonly ArcadeOptions Shared = new(ArcadeMode.LocalShared, Columns: 12, Rows: 12,
        InitialWalls: 0, WallLimit: 0, WallEverySeconds: 0, RoundSeconds: 15);

    [Test]
    public void SharedDuelUsesOneFruitAndTwoHumanControls()
    {
        var match = new ArcadeMatch(Shared, 26);
        var start = match.Snapshot.Fields.Single();
        var first = start.Snakes[0];
        var second = start.Snakes[1];
        Assert.That(start.Fruit, Is.Not.Null);
        Assert.That(start.Snakes.Select(s => s.IsBot), Is.EqualTo(new[] { false, false }));
        Assert.That(second.Body[0], Is.EqualTo(new Cell(11 - first.Body[0].Column, 11 - first.Body[0].Row)));

        match.Start();
        Assert.That(match.TryTurn(1, Direction.Up), Is.True);
        Assert.That(match.TryTurn(2, Direction.Down), Is.True);
        match.Advance(185);

        var after = match.Snapshot.Fields.Single().Snakes;
        Assert.That(after[0].Body[0], Is.EqualTo(first.Body[0] with { Row = first.Body[0].Row - 1 }));
        Assert.That(after[1].Body[0], Is.EqualTo(second.Body[0] with { Row = second.Body[0].Row + 1 }));
    }

    [TestCase(1)]
    [TestCase(2)]
    [TestCase(null)]
    public void SharedDuelEndsOnEliminationAndDrawsWhenBothCrash(int? winner)
    {
        var match = new ArcadeMatch(Shared, FindClearSeed(0));
        FinishWith(match, winner);

        Assert.That(match.Snapshot.Finish, Is.EqualTo(ArcadeFinish.SharedElimination));
        Assert.That(match.Snapshot.WinnerId, Is.EqualTo(winner));
        Assert.That(match.Snapshot.Fields.Single().Snakes.Count(s => s.Active), Is.EqualTo(winner.HasValue ? 1 : 0));
    }

    [Test]
    public void TournamentTracksBothPlayersAndDrawsUntilOneReachesTheGoal()
    {
        var tournament = new ArcadeTournament(Shared, 2);
        var first = tournament.PrepareRound(FindClearSeed(0));
        FinishWith(first, 1);
        first.Start();
        first.Advance(15_000);
        Assert.That(tournament.Score, Is.EqualTo(new ArcadeTournamentScore(2, 1, 0, 0)));

        var next = tournament.PrepareRound(FindClearSeed(first.Snapshot.Seed + 1));
        Assert.That(next.Snapshot.Seed, Is.Not.EqualTo(first.Snapshot.Seed));
        Assert.That(next.Snapshot.Options, Is.EqualTo(first.Snapshot.Options));
        FinishWith(next, null);
        FinishWith(tournament.PrepareRound(FindClearSeed(40)), 2);
        Assert.That(tournament.Score, Is.EqualTo(new ArcadeTournamentScore(2, 1, 1, 1)));
        Assert.That(tournament.Score.WinnerId, Is.Null);

        FinishWith(tournament.PrepareRound(FindClearSeed(80)), 2);
        Assert.That(tournament.Score.WinnerId, Is.EqualTo(2));
        Assert.That(tournament.Score.CompletedRounds, Is.EqualTo(4));
        Assert.That(() => tournament.PrepareRound(90), Throws.InvalidOperationException);
    }

    [Test]
    public void TournamentDoesNotCountAPendingOrPausedRound()
    {
        var tournament = new ArcadeTournament(Shared with { Mode = ArcadeMode.BotDuel }, 3);
        var current = tournament.PrepareRound(12);
        Assert.That(() => tournament.PrepareRound(13), Throws.InvalidOperationException);
        current.Start();
        current.Advance(185);
        current.TogglePause();
        current.Advance(20_000);

        Assert.That(tournament.Score.CompletedRounds, Is.Zero);
        Assert.That(() => tournament.PrepareRound(14), Throws.InvalidOperationException);
        current.TogglePause();
        current.Advance(20_000);
        Assert.That(tournament.Score.CompletedRounds, Is.EqualTo(1));
    }

    [Test]
    public void TournamentRequiresAnOpponentAndValidWinTarget()
    {
        Assert.That(() => new ArcadeTournament(Shared with { Mode = ArcadeMode.Practice }, 2), Throws.ArgumentException);
        Assert.That(() => new ArcadeTournament(Shared, 1), Throws.TypeOf<ArgumentOutOfRangeException>());
    }

    [Test]
    public void ReplayAcceptsBothHumansOnTheSharedFieldWithoutScoringAnotherTournamentRound()
    {
        var tournament = new ArcadeTournament(Shared, 2);
        var match = tournament.PrepareRound(FindClearSeed(16));
        FinishWith(match, null);
        var recording = match.CreateReplay(new DateTimeOffset(2026, 12, 17, 7, 0, 0, TimeSpan.Zero))!;
        Assert.That(recording.Inputs.Select(i => i.PlayerId), Is.EquivalentTo(new[] { 1, 2 }));
        var replay = new ArcadeReplayPlayer(recording);
        replay.Advance(15_000);

        Assert.That(replay.Snapshot.Fields, Has.Count.EqualTo(1));
        Assert.That(replay.Snapshot.Finish, Is.EqualTo(match.Snapshot.Finish));
        Assert.That(replay.Snapshot.WinnerId, Is.Null);
        Assert.That(replay.Snapshot.Fields[0].Snakes.Select(s => s.Crash), Is.EqualTo(new[] { ArcadeCrash.Border, ArcadeCrash.Border }));
        Assert.That(tournament.Score.CompletedRounds, Is.EqualTo(1));
        Assert.That(replay.PositionMilliseconds, Is.EqualTo(recording.DurationMilliseconds));
    }

    private static void FinishWith(ArcadeMatch match, int? winner)
    {
        match.Start();
        // Змейка с поворотом доходит до границы быстрее; оба поворота дают одновременное поражение.
        if (winner != 1) Assert.That(match.TryTurn(1, Direction.Down), Is.True);
        if (winner != 2) Assert.That(match.TryTurn(2, Direction.Up), Is.True);
        match.Advance(15_000);
    }

    private static int FindClearSeed(int start)
    {
        for (int seed = start; seed < start + 100; seed++)
        {
            var field = new ArcadeMatch(Shared, seed).Snapshot.Fields.Single();
            Cell food = field.Fruit!.Value.Cell;
            if (field.Snakes.All(s => food.Column != s.Body[0].Column && food.Row != s.Body[0].Row)) return seed;
        }
        throw new InvalidOperationException("Не нашлось раскладки, где еда не меняет скорость на проверяемом пути.");
    }
}
