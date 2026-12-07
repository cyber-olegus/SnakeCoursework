namespace SnakeCoursework.Core;

public readonly record struct Cell(int Column, int Row);

public enum Direction { Up, Right, Down, Left }

public enum GamePhase { Ready, Running, Paused, Lost, Won }

public enum GameMode { Classic, Obstacle }

public enum GameEndReason { Wall, Self, BoardFilled, Obstacle }

/// <summary>Состояние поля после завершённого хода. Голова идёт первой.</summary>
public sealed record GameSnapshot(
    int Columns,
    int Rows,
    IReadOnlyList<Cell> Body,
    Cell? Food,
    GamePhase Phase,
    GameEndReason? EndReason,
    TimeSpan StepInterval,
    GameMode Mode,
    IReadOnlySet<Cell> Obstacles)
{
    public int Length => Body.Count;
}
