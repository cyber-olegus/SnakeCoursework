namespace SnakeCoursework.Core.Arcade;

internal sealed class ArenaSnake(int id, bool isBot, IEnumerable<Cell> body, Direction heading,
    int initialStepMilliseconds = ArcadeOptions.DefaultStepMilliseconds,
    int accelerationPerFruitMilliseconds = ArcadeOptions.DefaultAccelerationMilliseconds)
{
    private readonly List<Cell> _body = new(body);
    private readonly Queue<Direction> _turns = new();

    internal int Id { get; } = id;
    internal bool IsBot { get; } = isBot;
    internal IReadOnlyList<Cell> Body => _body;
    internal Cell Head => _body[0];
    internal Cell Tail => _body[^1];
    internal Direction Heading { get; private set; } = heading;
    internal int Score { get; private set; }
    internal int FruitsEaten { get; private set; }
    internal ArcadeCrash? Crash { get; set; }
    internal bool Completed { get; set; }
    internal bool Active => Crash is null && !Completed;
    internal long NextStep { get; private set; } = initialStepMilliseconds;
    internal int StepIntervalMilliseconds { get; private set; } = initialStepMilliseconds;

    internal bool QueueTurn(Direction direction)
    {
        if (IsBot || !Active || !Enum.IsDefined(direction) || _turns.Count == 2) return false;
        Direction from = _turns.Count == 0 ? Heading : _turns.Last();
        if (direction == from || ArcadeGrid.IsReverse(from, direction)) return false;
        _turns.Enqueue(direction);
        return true;
    }

    internal Direction ReadTurn() => _turns.TryDequeue(out Direction turn) ? turn : Heading;
    internal bool ClearTurns()
    {
        bool hadTurns = _turns.Count != 0;
        _turns.Clear();
        return hadTurns;
    }

    internal void Move(Cell next, Direction heading, ArcadeFruit? eaten, long time)
    {
        if (eaten is { } fruit)
        {
            Score += fruit.Points;
            FruitsEaten++;
            StepIntervalMilliseconds = Math.Max(ArcadeOptions.MinimumStepMilliseconds,
                StepIntervalMilliseconds - accelerationPerFruitMilliseconds);
        }
        else _body.RemoveAt(_body.Count - 1);
        _body.Insert(0, next);
        Heading = heading;
        NextStep = time + StepIntervalMilliseconds;
    }

    internal ArcadeSnakeSnapshot Capture() =>
        new(Id, IsBot, Array.AsReadOnly(_body.ToArray()), Heading, Score, Crash, Completed, StepIntervalMilliseconds, FruitsEaten);
}
