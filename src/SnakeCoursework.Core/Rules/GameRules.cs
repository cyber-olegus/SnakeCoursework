using System.Collections.Frozen;

namespace SnakeCoursework.Core.Rules;

internal abstract class GameRules
{
    public abstract GameMode Mode { get; }
    public abstract FrozenSet<Cell> CreateObstacles(
        int columns, int rows, IReadOnlyList<Cell> startBody, Random random);

    public TimeSpan IntervalForLength(int length)
    {
        int growth = Math.Max(0, length - SnakeBody.StartingLength);
        return TimeSpan.FromMilliseconds(Math.Max(65, 185 - 7 * growth));
    }
}
