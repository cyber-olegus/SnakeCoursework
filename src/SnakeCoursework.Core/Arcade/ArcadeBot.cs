namespace SnakeCoursework.Core.Arcade;

internal static class ArcadeBot
{
    internal static Direction Choose(ArcadeBoard board, ArenaSnake snake, BotLevel level)
    {
        var others = board.Snakes.Where(s => s != snake && s.Active).ToArray();
        var occupied = new HashSet<Cell>(board.Walls);
        foreach (ArenaSnake other in others) occupied.UnionWith(other.Body);
        occupied.UnionWith(snake.Body);

        Direction bestTurn = snake.Heading;
        int bestScore = int.MinValue;
        foreach (Direction turn in ArcadeGrid.Turns)
        {
            if (ArcadeGrid.IsReverse(snake.Heading, turn)) continue;
            Cell next = ArcadeGrid.Step(snake.Head, turn);
            if (!ArcadeGrid.Inside(next, board.Columns, board.Rows)) continue;

            Cell? fruit = board.Fruit?.Cell;
            var blocked = new HashSet<Cell>(occupied);
            if (next != fruit) blocked.Remove(snake.Tail);
            if (blocked.Contains(next)) continue;

            int score;
            if (level == BotLevel.Easy)
            {
                score = fruit is Cell target ? -10 * ArcadeGrid.Distance(next, target) : 0;
            }
            else
            {
                var (space, distance) = ArcadeGrid.Scan(next, board.Columns, board.Rows, blocked, fruit);
                score = Math.Min(space, 80) * 2;
                if (distance is int moves) score += 1_600 - 20 * Math.Min(moves, 65);
                if (space <= snake.Body.Count + 2) score -= 4_000;
                if (others.Any(other => ArcadeGrid.Distance(next, other.Head) == 1)) score -= 500;
            }
            if (turn == snake.Heading) score++;
            if (score <= bestScore) continue;
            bestScore = score;
            bestTurn = turn;
        }
        return bestTurn;
    }
}
