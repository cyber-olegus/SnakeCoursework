namespace SnakeCoursework.Core.Arcade;

/// <summary>Единые часы матча. Поля получают свой набор объектов и независимый генератор.</summary>
public sealed class ArcadeMatch
{
    private readonly ArcadeOptions _options;
    private readonly int _seed;
    private readonly ArcadeBoard[] _boards;
    private readonly ArenaSnake[] _snakes;
    private readonly long? _deadline;
    private long _time;
    private long _nextWall;
    private ArcadePhase _phase;
    private ArcadeFinish? _reason;
    private int? _winner;
    private readonly Guid _recordingId;
    private List<ArcadeReplayInput>? _recordedInputs;

    public ArcadeMatch(ArcadeOptions options, int seed) : this(WithLiveDefaults(options), seed, recordInputs: true) { }

    private static ArcadeOptions WithLiveDefaults(ArcadeOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        // При запуске новой игры задаём цель по очкам. Повтор обходит этот шаг, чтобы сохранить правила записи.
        return options.Mode.IsCooperative() && options.CooperativeTargetPoints is null
            ? options with { CooperativeTargetPoints = ArcadeOptions.DefaultCooperativeTargetPoints }
            : options;
    }

    internal ArcadeMatch(ArcadeOptions options, int seed, bool recordInputs)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        _options = options;
        _seed = seed;
        _recordingId = recordInputs ? Guid.NewGuid() : Guid.Empty;
        _recordedInputs = recordInputs ? [] : null;
        _deadline = options.RoundSeconds == ArcadeOptions.UnlimitedSeconds ? null : options.RoundSeconds * 1_000L;
        _boards = CreateBoards();
        _snakes = _boards.SelectMany(board => board.Snakes).ToArray();
        foreach (ArcadeBoard board in _boards) board.Initialize(options.InitialWalls);
        _nextWall = options.WallEverySeconds > 0 && _boards.Any(board => board.Walls.Count < options.WallLimit)
            ? options.WallEverySeconds * 1_000L : long.MaxValue;
        Snapshot = Capture();
    }

    public ArcadeSnapshot Snapshot { get; private set; }
    public long ElapsedMilliseconds => _time;
    public event Action<ArcadeSnapshot>? StateChanged;

    public void Start()
    {
        if (_phase != ArcadePhase.Ready) return;
        _phase = ArcadePhase.Running;
        Publish();
    }

    public void TogglePause()
    {
        if (_phase == ArcadePhase.Running)
        {
            _phase = ArcadePhase.Paused;
            // Сама пауза не меняет игровые часы, но сбрасывает ещё не выполненные повороты.
            if (ClearPendingTurns()) Record(new ArcadeReplayInput(_time, 0, null));
        }
        else if (_phase == ArcadePhase.Paused) _phase = ArcadePhase.Running;
        else return;
        Publish();
    }

    public bool TryTurn(int playerId, Direction direction)
    {
        if (_phase != ArcadePhase.Running ||
            _snakes.FirstOrDefault(s => s.Id == playerId)?.QueueTurn(direction) != true) return false;
        Record(new ArcadeReplayInput(_time, playerId, direction));
        return true;
    }

    public ArcadeReplayRecord? CreateReplay(DateTimeOffset finishedAt) =>
        _phase == ArcadePhase.Finished && _reason is ArcadeFinish reason && _recordedInputs is { } inputs
            ? new(_recordingId, finishedAt, _options, _seed, _time, reason, _winner, _snakes[0].Score,
                _snakes.Length == 2 ? _snakes[1].Score : null, Array.AsReadOnly(inputs.ToArray()), Snapshot.CooperativeFruits)
            : null;

    internal bool ClearPendingTurns()
    {
        bool cleared = false;
        foreach (ArenaSnake snake in _snakes) cleared |= snake.ClearTurns();
        return cleared;
    }

    private void Record(ArcadeReplayInput input)
    {
        if (_recordedInputs is not { } inputs) return;
        // Если журнал достиг предела, неполная запись не должна имитировать настоящий повтор.
        if (inputs.Count == ArcadeReplayRecord.MaxInputs) _recordedInputs = null;
        else inputs.Add(input);
    }

    public void Advance(long milliseconds)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(milliseconds);
        if (_phase != ArcadePhase.Running || milliseconds == 0) return;

        long end = _deadline ?? long.MaxValue;
        long target = _time + Math.Min(milliseconds, end - _time);
        bool changed = false;
        while (_phase == ArcadePhase.Running)
        {
            long nextStep = _boards.Min(board => board.NextStep);
            long next = Math.Min(end, Math.Min(nextStep, _nextWall));
            if (next > target || next == long.MaxValue) break;
            _time = next;
            changed = true;
            if (next == _deadline)
            {
                End(ArcadeFinish.TimeUp, WinnerByScore());
                break;
            }

            if (next == nextStep)
            {
                foreach (ArcadeBoard board in _boards)
                    if (board.NextStep == _time) board.AdvanceAt(_time, _options.Bot);
                CheckFinish();
            }
            if (_phase == ArcadePhase.Running && next == _nextWall)
                AddScheduledWalls();
        }
        if (_phase == ArcadePhase.Running) _time = target;

        if (changed || Snapshot.RemainingSeconds != SecondsLeft || Snapshot.NextWallSeconds != SecondsToWall)
            Publish();
    }

    private void CheckFinish()
    {
        if (_options.Mode.IsCooperative())
        {
            if (ArcadeCooperation.Evaluate(_snakes, _options.CooperativeTargetPoints, _boards[0].IsFilled) is { } finish)
                End(finish, null);
            return;
        }

        int alive = _snakes.Count(s => s.Active);
        if (_options.Mode.IsSharedField())
        {
            if (_boards[0].IsFilled) End(ArcadeFinish.FieldFilled, WinnerByScore());
            else if (alive < 2)
                End(ArcadeFinish.SharedElimination, _snakes.FirstOrDefault(s => s.Active)?.Id);
        }
        else if (_deadline is null && _snakes.Length == 2 && alive < 2)
        {
            // Сначала обе доски делают ход за один такт. Два одновременных столкновения дают ничью.
            var completed = _snakes.Where(s => s.Completed).ToArray();
            if (completed.Length != 0)
                End(ArcadeFinish.FieldFilled, completed.Length == 1 ? completed[0].Id : null);
            else
                End(ArcadeFinish.FirstCollision, _snakes.FirstOrDefault(s => s.Active)?.Id);
        }
        else if (alive == 0)
        {
            End(_boards.Any(b => b.IsFilled) ? ArcadeFinish.FieldFilled : ArcadeFinish.AllStopped, WinnerByScore());
        }
    }

    private int? WinnerByScore()
    {
        if (!_options.Mode.IsCompetitive() || _snakes[0].Score == _snakes[1].Score) return null;
        return _snakes[0].Score > _snakes[1].Score ? _snakes[0].Id : _snakes[1].Id;
    }

    private void End(ArcadeFinish reason, int? winner)
    {
        _phase = ArcadePhase.Finished;
        _reason = reason;
        _winner = winner;
    }

    private void AddScheduledWalls()
    {
        foreach (ArcadeBoard board in _boards)
            if (board.Walls.Count < _options.WallLimit) board.TryAddWall();
        _nextWall = _boards.Any(board => board.NextStep < long.MaxValue && board.Walls.Count < _options.WallLimit)
            ? _time + _options.WallEverySeconds * 1_000L : long.MaxValue;
    }

    private ArcadeBoard[] CreateBoards()
    {
        int width = _options.Columns, height = _options.Rows;
        var center = new Cell(width / 2, height / 2);
        if (_options.Mode.IsSharedField())
        {
            int row1 = center.Row + 1;
            // Сохраняем исходную позицию бота для старых повторов. В режиме для двоих позиции зеркальны.
            int row2 = _options.Mode.HasBot() ? center.Row - 1 : height - 1 - row1;
            return [new ArcadeBoard(width, height,
                [Spawn(1, false, new Cell(width / 4, row1), Direction.Right),
                 Spawn(2, _options.Mode.HasBot(), new Cell(width - 1 - width / 4, row2), Direction.Left)], _seed)];
        }

        var first = new ArcadeBoard(width, height, [Spawn(1, false, center, Direction.Right)], _seed);
        if (_options.Mode == ArcadeMode.Practice) return [first];
        var second = new ArcadeBoard(width, height,
            [Spawn(2, _options.Mode.HasBot(), center, Direction.Right)], _seed);
        return [first, second];
    }

    private ArenaSnake Spawn(int id, bool bot, Cell head, Direction direction)
    {
        int tailOffset = direction == Direction.Right ? -1 : 1;
        return new ArenaSnake(id, bot,
            [head, head with { Column = head.Column + tailOffset },
             head with { Column = head.Column + 2 * tailOffset }], direction,
            _options.InitialStepMilliseconds, _options.AccelerationPerFruitMilliseconds);
    }

    private int? SecondsLeft => _deadline is long deadline ? Seconds(deadline - _time) : null;
    private int? SecondsToWall => _phase != ArcadePhase.Finished && _nextWall < (_deadline ?? long.MaxValue)
        ? Seconds(_nextWall - _time) : null;
    private static int Seconds(long ms) => ms <= 0 ? 0 : (int)(1 + (ms - 1) / 1_000);

    private ArcadeSnapshot Capture() => new(_options, _seed, _phase, SecondsLeft, SecondsToWall, _reason, _winner,
        Array.AsReadOnly(_boards.Select(board => board.Capture()).ToArray()));

    private void Publish()
    {
        Snapshot = Capture();
        StateChanged?.Invoke(Snapshot);
    }
}
