using NUnit.Framework;
using SnakeCoursework.Core;

namespace SnakeCoursework.Tests;

[TestFixture]
public sealed class SnakeGameTests
{
    [Test]
    public void StepMovesHeadAndRemovesTailWhenNoFoodWasEaten()
    {
        var game = Started();
        game.Advance();

        Assert.That(game.Snapshot.Body, Is.EqualTo(new Cell[] { new(5, 3), new(4, 3), new(3, 3) }));
    }

    [Test]
    public void EatingGrowsSnakeAndPutsFoodOnFreeCell()
    {
        var game = Started(26, 0);
        Assert.That(game.Snapshot.Food, Is.EqualTo(new Cell(5, 3)));

        game.Advance();

        Assert.Multiple(() =>
        {
            Assert.That(game.Snapshot.Length, Is.EqualTo(4));
            Assert.That(game.Snapshot.Body, Does.Contain(new Cell(2, 3)));
            Assert.That(game.Snapshot.Food, Is.EqualTo(new Cell(0, 0)));
        });
    }

    [Test]
    public void ReverseAndSecondTurnBeforeSameStepAreRejected()
    {
        var game = Started();
        Assert.That(game.TryTurn(Direction.Left), Is.False);
        Assert.That(game.TryTurn(Direction.Up), Is.True);
        Assert.That(game.TryTurn(Direction.Left), Is.False);

        game.Advance();

        Assert.That(game.Snapshot.Body[0], Is.EqualTo(new Cell(4, 2)));
    }

    [Test]
    public void CrossingWallStopsTheRoundWithAnInBoundsHead()
    {
        var game = Started();
        for (int step = 0; step < 4; step++) game.Advance();

        Assert.Multiple(() =>
        {
            Assert.That(game.Snapshot.Phase, Is.EqualTo(GamePhase.Lost));
            Assert.That(game.Snapshot.EndReason, Is.EqualTo(GameEndReason.Wall));
            Assert.That(game.Snapshot.Body[0], Is.EqualTo(new Cell(7, 3)));
        });
        var finished = game.Snapshot;
        game.Advance();
        Assert.That(game.Snapshot, Is.SameAs(finished));
    }

    [Test]
    public void CrossingBodyStopsTheRound()
    {
        // Еда справа, затем сверху и слева. Змейка вырастает до шести клеток.
        var game = Started(26, 21, 20, 0);
        game.Advance();
        TurnAndAdvance(game, Direction.Up);
        TurnAndAdvance(game, Direction.Left);
        Assert.That(game.Snapshot.Length, Is.EqualTo(6));

        TurnAndAdvance(game, Direction.Down);

        Assert.That(game.Snapshot.EndReason, Is.EqualTo(GameEndReason.Self));
        Assert.That(game.Snapshot.Phase, Is.EqualTo(GamePhase.Lost));
    }

    [Test]
    public void MovingIntoTheDepartingTailIsAllowed()
    {
        var game = Started(26, 0);
        game.Advance();
        TurnAndAdvance(game, Direction.Up);
        TurnAndAdvance(game, Direction.Left);
        Cell tail = game.Snapshot.Body[^1];

        TurnAndAdvance(game, Direction.Down);

        Assert.That(game.Snapshot.Phase, Is.EqualTo(GamePhase.Running));
        Assert.That(game.Snapshot.Body[0], Is.EqualTo(tail));
        Assert.That(game.Snapshot.Body.Distinct().Count(), Is.EqualTo(4));
    }

    [Test]
    public void PauseDoesNotMoveSnakeAndResumeRestoresTheRound()
    {
        var game = Started();
        game.TogglePause();
        var paused = game.Snapshot;

        game.Advance();
        Assert.That(game.TryTurn(Direction.Up), Is.False);
        Assert.That(game.Snapshot, Is.SameAs(paused));
        Assert.That(paused.Phase, Is.EqualTo(GamePhase.Paused));

        game.TogglePause();
        game.Advance();
        Assert.That(game.Snapshot.Phase, Is.EqualTo(GamePhase.Running));
        Assert.That(game.Snapshot.Body[0], Is.EqualTo(new Cell(5, 3)));
    }

    [Test]
    public void RestartResetsLengthAndQueuedDirection()
    {
        var game = Started(26, 0);
        game.Advance();
        game.TryTurn(Direction.Up);

        game.StartNewGame();
        game.Advance();

        Assert.That(game.Snapshot.Length, Is.EqualTo(3));
        Assert.That(game.Snapshot.Body[0], Is.EqualTo(new Cell(5, 3)));
    }

    [Test]
    public void SubscribersSeeTheNewSnapshotAndPriorSnapshotStaysUnchanged()
    {
        var game = new SnakeGame(8, 6, new SequenceRandom());
        var received = new List<GameSnapshot>();
        game.StateChanged += received.Add;
        game.StartNewGame();
        game.Advance();

        Assert.That(received, Has.Count.EqualTo(2));
        Assert.That(received[0].Body[0], Is.EqualTo(new Cell(4, 3)));
        Assert.That(received[1], Is.SameAs(game.Snapshot));
        Assert.That(received[1].Body[0], Is.EqualTo(new Cell(5, 3)));
    }

    [Test]
    public void FillingAllCellsFinishesWithVictoryAndNoFood()
    {
        // Каждая порция еды лежит на следующей клетке обхода поля 5 × 5.
        int[] foodChoices = [10, 14, 13, 12, 11, 12, 12, 12, 12, 12, 11, 10, 9, 8, 7, 6, 5, 0, 0, 0, 0, 0];
        (Direction Direction, int Steps)[] route = [
            (Direction.Right, 1), (Direction.Down, 1), (Direction.Left, 3), (Direction.Down, 1),
            (Direction.Right, 4), (Direction.Up, 3), (Direction.Left, 4), (Direction.Up, 1),
            (Direction.Right, 4)
        ];
        var game = new SnakeGame(5, 5, new SequenceRandom(foodChoices));
        game.StartNewGame();
        foreach (var (direction, steps) in route)
        {
            game.TryTurn(direction);
            for (int step = 0; step < steps; step++) game.Advance();
        }

        Assert.Multiple(() =>
        {
            Assert.That(game.Snapshot.Phase, Is.EqualTo(GamePhase.Won));
            Assert.That(game.Snapshot.EndReason, Is.EqualTo(GameEndReason.BoardFilled));
            Assert.That(game.Snapshot.Length, Is.EqualTo(25));
            Assert.That(game.Snapshot.Food, Is.Null);
            Assert.That(game.Snapshot.StepInterval.TotalMilliseconds, Is.EqualTo(65));
        });
    }

    private static SnakeGame Started(params int[] picks)
    {
        var game = new SnakeGame(8, 6, new SequenceRandom(picks));
        game.StartNewGame();
        return game;
    }

    private static void TurnAndAdvance(SnakeGame game, Direction direction)
    {
        Assert.That(game.TryTurn(direction), Is.True);
        game.Advance();
    }

    private sealed class SequenceRandom(params int[] picks) : Random
    {
        private readonly Queue<int> _picks = new(picks);

        public override int Next(int maxValue)
        {
            int pick = _picks.Count == 0 ? 0 : _picks.Dequeue();
            if (pick < 0 || pick >= maxValue) throw new InvalidOperationException("Некорректный выбор тестовой клетки.");
            return pick;
        }
    }
}
