namespace SnakeCoursework.Core.Arcade;

internal sealed class ArcadeBoard(int columns, int rows, ArenaSnake[] snakes, int seed)
{
    private readonly HashSet<Cell> _walls = [];
    private readonly Random _wallsRandom = new(seed);
    private readonly Random _fruitRandom = new(seed ^ 0x4C8EB43B);
    private int _fruitNumber;

    internal int Columns { get; } = columns;
    internal int Rows { get; } = rows;
    internal IReadOnlyList<ArenaSnake> Snakes { get; } = snakes;
    internal IReadOnlySet<Cell> Walls => _walls;
    internal ArcadeFruit? Fruit { get; private set; }
    internal bool IsFilled { get; private set; }
    internal long NextStep => Snakes.Where(s => s.Active).Select(s => s.NextStep).DefaultIfEmpty(long.MaxValue).Min();

    internal void Initialize(int initialWalls)
    {
        for (int i = 0; i < initialWalls && TryAddWall(safeRadius: 3); i++) { }
        PlaceFruit();
    }

    internal void AdvanceAt(long time, BotLevel botLevel)
    {
        var plans = new List<MovePlan>(2);
        foreach (ArenaSnake snake in Snakes)
        {
            if (!snake.Active || snake.NextStep != time) continue;
            Direction direction = snake.IsBot ? ArcadeBot.Choose(this, snake, botLevel) : snake.ReadTurn();
            Cell destination = ArcadeGrid.Step(snake.Head, direction);
            var move = new MovePlan(snake, direction, destination, Fruit?.Cell == destination ? Fruit : null);
            if (!ArcadeGrid.Inside(destination, Columns, Rows)) move.Crash = ArcadeCrash.Border;
            else if (_walls.Contains(destination)) move.Crash = ArcadeCrash.Wall;
            plans.Add(move);
        }

        if (plans.Count == 2 && plans[0].Crash is null && plans[1].Crash is null)
        {
            MovePlan first = plans[0], second = plans[1];
            if (first.Target == second.Target ||
                (first.Target == second.Snake.Head && second.Target == first.Snake.Head))
                first.Crash = second.Crash = ArcadeCrash.HeadOn;
        }

        // Если змейка не сможет сделать ход, её хвост в этом такте не освободится.
        // Повторная проверка не даёт результату зависеть от порядка двух игроков.
        bool changed;
        do
        {
            changed = false;
            foreach (MovePlan plan in plans)
            {
                if (plan.Crash is not null || !HitsBody(plan.Target, plans)) continue;
                plan.Crash = ArcadeCrash.Body;
                changed = true;
            }
        } while (changed);

        bool fruitEaten = false;
        foreach (MovePlan plan in plans)
        {
            if (plan.Crash is ArcadeCrash crash)
            {
                plan.Snake.Crash = crash;
                continue;
            }
            plan.Snake.Move(plan.Target, plan.Heading, plan.Fruit, time);
            fruitEaten |= plan.Fruit is not null;
        }
        if (fruitEaten) PlaceFruit();
    }

    private bool HitsBody(Cell target, List<MovePlan> plans)
    {
        foreach (ArenaSnake snake in Snakes)
        {
            if (!snake.Active || !snake.Body.Contains(target)) continue;
            if (target != snake.Tail) return true;
            MovePlan? departure = plans.Find(plan => plan.Snake == snake);
            if (departure is null || departure.Crash is not null || departure.Fruit is not null) return true;
        }
        return false;
    }

    internal bool TryAddWall(int safeRadius = 2)
    {
        ArenaSnake[] active = Snakes.Where(s => s.Active).ToArray();
        if (active.Length == 0) return false;

        var occupied = new HashSet<Cell>(_walls);
        foreach (ArenaSnake snake in active) occupied.UnionWith(snake.Body);
        if (Fruit is ArcadeFruit fruit) occupied.Add(fruit.Cell);
        var candidates = Cells().Where(cell => !occupied.Contains(cell) &&
            active.All(s => ArcadeGrid.Distance(s.Head, cell) > safeRadius)).ToList();

        while (candidates.Count > 0)
        {
            int index = _wallsRandom.Next(candidates.Count);
            Cell candidate = candidates[index];
            candidates[index] = candidates[^1];
            candidates.RemoveAt(candidates.Count - 1);
            _walls.Add(candidate);
            var (area, _) = ArcadeGrid.Scan(active[0].Head, Columns, Rows, _walls);
            if (area == Columns * Rows - _walls.Count) return true;
            _walls.Remove(candidate);
        }
        return false;
    }

    private void PlaceFruit()
    {
        var occupied = new HashSet<Cell>(_walls);
        foreach (ArenaSnake snake in Snakes.Where(s => s.Active)) occupied.UnionWith(snake.Body);
        Cell[] free = Cells().Where(cell => !occupied.Contains(cell)).ToArray();
        if (free.Length == 0)
        {
            Fruit = null;
            IsFilled = true;
            foreach (ArenaSnake snake in Snakes.Where(s => s.Active)) snake.Completed = true;
            return;
        }
        Fruit = new ArcadeFruit(free[_fruitRandom.Next(free.Length)], ++_fruitNumber % 5 == 0);
    }

    private IEnumerable<Cell> Cells()
    {
        for (int row = 0; row < Rows; row++)
        for (int column = 0; column < Columns; column++)
            yield return new Cell(column, row);
    }

    internal ArcadeFieldSnapshot Capture() => new(Columns, Rows,
        Array.AsReadOnly(_walls.ToArray()), Fruit, Array.AsReadOnly(Snakes.Select(s => s.Capture()).ToArray()));

    private sealed class MovePlan(ArenaSnake snake, Direction heading, Cell target, ArcadeFruit? fruit)
    {
        internal ArenaSnake Snake { get; } = snake;
        internal Direction Heading { get; } = heading;
        internal Cell Target { get; } = target;
        internal ArcadeFruit? Fruit { get; } = fruit;
        internal ArcadeCrash? Crash { get; set; }
    }
}
