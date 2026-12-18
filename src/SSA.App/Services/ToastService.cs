using System.Collections.ObjectModel;
using System.Windows.Threading;

namespace SSA.App.Services;

public sealed record Toast(string Message, bool IsError);

/// <summary>Short notifications shown at the bottom of the window for a few seconds.</summary>
public sealed class ToastService
{
    public ObservableCollection<Toast> Items { get; } = [];

    public void Show(string message, bool error = false)
    {
        var toast = new Toast(message, error);
        Items.Add(toast);
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(error ? 6 : 3) };
        timer.Tick += (_, _) => { timer.Stop(); Items.Remove(toast); };
        timer.Start();
    }
}
