using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using SnakeCoursework.Core.Arcade;
using SnakeCoursework.Core.Persistence;

namespace SnakeCoursework.Wpf;

public partial class ArcadeHistoryWindow : Window
{
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(25) };
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly bool _smoothMotion;
    private ArcadeReplayPlayer? _player;
    private ArcadeSnapshot? _drawn;
    private long _lastTick;

    public ArcadeHistoryWindow(IReadOnlyList<ArcadeReplayRecord> matches, string? notice, bool smoothMotion)
    {
        _smoothMotion = smoothMotion;
        InitializeComponent();
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        _timer.Tick += RenderTick;
        Closed += (_, _) => _timer.Stop();
        ArchiveInfo.Text = $"Матчей в списке: {matches.Count} / {ArcadeReplayStore.Limit}";
        ArchiveNotice.Text = notice ?? "";
        ArchiveNotice.Visibility = notice is null ? Visibility.Collapsed : Visibility.Visible;
        MatchList.ItemsSource = matches.Select(match => new HistoryRow(match)).ToArray();
        if (matches.Count > 0) MatchList.SelectedIndex = 0;
    }

    private void SelectMatch(object sender, SelectionChangedEventArgs e)
    {
        _timer.Stop();
        _player = null;
        if (MatchList.SelectedItem is not HistoryRow row)
        {
            UpdateControls();
            return;
        }
        var record = row.Match;
        SelectionTitle.Text = row.ModeName;
        string format = record.Options.RoundSeconds == ArcadeOptions.UnlimitedSeconds ? " · без таймера" : "";
        SelectionDetails.Text = $"{record.Options.Columns} × {record.Options.Rows}{format} · скорость {record.Options.StartSpeedPercent}% · {row.ResultText}";
        try
        {
            _player = new ArcadeReplayPlayer(record);
            Timeline.Maximum = record.DurationMilliseconds;
            EmptyBoard.Visibility = Visibility.Collapsed;
            FirstBoard.Visibility = Visibility.Visible;
            ShowFrame();
            PlaybackStatus.Text = "Нажмите «Смотреть», чтобы запустить повтор.";
        }
        catch (InvalidDataException)
        {
            FirstBoard.Visibility = SecondBoard.Visibility = Visibility.Collapsed;
            EmptyBoard.Visibility = Visibility.Visible;
            EmptyBoard.Text = "Эта запись повреждена.";
        }
        UpdateControls();
    }

    private void TogglePlayback(object sender, RoutedEventArgs e)
    {
        if (_player is not { } player) return;
        if (_timer.IsEnabled)
        {
            _timer.Stop();
            ShowFrame(resetMotion: true);
            PlaybackStatus.Text = "Повтор на паузе.";
        }
        else
        {
            if (player.IsComplete) player.Restart();
            _lastTick = _clock.ElapsedMilliseconds;
            _timer.Start();
            ShowFrame(resetMotion: true);
            PlaybackStatus.Text = "Идёт повтор матча.";
        }
        UpdateControls();
    }

    private void RestartPlayback(object sender, RoutedEventArgs e)
    {
        if (_player is not { } player) return;
        _timer.Stop();
        player.Restart();
        ShowFrame(resetMotion: true);
        PlaybackStatus.Text = "Повтор возвращён к старту.";
        UpdateControls();
    }

    private void RenderTick(object? sender, EventArgs e)
    {
        if (_player is not { } player) return;
        long now = _clock.ElapsedMilliseconds;
        long elapsed = (now - _lastTick) * PlaybackSpeed;
        _lastTick = now;
        try
        {
            player.Advance(elapsed);
            ShowFrame();
            if (player.IsComplete)
            {
                _timer.Stop();
                PlaybackStatus.Text = "Повтор завершён. Итог совпал с записью.";
                UpdateControls();
            }
        }
        catch (InvalidDataException)
        {
            _timer.Stop();
            ShowFrame(resetMotion: true);
            _player = null;
            PlaybackStatus.Text = "Не удалось воспроизвести эту запись. Выберите другой матч.";
            UpdateControls();
        }
    }

    private int PlaybackSpeed => SpeedChoice.SelectedIndex switch { 1 => 2, 2 => 4, _ => 1 };

    private void ShowFrame(bool resetMotion = false)
    {
        if (_player is not { } player) return;
        ArcadeSnapshot state = player.Snapshot;
        if (resetMotion || !ReferenceEquals(_drawn, state))
        {
            _drawn = state;
            bool split = state.Fields.Count == 2;
            BoardGap.Width = new GridLength(split ? 7 : 0);
            SecondColumn.Width = split ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
            bool animate = !resetMotion && _smoothMotion && _timer.IsEnabled && !player.IsComplete;
            FirstBoard.ShowField(state.Fields[0], animate, PlaybackSpeed);
            SecondBoard.Visibility = split ? Visibility.Visible : Visibility.Collapsed;
            if (split) SecondBoard.ShowField(state.Fields[1], animate, PlaybackSpeed);

            var first = state.Fields[0].Snakes[0];
            var second = split ? state.Fields[1].Snakes[0] : state.Fields[0].Snakes.Count == 2 ? state.Fields[0].Snakes[1] : null;
            FirstScore.Text = state.Options.Mode.HasTwoHumans() ? $"Игрок 1: {first.Score}" : $"Вы: {first.Score}";
            SecondScore.Text = second is null ? "" : $"{(second.IsBot ? "Бот" : "Игрок 2")}: {second.Score}";
            TeamReplayProgress.Text = TeamProgress(state.Options, state.CooperativePoints.GetValueOrDefault(), state.CooperativeFruits) ?? "";
        }
        Timeline.Value = player.PositionMilliseconds;
        ReplayClock.Text = $"{ShortTime(player.PositionMilliseconds)} / {ShortTime(player.DurationMilliseconds)}";
    }

    private void UpdateControls()
    {
        PlayButton.IsEnabled = RestartButton.IsEnabled = _player is not null;
        PlayButton.Content = _timer.IsEnabled ? "Пауза" : _player?.IsComplete == true ? "Ещё раз"
            : _player?.PositionMilliseconds > 0 ? "Продолжить" : "Смотреть";
    }

    private static string ShortTime(long milliseconds) => $"{milliseconds / 60_000:D2}:{milliseconds / 1_000 % 60:D2}.{milliseconds / 100 % 10}";

    private static string? TeamProgress(ArcadeOptions options, long teamPoints, int? fruits)
    {
        if (fruits is null) return null;
        if (options.CooperativeTargetPoints is not { } target)
            return $"Плоды: {fruits} / {ArcadeOptions.CooperativeFruitGoal}";
        string digits = target.ToString(CultureInfo.InvariantCulture);
        if (digits.Length > 18) digits = digits[..18] + "…";
        return $"Очки: {teamPoints} / {digits}";
    }

    private sealed record HistoryRow(ArcadeReplayRecord Match)
    {
        public string ModeName => Match.Options.Mode switch
        {
            ArcadeMode.Practice => "Один игрок", ArcadeMode.LocalDuel => "Два поля вдвоём",
            ArcadeMode.LocalShared => "Общее поле вдвоём",
            ArcadeMode.LocalCooperative => "Кооператив",
            ArcadeMode.BotDuel => "Дуэль с ботом", _ => "Бот рядом"
        };
        public string DateText => Match.FinishedAt.ToLocalTime().ToString("dd.MM.yyyy HH:mm");
        public string ResultText => TeamProgress(Match.Options, (long)Match.FirstScore + Match.SecondScore.GetValueOrDefault(), Match.CooperativeFruits) is { } progress
            ? $"{progress} · {(Match.Finish == ArcadeFinish.CooperativeGoal ? "Победа" : "Поражение")}"
            : Match.SecondScore is int other
            ? $"{Match.FirstScore} : {other} · {Outcome}" : $"Очки: {Match.FirstScore}";

        private string Outcome => Match.WinnerId switch
        {
            1 => Match.Options.Mode.HasTwoHumans() ? "Игрок 1 победил" : "Вы победили",
            2 => Match.Options.Mode.HasTwoHumans() ? "Игрок 2 победил" : "Бот победил",
            _ => "Ничья"
        };
    }
}
