using System.Windows;
using System.Windows.Media;
using SnakeCoursework.Core;

namespace SnakeCoursework.Wpf;

public sealed class BoardView : FrameworkElement
{
    private static readonly Brush FieldBrush = MakeBrush(0x0C, 0x17, 0x20);
    private static readonly Brush BodyBrush = MakeBrush(0x40, 0xB9, 0x85);
    private static readonly Brush HeadBrush = MakeBrush(0x8B, 0xF5, 0xB7);
    private static readonly Brush FoodBrush = MakeBrush(0xFF, 0x88, 0x76);
    private static readonly Brush FoodGlowBrush = MakeBrush(0x40, 0x29, 0x32);
    private static readonly Brush ObstacleBrush = MakeBrush(0x33, 0x4C, 0x60);
    private static readonly Pen GridPen = MakePen(0x1C, 0x2A, 0x36);
    private static readonly Pen ObstacleMark = MakePen(0x8B, 0xA6, 0xB8, 1.5);
    private GameSnapshot? _snapshot;

    public void SetSnapshot(GameSnapshot snapshot)
    {
        _snapshot = snapshot;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext drawing)
    {
        base.OnRender(drawing);
        if (_snapshot is not { } state) return;

        double cell = Math.Floor(Math.Min(RenderSize.Width / state.Columns, RenderSize.Height / state.Rows));
        if (cell < 2) return;

        var area = new Rect(
            Math.Floor((RenderSize.Width - cell * state.Columns) / 2),
            Math.Floor((RenderSize.Height - cell * state.Rows) / 2),
            cell * state.Columns,
            cell * state.Rows);
        drawing.DrawRoundedRectangle(FieldBrush, GridPen, area, 10, 10);
        drawing.PushClip(new RectangleGeometry(area, 10, 10));

        for (int column = 1; column < state.Columns; column++)
        {
            double x = area.X + column * cell;
            drawing.DrawLine(GridPen, new Point(x, area.Top), new Point(x, area.Bottom));
        }
        for (int row = 1; row < state.Rows; row++)
        {
            double y = area.Y + row * cell;
            drawing.DrawLine(GridPen, new Point(area.Left, y), new Point(area.Right, y));
        }

        double gap = cell * .085;
        foreach (Cell obstacle in state.Obstacles)
        {
            Rect rectangle = InsetCell(area, cell, obstacle, gap);
            drawing.DrawRoundedRectangle(ObstacleBrush, null, rectangle, cell * .14, cell * .14);
            Point center = Center(area, cell, obstacle);
            double mark = cell * .18;
            drawing.DrawLine(ObstacleMark, center + new Vector(-mark, -mark), center + new Vector(mark, mark));
            drawing.DrawLine(ObstacleMark, center + new Vector(mark, -mark), center + new Vector(-mark, mark));
        }

        if (state.Food is Cell food)
        {
            Point center = Center(area, cell, food);
            drawing.DrawEllipse(FoodGlowBrush, null, center, cell * .42, cell * .42);
            drawing.DrawEllipse(FoodBrush, null, center, cell * .29, cell * .29);
        }

        for (int i = state.Body.Count - 1; i >= 0; i--)
        {
            Rect rectangle = InsetCell(area, cell, state.Body[i], gap);
            drawing.DrawRoundedRectangle(i == 0 ? HeadBrush : BodyBrush, null, rectangle, cell * .2, cell * .2);
        }

        if (state.Body.Count >= 2)
        {
            Cell head = state.Body[0], neck = state.Body[1];
            var heading = new Vector(head.Column - neck.Column, head.Row - neck.Row);
            var side = new Vector(-heading.Y, heading.X);
            Point front = Center(area, cell, head) + heading * (cell * .16);
            double radius = cell * .062;
            drawing.DrawEllipse(FieldBrush, null, front + side * (cell * .16), radius, radius);
            drawing.DrawEllipse(FieldBrush, null, front - side * (cell * .16), radius, radius);
        }

        drawing.Pop();
    }

    private static Point Center(Rect area, double cell, Cell point) =>
        new(area.X + (point.Column + .5) * cell, area.Y + (point.Row + .5) * cell);

    private static Rect InsetCell(Rect area, double cell, Cell point, double inset) =>
        new(area.X + point.Column * cell + inset, area.Y + point.Row * cell + inset,
            cell - 2 * inset, cell - 2 * inset);

    private static Brush MakeBrush(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    private static Pen MakePen(byte r, byte g, byte b, double thickness = 1)
    {
        var pen = new Pen(MakeBrush(r, g, b), thickness);
        pen.Freeze();
        return pen;
    }
}
