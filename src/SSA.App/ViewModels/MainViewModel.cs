using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SSA.App.Services;
using SSA.Core;

namespace SSA.App.ViewModels;

public abstract partial class PageViewModel(AppServices services) : ObservableObject
{
    protected AppServices S { get; } = services;

    /// <summary>The group (shift, stage, name) all pages work on; chosen in the sidebar.</summary>
    public ClassContext Classes => S.Classes;
    protected ClassGroup? Group => S.Classes.Current;
    public abstract string Title { get; }

    /// <summary>A file name made from text such as a group name ("·" becomes "-", invalid characters removed).</summary>
    protected static string SafeName(string text) =>
        string.Join("_", text.Replace(" · ", " - ").Split(System.IO.Path.GetInvalidFileNameChars()));

    /// <summary>Called every time the page is opened.</summary>
    public virtual Task OnShowAsync() => Task.CompletedTask;

    /// <summary>Runs database work off the UI thread and reports failures as a toast.</summary>
    protected async Task<T?> Run<T>(Func<T> work)
    {
        try { return await Task.Run(work); }
        catch (Exception e) { S.Toasts.Show(e.Message, error: true); return default; }
    }

    protected async Task<bool> Run(Action work)
    {
        try { await Task.Run(work); return true; }
        catch (Exception e) { S.Toasts.Show(e.Message, error: true); return false; }
    }
}

public sealed partial class MainViewModel : ObservableObject
{
    public AppServices Services { get; }
    public AttendanceViewModel Attendance { get; }
    public RecordsViewModel Records { get; }
    public StudentsViewModel Students { get; }
    public ReportsViewModel Reports { get; }
    public SettingsViewModel Settings { get; }

    [ObservableProperty] PageViewModel current;
    [ObservableProperty] string page = "attendance";
    [ObservableProperty] bool isCompact;

    public MainViewModel(AppServices services)
    {
        Services = services;
        Attendance = new AttendanceViewModel(services);
        Records = new RecordsViewModel(services);
        Students = new StudentsViewModel(services);
        Reports = new ReportsViewModel(services);
        Settings = new SettingsViewModel(services);
        current = Attendance;
        services.Classes.CanLeave = Attendance.ConfirmLeaveAsync;
        services.Classes.Changed += async () =>
        {
            try { await Current.OnShowAsync(); }
            catch (Exception e) { services.Toasts.Show(e.Message, error: true); }
        };
        _ = Navigate(page);
    }

    [RelayCommand]
    async Task Navigate(string target)
    {
        PageViewModel next = target switch
        {
            "records" => Records,
            "students" => Students,
            "reports" => Reports,
            "settings" => Settings,
            _ => Attendance,
        };
        if (Current == Attendance && next != Attendance && !await Attendance.ConfirmLeaveAsync())
        {
            OnPropertyChanged(nameof(Page)); // put the nav selection back
            return;
        }
        Page = target;
        Current = next;
        try { await next.OnShowAsync(); }
        catch (Exception e) { await Services.Dialogs.AlertAsync("تعذر فتح الصفحة", e.ToString(), danger: true); }
    }

    /// <summary>Asked when the window is closing. False keeps it open.</summary>
    public async Task<bool> CanCloseAsync()
    {
        if (!await Attendance.ConfirmLeaveAsync()) return false;
        await Attendance.StopCameraAsync();
        return true;
    }
}
