using System.Text.Json;
using NUnit.Framework;
using SnakeCoursework.Core;
using SnakeCoursework.Core.Persistence;

namespace SnakeCoursework.Tests;

[TestFixture]
public sealed class JsonRecordStoreTests
{
    private string _directory = null!;
    private string _path = null!;

    [SetUp]
    public void SetUp()
    {
        _directory = Path.Combine(Path.GetTempPath(), $"snake-records-{Guid.NewGuid():N}");
        _path = Path.Combine(_directory, "records.json");
    }

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(_directory)) Directory.Delete(_directory, recursive: true);
    }

    [Test]
    public void MissingFileReturnsEmptyRecordsWithoutWritingAnything()
    {
        var records = new JsonRecordStore(_path).Load();

        Assert.That(records, Is.EqualTo(GameRecords.Empty));
        Assert.That(Directory.Exists(_directory), Is.False);
    }

    [Test]
    public void NewRecordBookRestoresBothModesFromJson()
    {
        var first = new RecordBook(new JsonRecordStore(_path));
        first.RegisterLength(GameMode.Classic, 9);
        first.RegisterLength(GameMode.Obstacle, 6);
        first.RegisterLength(GameMode.Classic, 5);

        var reopened = new RecordBook(new JsonRecordStore(_path));
        using var json = JsonDocument.Parse(File.ReadAllText(_path));
        Assert.Multiple(() =>
        {
            Assert.That(reopened.Records, Is.EqualTo(new GameRecords(9, 6)));
            Assert.That(reopened.Status, Is.EqualTo(RecordStorageStatus.Ready));
            Assert.That(json.RootElement.GetProperty("classic").GetInt32(), Is.EqualTo(9));
            Assert.That(json.RootElement.GetProperty("obstacle").GetInt32(), Is.EqualTo(6));
        });
    }

    [Test]
    public void ReplacingFileLeavesCompleteJsonAndNoTemporaryFiles()
    {
        var store = new JsonRecordStore(_path);
        store.Save(new GameRecords(9, 4));
        store.Save(new GameRecords(10, 7));

        Assert.That(store.Load(), Is.EqualTo(new GameRecords(10, 7)));
        Assert.That(Directory.GetFiles(_directory), Is.EquivalentTo(new[] { _path }));
    }

    [TestCase("{")]
    [TestCase("null")]
    [TestCase("""{"classic":5}""")]
    [TestCase("""{"obstacle":4}""")]
    [TestCase("""{"classic":-1,"obstacle":4}""")]
    [TestCase("""{"classic":"5","obstacle":4}""")]
    public void InvalidJsonOrMissingScoreIsReported(string text)
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(_path, text);

        Assert.That(() => new JsonRecordStore(_path).Load(), Throws.TypeOf<InvalidDataException>());
    }

    [Test]
    public void ANewResultDoesNotOverwriteTheDamagedFile()
    {
        Directory.CreateDirectory(_directory);
        const string brokenJson = """{"classic":12,"obstacle":""";
        File.WriteAllText(_path, brokenJson);
        var book = new RecordBook(new JsonRecordStore(_path));

        book.RegisterLength(GameMode.Obstacle, 7);

        Assert.That(book.Status, Is.EqualTo(RecordStorageStatus.InvalidFile));
        Assert.That(book.Records.Obstacle, Is.EqualTo(7));
        Assert.That(File.ReadAllText(_path), Is.EqualTo(brokenJson));

        // Игрок заменил повреждённый файл резервной копией и попросил повторить загрузку.
        File.WriteAllText(_path, """{"classic":12,"obstacle":4}""");
        book.RetryStorage();

        Assert.That(book.Status, Is.EqualTo(RecordStorageStatus.Ready));
        Assert.That(new JsonRecordStore(_path).Load(), Is.EqualTo(new GameRecords(12, 7)));
    }
}
