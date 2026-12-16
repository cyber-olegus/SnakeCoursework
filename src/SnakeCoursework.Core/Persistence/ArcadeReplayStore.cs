using System.Text.Json;
using SnakeCoursework.Core.Arcade;

namespace SnakeCoursework.Core.Persistence;

public sealed class ArcadeReplayStore
{
    public const int Limit = 30;
    private const int FormatVersion = 1;
    private const int MaxFileSize = 25 * 1024 * 1024;
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private readonly string _path;

    public ArcadeReplayStore(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        _path = Path.GetFullPath(path);
    }

    public static ArcadeReplayStore OpenDefault() => new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SnakeCoursework", "arcade-history.json"));

    public IReadOnlyList<ArcadeReplayRecord> Load()
    {
        try
        {
            using var stream = File.OpenRead(_path);
            if (stream.Length > MaxFileSize) throw new InvalidDataException("Файл истории слишком большой.");
            var file = JsonSerializer.Deserialize<HistoryDocument>(stream, JsonOptions);
            if (file is null || file.Version != FormatVersion || file.Matches is null || file.Matches.Count > Limit)
                throw new InvalidDataException("Формат файла истории не поддерживается.");
            var ids = new HashSet<Guid>();
            foreach (ArcadeReplayRecord item in file.Matches)
            {
                if (item is null || !ids.Add(item.Id)) throw new InvalidDataException("Повреждён список матчей.");
                item.Validate();
            }
            return Array.AsReadOnly(file.Matches.OrderByDescending(item => item.FinishedAt).ToArray());
        }
        catch (FileNotFoundException) { return []; }
        catch (DirectoryNotFoundException) { return []; }
        catch (JsonException ex) { throw new InvalidDataException("Не удалось прочитать файл истории.", ex); }
    }

    public IReadOnlyList<ArcadeReplayRecord> Append(ArcadeReplayRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        record.Validate();
        ArcadeReplayRecord[] matches = Load().Prepend(record).DistinctBy(item => item.Id)
            .OrderByDescending(item => item.FinishedAt).Take(Limit).ToArray();
        string directory = Path.GetDirectoryName(_path)!;
        Directory.CreateDirectory(directory);
        string temporary = Path.Combine(directory, $".arcade-history-{Guid.NewGuid():N}.tmp");
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, new HistoryDocument(FormatVersion, matches), JsonOptions);
                if (stream.Length > MaxFileSize) throw new InvalidDataException("История превысила допустимый размер.");
            }
            File.Move(temporary, _path, overwrite: true);
        }
        finally
        {
            try { File.Delete(temporary); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        return Array.AsReadOnly(matches);
    }

    private sealed record HistoryDocument(int Version, IReadOnlyList<ArcadeReplayRecord> Matches);
}
