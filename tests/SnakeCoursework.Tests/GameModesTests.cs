using NUnit.Framework;
using SnakeCoursework.Core;

namespace SnakeCoursework.Tests;

[TestFixture]
public sealed class GameModesTests
{
    [Test]
    public void ClassicStartsWithNoObstacles()
    {
        var game = new SnakeGame(random: new Random(7));
        game.StartNewGame(GameMode.Classic);

        Assert.Multiple(() =>
        {
            Assert.That(game.Snapshot.Mode, Is.EqualTo(GameMode.Classic));
            Assert.That(game.Snapshot.Obstacles, Is.Empty);
            Assert.That(game.Snapshot.StepInterval.TotalMilliseconds, Is.EqualTo(185));
        });
    }

    [TestCase(1)]
    [TestCase(7)]
    [TestCase(42)]
    [TestCase(2026)]
    public void ObstaclesProtectStartAndKeepAllFreeCellsReachable(int seed)
    {
        var game = new SnakeGame(random: new Random(seed));
        game.StartNewGame(GameMode.Obstacle);
        GameSnapshot state = game.Snapshot;
        Cell head = state.Body[0];
        Cell[] safeCells = [
            ..state.Body, new(head.Column + 1, head.Row), new(head.Column + 2, head.Row),
            new(head.Column + 3, head.Row), new(head.Column, head.Row - 1), new(head.Column, head.Row + 1)
        ];
        HashSet<Cell> reachable = WalkFromHead(state);

        Assert.Multiple(() =>
        {
            Assert.That(state.Mode, Is.EqualTo(GameMode.Obstacle));
            Assert.That(state.Obstacles, Has.Count.EqualTo(12));
            Assert.That(state.Obstacles.All(cell => InBounds(state, cell)), Is.True);
            Assert.That(state.Obstacles.Overlaps(safeCells), Is.False);
            Assert.That(reachable, Has.Count.EqualTo(state.Columns * state.Rows - state.Obstacles.Count));
            Assert.That(state.Food.HasValue, Is.True);
            if (state.Food is Cell food)
            {
                Assert.That(reachable, Does.Contain(food));
                Assert.That(state.Body, Does.Not.Contain(food));
            }
        });
    }

    [Test]
    public void LayoutRejectsObstacleThatWouldIsolateCorner()
    {
        // Первыми рассматриваются (1, 0) и (0, 1). Две преграды отрезали бы (0, 0).
        var game = new SnakeGame(random: new FixedPicksRandom(1, 20));
        game.StartNewGame(GameMode.Obstacle);

        Assert.Multiple(() =>
        {
            Assert.That(game.Snapshot.Obstacles, Does.Contain(new Cell(1, 0)));
            Assert.That(game.Snapshot.Obstacles, Does.Not.Contain(new Cell(0, 1)));
            Assert.That(WalkFromHead(game.Snapshot), Does.Contain(new Cell(0, 0)));
        });
    }

    [Test]
    public void RestartGeneratesNewLayoutWhilePriorSnapshotStaysValid()
    {
        var game = new SnakeGame(random: new Random(23));
        game.StartNewGame(GameMode.Obstacle);
        GameSnapshot first = game.Snapshot;

        game.StartNewGame();

        Assert.Multiple(() =>
        {
            Assert.That(game.Snapshot.Mode, Is.EqualTo(GameMode.Obstacle));
            Assert.That(game.Snapshot.Obstacles.SetEquals(first.Obstacles), Is.False);
            Assert.That(first.Obstacles, Has.Count.EqualTo(12));
            Assert.That(game.Snapshot.Obstacles, Has.Count.EqualTo(12));
        });
    }

    [Test]
    public void SwitchingToClassicRemovesObstacles()
    {
        var game = new SnakeGame(random: new Random(42));
        game.StartNewGame(GameMode.Obstacle);
        Assert.That(game.Snapshot.Obstacles, Is.Not.Empty);
        game.StartNewGame(GameMode.Classic);

        Assert.That(game.Snapshot.Obstacles, Is.Empty);
        Assert.That(game.Snapshot.Length, Is.EqualTo(3));
        Assert.That(game.Snapshot.EndReason, Is.Null);
    }

    [Test]
    public void CrossingObstacleEndsRoundWithoutMovingHeadIntoIt()
    {
        var obstacle = new Cell(14, 10);
        // Клетка (14, 10) — первая преграда за тремя свободными клетками старта.
        var game = new SnakeGame(random: new FixedPicksRandom(207));
        game.StartNewGame(GameMode.Obstacle);
        Assert.That(game.Snapshot.Obstacles, Does.Contain(obstacle));

        for (int step = 0; step < 3; step++) game.Advance();
        Assert.That(game.Snapshot.Phase, Is.EqualTo(GamePhase.Running));
        game.Advance();

        Assert.Multiple(() =>
        {
            Assert.That(game.Snapshot.Phase, Is.EqualTo(GamePhase.Lost));
            Assert.That(game.Snapshot.EndReason, Is.EqualTo(GameEndReason.Obstacle));
            Assert.That(game.Snapshot.Body[0], Is.EqualTo(new Cell(13, 10)));
        });
    }

    [Test]
    public void IntervalChangesAfterEatingAndResetsOnRestart()
    {
        var game = new SnakeGame(8, 6, new FixedPicksRandom(26));
        game.StartNewGame();
        Assert.That(game.Snapshot.Food, Is.EqualTo(new Cell(5, 3)));
        game.Advance();

        Assert.That(game.Snapshot.Length, Is.EqualTo(4));
        Assert.That(game.Snapshot.StepInterval.TotalMilliseconds, Is.EqualTo(178));
        game.Advance();
        Assert.That(game.Snapshot.StepInterval.TotalMilliseconds, Is.EqualTo(178));

        game.StartNewGame();
        Assert.That(game.Snapshot.StepInterval.TotalMilliseconds, Is.EqualTo(185));
    }

    private static HashSet<Cell> WalkFromHead(GameSnapshot state)
    {
        var pending = new Stack<Cell>();
        var seen = new HashSet<Cell>();
        pending.Push(state.Body[0]);
        while (pending.TryPop(out Cell cell))
        {
            if (!InBounds(state, cell) || state.Obstacles.Contains(cell) || !seen.Add(cell)) continue;
            pending.Push(cell with { Column = cell.Column + 1 });
            pending.Push(cell with { Column = cell.Column - 1 });
            pending.Push(cell with { Row = cell.Row + 1 });
            pending.Push(cell with { Row = cell.Row - 1 });
        }
        return seen;
    }

    private static bool InBounds(GameSnapshot state, Cell cell) =>
        cell.Column >= 0 && cell.Column < state.Columns && cell.Row >= 0 && cell.Row < state.Rows;

    private sealed class FixedPicksRandom(params int[] picks) : Random
    {
        private readonly Queue<int> _picks = new(picks);

        public override int Next(int maxValue)
        {
            int choice = _picks.TryDequeue(out int pick) ? pick : maxValue - 1;
            if (choice < 0 || choice >= maxValue) throw new InvalidOperationException("Некорректный выбор тестовой клетки.");
            return choice;
        }
    }
}
