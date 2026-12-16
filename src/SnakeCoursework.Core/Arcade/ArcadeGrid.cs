namespace SnakeCoursework.Core.Arcade;

internal static class ArcadeGrid
{
    internal static readonly Direction[] Turns = [Direction.Up, Direction.Right, Direction.Down, Direction.Left];

    internal static bool Inside(Cell cell, int width, int height) =>
        cell.Column >= 0 && cell.Row >= 0 && cell.Column < width && cell.Row < height;

    internal static Cell Step(Cell cell, Direction heading) => heading switch
    {
        Direction.Up => cell with { Row = cell.Row - 1 },
        Direction.Down => cell with { Row = cell.Row + 1 },
        Direction.Left => cell with { Column = cell.Column - 1 },
        Direction.Right => cell with { Column = cell.Column + 1 },
        _ => throw new ArgumentOutOfRangeException(nameof(heading))
    };

    internal static bool IsReverse(Direction a, Direction b) => (a, b) is
        (Direction.Up, Direction.Down) or (Direction.Down, Direction.Up) or
        (Direction.Left, Direction.Right) or (Direction.Right, Direction.Left);

    internal static int Distance(Cell a, Cell b) => Math.Abs(a.Column - b.Column) + Math.Abs(a.Row - b.Row);

    internal static (int Area, int? GoalDistance) Scan(
        Cell start, int width, int height, IReadOnlySet<Cell> obstacles, Cell? goal = null)
    {
        if (!Inside(start, width, height) || obstacles.Contains(start)) return (0, null);
        var visited = new bool[width * height];
        var queue = new Queue<(Cell Cell, int Distance)>();
        visited[start.Row * width + start.Column] = true;
        queue.Enqueue((start, 0));
        int area = 1;
        int? distance = null;
        while (queue.TryDequeue(out var current))
        {
            if (current.Cell == goal) distance = current.Distance;
            foreach (Direction heading in Turns)
            {
                Cell next = Step(current.Cell, heading);
                if (!Inside(next, width, height) || obstacles.Contains(next)) continue;
                int index = next.Row * width + next.Column;
                if (visited[index]) continue;
                visited[index] = true;
                queue.Enqueue((next, current.Distance + 1));
                area++;
            }
        }
        return (area, distance);
    }
}
