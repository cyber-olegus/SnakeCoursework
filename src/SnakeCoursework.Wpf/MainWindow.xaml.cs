using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using SnakeCoursework.Core;

namespace SnakeCoursework.Wpf;

public partial class MainWindow : Window
{
    private readonly SnakeGame _game = new();
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Input);

    public MainWindow()
    {
        InitializeComponent();
        _game.StateChanged += ShowState;
        _timer.Tick += OnTick;
        ShowState(_game.Snapshot);
    }

    private void OnStartClick(object sender, RoutedEventArgs e) => _game.StartNewGame();
    private void OnPauseClick(object sender, RoutedEventArgs e) => _game.TogglePause();
    private void OnTick(object? sender, EventArgs e) => _game.Advance();

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        Direction? direction = e.Key switch
        {
            Key.Up => Direction.Up,
            Key.Right => Direction.Right,
            Key.Down => Direction.Down,
            Key.Left => Direction.Left,
            _ => null
        };
        if (direction is Direction turn)
        {
            e.Handled = true;
            if (!e.IsRepeat) _game.TryTurn(turn);
        }
        else if (e.Key == Key.Space)
        {
            e.Handled = true;
            if (e.IsRepeat) return;
            if (_game.Snapshot.Phase is GamePhase.Running or GamePhase.Paused) _game.TogglePause();
            else _game.StartNewGame();
        }
    }

    private void ShowState(GameSnapshot state)
    {
        Field.SetSnapshot(state);
        LengthValue.Text = state.Length.ToString();
        FieldLabel.Text = $"Поле {state.Columns} × {state.Rows}";
        bool running = state.Phase == GamePhase.Running;
        bool paused = state.Phase == GamePhase.Paused;
        StartButton.Content = state.Phase == GamePhase.Ready ? "Начать игру" : "Новая игра";
        PauseButton.Content = paused ? "Продолжить" : "Пауза";
        PauseButton.IsEnabled = running || paused;
        Overlay.Visibility = running ? Visibility.Collapsed : Visibility.Visible;
        (string title, string detail) = state.Phase switch
        {
            GamePhase.Ready => ("Готов к старту?", "Нажми «Начать игру» или пробел."),
            GamePhase.Paused => ("Пауза", "Нажми «Продолжить» или пробел."),
            GamePhase.Lost => ("Игра окончена", state.EndReason == GameEndReason.Wall
                ? "Змейка столкнулась с границей поля." : "Змейка столкнулась со своим телом."),
            GamePhase.Won => ("Поле заполнено!", $"Итоговая длина — {state.Length} клеток."),
            _ => ("Игра идёт", "")
        };
        PhaseValue.Text = title;
        OverlayTitle.Text = title;
        OverlayDetail.Text = detail;

        if (_timer.Interval != state.StepInterval) _timer.Interval = state.StepInterval;
        if (running && !_timer.IsEnabled) _timer.Start();
        else if (!running) _timer.Stop();
    }

    private void OnWindowClosed(object? sender, EventArgs e)
    {
        _timer.Stop();
        _timer.Tick -= OnTick;
        _game.StateChanged -= ShowState;
    }
}
