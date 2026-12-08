using NUnit.Framework;
using SnakeCoursework.Core;
using SnakeCoursework.Core.Persistence;

namespace SnakeCoursework.Tests;

[TestFixture]
public sealed class RecordBookTests
{
    [TestCase(GameMode.Classic, 9, 4)]
    [TestCase(GameMode.Obstacle, 6, 9)]
    public void OnlyHigherScoreForSelectedModeIsWritten(GameMode mode, int classic, int obstacle)
    {
        var store = new InMemoryRecordStore(new GameRecords(6, 4));
        var book = new RecordBook(store);

        book.RegisterLength(mode, 9);
        book.RegisterLength(mode, 9);
        book.RegisterLength(mode, 3);

        Assert.That(book.Records, Is.EqualTo(new GameRecords(classic, obstacle)));
        Assert.That(store.Stored, Is.EqualTo(book.Records));
        Assert.That(store.Saves, Is.EqualTo(1));
    }

    [Test]
    public void NegativeLengthCannotChangeRecords()
    {
        var store = new InMemoryRecordStore(new GameRecords(6, 4));
        var book = new RecordBook(store);

        Assert.That(() => book.RegisterLength(GameMode.Obstacle, -1), Throws.TypeOf<ArgumentOutOfRangeException>());
        Assert.That(book.Records, Is.EqualTo(new GameRecords(6, 4)));
        Assert.That(store.Saves, Is.Zero);
    }

    [Test]
    public void ReadFailureBlocksWritesUntilReloadCanMergeTheScores()
    {
        var store = new InMemoryRecordStore(new GameRecords(12, 5)) { FailReading = true };
        var book = new RecordBook(store);

        book.RegisterLength(GameMode.Classic, 6);
        book.RegisterLength(GameMode.Obstacle, 9);
        Assert.That(book.Status, Is.EqualTo(RecordStorageStatus.ReadFailed));
        Assert.That(book.Records, Is.EqualTo(new GameRecords(6, 9)));
        Assert.That(store.Saves, Is.Zero);

        store.FailReading = false;
        book.RetryStorage();

        Assert.That(book.Status, Is.EqualTo(RecordStorageStatus.Ready));
        Assert.That(store.Stored, Is.EqualTo(new GameRecords(12, 9)));
        Assert.That(book.Records, Is.EqualTo(store.Stored));
    }

    [Test]
    public void SaveFailureKeepsTheNewScoreAndRetryPersistsIt()
    {
        var store = new InMemoryRecordStore(new GameRecords(5, 6)) { FailSaving = true };
        var book = new RecordBook(store);

        book.RegisterLength(GameMode.Classic, 8);
        Assert.That(book.Status, Is.EqualTo(RecordStorageStatus.SaveFailed));
        Assert.That(book.Records.Classic, Is.EqualTo(8));
        Assert.That(store.Stored.Classic, Is.EqualTo(5));

        store.FailSaving = false;
        book.RetryStorage();

        Assert.That(book.Status, Is.EqualTo(RecordStorageStatus.Ready));
        Assert.That(store.Stored, Is.EqualTo(new GameRecords(8, 6)));
    }

    private sealed class InMemoryRecordStore(GameRecords initial) : IRecordStore
    {
        public GameRecords Stored { get; private set; } = initial;
        public int Saves { get; private set; }
        public bool FailReading { get; set; }
        public bool FailSaving { get; set; }

        public GameRecords Load() => FailReading ? throw new UnauthorizedAccessException() : Stored;

        public void Save(GameRecords records)
        {
            if (FailSaving) throw new IOException("Тестовая ошибка записи.");
            Stored = records;
            Saves++;
        }
    }
}
