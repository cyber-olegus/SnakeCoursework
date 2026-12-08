namespace SnakeCoursework.Core.Persistence;

public interface IRecordStore
{
    /// <summary>Читает рекорды. Если данных ещё нет, возвращает GameRecords.Empty.</summary>
    /// <exception cref="InvalidDataException">Данные найдены, но не распознаны.</exception>
    GameRecords Load();

    /// <summary>Записывает рекорды обоих режимов.</summary>
    void Save(GameRecords records);
}
