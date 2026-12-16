using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using SnakeCoursework.Core;
using SnakeCoursework.Core.Arcade;
using SnakeCoursework.Core.Persistence;

namespace SnakeCoursework.Wpf;

public partial class ArcadeWindow : Window
{
    private readonly DispatcherTimer _gameTimer = new(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(25) };
    private readonly DispatcherTimer _previewTimer = new() { Interval = TimeSpan.FromMilliseconds(140) };
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly Dictionary<ArcadeMode, (int First, int Second, int Draws)> _series = [];
    private readonly ArcadeReplayStore _replayStore = ArcadeReplayStore.OpenDefault();
    private IReadOnlyList<ArcadeReplayRecord> _recordings = [];
    private string? _historyNotice;
    private ArcadeMatch? _match;
    private ArcadeTournament? _tournament;
    private BigInteger? _enteredCooperativeTarget;
    private long _lastTick;
    private long? _countdownEndsAt;
    private bool _countedResult;

    public ArcadeWindow()
    {
        InitializeComponent();
        CooperativeMeter.Maximum = 1;
        CooperativeGoalInput.Text = ArcadeOptions.DefaultCooperativeTargetPoints.ToString(CultureInfo.InvariantCulture);
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        _gameTimer.Tick += UpdateRound;
        _previewTimer.Tick += UpdatePreview;
        ModeCategory.SelectionChanged += SettingsChanged;
        foreach (var button in new[] { LocalMode, BotMode, SharedMode, SharedLocalMode, CooperativeMode }) button.Checked += SettingsChanged;
        foreach (var slider in new[] { ColumnsSlider, RowsSlider, InitialWallsSlider, WallLimitSlider, SpeedSlider, AccelerationSlider })
            slider.ValueChanged += SettingsChanged;
        foreach (var box in new[] { WallInterval, RoundLength, BotDifficulty, WinTarget }) box.SelectionChanged += SettingsChanged;
        AccelerateOnFruit.Checked += SettingsChanged;
        AccelerateOnFruit.Unchecked += SettingsChanged;
        CooperativeGoalInput.TextChanged += SettingsChanged;
        PreviewKeyDown += ReadKey;
        Deactivated += (_, _) => PauseIfRunning();
        Loaded += (_, _) => PlayArea.Focus();
        Closed += (_, _) =>
        {
            _gameTimer.Stop();
            _previewTimer.Stop();
            if (_match is not null) _match.StateChanged -= ShowState;
        };
        UpdateSettingsHint();
        PrepareMatch(ReadOptions(), Random.Shared.Next());
    }

    private ArcadeMode SelectedMode => ModeCategory.SelectedItem == SoloCategory ? ArcadeMode.Practice
        : ModeCategory.SelectedItem == BotCategory ? (SharedMode.IsChecked == true ? ArcadeMode.SharedBot : ArcadeMode.BotDuel)
        : CooperativeMode.IsChecked == true ? ArcadeMode.LocalCooperative
        : SharedLocalMode.IsChecked == true ? ArcadeMode.LocalShared : ArcadeMode.LocalDuel;

    private int SelectedRoundSeconds => ReadChoice(RoundLength.SelectedValue, 90);
    private int SelectedWinTarget => SelectedMode.IsCompetitive() ? ReadChoice(WinTarget.SelectedValue, 0) : 0;
    private bool TournamentInProgress => _tournament?.Score is { WinnerId: null };
    private bool HasValidRoundSettings => !SelectedMode.IsCooperative() || _enteredCooperativeTarget.HasValue;

    private ArcadeOptions ReadOptions() => new(SelectedMode, (int)ColumnsSlider.Value, (int)RowsSlider.Value,
        (int)InitialWallsSlider.Value, (int)WallLimitSlider.Value, ReadChoice(WallInterval.SelectedValue, 12),
        SelectedRoundSeconds, BotDifficulty.SelectedIndex == 0 ? BotLevel.Easy : BotLevel.Tactical,
        (int)SpeedSlider.Value, AccelerateOnFruit.IsChecked == true ? (int)AccelerationSlider.Value : 0,
        SelectedMode.IsCooperative() ? _enteredCooperativeTarget : null);

    private static int ReadChoice(object? value, int fallback) => int.TryParse(value?.ToString(), out int choice) ? choice : fallback;

    private void SettingsChanged(object sender, RoutedEventArgs e)
    {
        InitialWallsSlider.Maximum = WallLimitSlider.Value;
        UpdateSettingsHint();
        if (_match?.Snapshot is not { } state) return;
        UpdateRoundControls(state);
        if (state.Phase != ArcadePhase.Ready || _tournament is not null || !HasValidRoundSettings) return;
        // Пока ползунок двигается, откладываем пересоздание раскладки до короткой паузы.
        _previewTimer.Stop();
        _previewTimer.Start();
    }

    private void UpdateSettingsHint()
    {
        ArcadeMode mode = SelectedMode;
        bool unlimited = SelectedRoundSeconds == ArcadeOptions.UnlimitedSeconds;
        _enteredCooperativeTarget = ArcadeOptions.TryParseCooperativeTarget(CooperativeGoalInput.Text, out BigInteger target) ? target : null;
        CooperativeGoalPane.Visibility = mode.IsCooperative() ? Visibility.Visible : Visibility.Collapsed;
        CooperativeGoalError.Visibility = mode.IsCooperative() && !_enteredCooperativeTarget.HasValue ? Visibility.Visible : Visibility.Collapsed;
        BotOptions.Visibility = mode.HasBot() ? Visibility.Visible : Visibility.Collapsed;
        FormatPane.Visibility = mode.IsCompetitive() ? Visibility.Visible : Visibility.Collapsed;
        ModeHint.Text = mode switch
        {
            ArcadeMode.Practice when unlimited => "Собирайте плоды, пока змейка не врежется.",
            ArcadeMode.Practice => "Одна змейка. Наберите как можно больше очков за раунд.",
            ArcadeMode.LocalDuel when unlimited => "Два поля. Первое столкновение завершает раунд.",
            ArcadeMode.LocalDuel => "Два поля с одинаковым стартом. Побеждает тот, у кого больше очков.",
            ArcadeMode.LocalShared => "WASD и стрелки на одном поле. Выжившая змейка выигрывает раунд.",
            ArcadeMode.LocalCooperative => "Наберите общие очки. Столкновение любой змейки завершит раунд.",
            ArcadeMode.BotDuel when unlimited => "Два поля. Побеждает тот, кто продержится дольше.",
            ArcadeMode.BotDuel => "Проверьте, кто наберёт больше очков: вы или бот на соседнем поле.",
            _ => "Одна еда и одно поле на двоих. Выживший побеждает."
        };
    }

    private void UpdatePreview(object? sender, EventArgs e)
    {
        _previewTimer.Stop();
        if (HasValidRoundSettings && _tournament is null && _match?.Snapshot is { Phase: ArcadePhase.Ready } state)
            PrepareMatch(ReadOptions(), state.Seed);
    }

    private void PrepareMatch(ArcadeOptions options, int seed) => PresentMatch(new ArcadeMatch(options, seed));

    private void PresentMatch(ArcadeMatch match)
    {
        _previewTimer.Stop();
        _countdownEndsAt = null;
        if (_match is not null) _match.StateChanged -= ShowState;
        _countedResult = false;
        _match = match;
        _match.StateChanged += ShowState;
        ShowState(_match.Snapshot);
    }

    private void StartRound(object sender, RoutedEventArgs e) => RunRound();

    private void RunRound()
    {
        if (_match is null || _countdownEndsAt.HasValue || _match.Snapshot.Phase == ArcadePhase.Running) return;
        ArcadeSnapshot previous = _match.Snapshot;
        if (previous.Phase == ArcadePhase.Paused)
        {
            ReturnToSettings();
            return;
        }

        if (TournamentInProgress && _tournament is { } currentTournament)
        {
            if (previous.Phase == ArcadePhase.Finished) PresentMatch(currentTournament.PrepareRound(Random.Shared.Next()));
        }
        else
        {
            if (!HasValidRoundSettings)
            {
                CooperativeGoalInput.Focus();
                return;
            }
            ArcadeOptions options = ReadOptions();
            int seed = previous.Phase == ArcadePhase.Finished ? Random.Shared.Next() : previous.Seed;
            int winsRequired = SelectedWinTarget;
            if (winsRequired > 0)
            {
                _tournament = new ArcadeTournament(options, winsRequired);
                PresentMatch(_tournament.PrepareRound(seed));
            }
            else
            {
                _tournament = null;
                if (previous.Phase == ArcadePhase.Finished || options != previous.Options) PrepareMatch(options, seed);
            }
        }
        BeginCountdown();
    }

    private void ExitTournament(object sender, RoutedEventArgs e) => ReturnToSettings();

    private void ReturnToSettings()
    {
        _tournament = null;
        PrepareMatch(ReadOptions(), Random.Shared.Next());
        PlayArea.Focus();
    }

    private void ReplayRound(object sender, RoutedEventArgs e)
    {
        if (_tournament is not null || _match?.Snapshot is not { Phase: ArcadePhase.Finished } state) return;
        WinTarget.SelectedIndex = 0;
        RestoreOptions(state.Options);
        PrepareMatch(state.Options, state.Seed);
        BeginCountdown();
    }

    private void BeginCountdown()
    {
        if (_match is not { } match) return;
        _previewTimer.Stop();
        _countdownEndsAt = _clock.ElapsedMilliseconds + 3_000;
        ShowState(match.Snapshot);
        PlayArea.Focus();
    }

    private void RestoreOptions(ArcadeOptions options)
    {
        ModeCategory.SelectedItem = options.Mode == ArcadeMode.Practice ? SoloCategory
            : options.Mode.HasBot() ? BotCategory : LocalCategory;
        var radio = options.Mode switch
        {
            ArcadeMode.LocalDuel => LocalMode, ArcadeMode.LocalShared => SharedLocalMode,
            ArcadeMode.LocalCooperative => CooperativeMode,
            ArcadeMode.BotDuel => BotMode, ArcadeMode.SharedBot => SharedMode, _ => null
        };
        if (radio is not null) radio.IsChecked = true;
        ColumnsSlider.Value = options.Columns;
        RowsSlider.Value = options.Rows;
        WallLimitSlider.Value = options.WallLimit;
        InitialWallsSlider.Value = options.InitialWalls;
        WallInterval.SelectedValue = options.WallEverySeconds.ToString();
        RoundLength.SelectedValue = options.RoundSeconds.ToString();
        BotDifficulty.SelectedIndex = options.Bot == BotLevel.Easy ? 0 : 1;
        SpeedSlider.Value = options.StartSpeedPercent;
        if (options.AccelerationPerFruitMilliseconds > 0) AccelerationSlider.Value = options.AccelerationPerFruitMilliseconds;
        AccelerateOnFruit.IsChecked = options.AccelerationPerFruitMilliseconds > 0;
        if (options.Mode.IsCooperative())
            CooperativeGoalInput.Text = (options.CooperativeTargetPoints ?? ArcadeOptions.DefaultCooperativeTargetPoints).ToString(CultureInfo.InvariantCulture);
    }

    private void TogglePause(object sender, RoutedEventArgs e)
    {
        if (!CancelCountdown()) _match?.TogglePause();
        PlayArea.Focus();
    }

    private bool CancelCountdown()
    {
        if (_countdownEndsAt is null || _match is not { } match) return false;
        _countdownEndsAt = null;
        ShowState(match.Snapshot);
        return true;
    }

    private void PauseIfRunning()
    {
        if (CancelCountdown()) return;
        if (_match?.Snapshot.Phase == ArcadePhase.Running) _match.TogglePause();
    }

    private void OpenHistory(object sender, RoutedEventArgs e)
    {
        PauseIfRunning();
        try { _recordings = MergeHistory(_recordings, _replayStore.Load()); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            _historyNotice ??= "Файл истории недоступен. Здесь показаны записи текущего сеанса.";
        }
        new ArcadeHistoryWindow(_recordings, _historyNotice, SmoothMotion.IsChecked == true) { Owner = this }.ShowDialog();
        PlayArea.Focus();
    }

    private void SaveCompletedMatch()
    {
        if (_match?.CreateReplay(DateTimeOffset.UtcNow) is not { } recording)
        {
            _historyNotice = "Журнал последнего раунда не поместился в историю.";
            return;
        }
        _recordings = MergeHistory([recording], _recordings);
        try
        {
            _recordings = MergeHistory(_replayStore.Append(recording), _recordings);
            _historyNotice = null;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            _historyNotice = "Не удалось сохранить последний матч на диск. Его повтор доступен до закрытия игры.";
        }
    }

    private static IReadOnlyList<ArcadeReplayRecord> MergeHistory(IEnumerable<ArcadeReplayRecord> latest,
        IEnumerable<ArcadeReplayRecord> previous) => latest.Concat(previous).DistinctBy(item => item.Id)
            .OrderByDescending(item => item.FinishedAt).Take(ArcadeReplayStore.Limit).ToArray();

    private void ReadKey(object sender, KeyEventArgs e)
    {
        if (_match?.Snapshot is not { } state || (Keyboard.Modifiers & (ModifierKeys.Alt | ModifierKeys.Control)) != 0) return;
        bool counting = _countdownEndsAt.HasValue;
        bool playing = state.Phase is ArcadePhase.Running or ArcadePhase.Paused;
        if ((e.Key == Key.Escape && (playing || counting)) ||
            (e.Key == Key.Space && (counting || state.Phase == ArcadePhase.Running || PlayArea.IsKeyboardFocusWithin)))
        {
            if (!e.IsRepeat)
            {
                if (playing || counting) TogglePause(sender, e);
                else RunRound();
            }
            e.Handled = true;
            return;
        }
        if (state.Phase != ArcadePhase.Running) return;
        Direction? direction = e.Key switch
        {
            Key.W or Key.Up => Direction.Up, Key.A or Key.Left => Direction.Left,
            Key.S or Key.Down => Direction.Down, Key.D or Key.Right => Direction.Right, _ => null
        };
        if (!direction.HasValue) return;
        bool arrows = e.Key is Key.Up or Key.Left or Key.Down or Key.Right;
        int player = state.Options.Mode.HasTwoHumans() && arrows ? 2 : 1;
        if (!e.IsRepeat) _match.TryTurn(player, direction.Value);
        e.Handled = true;
    }

    private void UpdateRound(object? sender, EventArgs e)
    {
        long now = _clock.ElapsedMilliseconds;
        if (_countdownEndsAt is long end)
        {
            if (now < end) ShowCountdownNumber(end - now);
            else
            {
                _countdownEndsAt = null;
                _lastTick = now;
                _match?.Start();
            }
            return;
        }
        long elapsed = now - _lastTick;
        _lastTick = now;
        _match?.Advance(elapsed);
    }

    private void UpdateRoundControls(ArcadeSnapshot state)
    {
        bool running = state.Phase == ArcadePhase.Running;
        bool paused = state.Phase == ArcadePhase.Paused;
        bool counting = _countdownEndsAt.HasValue;
        bool tournamentActive = TournamentInProgress;
        SettingsPane.IsEnabled = !running && !paused && !counting && !tournamentActive;
        StartButton.IsEnabled = !running && !counting && (paused || tournamentActive || HasValidRoundSettings);
        StartButton.Content = state.Phase switch
        {
            ArcadePhase.Paused => "К настройкам",
            ArcadePhase.Finished when tournamentActive => "Следующий раунд",
            ArcadePhase.Finished when SelectedWinTarget > 0 => "Новый турнир",
            ArcadePhase.Finished => "Новый раунд",
            ArcadePhase.Ready when _tournament is null && SelectedWinTarget > 0 => "Начать турнир",
            _ => "Начать раунд"
        };
        PauseButton.IsEnabled = running || paused || counting;
        PauseButton.Content = counting ? "Отмена" : paused ? "Продолжить" : "Пауза";
        ReplayButton.Visibility = state.Phase == ArcadePhase.Finished && _tournament is null ? Visibility.Visible : Visibility.Collapsed;
        ExitTournamentButton.Visibility = tournamentActive && !counting && (state.Phase is ArcadePhase.Ready or ArcadePhase.Finished)
            ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ShowState(ArcadeSnapshot state)
    {
        bool running = state.Phase == ArcadePhase.Running;
        bool paused = state.Phase == ArcadePhase.Paused;
        bool finished = state.Phase == ArcadePhase.Finished;
        bool counting = _countdownEndsAt.HasValue;
        if ((running || counting) && !_gameTimer.IsEnabled)
        {
            _lastTick = _clock.ElapsedMilliseconds;
            _gameTimer.Start();
        }
        else if (!running && !counting) _gameTimer.Stop();

        UpdateRoundControls(state);
        RoundClockLabel.Text = state.RemainingSeconds.HasValue ? "ВРЕМЯ" : "БЕЗ ТАЙМЕРА";
        RoundClock.Text = state.RemainingSeconds is int seconds ? $"{seconds / 60:D2}:{seconds % 60:D2}" : "∞";
        MatchTitle.Text = state.Options.Mode switch
        {
            ArcadeMode.Practice => "Тренировка", ArcadeMode.LocalDuel => "Дуэль на двух полях",
            ArcadeMode.LocalShared => "Дуэль на общем поле",
            ArcadeMode.LocalCooperative => "Кооператив на общем поле",
            ArcadeMode.BotDuel => "Дуэль с ботом на двух полях", _ => "Общая арена с ботом"
        };
        ArcadeTournamentScore? standings = _tournament?.Score;
        TournamentStatus.Visibility = standings.HasValue ? Visibility.Visible : Visibility.Collapsed;
        if (standings is { } score)
        {
            int roundNumber = score.CompletedRounds + (finished ? 0 : 1);
            TournamentStatus.Text = $"Турнир до {score.WinsRequired} побед · раунд {roundNumber} · {score.FirstWins} : {score.SecondWins} · ничьих: {score.Draws}";
        }
        CooperativeProgress.Visibility = state.Options.Mode.IsCooperative() ? Visibility.Visible : Visibility.Collapsed;
        if (state.CooperativePoints is int teamScore && state.Options.CooperativeTargetPoints is { } targetPoints)
        {
            CooperativeStatus.Text = $"Очки команды: {teamScore} / {targetPoints}";
            // При очень большой цели доля от заполнения настолько мала, что полоса всё равно выглядела бы пустой.
            CooperativeMeter.Value = targetPoints <= int.MaxValue ? Math.Min(1, teamScore / (double)(int)targetPoints) : 0;
        }

        bool twoBoards = state.Fields.Count == 2;
        bool twoSnakes = state.Options.Mode != ArcadeMode.Practice;
        BoardGap.Width = new GridLength(twoBoards ? 7 : 0);
        Board2Column.Width = new GridLength(twoBoards ? 1 : 0, GridUnitType.Star);
        Field2.Visibility = twoBoards ? Visibility.Visible : Visibility.Collapsed;
        ScoreGap.Width = new GridLength(twoSnakes ? 8 : 0);
        Score2Column.Width = new GridLength(twoSnakes ? 1 : 0, GridUnitType.Star);
        Score2Card.Visibility = twoSnakes ? Visibility.Visible : Visibility.Collapsed;
        bool animate = running && SmoothMotion.IsChecked == true;
        Field1.ShowField(state.Fields[0], animate);
        if (twoBoards) Field2.ShowField(state.Fields[1], animate);

        var first = state.Fields[0].Snakes[0];
        bool twoHumans = state.Options.Mode.HasTwoHumans();
        Player1Label.Text = twoHumans ? "Игрок 1 · WASD" : "Вы · WASD или стрелки";
        Player1Score.Text = $"Очки: {first.Score}";
        Player1Info.Text = SnakeInfo(first);
        if (twoSnakes)
        {
            var second = state.Fields[twoBoards ? 1 : 0].Snakes[twoBoards ? 0 : 1];
            Player2Label.Text = second.IsBot
                ? (state.Options.Bot == BotLevel.Easy ? "Бот · простой" : "Бот · тактик") : "Игрок 2 · стрелки";
            Player2Score.Text = $"Очки: {second.Score}";
            Player2Info.Text = SnakeInfo(second);
        }

        string wallCount = twoBoards && state.Fields[0].Walls.Count != state.Fields[1].Walls.Count
            ? $"{state.Fields[0].Walls.Count} / {state.Fields[1].Walls.Count}" : state.Fields[0].Walls.Count.ToString();
        WallStatus.Text = $"Стенок: {wallCount}" + (state.NextWallSeconds is int next ? $" · новая через {next} с" : "");
        MatchHint.Text = state.Phase switch
        {
            ArcadePhase.Paused when standings.HasValue => "При выходе к настройкам турнир завершится. Сыгранные раунды останутся в истории.",
            ArcadePhase.Paused => "Продолжите или вернитесь к настройкам. Незавершённый раунд не сохранится.",
            ArcadePhase.Finished when standings?.WinnerId is not null => "Турнир окончен. Повторы раундов доступны в истории.",
            ArcadePhase.Finished when standings.HasValue => "Нажмите «Следующий раунд». Ничья не прибавляет побед.",
            ArcadePhase.Finished => "«Реванш» повторяет старт. Сыгранный раунд можно посмотреть в истории.",
            _ => "Яблоко: +1. Золотой плод: +3. Пробел / Esc: пауза."
        };
        RoundOverlay.Visibility = paused || finished || counting ? Visibility.Visible : Visibility.Collapsed;
        if (_countdownEndsAt is long end)
        {
            ShowCountdownNumber(end - _clock.ElapsedMilliseconds);
            OverlayDetail.Text = "До начала раунда";
        }
        else if (paused)
        {
            OverlayTitle.Text = "Пауза";
            OverlayDetail.Text = "Пробел, чтобы продолжить";
        }
        else if (finished)
        {
            OverlayTitle.Text = state.Options.Mode switch
            {
                ArcadeMode.LocalCooperative => state.Finish == ArcadeFinish.CooperativeGoal ? "Команда победила" : "Команда проиграла",
                ArcadeMode.Practice => "Раунд завершён",
                _ => state.WinnerId switch
                {
                    1 => twoHumans ? "Игрок 1 победил" : "Вы победили",
                    2 => twoHumans ? "Игрок 2 победил" : "Бот победил",
                    _ => "Ничья"
                }
            };
            OverlayDetail.Text = state.Finish switch
            {
                ArcadeFinish.TimeUp => "Время вышло",
                ArcadeFinish.CooperativeGoal => "Общая цель выполнена",
                ArcadeFinish.CooperativeCrash => "Одна из змеек столкнулась",
                ArcadeFinish.FieldFilled when state.Options.Mode.IsCooperative() => "Поле заполнилось до набора нужных очков",
                ArcadeFinish.FieldFilled => "На поле не осталось свободных клеток",
                ArcadeFinish.FirstCollision => state.WinnerId is null ? "Обе змейки столкнулись одновременно" : "Первое столкновение завершило раунд",
                ArcadeFinish.SharedElimination => "Исход определило столкновение",
                _ => "Движение остановилось"
            };
            if (standings is { WinnerId: int champion } winningScore)
            {
                OverlayTitle.Text = twoHumans ? $"Игрок {champion} выиграл турнир" : champion == 1 ? "Вы выиграли турнир" : "Бот выиграл турнир";
                OverlayDetail.Text = $"Победы {winningScore.FirstWins} : {winningScore.SecondWins} · ничьих: {winningScore.Draws}";
            }
            if (!_countedResult)
            {
                _countedResult = true;
                if (state.Options.Mode.IsCompetitive())
                {
                    var (one, two, draws) = _series.GetValueOrDefault(state.Options.Mode);
                    _series[state.Options.Mode] = (one + (state.WinnerId == 1 ? 1 : 0),
                        two + (state.WinnerId == 2 ? 1 : 0), draws + (state.WinnerId is null ? 1 : 0));
                }
                SaveCompletedMatch();
            }
        }

        var totals = _series.GetValueOrDefault(state.Options.Mode);
        SeriesScore.Text = state.Options.Mode.IsCooperative() ? "Обычный плод даёт 1 очко, золотой — 3. Все очки идут в счёт команды."
            : twoSnakes ? $"Победы в этом режиме за сеанс: {totals.First} : {totals.Second} · ничьих: {totals.Draws}"
            : "Результат тренировки виден над полем.";
    }

    private void ShowCountdownNumber(long millisecondsLeft) =>
        OverlayTitle.Text = ((Math.Max(1, millisecondsLeft) + 999) / 1_000).ToString();

    private static string SnakeInfo(ArcadeSnakeSnapshot snake)
    {
        string status = snake.Crash switch
        {
            ArcadeCrash.Border => "край поля", ArcadeCrash.Wall => "стенка",
            ArcadeCrash.Body => "тело змейки", ArcadeCrash.HeadOn => "встречный удар",
            _ => snake.Completed ? "поле заполнено" : ""
        };
        return $"Длина: {snake.Length} · " + (status.Length == 0 ? $"{1_000.0 / snake.StepIntervalMilliseconds:0.0} кл/с" : status);
    }
}
