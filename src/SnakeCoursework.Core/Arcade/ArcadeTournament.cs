namespace SnakeCoursework.Core.Arcade;

public readonly record struct ArcadeTournamentScore(int WinsRequired, int FirstWins, int SecondWins, int Draws)
{
    public int CompletedRounds => FirstWins + SecondWins + Draws;
    public int? WinnerId => FirstWins >= WinsRequired ? 1 : SecondWins >= WinsRequired ? 2 : null;
}

/// <summary>Серия раундов с неизменными настройками. Каждый завершённый раунд учитывается один раз.</summary>
public sealed class ArcadeTournament
{
    private ArcadeMatch? _current;

    public ArcadeTournament(ArcadeOptions options, int winsRequired)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        if (!options.Mode.IsCompetitive()) throw new ArgumentException("Турниру нужны соперники.", nameof(options));
        if (winsRequired is < 2 or > 5) throw new ArgumentOutOfRangeException(nameof(winsRequired));
        Options = options;
        Score = new ArcadeTournamentScore(winsRequired, 0, 0, 0);
    }

    public ArcadeOptions Options { get; }
    public ArcadeTournamentScore Score { get; private set; }

    public ArcadeMatch PrepareRound(int seed)
    {
        if (Score.WinnerId is not null) throw new InvalidOperationException("Победитель турнира уже определён.");
        if (_current is not null && _current.Snapshot.Phase != ArcadePhase.Finished)
            throw new InvalidOperationException("Сначала завершите текущий раунд.");

        _current = new ArcadeMatch(Options, seed);
        _current.StateChanged += CountCompletedRound;
        return _current;
    }

    private void CountCompletedRound(ArcadeSnapshot state)
    {
        if (state.Phase != ArcadePhase.Finished) return;
        // Отписка также защищает счёт от повторного учёта этого раунда.
        _current!.StateChanged -= CountCompletedRound;
        Score = state.WinnerId switch
        {
            1 => Score with { FirstWins = Score.FirstWins + 1 },
            2 => Score with { SecondWins = Score.SecondWins + 1 },
            _ => Score with { Draws = Score.Draws + 1 }
        };
    }
}
