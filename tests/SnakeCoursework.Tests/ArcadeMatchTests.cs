using NUnit.Framework;
using SnakeCoursework.Core;
using SnakeCoursework.Core.Arcade;

namespace SnakeCoursework.Tests;

[TestFixture]
public sealed class ArcadeMatchTests
{
    [Test]
    public void LocalDuelBeginsWithIdenticalFieldsAndIndependentSnakes()
    {
        var match = new ArcadeMatch(new ArcadeOptions(Columns: 26, Rows: 16, InitialWalls: 14), 125);
        var left = match.Snapshot.Fields[0];
        var right = match.Snapshot.Fields[1];

        Assert.That((left.Columns, left.Rows), Is.EqualTo((26, 16)));
        Assert.That(left.Walls, Has.Count.EqualTo(14));
        Assert.That(right.Walls, Is.EquivalentTo(left.Walls));
        Assert.That(right.Fruit, Is.EqualTo(left.Fruit));
        Assert.That(right.Snakes[0].Body, Is.EqualTo(left.Snakes[0].Body));
        Assert.That(right.Snakes[0].Id, Is.EqualTo(2));
    }

    [Test]
    public void EachPlayerCanTurnOnlyTheirOwnField()
    {
        var match = Start(Empty(ArcadeMode.LocalDuel));
        Cell start = match.Snapshot.Fields[0].Snakes[0].Body[0];
        Assert.That(match.TryTurn(1, Direction.Left), Is.False);
        Assert.That(match.TryTurn(1, Direction.Up), Is.True);
        Assert.That(match.TryTurn(2, Direction.Down), Is.True);
        match.Advance(185);

        Assert.That(match.Snapshot.Fields[0].Snakes[0].Body[0], Is.EqualTo(start with { Row = start.Row - 1 }));
        Assert.That(match.Snapshot.Fields[1].Snakes[0].Body[0], Is.EqualTo(start with { Row = start.Row + 1 }));
    }

    [TestCase(ArcadeMode.BotDuel, 2)]
    [TestCase(ArcadeMode.SharedBot, 1)]
    public void BotMovesWithoutInputInTheChosenArena(ArcadeMode mode, int fields)
    {
        var match = Start(Empty(mode));
        var before = match.Snapshot.Fields.SelectMany(f => f.Snakes).Single(s => s.IsBot);
        Assert.That(match.Snapshot.Fields, Has.Count.EqualTo(fields));
        Assert.That(match.TryTurn(before.Id, Direction.Up), Is.False);
        match.Advance(185);

        var after = match.Snapshot.Fields.SelectMany(f => f.Snakes).Single(s => s.IsBot);
        Assert.That(after.Body[0], Is.Not.EqualTo(before.Body[0]));
        Assert.That(after.Crash, Is.Null);
        if (mode == ArcadeMode.SharedBot)
            Assert.That(match.Snapshot.Fields[0].Snakes, Has.Count.EqualTo(2));
    }

    [Test]
    public void WallsFollowScheduleAndDoNotCoverFoodOrDisconnectFreeCells()
    {
        var match = Start(Empty(ArcadeMode.Practice) with { Columns = 36, WallLimit = 2, WallEverySeconds = 1 });
        match.Advance(999);
        Assert.That(match.Snapshot.Fields[0].Walls, Is.Empty);
        match.Advance(1);
        Assert.That(match.Snapshot.Fields[0].Walls, Has.Count.EqualTo(1));
        match.Advance(1_000);
        var field = match.Snapshot.Fields[0];

        Assert.That(field.Walls, Has.Count.EqualTo(2));
        Assert.That(match.Snapshot.NextWallSeconds, Is.Null);
        Assert.That(field.Walls.Intersect(field.Snakes[0].Body), Is.Empty);
        Assert.That(field.Walls, Does.Not.Contain(field.Fruit!.Value.Cell));
        int reachable = ArcadeGrid.Scan(field.Snakes[0].Body[0], field.Columns, field.Rows, field.Walls.ToHashSet()).Area;
        Assert.That(reachable, Is.EqualTo(field.Columns * field.Rows - 2));
    }

    [Test]
    public void PauseDoesNotSpendTimeOrAdvanceTheBoard()
    {
        var match = Start(Empty(ArcadeMode.Practice));
        match.Advance(185);
        match.TogglePause();
        ArcadeSnapshot paused = match.Snapshot;
        match.Advance(25_000);

        Assert.That(match.Snapshot, Is.SameAs(paused));
        Assert.That(match.TryTurn(1, Direction.Up), Is.False);
        match.TogglePause();
        match.Advance(185);
        Assert.That(match.Snapshot.Fields[0].Snakes[0].Body[0], Is.Not.EqualTo(paused.Fields[0].Snakes[0].Body[0]));
    }

    [Test]
    public void DelayedUiTickAndManySmallTicksProduceTheSameMatch()
    {
        var options = Empty(ArcadeMode.BotDuel) with { InitialWalls = 5, WallLimit = 12, WallEverySeconds = 1 };
        var first = Start(options);
        var second = Start(options);
        first.Advance(2_400);
        for (int step = 0; step < 48; step++) second.Advance(50);

        Assert.That(second.Snapshot.RemainingSeconds, Is.EqualTo(first.Snapshot.RemainingSeconds));
        for (int i = 0; i < first.Snapshot.Fields.Count; i++)
        {
            ArcadeFieldSnapshot a = first.Snapshot.Fields[i], b = second.Snapshot.Fields[i];
            Assert.That(b.Walls, Is.EquivalentTo(a.Walls));
            Assert.That(b.Fruit, Is.EqualTo(a.Fruit));
            Assert.That(b.Snakes[0].Body, Is.EqualTo(a.Snakes[0].Body));
            Assert.That(b.Snakes[0].Score, Is.EqualTo(a.Snakes[0].Score));
        }
    }

    [Test]
    public void SplitDuelContinuesAfterOnlyOneSnakeCrashes()
    {
        var match = Start(Empty(ArcadeMode.LocalDuel));
        match.TryTurn(1, Direction.Down);
        match.Advance(1_300);
        match.TryTurn(1, Direction.Left);
        match.Advance(650);

        Assert.That(match.Snapshot.Fields[1].Snakes[0].Crash, Is.EqualTo(ArcadeCrash.Border));
        Assert.That(match.Snapshot.Fields[0].Snakes[0].Active, Is.True);
        Assert.That(match.Snapshot.Phase, Is.EqualTo(ArcadePhase.Running));
    }

    [Test]
    public void SameScoreAtTheTimerEndsAsADraw()
    {
        var match = Start(Empty(ArcadeMode.LocalDuel) with { Columns = 36, Rows = 30, RoundSeconds = 15 });
        for (int tick = 0; tick < 750; tick++)
        {
            foreach (var snake in match.Snapshot.Fields.SelectMany(field => field.Snakes))
            {
                Cell head = snake.Body[0];
                Direction? turn = snake.Heading switch
                {
                    Direction.Right when head.Column >= 31 => Direction.Down,
                    Direction.Down when head.Row >= 25 => Direction.Left,
                    Direction.Left when head.Column <= 4 => Direction.Up,
                    Direction.Up when head.Row <= 4 => Direction.Right,
                    _ => null
                };
                if (turn is Direction next) match.TryTurn(snake.Id, next);
            }
            match.Advance(20);
        }
        Assert.That(match.Snapshot.Phase, Is.EqualTo(ArcadePhase.Finished));
        Assert.That(match.Snapshot.Finish, Is.EqualTo(ArcadeFinish.TimeUp));
        Assert.That(match.Snapshot.WinnerId, Is.Null);
    }

    [Test]
    public void SharedDuelEndsOnEliminationAndAwardsTheSurvivor()
    {
        var match = Start(Empty(ArcadeMode.SharedBot) with { Columns = 12 });
        match.TryTurn(1, Direction.Down);
        match.Advance(2_400);

        Assert.That(match.Snapshot.Phase, Is.EqualTo(ArcadePhase.Finished));
        Assert.That(match.Snapshot.Finish, Is.EqualTo(ArcadeFinish.SharedElimination));
        Assert.That(match.Snapshot.WinnerId, Is.EqualTo(2));
    }

    [Test]
    public void BothSnakesCrashIfTheirHeadsEnterTheSameCell()
    {
        var first = Snake(1, Direction.Right, new(3, 5), new(2, 5), new(1, 5));
        var second = Snake(2, Direction.Left, new(5, 5), new(6, 5), new(7, 5));
        var board = new ArcadeBoard(12, 12, [first, second], 10);
        board.AdvanceAt(185, BotLevel.Tactical);

        Assert.That(first.Crash, Is.EqualTo(ArcadeCrash.HeadOn));
        Assert.That(second.Crash, Is.EqualTo(ArcadeCrash.HeadOn));
        Assert.That(first.Head, Is.EqualTo(new Cell(3, 5)));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void OtherTailCanBeEnteredOnlyWhenItsOwnerCanMove(bool otherHitsBorder)
    {
        var first = Snake(1, Direction.Right, new(2, 5), new(1, 5), new(0, 5));
        int otherHead = otherHitsBorder ? 11 : 5;
        var second = new ArenaSnake(2, false,
            Enumerable.Range(3, otherHead - 2).Reverse().Select(column => new Cell(column, 5)), Direction.Right);
        var board = new ArcadeBoard(12, 12, [first, second], 20);
        board.AdvanceAt(185, BotLevel.Easy);

        if (otherHitsBorder)
        {
            Assert.That(first.Crash, Is.EqualTo(ArcadeCrash.Body));
            Assert.That(second.Crash, Is.EqualTo(ArcadeCrash.Border));
        }
        else
        {
            Assert.That(first.Crash, Is.Null);
            Assert.That(first.Head, Is.EqualTo(new Cell(3, 5)));
        }
    }

    [TestCase(BotLevel.Easy)]
    [TestCase(BotLevel.Tactical)]
    public void BotChoosesASafeTurnInsteadOfDrivingOutOfBounds(BotLevel level)
    {
        var bot = new ArenaSnake(2, true, [new(11, 5), new(10, 5), new(9, 5)], Direction.Right);
        var board = new ArcadeBoard(12, 12, [bot], 18);
        board.AdvanceAt(185, level);

        Assert.That(bot.Crash, Is.Null);
        Assert.That(bot.Heading, Is.AnyOf(Direction.Up, Direction.Down));
    }

    [Test]
    public void GrowingInTheArcadeUsesMorePointsForGoldenFruit()
    {
        var snake = Snake(1, Direction.Right, new(3, 5), new(2, 5), new(1, 5));
        var golden = new ArcadeFruit(new(4, 5), IsGolden: true);
        snake.Move(golden.Cell, Direction.Right, golden, 185);

        Assert.That(snake.Score, Is.EqualTo(3));
        Assert.That(snake.Body, Has.Count.EqualTo(4));
        Assert.That(snake.NextStep, Is.EqualTo(363));
    }

    private static ArenaSnake Snake(int id, Direction heading, params Cell[] body) => new(id, false, body, heading);
    private static ArcadeOptions Empty(ArcadeMode mode) => new(Mode: mode, InitialWalls: 0, WallLimit: 0, WallEverySeconds: 0);

    private static ArcadeMatch Start(ArcadeOptions options)
    {
        var match = new ArcadeMatch(options, seed: 125);
        match.Start();
        return match;
    }
}
