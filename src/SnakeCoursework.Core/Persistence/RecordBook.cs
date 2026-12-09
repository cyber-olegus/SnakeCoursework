namespace SnakeCoursework.Core.Persistence;

public enum RecordStorageStatus { Ready, InvalidFile, ReadFailed, SaveFailed }

/// <summary>Хранит лучшие длины в памяти и синхронизирует их с выбранным хранилищем.</summary>
public sealed class RecordBook
{
    private readonly IRecordStore _store;
    private GameRecords _saved = GameRecords.Empty;
    private bool _canSave;

    public RecordBook(IRecordStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        _store = store;
        TryLoad();
    }

    public GameRecords Records { get; private set; } = GameRecords.Empty;
    public RecordStorageStatus Status { get; private set; }

    public void ObserveRound(GameSnapshot state)
    {
        ArgumentNullException.ThrowIfNull(state);

        // Предпросмотр ещё не партия; последний ход победы тоже может дать новый рекорд.
        if (state.Phase is GamePhase.Running or GamePhase.Won)
            RegisterLength(state.Mode, state.Length);
    }

    public void RegisterLength(GameMode mode, int length)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        GameRecords next = Records.WithResult(mode, length);
        if (next == Records) return;

        Records = next;
        TrySave();
    }

    public void RetryStorage()
    {
        TryLoad();
        TrySave();
    }

    private void TryLoad()
    {
        _canSave = false;
        try
        {
            _saved = _store.Load();
            Records = Records.BestOf(_saved);
            Status = RecordStorageStatus.Ready;
            _canSave = true;
        }
        catch (InvalidDataException) { Status = RecordStorageStatus.InvalidFile; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Status = RecordStorageStatus.ReadFailed;
        }
    }

    private void TrySave()
    {
        // Если чтение не удалось, не затираем неизвестные старые результаты.
        if (!_canSave || Records == _saved) return;

        try
        {
            _store.Save(Records);
            _saved = Records;
            Status = RecordStorageStatus.Ready;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Status = RecordStorageStatus.SaveFailed;
        }
    }
}
