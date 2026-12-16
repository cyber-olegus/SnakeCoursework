using NUnit.Framework;
using SnakeCoursework.Core;
using SnakeCoursework.Core.Arcade;

namespace SnakeCoursework.Tests;

[TestFixture]
public sealed class ArcadeSnakeMotionTests
{
    [Test]
    public void HeadAndTurningBodyHaveIntermediatePositions()
    {
        var previous = Snake(Direction.Right, new(5, 5), new(4, 5), new(3, 5));
        var next = Snake(Direction.Up, new(5, 4), new(5, 5), new(4, 5));
        var motion = ArcadeSnakeMotion.Between(previous, next)!;

        Assert.That(motion.PositionAt(0, .5), Is.EqualTo(new ArcadeRenderPoint(5, 4.5)));
        Assert.That(motion.PositionAt(1, .5), Is.EqualTo(new ArcadeRenderPoint(4.5, 5)));
        Assert.That(motion.AngleAt(.5), Is.EqualTo(-Math.PI / 4).Within(1e-10));
    }

    [Test]
    public void WhenTheSnakeGrowsTheLastSegmentKeepsTheOldTailPosition()
    {
        var previous = Snake(Direction.Right, new(5, 5), new(4, 5), new(3, 5));
        var next = Snake(Direction.Right, new(6, 5), new(5, 5), new(4, 5), new(3, 5));
        var motion = ArcadeSnakeMotion.Between(previous, next)!;

        Assert.That(motion.PositionAt(3, 0), Is.EqualTo(motion.PositionAt(3, 1)));
        Assert.That(motion.PositionAt(3, .5), Is.EqualTo(new ArcadeRenderPoint(3, 5)));
    }

    [Test]
    public void EarlyNextStepStartsFromTheDisplayedPosition()
    {
        var start = Snake(Direction.Right, new(5, 5), new(4, 5), new(3, 5));
        var corner = Snake(Direction.Up, new(5, 4), new(5, 5), new(4, 5));
        var next = Snake(Direction.Up, new(5, 3), new(5, 4), new(5, 5));
        var first = ArcadeSnakeMotion.Between(start, corner)!;
        var second = ArcadeSnakeMotion.Between(corner, next, first, .8)!;

        Assert.That(second.PositionAt(0, 0), Is.EqualTo(first.PositionAt(0, .8)));
        Assert.That(second.AngleAt(0), Is.EqualTo(first.AngleAt(.8)));
        Assert.That(second.PositionAt(0, 1), Is.EqualTo(new ArcadeRenderPoint(5, 3)));
    }

    [Test]
    public void MissingStepsDoNotAnimateTheHeadAcrossUnrelatedCells()
    {
        var previous = Snake(Direction.Right, new(5, 5), new(4, 5), new(3, 5));
        var next = Snake(Direction.Up, new(5, 3), new(5, 4), new(5, 5));

        Assert.That(ArcadeSnakeMotion.Between(previous, next), Is.Null);
    }

    private static ArcadeSnakeSnapshot Snake(Direction direction, params Cell[] body) =>
        new(1, false, body, direction, 0, null, false);
}
