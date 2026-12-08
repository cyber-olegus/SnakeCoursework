using System.Text.Json;

namespace SnakeCoursework.Core.Persistence;

public sealed class JsonRecordStore : IRecordStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };

    private readonly string _path;

    public JsonRecordStore(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        _path = Path.GetFullPath(path);
        if (string.IsNullOrEmpty(Path.GetFileName(_path)))
            throw new ArgumentException("Укажите имя файла рекордов.", nameof(path));
    }

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "SnakeCoursework", "records.json");

    public GameRecords Load()
    {
        try
        {
            using var stream = File.OpenRead(_path);
            var document = JsonSerializer.Deserialize<RecordDocument>(stream, Options)
                ?? throw new InvalidDataException("В файле рекордов нет данных.");
            if (document.Classic < 0 || document.Obstacle < 0)
                throw new InvalidDataException("Длина в файле рекордов не может быть отрицательной.");
            return new GameRecords(document.Classic, document.Obstacle);
        }
        catch (FileNotFoundException) { return GameRecords.Empty; }
        catch (DirectoryNotFoundException) { return GameRecords.Empty; }
        catch (JsonException error)
        {
            throw new InvalidDataException("Некорректный JSON рекордов.", error);
        }
    }

    public void Save(GameRecords records)
    {
        ArgumentNullException.ThrowIfNull(records);
        string directory = Path.GetDirectoryName(_path)!;
        Directory.CreateDirectory(directory);
        string temporary = Path.Combine(directory, $".records-{Guid.NewGuid():N}.tmp");

        try
        {
            var document = new RecordDocument { Classic = records.Classic, Obstacle = records.Obstacle };
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write))
                JsonSerializer.Serialize(stream, document, Options);

            // Сначала полностью записываем временный файл, затем заменяем рекорды.
            File.Move(temporary, _path, overwrite: true);
        }
        catch
        {
            TryDeleteTemporary(temporary);
            throw;
        }
    }

    private static void TryDeleteTemporary(string path)
    {
        try { File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private sealed class RecordDocument
    {
        public required int Classic { get; init; }
        public required int Obstacle { get; init; }
    }
}
