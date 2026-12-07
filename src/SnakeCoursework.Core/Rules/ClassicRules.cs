using System.Collections.Frozen;

namespace SnakeCoursework.Core.Rules;

internal sealed class ClassicRules : GameRules
{
    public override GameMode Mode => GameMode.Classic;

    public override FrozenSet<Cell> CreateObstacles(
        int columns, int rows, IReadOnlyList<Cell> startBody, Random random) =>
        FrozenSet<Cell>.Empty;
}
