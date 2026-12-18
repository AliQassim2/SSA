using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SSA.App.Services;
using SSA.Core;

namespace SSA.App.ViewModels;

public sealed record DayItem(string Key)
{
    public string Display => Dates.Display(Key);
}

public sealed class RecordRow(AttendanceMark m, int number)
{
    public int Number { get; } = number;
    public string Name { get; } = m.Name;
    public long CardNumber { get; } = m.CardNumber;
    public bool Present { get; } = m.Present;
    public string Note { get; } = m.Note;
}

public sealed partial class RecordsViewModel : PageViewModel
{
    public override string Title => "سجلات الحضور";

    public ObservableCollection<DayItem> Days { get; } = [];
    public ObservableCollection<RecordRow> Rows { get; } = [];
    public ICollectionView View { get; }

    [ObservableProperty] bool isMorning = true;
    [ObservableProperty] DayItem? selectedDay;
    [ObservableProperty] string search = "";
    [ObservableProperty] int presentCount;
    [ObservableProperty] int absentCount;

    public RecordsViewModel(AppServices services) : base(services)
    {
        View = CollectionViewSource.GetDefaultView(Rows);
        View.Filter = o => string.IsNullOrWhiteSpace(Search) || o is RecordRow r &&
            (r.Name.Contains(Search.Trim(), StringComparison.CurrentCultureIgnoreCase) || r.CardNumber.ToString().Contains(Search.Trim()));
    }

    StudyGroup Group => IsMorning ? StudyGroup.Morning : StudyGroup.Evening;
    public bool HasDays => Days.Count > 0;

    public override Task OnShowAsync() => LoadDaysAsync();
    partial void OnIsMorningChanged(bool value) => _ = LoadDaysAsync();
    partial void OnSelectedDayChanged(DayItem? value) => _ = LoadRowsAsync();
    partial void OnSearchChanged(string value) => View.Refresh();

    async Task LoadDaysAsync()
    {
        string? keep = SelectedDay?.Key;
        var group = Group;
        var days = await Run(() => S.Store.Days(group)) ?? [];
        Days.Clear();
        foreach (var d in days) Days.Add(new DayItem(d));
        OnPropertyChanged(nameof(HasDays));
        SelectedDay = Days.FirstOrDefault(d => d.Key == keep) ?? Days.FirstOrDefault();
        if (SelectedDay == null) await LoadRowsAsync();
    }

    async Task LoadRowsAsync()
    {
        Rows.Clear();
        PresentCount = AbsentCount = 0;
        if (SelectedDay == null) return;
        string day = SelectedDay.Key;
        var group = Group;
        var marks = await Run(() => S.Store.SavedDay(day, group)) ?? [];
        int n = 1;
        foreach (var m in marks) Rows.Add(new RecordRow(m, n++));
        PresentCount = marks.Count(m => m.Present);
        AbsentCount = marks.Count - PresentCount;
    }

    [RelayCommand]
    async Task Export()
    {
        if (SelectedDay == null) return;
        string? path = S.Dialogs.SaveExcel("حضور " + SelectedDay.Key);
        if (path == null) return;
        string day = SelectedDay.Key;
        if (await Run(() => S.Excel.ExportDay(day, path)))
            S.Toasts.Show("تم حفظ ملف Excel");
    }

    [RelayCommand]
    async Task Delete()
    {
        if (SelectedDay == null) return;
        if (!await S.Dialogs.ConfirmAsync("حذف سجل يوم", "سيتم حذف حضور " + SelectedDay.Display + " لطلاب " + Group.Arabic() + " نهائياً. لا يمكن التراجع عن ذلك.", "حذف", danger: true))
            return;
        string day = SelectedDay.Key;
        var group = Group;
        if (await Run(() => S.Store.DeleteDay(day, group)))
        {
            S.Toasts.Show("تم حذف السجل");
            SelectedDay = null;
            await LoadDaysAsync();
        }
    }
}
