namespace SnakeCoursework.Core.Arcade;

/// <summary>Проигрывает команды записи в отдельной копии модели с тем же случайным стартом.</summary>
public sealed class ArcadeReplayPlayer
{
    private readonly ArcadeReplayRecord _record;
    private ArcadeMatch _match;
    private int _nextInput;

    public ArcadeReplayPlayer(ArcadeReplayRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        record.Validate();
        _record = record with { Inputs = Array.AsReadOnly(record.Inputs.ToArray()) };
        _match = CreateMatch();
    }

    public ArcadeSnapshot Snapshot => _match.Snapshot;
    public long PositionMilliseconds => _match.ElapsedMilliseconds;
    public long DurationMilliseconds => _record.DurationMilliseconds;
    public bool IsComplete => _match.Snapshot.Phase == ArcadePhase.Finished;

    public void Restart()
    {
        _nextInput = 0;
        _match = CreateMatch();
    }

    public void Advance(long milliseconds)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(milliseconds);
        if (IsComplete || milliseconds == 0) return;
        long target = PositionMilliseconds + Math.Min(milliseconds, DurationMilliseconds - PositionMilliseconds);

        while (_nextInput < _record.Inputs.Count && _record.Inputs[_nextInput].AtMilliseconds <= target)
        {
            ArcadeReplayInput input = _record.Inputs[_nextInput++];
            _match.Advance(input.AtMilliseconds - PositionMilliseconds);
            if (IsComplete || !(input.Direction is Direction turn
                    ? _match.TryTurn(input.PlayerId, turn)
                    : _match.ClearPendingTurns()))
                throw new InvalidDataException("Записанная команда не совпадает с ходом матча.");
        }

        _match.Advance(target - PositionMilliseconds);
        if (target == DurationMilliseconds || IsComplete) VerifyResult();
    }

    private ArcadeMatch CreateMatch()
    {
        var match = new ArcadeMatch(_record.Options, _record.Seed, recordInputs: false);
        match.Start();
        return match;
    }

    private void VerifyResult()
    {
        ArcadeSnapshot state = Snapshot;
        ArcadeSnakeSnapshot[] snakes = state.Fields.SelectMany(f => f.Snakes).ToArray();
        if (!IsComplete || PositionMilliseconds != DurationMilliseconds || state.Finish != _record.Finish ||
            state.WinnerId != _record.WinnerId || state.CooperativeFruits != _record.CooperativeFruits || snakes[0].Score != _record.FirstScore ||
            (snakes.Length == 2 ? snakes[1].Score : (int?)null) != _record.SecondScore)
            throw new InvalidDataException("Повтор не сошёлся с сохранённым результатом.");
    }
}
