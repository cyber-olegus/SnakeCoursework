using NUnit.Framework;
using SnakeCoursework.Core;
using SnakeCoursework.Core.Arcade;
using SnakeCoursework.Core.Persistence;

namespace SnakeCoursework.Tests;

[TestFixture]
public sealed class ArcadeUnlimitedTests
{
    private static readonly ArcadeOptions UnlimitedDuel = new(ArcadeMode.LocalDuel, Columns: 24, Rows: 12,
         InitialWalls: 0, WallLimit: 0, WallEverySeconds: 0, RoundSeconds: ArcadeOptions.UnlimitedSeconds);

    [Test]
    public void UnlimitedMatchKeepsMovingPastTheLongestPreset()
    {
        var options = UnlimitedDuel with { Mode = ArcadeMode.Practice };
        var match = Enumerable.Range(0, 100).Select(seed => new ArcadeMatch(options, seed)).First(m =>
        {
            Cell fruit = m.Snapshot.Fields[0].Fruit!.Value.Cell;
            return fruit.Column > 0 && fruit.Column < options.Columns - 1 &&
                fruit.Row > 0 && fruit.Row < options.Rows - 1 && fruit.Row != options.Rows / 2;
        });
        match.Start();
        for (int i = 0; i < 1_650; i++)
        {
            var snake = match.Snapshot.Fields[0].Snakes[0];
            Direction? turn = snake.Heading switch
            {
                Direction.Right when snake.Body[0].Column == options.Columns - 1 => Direction.Down,
                Direction.Down when snake.Body[0].Row == options.Rows - 1 => Direction.Left,
                Direction.Left when snake.Body[0].Column == 0 => Direction.Up,
                Direction.Up when snake.Body[0].Row == 0 => Direction.Right,
                _ => null
            };
            if (turn.HasValue) match.TryTurn(1, turn.Value);
            match.Advance(snake.StepIntervalMilliseconds);
        }

        Assert.That(match.ElapsedMilliseconds, Is.GreaterThan(300_000));
        Assert.That(match.Snapshot.RemainingSeconds, Is.Null);
        Assert.That(match.Snapshot.Phase, Is.EqualTo(ArcadePhase.Running));
        Assert.That(match.Snapshot.Fields[0].Snakes[0].Active, Is.True);
    }

    [Test]
    public void FirstCrashEndsAnUnlimitedDuelWithTheSurvivorWinning()
    {
        var match = StartSplitDuel();
        match.Advance(20_000);

        Assert.That(match.Snapshot.Finish, Is.EqualTo(ArcadeFinish.FirstCollision));
        Assert.That(match.Snapshot.WinnerId, Is.EqualTo(2));
        Assert.That(match.Snapshot.Fields[0].Snakes[0].Crash, Is.EqualTo(ArcadeCrash.Border));
        Assert.That(match.Snapshot.Fields[1].Snakes[0].Active, Is.True);
    }

    [Test]
    public void CrashesAtTheSameTimeOnSeparateFieldsAreADraw()
    {
        var match = new ArcadeMatch(UnlimitedDuel, 64);
        match.Start();
        match.Advance(20_000);

        Assert.That(match.Snapshot.Finish, Is.EqualTo(ArcadeFinish.FirstCollision));
        Assert.That(match.Snapshot.WinnerId, Is.Null);
        Assert.That(match.Snapshot.Fields.SelectMany(f => f.Snakes).All(s => s.Crash == ArcadeCrash.Border), Is.True);
    }

    [Test]
    public void ScheduledWallStillAppearsWhenThereIsNoClock()
    {
        var match = new ArcadeMatch(UnlimitedDuel with { WallLimit = 1, WallEverySeconds = 1 }, 33);
        match.Start();
        Assert.That(match.Snapshot.NextWallSeconds, Is.EqualTo(1));
        match.Advance(1_000);

        Assert.That(match.Snapshot.Fields.Select(f => f.Walls.Count), Is.EqualTo(new[] { 1, 1 }));
        Assert.That(match.Snapshot.RemainingSeconds, Is.Null);
        Assert.That(match.Snapshot.NextWallSeconds, Is.Null);
    }

    [Test]
    public void UnlimitedRoundCanBeSavedAndReplayedAfterReloadingHistory()
    {
        var match = StartSplitDuel();
        match.Advance(20_000);
        var recorded = match.CreateReplay(DateTimeOffset.UnixEpoch)!;
        string folder = Path.Combine(Path.GetTempPath(), $"snake-unlimited-{Guid.NewGuid():N}");
        try
        {
            string path = Path.Combine(folder, "arcade-history.json");
            new ArcadeReplayStore(path).Append(recorded);
            var replay = new ArcadeReplayPlayer(new ArcadeReplayStore(path).Load().Single());
            replay.Advance(20_000);

            Assert.That(replay.IsComplete, Is.True);
            Assert.That(replay.Snapshot.RemainingSeconds, Is.Null);
            Assert.That(replay.Snapshot.WinnerId, Is.EqualTo(match.Snapshot.WinnerId));
            Assert.That(replay.PositionMilliseconds, Is.EqualTo(match.ElapsedMilliseconds));
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
    }

    private static ArcadeMatch StartSplitDuel()
    {
        var match = new ArcadeMatch(UnlimitedDuel, 31);
        match.Start();
        match.Advance(100);
        match.TryTurn(1, Direction.Up);
        return match;
    }
}
