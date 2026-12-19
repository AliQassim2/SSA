using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Media;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SSA.App.Services;
using SSA.Core;

namespace SSA.App.ViewModels;

public sealed partial class AttendanceRow(AttendanceMark mark, Action changed) : ObservableObject
{
    public long StudentId { get; } = mark.StudentId;
    public string Name { get; } = mark.Name;
    public long CardNumber { get; } = mark.CardNumber;
    public int Number { get; set; }

    [ObservableProperty] bool present = mark.Present;
    [ObservableProperty] string note = mark.Note;
    [ObservableProperty] bool justScanned;

    partial void OnPresentChanged(bool value) => changed();
    partial void OnNoteChanged(string value) => changed();

    public AttendanceMark ToMark() => new(StudentId, Name, CardNumber, Present, Note ?? "");
}

public enum ScanStatus { Idle, Success, Already, Unknown }

public sealed partial class AttendanceViewModel : PageViewModel
{
    public override string Title => "تسجيل الحضور";

    public ObservableCollection<AttendanceRow> Rows { get; } = [];
    public ICollectionView View { get; }
    public ObservableCollection<CameraInfo> Cameras { get; } = [];

    [ObservableProperty] DateTime date = DateTime.Today;
    [ObservableProperty] bool isMorning = true;
    [ObservableProperty] string search = "";
    [ObservableProperty] int presentCount;
    [ObservableProperty] int absentCount;
    [ObservableProperty] bool isDirty;
    [ObservableProperty] bool isSaved;          // this day already has a saved record
    [ObservableProperty] bool isBusy;
    [ObservableProperty] string scanText = "";
    [ObservableProperty] ScanStatus scanStatus;
    [ObservableProperty] string scanTitle = "جاهز للمسح";
    [ObservableProperty] string scanDetail = "امسح بطاقة الطالب بالقارئ أو الكامرة";
    [ObservableProperty] bool cameraOn;
    [ObservableProperty] CameraInfo? selectedCamera;
    [ObservableProperty] BitmapSource? cameraFrame;

    /// <summary>Raised after a successful scan so the view can scroll to the student.</summary>
    public event Action<AttendanceRow>? Scanned;

    readonly CameraService camera = new();
    string loadedDay = "";
    StudyGroup loadedGroup;
    bool loading;

    public AttendanceViewModel(AppServices services) : base(services)
    {
        View = CollectionViewSource.GetDefaultView(Rows);
        View.Filter = o => string.IsNullOrWhiteSpace(Search) || o is AttendanceRow r &&
            (r.Name.Contains(Search.Trim(), StringComparison.CurrentCultureIgnoreCase) || r.CardNumber.ToString().Contains(Search.Trim()));
        camera.FrameReady += f => Application.Current?.Dispatcher.BeginInvoke(() => { if (CameraOn) CameraFrame = f; });
        camera.CodeScanned += c => Application.Current?.Dispatcher.BeginInvoke(() => Scan(c));
    }

    public StudyGroup Group => IsMorning ? StudyGroup.Morning : StudyGroup.Evening;
    public int Total => Rows.Count;
    public string Rate => Total == 0 ? "0%" : $"{Math.Round(100.0 * PresentCount / Total)}%";
    public string DayTitle => Dates.Display(Dates.ToKey(Date));

    public override async Task OnShowAsync()
    {
        if (Rows.Count == 0 || loadedDay != Dates.ToKey(Date) || loadedGroup != Group) await LoadAsync();
        else await ReloadIfCleanAsync();
    }

    async Task ReloadIfCleanAsync()
    {
        if (!IsDirty) await LoadAsync(); // students may have changed on another page
    }

    partial void OnSearchChanged(string value) => View.Refresh();
    partial void OnDateChanged(DateTime oldValue, DateTime newValue) { if (!loading) _ = SwitchAsync(() => { loading = true; Date = oldValue; loading = false; }); OnPropertyChanged(nameof(DayTitle)); }
    partial void OnIsMorningChanged(bool oldValue, bool newValue) { if (!loading) _ = SwitchAsync(() => { loading = true; IsMorning = oldValue; loading = false; }); }

    /// <summary>Date or group changed: offer to save unsaved marks of the previous day first.</summary>
    async Task SwitchAsync(Action undo)
    {
        if (IsDirty)
        {
            var choice = await S.Dialogs.ShowAsync(new DialogViewModel
            {
                Title = "تغييرات غير محفوظة",
                Message = "سجّلت حضوراً لم يُحفظ بعد ليوم " + Dates.Display(loadedDay) + " (" + loadedGroup.Arabic() + "). هل تريد حفظه؟",
                Icon = "alert-triangle",
                Buttons = [new("رجوع", "back"), new("تجاهل", "discard", Danger: true), new("حفظ", "save", Primary: true)],
            });
            if (choice is null or "back") { undo(); return; }
            if (choice == "save" && !await SaveCoreAsync()) { undo(); return; }
        }
        await LoadAsync();
    }

    [RelayCommand]
    public async Task LoadAsync()
    {
        IsBusy = true;
        string day = Dates.ToKey(Date);
        var group = Group;
        var marks = await Run(() => (S.Store.LoadDay(day, group), S.Store.DayExists(day, group)));
        IsBusy = false;
        loading = true;
        Rows.Clear();
        int n = 1;
        foreach (var m in marks.Item1 ?? [])
            Rows.Add(new AttendanceRow(m, OnRowChanged) { Number = n++ });
        loading = false;
        loadedDay = day;
        loadedGroup = group;
        IsSaved = marks.Item2;
        IsDirty = false;
        UpdateCounts();
        ResetScan();
    }

    void OnRowChanged()
    {
        if (loading) return;
        IsDirty = true;
        UpdateCounts();
    }

    void UpdateCounts()
    {
        PresentCount = Rows.Count(r => r.Present);
        AbsentCount = Rows.Count - PresentCount;
        OnPropertyChanged(nameof(Total));
        OnPropertyChanged(nameof(Rate));
    }

    void ResetScan()
    {
        ScanStatus = ScanStatus.Idle;
        ScanTitle = "جاهز للمسح";
        ScanDetail = "امسح بطاقة الطالب بالقارئ أو الكامرة";
    }

    /// <summary>Marks the student with this card number as present.</summary>
    [RelayCommand]
    public void Scan(string? code)
    {
        code = (code ?? ScanText).Trim();
        ScanText = "";
        if (code.Length == 0) return;
        var row = long.TryParse(code, out long card) ? Rows.FirstOrDefault(r => r.CardNumber == card) : null;
        if (row == null)
        {
            ScanStatus = ScanStatus.Unknown;
            ScanTitle = "البطاقة غير معرفة";
            ScanDetail = "الرقم " + code + " غير موجود في قائمة " + Group.Arabic();
            SystemSounds.Hand.Play();
            return;
        }
        foreach (var r in Rows.Where(r => r.JustScanned)) r.JustScanned = false;
        row.JustScanned = true;
        if (row.Present)
        {
            ScanStatus = ScanStatus.Already;
            ScanTitle = row.Name;
            ScanDetail = "مسجّل حضوره مسبقاً";
        }
        else
        {
            row.Present = true;
            ScanStatus = ScanStatus.Success;
            ScanTitle = row.Name;
            ScanDetail = "تم تسجيل الحضور  •  " + row.CardNumber;
            SystemSounds.Asterisk.Play();
        }
        Scanned?.Invoke(row);
    }

    [RelayCommand]
    void MarkAll(string? present)
    {
        bool value = present == "true";
        loading = true;
        foreach (AttendanceRow r in View) r.Present = value;
        loading = false;
        IsDirty = true;
        UpdateCounts();
    }

    [RelayCommand]
    async Task Save()
    {
        if (await SaveCoreAsync())
            S.Toasts.Show("تم حفظ حضور " + Dates.Display(loadedDay) + " (" + PresentCount + " حاضر، " + AbsentCount + " غائب)");
    }

    async Task<bool> SaveCoreAsync()
    {
        if (Rows.Count == 0) return true;
        var marks = Rows.Select(r => r.ToMark()).ToList();
        string day = loadedDay;
        if (!await Run(() => S.Store.SaveDay(day, marks))) return false;
        IsDirty = false;
        IsSaved = true;
        return true;
    }

    /// <summary>Before leaving the page or closing: save, discard or stay.</summary>
    public async Task<bool> ConfirmLeaveAsync()
    {
        if (!IsDirty) return true;
        var choice = await S.Dialogs.ShowAsync(new DialogViewModel
        {
            Title = "تغييرات غير محفوظة",
            Message = "هل تريد حفظ حضور " + Dates.Display(loadedDay) + " قبل المتابعة؟",
            Icon = "alert-triangle",
            Buttons = [new("رجوع", "back"), new("تجاهل", "discard", Danger: true), new("حفظ", "save", Primary: true)],
        });
        if (choice == "save") return await SaveCoreAsync();
        if (choice == "discard") { await LoadAsync(); return true; }
        return false;
    }

    // ---------------- camera ----------------

    bool refreshingCameras;

    [RelayCommand]
    async Task ToggleCamera()
    {
        if (CameraOn) { await StopCameraAsync(); return; }
        var found = await Task.Run(CameraService.List);
        if (found.Count == 0)
        {
            S.Toasts.Show("لا توجد كامرة متصلة بالحاسبة", error: true);
            return;
        }
        string? previous = SelectedCamera?.Name;
        refreshingCameras = true;
        try
        {
            Cameras.Clear();
            foreach (var c in found) Cameras.Add(c);
            SelectedCamera = found.FirstOrDefault(c => c.Name == previous) ?? found[0];
        }
        finally { refreshingCameras = false; }
        await StartCameraAsync();
    }

    async Task StartCameraAsync()
    {
        var cam = SelectedCamera;
        if (cam == null) return;
        CameraOn = true;
        CameraFrame = null;
        try
        {
            await camera.StartAsync(cam);
        }
        catch (Exception e)
        {
            if (SelectedCamera != cam) return; // the user already picked another camera
            CameraOn = false;
            S.Toasts.Show(e is CameraException ? e.Message : "تعذر تشغيل الكامرة: " + e.Message, error: true);
        }
    }

    partial void OnSelectedCameraChanged(CameraInfo? value)
    {
        if (!refreshingCameras && CameraOn && value != null) _ = StartCameraAsync();
    }

    public async Task StopCameraAsync()
    {
        CameraOn = false;
        CameraFrame = null;
        await camera.StopAsync();
    }
}
