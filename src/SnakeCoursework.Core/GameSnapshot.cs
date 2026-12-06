namespace SnakeCoursework.Core;

public readonly record struct Cell(int Column, int Row);

public enum Direction { Up, Right, Down, Left }

public enum GamePhase { Ready, Running, Paused, Lost, Won }

public enum GameEndReason { Wall, Self, BoardFilled }

/// <summary>Состояние поля после завершённого хода. Голова идёт первой.</summary>
public sealed record GameSnapshot(
    int Columns,
    int Rows,
    IReadOnlyList<Cell> Body,
    Cell? Food,
    GamePhase Phase,
    GameEndReason? EndReason,
    TimeSpan StepInterval)
{
    public int Length => Body.Count;
}
