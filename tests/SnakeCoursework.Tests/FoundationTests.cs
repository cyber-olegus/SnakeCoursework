using NUnit.Framework;
using SnakeCoursework.Core;

namespace SnakeCoursework.Tests;

[TestFixture]
public sealed class FoundationTests
{
    [Test]
    public void NewGameExposesReadySnapshotWithInitialBoard()
    {
        GameSnapshot snapshot = new SnakeGame().Snapshot;
        Assert.Multiple(() =>
        {
            Assert.That(snapshot.Phase, Is.EqualTo(GamePhase.Ready));
            Assert.That(snapshot.Columns, Is.EqualTo(20));
            Assert.That(snapshot.Rows, Is.EqualTo(20));
            Assert.That(snapshot.Length, Is.EqualTo(3));
        });
    }
}
