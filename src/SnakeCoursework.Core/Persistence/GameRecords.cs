namespace SnakeCoursework.Core.Persistence;

/// <summary>Максимальная длина отдельно для каждого режима. Ноль означает, что партия ещё не сыграна.</summary>
public sealed record GameRecords
{
    public static GameRecords Empty { get; } = new(0, 0);

    public GameRecords(int classic, int obstacle)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(classic);
        ArgumentOutOfRangeException.ThrowIfNegative(obstacle);
        Classic = classic;
        Obstacle = obstacle;
    }

    public int Classic { get; }
    public int Obstacle { get; }

    public int BestFor(GameMode mode) => mode switch
    {
        GameMode.Classic => Classic,
        GameMode.Obstacle => Obstacle,
        _ => throw new ArgumentOutOfRangeException(nameof(mode))
    };

    internal GameRecords WithResult(GameMode mode, int length)
    {
        if (length <= BestFor(mode)) return this;

        return mode == GameMode.Classic
            ? new GameRecords(length, Obstacle)
            : new GameRecords(Classic, length);
    }

    internal GameRecords BestOf(GameRecords other) =>
        new(Math.Max(Classic, other.Classic), Math.Max(Obstacle, other.Obstacle));
}
