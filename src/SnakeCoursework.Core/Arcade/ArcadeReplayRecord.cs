namespace SnakeCoursework.Core.Arcade;

/// <summary>Принятый поворот либо сброс очереди обоих игроков при паузе (игрок 0).</summary>
public readonly record struct ArcadeReplayInput(long AtMilliseconds, int PlayerId, Direction? Direction);

public sealed record ArcadeReplayRecord(Guid Id, DateTimeOffset FinishedAt, ArcadeOptions Options, int Seed,
    long DurationMilliseconds, ArcadeFinish Finish, int? WinnerId, int FirstScore, int? SecondScore,
    IReadOnlyList<ArcadeReplayInput> Inputs, int? CooperativeFruits = null)
{
    internal const int MaxInputs = 24_000;

    internal void Validate()
    {
        if (Options is null || Id == Guid.Empty || FinishedAt == default)
            throw new InvalidDataException("В истории матча не хватает обязательных полей.");
        try { Options.Validate(); }
        catch (ArgumentOutOfRangeException ex) { throw new InvalidDataException("Неверные настройки сохранённого матча.", ex); }

        bool practice = Options.Mode == ArcadeMode.Practice;
        bool cooperative = Options.Mode.IsCooperative();
        bool teamFinish = Finish is ArcadeFinish.CooperativeGoal or ArcadeFinish.CooperativeCrash;
        bool unlimited = Options.RoundSeconds == ArcadeOptions.UnlimitedSeconds;
        if (DurationMilliseconds <= 0 || (unlimited ? Finish == ArcadeFinish.TimeUp : DurationMilliseconds > Options.RoundSeconds * 1_000L) ||
            !Enum.IsDefined(Finish) || WinnerId is < 1 or > 2 || FirstScore < 0 || SecondScore is < 0 ||
            practice != (SecondScore is null) || (!Options.Mode.IsCompetitive() && WinnerId is not null))
            throw new InvalidDataException("Неверный результат сохранённого матча.");
        if (cooperative != CooperativeFruits.HasValue || (!cooperative && teamFinish))
            throw new InvalidDataException("Неверный результат команды в сохранённом матче.");
        if (CooperativeFruits is int picked)
        {
            bool pointsGame = Options.CooperativeTargetPoints.HasValue;
            int maxFruits = pointsGame ? Options.Columns * Options.Rows : ArcadeOptions.CooperativeFruitGoal;
            bool reachedGoal = Options.CooperativeTargetPoints is { } target
                ? (long)FirstScore + SecondScore.GetValueOrDefault() >= target
                : picked == ArcadeOptions.CooperativeFruitGoal;
            if (picked < 0 || picked > maxFruits ||
                (!teamFinish && Finish != ArcadeFinish.TimeUp && !(pointsGame && Finish == ArcadeFinish.FieldFilled)) ||
                (Finish == ArcadeFinish.CooperativeGoal && !reachedGoal) ||
                ((Finish is ArcadeFinish.TimeUp or ArcadeFinish.FieldFilled) && reachedGoal))
                throw new InvalidDataException("Неверный результат команды в сохранённом матче.");
        }
        if (Inputs is null || Inputs.Count > MaxInputs)
            throw new InvalidDataException("Неверный размер журнала команд матча.");

        long previous = 0;
        foreach (ArcadeReplayInput input in Inputs)
        {
            if (input.AtMilliseconds < previous || input.AtMilliseconds >= DurationMilliseconds ||
                (input.Direction is Direction turn
                    ? !Enum.IsDefined(turn) || !(input.PlayerId == 1 || (input.PlayerId == 2 && Options.Mode.HasTwoHumans()))
                    : input.PlayerId != 0))
                throw new InvalidDataException("Неверная команда в журнале матча.");
            previous = input.AtMilliseconds;
        }
    }
}
