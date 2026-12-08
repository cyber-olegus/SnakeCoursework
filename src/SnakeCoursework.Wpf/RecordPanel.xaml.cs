using System.Windows;
using System.Windows.Controls;
using SnakeCoursework.Core.Persistence;

namespace SnakeCoursework.Wpf;

public partial class RecordPanel : UserControl
{
    public RecordPanel() => InitializeComponent();

    public event EventHandler? RetryRequested;

    public void ShowRecords(GameRecords records, RecordStorageStatus status)
    {
        ClassicValue.Text = FormatLength(records.Classic);
        ObstacleValue.Text = FormatLength(records.Obstacle);
        StorageMessage.Text = status switch
        {
            RecordStorageStatus.InvalidFile => "Файл рекордов повреждён. Новые результаты пока хранятся только в этой сессии.",
            RecordStorageStatus.ReadFailed => "Не удалось открыть файл рекордов. Проверь доступ и повтори.",
            RecordStorageStatus.SaveFailed => "Не удалось сохранить рекорд. Повтори попытку, пока игра открыта.",
            _ => ""
        };
        Visibility visibility = status == RecordStorageStatus.Ready ? Visibility.Collapsed : Visibility.Visible;
        StorageMessage.Visibility = visibility;
        RetryButton.Visibility = visibility;
    }

    private void RetryClick(object sender, RoutedEventArgs e) => RetryRequested?.Invoke(this, EventArgs.Empty);

    private static string FormatLength(int length) => length == 0 ? "—" : length.ToString();
}
