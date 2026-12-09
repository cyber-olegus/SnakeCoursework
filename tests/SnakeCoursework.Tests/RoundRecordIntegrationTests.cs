using NUnit.Framework;
using SnakeCoursework.Core;
using SnakeCoursework.Core.Persistence;

namespace SnakeCoursework.Tests;

[TestFixture]
public sealed class RoundRecordIntegrationTests
{
    private string _directory = null!;
    private string _recordPath = null!;

    [SetUp]
    public void SetUp()
    {
        _directory = Path.Combine(Path.GetTempPath(), $"snake-round-{Guid.NewGuid():N}");
        _recordPath = Path.Combine(_directory, "records.json");
    }

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(_directory)) Directory.Delete(_directory, recursive: true);
    }

    [Test]
    public void PreviewDoesNotCountAsCompletedPlay()
    {
        var book = new RecordBook(new JsonRecordStore(_recordPath));
        var game = new SnakeGame();

        book.ObserveRound(game.Snapshot);

        Assert.That(game.Snapshot.Phase, Is.EqualTo(GamePhase.Ready));
        Assert.That(book.Records, Is.EqualTo(GameRecords.Empty));
        Assert.That(File.Exists(_recordPath), Is.False);
    }

    [Test]
    public void GrowthInBothModesPersistsIndependentRecordsAcrossReopening()
    {
        var book = new RecordBook(new JsonRecordStore(_recordPath));

        // На поле 8 × 6 классическая змейка получает еду в двух клетках прямо по курсу.
        var classic = new SnakeGame(8, 6, new ScriptedRandom(26, 26));
        classic.StateChanged += book.ObserveRound;
        classic.StartNewGame(GameMode.Classic);
        classic.Advance();
        classic.Advance();
        Assert.That(classic.Snapshot.Length, Is.EqualTo(5));

        // В усложнённой игре два угловых препятствия. Первая еда лежит перед головой.
        var obstacle = new SnakeGame(8, 6, new ScriptedRandom(0, 0, 25));
        obstacle.StateChanged += book.ObserveRound;
        obstacle.StartNewGame(GameMode.Obstacle);
        Assert.That(obstacle.Snapshot.Obstacles, Has.Count.EqualTo(2));
        obstacle.Advance();
        Assert.That(obstacle.Snapshot.Length, Is.EqualTo(4));

        classic.StartNewGame(GameMode.Classic);
        Assert.That(classic.Snapshot.Length, Is.EqualTo(3));

        var reopened = new RecordBook(new JsonRecordStore(_recordPath));
        Assert.That(reopened.Records, Is.EqualTo(new GameRecords(5, 4)));
        Assert.That(reopened.Status, Is.EqualTo(RecordStorageStatus.Ready));
    }

    [Test]
    public void FinalGrowthInWinningSnapshotIsSaved()
    {
        var store = new JsonRecordStore(_recordPath);
        store.Save(new GameRecords(24, 8));
        var book = new RecordBook(store);
        var game = new SnakeGame(5, 5);
        var final = game.Snapshot with
        {
            Phase = GamePhase.Won,
            EndReason = GameEndReason.BoardFilled,
            Food = null,
            Body = Array.AsReadOnly(Enumerable.Range(0, 25).Select(i => new Cell(i % 5, i / 5)).ToArray())
        };

        book.ObserveRound(final);

        Assert.That(store.Load(), Is.EqualTo(new GameRecords(25, 8)));
    }

    private sealed class ScriptedRandom(params int[] picks) : Random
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
