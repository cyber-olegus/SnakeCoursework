using System.Numerics;

namespace SnakeCoursework.Core.Arcade;

internal static class ArcadeCooperation
{
    internal static ArcadeFinish? Evaluate(IReadOnlyList<ArenaSnake> team, BigInteger? targetPoints = null, bool fieldFilled = false)
    {
        // Если в такте с последним плодом напарник столкнулся, команда не выполнила условие выживания.
        if (team.Any(snake => snake.Crash is not null)) return ArcadeFinish.CooperativeCrash;

        bool reachedGoal = targetPoints is { } target
            ? team.Sum(snake => snake.Score) >= target
            : team.Sum(snake => snake.FruitsEaten) >= ArcadeOptions.CooperativeFruitGoal;
        if (reachedGoal) return ArcadeFinish.CooperativeGoal;
        return fieldFilled ? ArcadeFinish.FieldFilled : null;
    }
}
