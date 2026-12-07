using System.Collections.Frozen;
using SnakeCoursework.Core.Rules;

namespace SnakeCoursework.Core;

/// <summary>Правила игры. Один вызов Advance соответствует одному шагу по полю.</summary>
public sealed class SnakeGame
{
    public const int DefaultBoardSize = 20;

    private static readonly GameRules Classic = new ClassicRules();
    private static readonly GameRules WithObstacles = new ObstacleRules();

    private readonly int _columns;
    private readonly int _rows;
    private readonly Random _random;
    private SnakeBody _snake;
    private Cell? _food;
    private GameRules _rules = Classic;
    private FrozenSet<Cell> _obstacles = FrozenSet<Cell>.Empty;
    private Direction _heading = Direction.Right;
    private Direction? _queuedTurn;

    public SnakeGame(int columns = DefaultBoardSize, int rows = DefaultBoardSize, Random? random = null)
    {
        if (columns is < 5 or > 60) throw new ArgumentOutOfRangeException(nameof(columns));
        if (rows is < 5 or > 60) throw new ArgumentOutOfRangeException(nameof(rows));

        _columns = columns;
        _rows = rows;
        _random = random ?? Random.Shared;
        _snake = CreateSnake();
        _food = new Cell(_snake.Head.Column + 1, _snake.Head.Row - 1);
        Snapshot = Capture(GamePhase.Ready);
    }

    public GameSnapshot Snapshot { get; private set; }
    public event Action<GameSnapshot>? StateChanged;

    public void StartNewGame() => StartNewGame(_rules.Mode);

    public void StartNewGame(GameMode mode)
    {
        _rules = mode switch
        {
            GameMode.Classic => Classic,
            GameMode.Obstacle => WithObstacles,
            _ => throw new ArgumentOutOfRangeException(nameof(mode))
        };
        _snake = CreateSnake();
        _heading = Direction.Right;
        _queuedTurn = null;
        _obstacles = _rules.CreateObstacles(_columns, _rows, _snake.CopyCells(), _random);
        _food = PlaceFood();
        Publish(GamePhase.Running);
    }

    public void TogglePause()
    {
        if (Snapshot.Phase == GamePhase.Running)
        {
            _queuedTurn = null;
            Publish(GamePhase.Paused);
        }
        else if (Snapshot.Phase == GamePhase.Paused)
        {
            Publish(GamePhase.Running);
        }
    }

    public bool TryTurn(Direction direction)
    {
        // Между шагами разрешаем один поворот: две быстрые клавиши иначе могли бы
        // развернуть голову в шею без промежуточного перемещения.
        if (Snapshot.Phase != GamePhase.Running || _queuedTurn.HasValue ||
            !Enum.IsDefined(direction) || direction == _heading || IsReverse(_heading, direction))
        {
            return false;
        }

        _queuedTurn = direction;
        return true;
    }

    public void Advance()
    {
        if (Snapshot.Phase != GamePhase.Running) return;

        _heading = _queuedTurn ?? _heading;
        _queuedTurn = null;
        Cell next = StepFrom(_snake.Head, _heading);
        if (next.Column < 0 || next.Column >= _columns || next.Row < 0 || next.Row >= _rows)
        {
            Publish(GamePhase.Lost, GameEndReason.Wall);
            return;
        }

        if (_obstacles.Contains(next))
        {
            Publish(GamePhase.Lost, GameEndReason.Obstacle);
            return;
        }

        bool grows = next == _food;
        if (_snake.HitsBody(next, grows))
        {
            Publish(GamePhase.Lost, GameEndReason.Self);
            return;
        }

        _snake.MoveTo(next, grows);
        if (grows) _food = PlaceFood();

        if (_food is null) Publish(GamePhase.Won, GameEndReason.BoardFilled);
        else Publish(GamePhase.Running);
    }

    private SnakeBody CreateSnake() => new(new Cell(_columns / 2, _rows / 2));

    private Cell? PlaceFood()
    {
        // Случайный выбор из свободных клеток завершается и на заполненном поле.
        var free = new List<Cell>();
        for (int row = 0; row < _rows; row++)
        for (int column = 0; column < _columns; column++)
        {
            var cell = new Cell(column, row);
            if (!_snake.Contains(cell) && !_obstacles.Contains(cell)) free.Add(cell);
        }

        return free.Count == 0 ? null : free[_random.Next(free.Count)];
    }

    private GameSnapshot Capture(GamePhase phase, GameEndReason? reason = null) =>
        new(_columns, _rows, _snake.CopyCells(), _food, phase, reason,
            _rules.IntervalForLength(_snake.Length), _rules.Mode, _obstacles);

    private void Publish(GamePhase phase, GameEndReason? reason = null)
    {
        Snapshot = Capture(phase, reason);
        StateChanged?.Invoke(Snapshot);
    }

    private static bool IsReverse(Direction heading, Direction turn) => (heading, turn) is
        (Direction.Up, Direction.Down) or (Direction.Down, Direction.Up) or
        (Direction.Left, Direction.Right) or (Direction.Right, Direction.Left);

    private static Cell StepFrom(Cell cell, Direction heading) => heading switch
    {
        Direction.Up => cell with { Row = cell.Row - 1 },
        Direction.Right => cell with { Column = cell.Column + 1 },
        Direction.Down => cell with { Row = cell.Row + 1 },
        Direction.Left => cell with { Column = cell.Column - 1 },
        _ => throw new ArgumentOutOfRangeException(nameof(heading))
    };
}
