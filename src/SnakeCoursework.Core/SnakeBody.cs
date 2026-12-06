namespace SnakeCoursework.Core;

internal sealed class SnakeBody
{
    // Тело принадлежит модели. Внешний код получает только копию для отрисовки.
    private readonly List<Cell> _cells;

    public SnakeBody(Cell head) => _cells = [
        head, head with { Column = head.Column - 1 }, head with { Column = head.Column - 2 }
    ];

    public Cell Head => _cells[0];
    public bool Contains(Cell cell) => _cells.Contains(cell);
    public IReadOnlyList<Cell> CopyCells() => Array.AsReadOnly(_cells.ToArray());

    public bool HitsBody(Cell cell, bool grows)
    {
        // Без роста хвост уйдёт с последней клетки в этот же ход.
        int solidSegments = grows ? _cells.Count : _cells.Count - 1;
        for (int i = 0; i < solidSegments; i++)
        {
            if (_cells[i] == cell) return true;
        }
        return false;
    }

    public void MoveTo(Cell head, bool grows)
    {
        if (!grows) _cells.RemoveAt(_cells.Count - 1);
        _cells.Insert(0, head);
    }
}
