using System.Collections.Frozen;

namespace SnakeCoursework.Core.Rules;

internal sealed class ObstacleRules : GameRules
{
    private static readonly Cell[] Neighbors = [new(1, 0), new(-1, 0), new(0, 1), new(0, -1)];

    public override GameMode Mode => GameMode.Obstacle;

    public override FrozenSet<Cell> CreateObstacles(
        int columns, int rows, IReadOnlyList<Cell> startBody, Random random)
    {
        Cell head = startBody[0];
        var reserved = new HashSet<Cell>(startBody);
        // Оставляем время на первый манёвр и возможность сразу повернуть вверх или вниз.
        for (int offset = 1; offset <= 3 && head.Column + offset < columns; offset++)
            reserved.Add(head with { Column = head.Column + offset });
        reserved.Add(head with { Row = head.Row - 1 });
        reserved.Add(head with { Row = head.Row + 1 });

        var candidates = new List<Cell>();
        for (int row = 0; row < rows; row++)
        for (int column = 0; column < columns; column++)
        {
            var cell = new Cell(column, row);
            if (!reserved.Contains(cell)) candidates.Add(cell);
        }

        int target = Math.Clamp(columns * rows / 24, 1, 12);
        var obstacles = new HashSet<Cell>();
        while (obstacles.Count < target && candidates.Count > 0)
        {
            // Каждую случайно выбранную клетку проверяем не более одного раза.
            int index = random.Next(candidates.Count);
            Cell candidate = candidates[index];
            candidates[index] = candidates[^1];
            candidates.RemoveAt(candidates.Count - 1);
            obstacles.Add(candidate);
            if (!IsFreeAreaConnected(head, columns, rows, obstacles)) obstacles.Remove(candidate);
        }

        return obstacles.ToFrozenSet();
    }

    private static bool IsFreeAreaConnected(Cell head, int columns, int rows, HashSet<Cell> obstacles)
    {
        // Обход в ширину считает все свободные клетки, достижимые от старта.
        var visited = new bool[rows, columns];
        var queue = new Queue<Cell>();
        visited[head.Row, head.Column] = true;
        queue.Enqueue(head);
        int reachable = 1;

        while (queue.TryDequeue(out Cell current))
        {
            foreach (Cell offset in Neighbors)
            {
                var next = new Cell(current.Column + offset.Column, current.Row + offset.Row);
                if (next.Column < 0 || next.Column >= columns || next.Row < 0 || next.Row >= rows ||
                    visited[next.Row, next.Column] || obstacles.Contains(next))
                    continue;

                visited[next.Row, next.Column] = true;
                queue.Enqueue(next);
                reachable++;
            }
        }

        return reachable == columns * rows - obstacles.Count;
    }
}
