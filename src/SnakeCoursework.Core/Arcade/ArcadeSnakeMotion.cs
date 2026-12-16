namespace SnakeCoursework.Core.Arcade;

public readonly record struct ArcadeRenderPoint(double Column, double Row);

/// <summary>Промежуточные положения для отрисовки. Игровые клетки остаются у модели.</summary>
public sealed class ArcadeSnakeMotion
{
    private readonly ArcadeRenderPoint[] _source;
    private readonly Cell[] _destination;
    private readonly double _fromAngle;
    private readonly double _angleChange;

    private ArcadeSnakeMotion(ArcadeRenderPoint[] source, Cell[] destination, double fromAngle, double toAngle)
    {
        _source = source;
        _destination = destination;
        _fromAngle = fromAngle;
        double difference = toAngle - fromAngle;
        _angleChange = Math.Atan2(Math.Sin(difference), Math.Cos(difference));
    }

    public static ArcadeSnakeMotion? Between(ArcadeSnakeSnapshot previous, ArcadeSnakeSnapshot next,
        ArcadeSnakeMotion? ongoing = null, double previousProgress = 1)
    {
        if (previous.Id != next.Id || !previous.Active || !next.Active || previous.Length == 0 || next.Length < 2 ||
            next.Length < previous.Length || next.Length > previous.Length + 1 ||
            next.Body[1] != previous.Body[0] || ArcadeGrid.Distance(previous.Body[0], next.Body[0]) != 1)
            return null;

        // Если новый такт пришёл чуть раньше, начинаем с уже показанного кадра. При росте хвост остаётся на месте.
        var source = new ArcadeRenderPoint[next.Length];
        for (int i = 0; i < source.Length; i++)
        {
            int previousIndex = Math.Min(i, previous.Length - 1);
            Cell cell = previous.Body[previousIndex];
            source[i] = ongoing is not null && ongoing._destination.Length == previous.Length
                ? ongoing.PositionAt(previousIndex, previousProgress) : new(cell.Column, cell.Row);
        }
        double angle = ongoing?.AngleAt(previousProgress) ?? HeadingAngle(previous.Heading);
        return new ArcadeSnakeMotion(source, next.Body.ToArray(), angle, HeadingAngle(next.Heading));
    }

    public ArcadeRenderPoint PositionAt(int index, double progress)
    {
        double t = Math.Clamp(progress, 0, 1);
        ArcadeRenderPoint a = _source[index];
        Cell b = _destination[index];
        return new(a.Column + (b.Column - a.Column) * t, a.Row + (b.Row - a.Row) * t);
    }

    public double AngleAt(double progress) => _fromAngle + _angleChange * Math.Clamp(progress, 0, 1);

    private static double HeadingAngle(Direction heading) => heading switch
    {
        Direction.Up => -Math.PI / 2, Direction.Down => Math.PI / 2, Direction.Left => Math.PI, _ => 0
    };
}
