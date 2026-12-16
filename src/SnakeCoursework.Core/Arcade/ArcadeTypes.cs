using System.Globalization;
using System.Numerics;
using System.Text.Json.Serialization;

namespace SnakeCoursework.Core.Arcade;

// Числовые значения входят в формат сохранённых повторов.
public enum ArcadeMode { Practice = 0, LocalDuel = 1, BotDuel = 2, SharedBot = 3, LocalShared = 4, LocalCooperative = 5 }

public static class ArcadeModeRules
{
    public static bool HasTwoHumans(this ArcadeMode mode) => mode is ArcadeMode.LocalDuel or ArcadeMode.LocalShared or ArcadeMode.LocalCooperative;
    public static bool HasBot(this ArcadeMode mode) => mode is ArcadeMode.BotDuel or ArcadeMode.SharedBot;
    public static bool IsSharedField(this ArcadeMode mode) => mode is ArcadeMode.SharedBot or ArcadeMode.LocalShared or ArcadeMode.LocalCooperative;
    public static bool IsCooperative(this ArcadeMode mode) => mode == ArcadeMode.LocalCooperative;
    public static bool IsCompetitive(this ArcadeMode mode) => mode is ArcadeMode.LocalDuel or ArcadeMode.BotDuel or ArcadeMode.SharedBot or ArcadeMode.LocalShared;
}
public enum BotLevel { Easy, Tactical }
public enum ArcadePhase { Ready, Running, Paused, Finished }
public enum ArcadeCrash { Border, Wall, Body, HeadOn }
// Порядок прежних значений сохраняется для уже записанных матчей.
public enum ArcadeFinish
{
    TimeUp = 0, AllStopped = 1, FieldFilled = 2, SharedElimination = 3, FirstCollision = 4,
    CooperativeGoal = 5, CooperativeCrash = 6
}

public sealed record ArcadeOptions(
    ArcadeMode Mode = ArcadeMode.LocalDuel,
    int Columns = 20,
    int Rows = 20,
    int InitialWalls = 6,
    int WallLimit = 18,
    int WallEverySeconds = 12,
    int RoundSeconds = 90,
    BotLevel Bot = BotLevel.Tactical,
    int StartSpeedPercent = 100,
    int AccelerationPerFruitMilliseconds = ArcadeOptions.DefaultAccelerationMilliseconds,
    [property: JsonConverter(typeof(CooperativeTargetJsonConverter)), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    BigInteger? CooperativeTargetPoints = null)
{
    public const int UnlimitedSeconds = 0;
    // В записях, созданных до настройки цели, кооператив считался по плодам.
    public const int CooperativeFruitGoal = 12;
    public const int DefaultCooperativeTargetPoints = 12;
    public const int DefaultStepMilliseconds = 185;
    public const int MinimumStepMilliseconds = 65;
    public const int DefaultAccelerationMilliseconds = 7;
    public const int MaxAccelerationMilliseconds = 25;

    internal int InitialStepMilliseconds => (DefaultStepMilliseconds * 100 + StartSpeedPercent / 2) / StartSpeedPercent;

    public static bool TryParseCooperativeTarget(string? text, out BigInteger points) =>
        BigInteger.TryParse(text?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out points) && points.Sign > 0;

    internal void Validate()
    {
        if (!Enum.IsDefined(Mode)) throw new ArgumentOutOfRangeException(nameof(Mode));
        if (!Enum.IsDefined(Bot)) throw new ArgumentOutOfRangeException(nameof(Bot));
        if (Columns is < 12 or > 36) throw new ArgumentOutOfRangeException(nameof(Columns));
        if (Rows is < 12 or > 32) throw new ArgumentOutOfRangeException(nameof(Rows));
        if (WallLimit is < 0 or > 30) throw new ArgumentOutOfRangeException(nameof(WallLimit));
        if (InitialWalls < 0 || InitialWalls > WallLimit) throw new ArgumentOutOfRangeException(nameof(InitialWalls));
        if (WallEverySeconds is < 0 or > 60) throw new ArgumentOutOfRangeException(nameof(WallEverySeconds));
        if (RoundSeconds != UnlimitedSeconds && (RoundSeconds is < 15 or > 300))
            throw new ArgumentOutOfRangeException(nameof(RoundSeconds));
        if (StartSpeedPercent is < 50 or > 200) throw new ArgumentOutOfRangeException(nameof(StartSpeedPercent));
        if (AccelerationPerFruitMilliseconds is < 0 or > MaxAccelerationMilliseconds)
            throw new ArgumentOutOfRangeException(nameof(AccelerationPerFruitMilliseconds));
        if (CooperativeTargetPoints is { } target && target.Sign <= 0)
            throw new ArgumentOutOfRangeException(nameof(CooperativeTargetPoints));
    }
}

public readonly record struct ArcadeFruit(Cell Cell, bool IsGolden)
{
    public int Points => IsGolden ? 3 : 1;
}

public sealed record ArcadeSnakeSnapshot(
    int Id, bool IsBot, IReadOnlyList<Cell> Body, Direction Heading, int Score,
    ArcadeCrash? Crash, bool Completed, int StepIntervalMilliseconds = ArcadeOptions.DefaultStepMilliseconds, int FruitsEaten = 0)
{
    public bool Active => Crash is null && !Completed;
    public int Length => Body.Count;
}

public sealed record ArcadeFieldSnapshot(
    int Columns, int Rows, IReadOnlyList<Cell> Walls, ArcadeFruit? Fruit,
    IReadOnlyList<ArcadeSnakeSnapshot> Snakes);

public sealed record ArcadeSnapshot(
    ArcadeOptions Options, int Seed, ArcadePhase Phase, int? RemainingSeconds,
    int? NextWallSeconds, ArcadeFinish? Finish, int? WinnerId,
    IReadOnlyList<ArcadeFieldSnapshot> Fields)
{
    public int? CooperativeFruits => Options.Mode.IsCooperative() ? Fields[0].Snakes.Sum(snake => snake.FruitsEaten) : null;
    public int? CooperativePoints => Options.Mode.IsCooperative() ? Fields[0].Snakes.Sum(snake => snake.Score) : null;
}
