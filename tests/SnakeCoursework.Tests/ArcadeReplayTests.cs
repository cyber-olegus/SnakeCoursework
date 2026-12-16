using NUnit.Framework;
using SnakeCoursework.Core;
using SnakeCoursework.Core.Arcade;
using SnakeCoursework.Core.Persistence;

namespace SnakeCoursework.Tests;

[TestFixture]
public sealed class ArcadeReplayTests
{
    private static readonly DateTimeOffset PlayedAt = new(2026, 12, 16, 8, 0, 0, TimeSpan.Zero);
    private string _directory = null!;
    private string _path = null!;

    [SetUp]
    public void SetUp()
    {
        _directory = Path.Combine(Path.GetTempPath(), $"snake-arena-replay-{Guid.NewGuid():N}");
        _path = Path.Combine(_directory, "arcade-history.json");
    }

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(_directory)) Directory.Delete(_directory, recursive: true);
    }

    [Test]
    public void ReplayMatchesBothFieldsWithCommandsBetweenSteps()
    {
        var live = Start(ArcadeMode.LocalDuel);
        live.Advance(92);
        Assert.That(live.TryTurn(1, Direction.Up), Is.True);
        Assert.That(live.TryTurn(2, Direction.Down), Is.True);
        live.Advance(200);
        Assert.That(live.TryTurn(1, Direction.Left), Is.True);
        Assert.That(live.TryTurn(2, Direction.Right), Is.True);
        live.Advance(941);
        var replay = new ArcadeReplayPlayer(Finish(live));

        for (int i = 0; i < 120 && !replay.IsComplete; i++) replay.Advance(137);

        AssertFieldsEqual(live.Snapshot, replay.Snapshot);
        Assert.That(replay.PositionMilliseconds, Is.EqualTo(live.ElapsedMilliseconds));
    }

    [TestCase(ArcadeMode.BotDuel)]
    [TestCase(ArcadeMode.SharedBot)]
    public void ReplayReproducesBotAndMovingWallSchedule(ArcadeMode mode)
    {
        var live = Start(mode);
        live.Advance(1_000);
        Assert.That(live.Snapshot.Fields[0].Walls, Has.Count.EqualTo(1));
        ArcadeSnapshot middle = live.Snapshot;
        var replay = new ArcadeReplayPlayer(Finish(live));

        replay.Advance(1_000);
        AssertFieldsEqual(middle, replay.Snapshot);
        replay.Advance(180_000);
        AssertFieldsEqual(live.Snapshot, replay.Snapshot);
        replay.Restart();
        Assert.That(replay.PositionMilliseconds, Is.Zero);
        replay.Advance(1_000);
        AssertFieldsEqual(middle, replay.Snapshot);
    }

    [Test]
    public void ClearedTurnsAndWallClockPauseAreNotReplayedAsMovesOrWaiting()
    {
        var live = Start(ArcadeMode.Practice);
        live.Advance(60);
        Assert.That(live.TryTurn(1, Direction.Up), Is.True);
        live.TogglePause();
        live.Advance(8_000);
        live.TogglePause();
        Assert.That(live.TryTurn(1, Direction.Down), Is.True);
        var record = Finish(live);
        var replay = new ArcadeReplayPlayer(record);

        replay.Advance(185);
        Assert.That(replay.Snapshot.Fields[0].Snakes[0].Heading, Is.EqualTo(Direction.Down));
        Assert.That(record.Inputs.Select(i => i.AtMilliseconds), Is.EqualTo(new[] { 60, 60, 60 }));
        replay.Advance(180_000);
        Assert.That(replay.PositionMilliseconds, Is.EqualTo(record.DurationMilliseconds));
    }

    [Test]
    public void OnlyCompletedMatchesHaveARecordingAndRejectedTurnsAreNotLogged()
    {
        var live = Start(ArcadeMode.BotDuel);
        Assert.That(live.CreateReplay(PlayedAt), Is.Null);
        Assert.That(live.TryTurn(1, Direction.Left), Is.False);
        Assert.That(live.TryTurn(2, Direction.Up), Is.False);
        Assert.That(live.TryTurn(1, Direction.Up), Is.True);
        var result = Finish(live);

        Assert.That(result.Inputs, Is.EqualTo(new[] { new ArcadeReplayInput(0, 1, Direction.Up) }));
        Assert.That(live.CreateReplay(PlayedAt)!.Id, Is.EqualTo(result.Id));
    }

    [Test]
    public void ImpossiblePlaybackDoesNotClaimSuccess()
    {
        var record = Finish(Start(ArcadeMode.BotDuel));
        var differentResult = new ArcadeReplayPlayer(record with { FirstScore = record.FirstScore + 1 });

        Assert.That(() => differentResult.Advance(180_000), Throws.TypeOf<InvalidDataException>());
        var wrongPlayer = record with { Inputs = new[] { new ArcadeReplayInput(0, 2, Direction.Up) } };
        Assert.That(() => new ArcadeReplayPlayer(wrongPlayer), Throws.TypeOf<InvalidDataException>());
    }

    [Test]
    public void SavedCommandsCanBePlayedByASeparateStoreAfterRestart()
    {
        var live = Start(ArcadeMode.LocalDuel);
        live.Advance(103);
        live.TryTurn(1, Direction.Up);
        live.TryTurn(2, Direction.Down);
        var recorded = Finish(live);
        new ArcadeReplayStore(_path).Append(recorded);

        var loaded = new ArcadeReplayStore(_path).Load().Single();
        Assert.That(loaded.Id, Is.EqualTo(recorded.Id));
        Assert.That(loaded.FinishedAt, Is.EqualTo(recorded.FinishedAt));
        Assert.That(loaded.Inputs, Is.EqualTo(recorded.Inputs));
        var replay = new ArcadeReplayPlayer(loaded);
        replay.Advance(180_000);

        AssertFieldsEqual(live.Snapshot, replay.Snapshot);
    }

    [Test]
    public void HistoryKeepsLatestMatchesDeduplicatesAndLeavesNoTemporaryFiles()
    {
        var store = new ArcadeReplayStore(_path);
        var template = Finish(Start(ArcadeMode.Practice));
        ArcadeReplayRecord latest = template;
        for (int i = 0; i <= ArcadeReplayStore.Limit; i++)
        {
            latest = template with { Id = Guid.NewGuid(), FinishedAt = PlayedAt.AddMinutes(i) };
            store.Append(latest);
        }
        store.Append(latest);
        var saved = new ArcadeReplayStore(_path).Load();

        Assert.That(saved, Has.Count.EqualTo(ArcadeReplayStore.Limit));
        Assert.That(saved[0].Id, Is.EqualTo(latest.Id));
        Assert.That(saved[^1].FinishedAt, Is.EqualTo(PlayedAt.AddMinutes(1)));
        Assert.That(Directory.GetFiles(_directory), Is.EqualTo(new[] { _path }));
    }

    [TestCase("{")]
    [TestCase("""{"version":99,"matches":[]}""")]
    public void ANewMatchDoesNotOverwriteCorruptOrUnrecognisedHistory(string contents)
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(_path, contents);
        var store = new ArcadeReplayStore(_path);
        var record = Finish(Start(ArcadeMode.Practice));

        Assert.That(() => store.Append(record), Throws.TypeOf<InvalidDataException>());
        Assert.That(File.ReadAllText(_path), Is.EqualTo(contents));
    }

    private static ArcadeMatch Start(ArcadeMode mode)
    {
        var match = new ArcadeMatch(new ArcadeOptions(mode, Columns: 36, InitialWalls: 0,
            WallLimit: 3, WallEverySeconds: 1, RoundSeconds: 15), 458);
        match.Start();
        return match;
    }

    private static ArcadeReplayRecord Finish(ArcadeMatch match)
    {
        match.Advance(20_000);
        return match.CreateReplay(PlayedAt) ?? throw new InvalidOperationException("Раунд не завершён.");
    }

    private static void AssertFieldsEqual(ArcadeSnapshot expected, ArcadeSnapshot actual)
    {
        Assert.That((actual.Phase, actual.RemainingSeconds, actual.Finish, actual.WinnerId),
            Is.EqualTo((expected.Phase, expected.RemainingSeconds, expected.Finish, expected.WinnerId)));
        Assert.That(actual.Fields, Has.Count.EqualTo(expected.Fields.Count));
        foreach (var (a, b) in actual.Fields.Zip(expected.Fields))
        {
            Assert.That(a.Walls, Is.EquivalentTo(b.Walls));
            Assert.That(a.Fruit, Is.EqualTo(b.Fruit));
            foreach (var (snake, original) in a.Snakes.Zip(b.Snakes))
            {
                Assert.That((snake.Heading, snake.Score, snake.Crash), Is.EqualTo((original.Heading, original.Score, original.Crash)));
                Assert.That(snake.Body, Is.EqualTo(original.Body));
            }
        }
    }
}
