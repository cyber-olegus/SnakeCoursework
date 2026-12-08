using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using SnakeCoursework.Core;
using SnakeCoursework.Core.Persistence;

namespace SnakeCoursework.Wpf;

public partial class MainWindow : Window
{
    private readonly SnakeGame _game = new();
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Input);
    private readonly RecordBook _recordBook = new(new JsonRecordStore(JsonRecordStore.DefaultPath));

    public MainWindow()
    {
        InitializeComponent();
        _game.StateChanged += ShowState;
        _timer.Tick += OnTick;
        RecordsView.RetryRequested += OnRetryRecords;
        ShowState(_game.Snapshot);
    }

    private void OnStartClick(object sender, RoutedEventArgs e) => StartSelectedMode();
    private void OnPauseClick(object sender, RoutedEventArgs e) => _game.TogglePause();
    private void OnTick(object? sender, EventArgs e) => _game.Advance();

    private void StartSelectedMode() =>
        _game.StartNewGame(ModePicker.SelectedValue is GameMode mode ? mode : GameMode.Classic);

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        // Стрелки остаются доступными списку, когда игрок выбирает режим с клавиатуры.
        if (ModePicker.IsKeyboardFocusWithin || ModePicker.IsDropDownOpen) return;
        if (e.Key == Key.Space && RecordsView.IsKeyboardFocusWithin) return;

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
            else StartSelectedMode();
        }
    }

    private void ShowState(GameSnapshot state)
    {
        if (state.Phase is GamePhase.Running or GamePhase.Won)
            _recordBook.RegisterLength(state.Mode, state.Length);
        ShowRecords();

        Field.SetSnapshot(state);
        LengthValue.Text = state.Length.ToString();
        SpeedValue.Text = $"{1 / state.StepInterval.TotalSeconds:0.0} кл./с";
        IntervalValue.Text = $"{state.StepInterval.TotalMilliseconds:0} мс на шаг";
        FieldLabel.Text = $"Поле {state.Columns} × {state.Rows}";
        bool running = state.Phase == GamePhase.Running;
        bool paused = state.Phase == GamePhase.Paused;
        ModePicker.IsEnabled = !running;
        ModeHint.Text = running ? "Для смены режима поставь игру на паузу." : "Выбор применяется при новом старте.";
        ModeLabel.Text = state.Phase == GamePhase.Ready ? "Выбери режим справа"
            : state.Mode == GameMode.Obstacle ? $"Усложнённый · преград: {state.Obstacles.Count}"
            : "Классический · без преград";
        StartButton.Content = state.Phase == GamePhase.Ready ? "Начать игру" : "Новая игра";
        PauseButton.Content = paused ? "Продолжить" : "Пауза";
        PauseButton.IsEnabled = running || paused;
        Overlay.Visibility = running ? Visibility.Collapsed : Visibility.Visible;
        (string title, string detail) = state.Phase switch
        {
            GamePhase.Ready => ("Готов к старту?", "Нажми «Начать игру» или пробел."),
            GamePhase.Paused => ("Пауза", "Нажми «Продолжить» или пробел."),
            GamePhase.Lost => ("Игра окончена", LossMessage(state.EndReason)),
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

    private void OnRetryRecords(object? sender, EventArgs e)
    {
        _recordBook.RetryStorage();
        ShowRecords();
    }

    private void ShowRecords() => RecordsView.ShowRecords(_recordBook.Records, _recordBook.Status);

    private static string LossMessage(GameEndReason? reason) => reason switch
    {
        GameEndReason.Wall => "Змейка столкнулась с границей поля.",
        GameEndReason.Self => "Змейка столкнулась со своим телом.",
        GameEndReason.Obstacle => "Змейка столкнулась с препятствием.",
        _ => "Раунд завершён."
    };

    private void OnWindowClosed(object? sender, EventArgs e)
    {
        _timer.Stop();
        _timer.Tick -= OnTick;
        _game.StateChanged -= ShowState;
        RecordsView.RetryRequested -= OnRetryRecords;
    }
}
