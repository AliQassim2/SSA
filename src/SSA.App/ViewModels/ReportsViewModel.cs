using System.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SSA.App.Services;
using SSA.Core;

namespace SSA.App.ViewModels;

public sealed record LevelCount(WarningLevel Level, string Label, int Count, int From);

public sealed partial class ReportsViewModel : PageViewModel
{
    public override string Title => "التقارير والإنذارات";

    /// <summary>Column names used in <see cref="Table"/>; date columns are named by their yyyy-MM-dd key.</summary>
    public const string ColNumber = "#", ColName = "اسم الطالب", ColCard = "رقم البطاقة", ColAbsences = "الغياب", ColLevel = "الحالة";

    [ObservableProperty] bool isMorning = true;
    [ObservableProperty] DataView? table;
    [ObservableProperty] string search = "";
    [ObservableProperty] IReadOnlyList<LevelCount> levels = [];
    [ObservableProperty] int days;
    [ObservableProperty] int students;
    [ObservableProperty] bool isLoading = true;

    AttendanceReport? report;

    public ReportsViewModel(AppServices services) : base(services) { }

    StudyGroup Group => IsMorning ? StudyGroup.Morning : StudyGroup.Evening;
    public bool IsEmpty => Students == 0 && !IsLoading;

    public override Task OnShowAsync() => LoadAsync();
    partial void OnIsMorningChanged(bool value) => _ = LoadAsync();
    partial void OnSearchChanged(string value) => ApplyFilter();
    partial void OnStudentsChanged(int value) => OnPropertyChanged(nameof(IsEmpty));
    partial void OnIsLoadingChanged(bool value) => OnPropertyChanged(nameof(IsEmpty));

    async Task LoadAsync()
    {
        var group = Group;
        IsLoading = true;
        var result = await Run(() => (S.Store.Report(group), S.Store.GetThresholds()));
        IsLoading = false;
        if (result.Item1 == null) return;
        report = result.Item1;
        var t = result.Item2;

        var dt = new DataTable();
        dt.Columns.Add(ColNumber, typeof(int));
        dt.Columns.Add(ColName, typeof(string));
        dt.Columns.Add(ColCard, typeof(long));
        foreach (var d in report.Dates) dt.Columns.Add(d, typeof(string));
        dt.Columns.Add(ColAbsences, typeof(int));
        dt.Columns.Add(ColLevel, typeof(string));
        int n = 1;
        foreach (var row in report.Rows)
        {
            var values = new List<object> { n++, row.Name, row.CardNumber };
            values.AddRange(report.Dates.Select(d => row.Marks.TryGetValue(d, out bool p) ? (p ? "✓" : "✗") : ""));
            values.Add(row.Absences);
            values.Add(row.Level.Arabic());
            dt.Rows.Add(values.ToArray());
        }
        Table = dt.DefaultView;
        ApplyFilter();
        Days = report.Dates.Count;
        Students = report.Rows.Count;
        Levels =
        [
            new(WarningLevel.Notice, "تنبيه", report.Rows.Count(r => r.Level == WarningLevel.Notice), t.Notice),
            new(WarningLevel.FirstWarning, "انذار اول", report.Rows.Count(r => r.Level == WarningLevel.FirstWarning), t.FirstWarning),
            new(WarningLevel.SecondWarning, "انذار ثاني", report.Rows.Count(r => r.Level == WarningLevel.SecondWarning), t.SecondWarning),
            new(WarningLevel.FinalWarning, "انذار نهائي", report.Rows.Count(r => r.Level == WarningLevel.FinalWarning), t.FinalWarning),
            new(WarningLevel.Dismissal, "فصل", report.Rows.Count(r => r.Level == WarningLevel.Dismissal), t.Dismissal),
        ];
    }

    void ApplyFilter()
    {
        if (Table == null) return;
        string s = Search.Trim().Replace("'", "''").Replace("[", "[[]").Replace("*", "[*]").Replace("%", "[%]");
        Table.RowFilter = s.Length == 0 ? "" : $"[{ColName}] LIKE '%{s}%'";
    }

    [RelayCommand]
    async Task Export()
    {
        if (report == null || report.Rows.Count == 0) { S.Toasts.Show("لا توجد بيانات للتصدير", error: true); return; }
        string? path = S.Dialogs.SaveExcel("تقرير الغياب " + Group.Arabic());
        if (path == null) return;
        var r = report;
        if (await Run(() => S.Excel.ExportReport(r, path)))
            S.Toasts.Show("تم حفظ التقرير في Excel");
    }

    [RelayCommand]
    Task Refresh() => LoadAsync();
}
