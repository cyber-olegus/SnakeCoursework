namespace SnakeCoursework.Core;

/// <summary>Основа контракта, по которой можно собрать окно до готовности механики.</summary>
public sealed class SnakeGame
{
    public const int DefaultBoardSize = 20;

    public SnakeGame(int columns = DefaultBoardSize, int rows = DefaultBoardSize, Random? random = null)
    {
        int x = columns / 2, y = rows / 2;
        Snapshot = new GameSnapshot(columns, rows,
            Array.AsReadOnly(new Cell[] { new(x, y), new(x - 1, y), new(x - 2, y) }),
            new Cell(x + 2, y), GamePhase.Ready, null, TimeSpan.FromMilliseconds(185));
    }

    public GameSnapshot Snapshot { get; private set; }
    public event Action<GameSnapshot>? StateChanged;

    public void StartNewGame() => SetPhase(GamePhase.Running);

    public void TogglePause()
    {
        if (Snapshot.Phase == GamePhase.Running) SetPhase(GamePhase.Paused);
        else if (Snapshot.Phase == GamePhase.Paused) SetPhase(GamePhase.Running);
    }

    public bool TryTurn(Direction direction) => false;
    public void Advance() { }

    private void SetPhase(GamePhase phase)
    {
        Snapshot = Snapshot with { Phase = phase };
        StateChanged?.Invoke(Snapshot);
    }
}
