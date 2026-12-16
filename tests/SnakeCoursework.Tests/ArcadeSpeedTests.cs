using NUnit.Framework;
using SnakeCoursework.Core;
using SnakeCoursework.Core.Arcade;

namespace SnakeCoursework.Tests;

[TestFixture]
public sealed class ArcadeSpeedTests
{
    [TestCase(50, 370)]
    [TestCase(100, 185)]
    [TestCase(200, 93)]
    public void InitialSpeedControlsTheFirstStepOfBothPlayers(int speed, int interval)
    {
        var match = new ArcadeMatch(new ArcadeOptions(ArcadeMode.LocalDuel, InitialWalls: 0,
            WallLimit: 0, StartSpeedPercent: speed), 67);
        var startingHeads = match.Snapshot.Fields.Select(field => field.Snakes[0].Body[0]).ToArray();
        match.Start();
        match.Advance(interval - 1);
        Assert.That(match.Snapshot.Fields.Select(field => field.Snakes[0].StepIntervalMilliseconds), Is.All.EqualTo(interval));
        Assert.That(match.Snapshot.Fields.Select(field => field.Snakes[0].Body[0]), Is.EqualTo(startingHeads));

        match.Advance(1);
        Assert.That(match.Snapshot.Fields.Select(field => field.Snakes[0].Body[0]),
            Is.EqualTo(startingHeads.Select(head => head with { Column = head.Column + 1 })));
    }

    [TestCase(0, 185)]
    [TestCase(17, 168)]
    public void GoldenFruitAddsPointsButAcceleratesAtMostOnce(int acceleration, int nextInterval)
    {
        var snake = NewSnake(185, acceleration);
        snake.Move(new(4, 5), Direction.Right, null, snake.NextStep);
        Assert.That(snake.StepIntervalMilliseconds, Is.EqualTo(185));
        long foodTick = snake.NextStep;
        var fruit = new ArcadeFruit(new(5, 5), IsGolden: true);
        snake.Move(fruit.Cell, Direction.Right, fruit, foodTick);

        Assert.That(snake.Score, Is.EqualTo(3));
        Assert.That(snake.FruitsEaten, Is.EqualTo(1));
        Assert.That(snake.StepIntervalMilliseconds, Is.EqualTo(nextInterval));
        Assert.That(snake.NextStep, Is.EqualTo(foodTick + nextInterval));
    }

    [Test]
    public void AccelerationDoesNotMakeTheIntervalSmallerThanTheMinimum()
    {
        var snake = NewSnake(93, 25);
        for (int i = 0; i < 10; i++)
        {
            Cell next = ArcadeGrid.Step(snake.Head, Direction.Right);
            snake.Move(next, Direction.Right, new ArcadeFruit(next, false), snake.NextStep);
        }
        Assert.That(snake.StepIntervalMilliseconds, Is.EqualTo(65));
    }

    private static ArenaSnake NewSnake(int step, int acceleration) =>
        new(1, false, [new(3, 5), new(2, 5), new(1, 5)], Direction.Right, step, acceleration);
}
