using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using SnakeCoursework.Core;
using SnakeCoursework.Core.Arcade;

namespace SnakeCoursework.Wpf;

public sealed class ArenaView : FrameworkElement
{
    private static readonly Brush Ground = Paint(13, 24, 39);
    private static readonly Pen GridLine = Stroke(Paint(23, 36, 54), .6);
    private static readonly Pen FrameLine = Stroke(Paint(53, 70, 93), 1.1);
    private static readonly Brush Stone = Paint(53, 73, 100);
    private static readonly Pen StoneTop = Stroke(Paint(113, 137, 166), 1.3);
    private static readonly Brush MintBody = Paint(49, 194, 154);
    private static readonly Brush MintHead = Paint(100, 245, 196);
    private static readonly Brush MintShadow = Paint(24, 91, 87);
    private static readonly Brush LilacBody = Paint(143, 111, 240);
    private static readonly Brush LilacHead = Paint(194, 172, 255);
    private static readonly Brush LilacShadow = Paint(68, 47, 127);
    private static readonly Brush Ink = Paint(13, 23, 38);
    private static readonly Brush Eye = Paint(247, 252, 255);
    private static readonly Brush Apple = Paint(255, 115, 124);
    private static readonly Brush AppleGlow = Paint(78, 40, 58);
    private static readonly Brush Gold = Paint(255, 202, 102);
    private static readonly Brush GoldGlow = Paint(80, 64, 46);
    private readonly Dictionary<int, StepAnimation> _moving = [];
    private ArcadeFieldSnapshot? _field;
    private bool _renderSubscribed;

    public ArenaView()
    {
        Loaded += (_, _) => UpdateRenderingSubscription();
        Unloaded += (_, _) => SetRendering(false);
        IsVisibleChanged += (_, _) => UpdateRenderingSubscription();
    }

    public void ShowField(ArcadeFieldSnapshot field, bool animate = false, double playbackSpeed = 1)
    {
        if (animate && _field is { } before && before.Columns == field.Columns && before.Rows == field.Rows)
        {
            long now = Stopwatch.GetTimestamp();
            foreach (var snake in field.Snakes)
            {
                var previous = before.Snakes.FirstOrDefault(candidate => candidate.Id == snake.Id);
                if (!snake.Active || previous is null)
                {
                    _moving.Remove(snake.Id);
                    continue;
                }
                if (previous.Body.SequenceEqual(snake.Body)) continue;

                StepAnimation? ongoing = _moving.GetValueOrDefault(snake.Id);
                var motion = ArcadeSnakeMotion.Between(previous, snake, ongoing?.Motion, ongoing?.Progress(now) ?? 1);
                if (motion is null) _moving.Remove(snake.Id);
                else _moving[snake.Id] = new(motion, now, snake.StepIntervalMilliseconds / Math.Max(1, playbackSpeed));
            }
        }
        else _moving.Clear();

        _field = field;
        UpdateRenderingSubscription();
        InvalidateVisual();
    }

    private void UpdateRenderingSubscription() => SetRendering(IsLoaded && IsVisible && _moving.Count != 0);

    private void SetRendering(bool subscribe)
    {
        if (subscribe == _renderSubscribed) return;
        if (subscribe) CompositionTarget.Rendering += RenderMotion;
        else CompositionTarget.Rendering -= RenderMotion;
        _renderSubscribed = subscribe;
    }

    private void RenderMotion(object? sender, EventArgs e)
    {
        long now = Stopwatch.GetTimestamp();
        foreach (var (id, tween) in _moving)
            if (tween.Progress(now) >= 1) _moving.Remove(id);
        InvalidateVisual();
        UpdateRenderingSubscription();
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (_field is not { } field) return;
        double cell = Math.Min((RenderSize.Width - 4) / field.Columns, (RenderSize.Height - 4) / field.Rows);
        if (cell < 2) return;
        var area = new Rect((RenderSize.Width - field.Columns * cell) / 2,
            (RenderSize.Height - field.Rows * cell) / 2, field.Columns * cell, field.Rows * cell);
        long now = Stopwatch.GetTimestamp();
        var clip = new RectangleGeometry(area, 10, 10);
        dc.DrawGeometry(Ground, FrameLine, clip);
        dc.PushClip(clip);
        for (int x = 1; x < field.Columns; x++)
            dc.DrawLine(GridLine, new Point(area.X + x * cell, area.Top), new Point(area.X + x * cell, area.Bottom));
        for (int y = 1; y < field.Rows; y++)
            dc.DrawLine(GridLine, new Point(area.Left, area.Y + y * cell), new Point(area.Right, area.Y + y * cell));

        foreach (Cell wall in field.Walls) DrawWall(dc, Center(area, cell, wall), cell);
        foreach (var snake in field.Snakes.Where(s => s.Crash is not null))
        {
            dc.PushOpacity(.33);
            DrawSnake(dc, area, cell, snake, null, now);
            dc.Pop();
        }
        if (field.Fruit is ArcadeFruit fruit) DrawFruit(dc, Center(area, cell, fruit.Cell), cell, fruit.IsGolden);
        foreach (var snake in field.Snakes.Where(s => s.Crash is null))
            DrawSnake(dc, area, cell, snake, _moving.GetValueOrDefault(snake.Id), now);
        dc.Pop();
    }

    private static void DrawSnake(DrawingContext dc, Rect field, double cell, ArcadeSnakeSnapshot snake, StepAnimation? animation, long now)
    {
        if (snake.Body.Count == 0) return;
        bool first = snake.Id == 1;
        Brush body = first ? MintBody : LilacBody;
        Brush head = first ? MintHead : LilacHead;
        Brush shadow = first ? MintShadow : LilacShadow;
        double progress = animation?.Progress(now) ?? 1;
        Point[] points = new Point[snake.Length];
        for (int i = 0; i < snake.Length; i++)
        {
            var p = animation?.Motion.PositionAt(i, progress);
            points[snake.Length - 1 - i] = p is { } sample
                ? new Point(field.X + (sample.Column + .5) * cell, field.Y + (sample.Row + .5) * cell)
                : Center(field, cell, snake.Body[i]);
        }
        Point face = points[^1];
        if (points.Length > 1)
        {
            var geometry = new StreamGeometry();
            using (StreamGeometryContext g = geometry.Open())
            {
                g.BeginFigure(points[0], isFilled: false, isClosed: false);
                for (int i = 1; i < points.Length - 1; i++)
                {
                    Point turn = points[i];
                    g.LineTo(turn + .27 * (points[i - 1] - turn), true, false);
                    g.QuadraticBezierTo(turn, turn + .27 * (points[i + 1] - turn), true, false);
                }
                g.LineTo(face, true, false);
            }
            dc.DrawGeometry(null, Stroke(shadow, cell * .87, rounded: true), geometry);
            dc.DrawGeometry(null, Stroke(body, cell * .71, rounded: true), geometry);
        }
        dc.DrawEllipse(head, null, face, cell * .43, cell * .43);
        Vector direction = animation is { } tween ? Facing(tween.Motion.AngleAt(progress)) : snake.Heading switch
        {
            Direction.Up => new(0, -1), Direction.Down => new(0, 1),
            Direction.Left => new(-1, 0), _ => new(1, 0)
        };
        Vector side = new(-direction.Y, direction.X);
        for (int i = -1; i <= 1; i += 2)
        {
            Point eye = face + direction * (cell * .16) + side * (i * cell * .16);
            dc.DrawEllipse(Eye, null, eye, cell * .106, cell * .106);
            dc.DrawEllipse(Ink, null, eye + direction * (cell * .038), cell * .056, cell * .056);
        }
    }

    private static Vector Facing(double angle) => new(Math.Cos(angle), Math.Sin(angle));

    private static void DrawWall(DrawingContext dc, Point center, double cell)
    {
        double inset = .38 * cell;
        var rect = new Rect(center.X - inset, center.Y - inset, 2 * inset, 2 * inset);
        dc.DrawRoundedRectangle(Stone, null, rect, cell * .17, cell * .17);
        dc.DrawLine(StoneTop, center + new Vector(-.19 * cell, -.20 * cell), center + new Vector(.19 * cell, -.20 * cell));
        dc.DrawLine(StoneTop, center + new Vector(-.14 * cell, .06 * cell), center + new Vector(.14 * cell, .06 * cell));
    }

    private static void DrawFruit(DrawingContext dc, Point center, double cell, bool golden)
    {
        dc.DrawEllipse(golden ? GoldGlow : AppleGlow, null, center, cell * .44, cell * .44);
        if (!golden)
        {
            dc.DrawEllipse(Apple, null, center + new Vector(0, cell * .035), cell * .252, cell * .23);
            dc.DrawEllipse(MintHead, null, center + new Vector(cell * .09, -cell * .20), cell * .10, cell * .055);
            return;
        }
        var star = new StreamGeometry();
        using (StreamGeometryContext g = star.Open())
        {
            for (int i = 0; i < 10; i++)
            {
                double angle = -Math.PI / 2 + i * Math.PI / 5;
                double radius = cell * (i % 2 == 0 ? .35 : .165);
                var vertex = new Point(center.X + radius * Math.Cos(angle), center.Y + radius * Math.Sin(angle));
                if (i == 0) g.BeginFigure(vertex, true, true);
                else g.LineTo(vertex, true, false);
            }
        }
        dc.DrawGeometry(Gold, null, star);
    }

    private static Point Center(Rect area, double cell, Cell p) =>
        new(area.X + (p.Column + .5) * cell, area.Y + (p.Row + .5) * cell);

    private static Brush Paint(byte red, byte green, byte blue)
    {
        var brush = new SolidColorBrush(Color.FromRgb(red, green, blue));
        brush.Freeze();
        return brush;
    }

    private static Pen Stroke(Brush brush, double width, bool rounded = false)
    {
        var pen = new Pen(brush, width);
        if (rounded) pen.StartLineCap = pen.EndLineCap = PenLineCap.Round;
        pen.Freeze();
        return pen;
    }

    private sealed record StepAnimation(ArcadeSnakeMotion Motion, long StartedAt, double DurationMs)
    {
        internal double Progress(long now) => Math.Clamp(Stopwatch.GetElapsedTime(StartedAt, now).TotalMilliseconds / DurationMs, 0, 1);
    }
}
