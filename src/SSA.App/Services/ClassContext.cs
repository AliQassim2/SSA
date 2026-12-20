using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SSA.Core;

namespace SSA.App.Services;

/// <summary>A group as shown in the group picker.</summary>
public sealed record GroupItem(ClassGroup Group, bool IsCurrent)
{
    public string Badge => Group.Stage == 0 ? "" : Group.Stage.ToString();
    public string Students => Group.StudentCount == 0 ? "لا يوجد طلاب" : Group.StudentCount + " طالب";
}

/// <summary>One option of the stage chooser in the group form.</summary>
public sealed record StageOption(int Stage, string Short, string Long);

/// <summary>Add / edit group form (dialog body).</summary>
public sealed partial class GroupFormViewModel : ObservableObject
{
    public static IReadOnlyList<StageOption> StageOptions { get; } =
        [new(0, "بدون", "بدون مرحلة"), .. Enumerable.Range(1, Stages.Max).Select(i => new StageOption(i, i.ToString(), Stages.Arabic(i)))];

    readonly SsaStore store;
    readonly bool isNew;
    string suggested = "";

    public GroupFormViewModel(SsaStore store, ClassGroup? existing, Shift shift)
    {
        this.store = store;
        isNew = existing == null;
        int stage0 = existing?.Stage ?? 1;
        Name = suggested = existing?.Name ?? store.NextGroupName(shift, stage0);
        Stage = stage0;
        IsMorning = (existing?.Shift ?? shift) == Shift.Morning;
    }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(Preview))] bool isMorning;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Preview))] int stage;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Preview))] string name = "";
    [ObservableProperty] string error = "";

    public Shift Shift => IsMorning ? Shift.Morning : Shift.Evening;
    public string Preview => new ClassGroup(0, Shift, Stage, string.IsNullOrWhiteSpace(Name) ? "…" : Name.Trim()).FullName;

    // Keep the suggested name in step (مجموعة 1, 2, ...) until the user types their own.
    partial void OnIsMorningChanged(bool value) => Suggest();
    partial void OnStageChanged(int value) => Suggest();

    void Suggest()
    {
        if (!isNew || Name != suggested) return;
        Name = suggested = store.NextGroupName(Shift, Stage);
    }

    public bool Validate()
    {
        if (string.IsNullOrWhiteSpace(Name)) { Error = "اكتب اسم المجموعة، مثلاً: مجموعة 1"; return false; }
        if (Name.Trim().Length > 40) { Error = "اسم المجموعة طويل، اكتب اسماً أقصر"; return false; }
        Error = "";
        return true;
    }
}

/// <summary>
/// The group (class list) every page works on, chosen from the picker in the sidebar.
/// The choice is remembered between runs.
/// </summary>
public sealed partial class ClassContext : ObservableObject
{
    const string LastGroupKey = "LastGroupId";
    readonly SsaStore store;
    readonly DialogService dialogs;
    readonly ToastService toasts;
    List<ClassGroup> all = [];

    public ObservableCollection<GroupItem> Items { get; } = [];

    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsMorningShown))] Shift shownShift = Shift.Morning;
    [ObservableProperty] ClassGroup? current;
    [ObservableProperty] bool isOpen;
    [ObservableProperty] int morningCount;
    [ObservableProperty] int eveningCount;

    /// <summary>Asked before switching group; false keeps the current one (e.g. unsaved attendance).</summary>
    public Func<Task<bool>>? CanLeave { get; set; }

    /// <summary>Raised after the current group changed (or was edited).</summary>
    public event Action? Changed;

    public ClassContext(SsaStore store, DialogService dialogs, ToastService toasts)
    {
        this.store = store;
        this.dialogs = dialogs;
        this.toasts = toasts;
        Reload();
        long.TryParse(store.GetSetting(LastGroupKey), out long last);
        Current = all.FirstOrDefault(g => g.Id == last) ?? all.FirstOrDefault(g => g.StudentCount > 0) ?? all.FirstOrDefault();
        ShownShift = Current?.Shift ?? Shift.Morning;
        BuildItems();
    }

    public bool IsMorningShown
    {
        get => ShownShift == Shift.Morning;
        set => ShownShift = value ? Shift.Morning : Shift.Evening;
    }

    partial void OnShownShiftChanged(Shift value) => BuildItems();

    [RelayCommand]
    void Open() => IsOpen = true;

    partial void OnIsOpenChanged(bool value)
    {
        if (value && Current != null) ShownShift = Current.Shift;
    }

    /// <summary>Re-reads the groups (names and student counts) and keeps the current one.</summary>
    public void Reload()
    {
        all = store.Groups();
        MorningCount = all.Count(g => g.Shift == Shift.Morning);
        EveningCount = all.Count(g => g.Shift == Shift.Evening);
        if (Current != null) Current = all.FirstOrDefault(g => g.Id == Current.Id) ?? all.FirstOrDefault();
        BuildItems();
    }

    void BuildItems()
    {
        Items.Clear();
        foreach (var g in all.Where(g => g.Shift == ShownShift))
            Items.Add(new GroupItem(g, g.Id == Current?.Id));
    }

    [RelayCommand]
    async Task Select(ClassGroup? group)
    {
        if (group == null) return;
        IsOpen = false;
        if (group.Id == Current?.Id) return;
        if (CanLeave != null && !await CanLeave()) return;
        SetCurrent(group);
    }

    void SetCurrent(ClassGroup? group)
    {
        Current = group;
        if (group != null) store.SetSetting(LastGroupKey, group.Id.ToString());
        BuildItems();
        Changed?.Invoke();
    }

    [RelayCommand]
    Task Add() => EditAsync(null);

    [RelayCommand]
    Task Edit(ClassGroup? group) => group == null ? Task.CompletedTask : EditAsync(group);

    async Task EditAsync(ClassGroup? existing)
    {
        IsOpen = false;
        var form = new GroupFormViewModel(store, existing, ShownShift);
        long newId = 0;
        var result = await dialogs.ShowAsync(new DialogViewModel
        {
            Title = existing == null ? "مجموعة جديدة" : "تعديل المجموعة",
            Icon = existing == null ? "layers" : "edit",
            Body = form,
            Buttons = [new("إلغاء", "cancel"), new(existing == null ? "إنشاء المجموعة" : "حفظ", "ok", Primary: true)],
            CanClose = r =>
            {
                if (r != "ok") return true;
                if (!form.Validate()) return false;
                try
                {
                    if (existing == null) newId = store.AddGroup(form.Shift, form.Stage, form.Name);
                    else store.UpdateGroup(existing.Id, form.Shift, form.Stage, form.Name);
                    return true;
                }
                catch (DuplicateGroupException)
                {
                    form.Error = "توجد مجموعة بنفس الاسم: " + form.Preview;
                    return false;
                }
            },
        });
        if (result != "ok") return;
        Reload();
        if (existing == null)
        {
            var created = all.First(g => g.Id == newId);
            toasts.Show("تم إنشاء " + created.FullName);
            ShownShift = created.Shift;
            if (CanLeave == null || await CanLeave()) SetCurrent(created);
        }
        else
        {
            toasts.Show("تم حفظ المجموعة");
            if (existing.Id == Current?.Id) Changed?.Invoke();
        }
    }

    [RelayCommand]
    async Task Delete(ClassGroup? group)
    {
        if (group == null) return;
        IsOpen = false;
        if (all.Count <= 1)
        {
            await dialogs.AlertAsync("لا يمكن الحذف", "هذه آخر مجموعة. أنشئ مجموعة أخرى أولاً، أو عدّل اسم هذه المجموعة.");
            return;
        }
        string what = group.StudentCount == 0 ? "" : " مع " + group.StudentCount + " طالب وكل سجلات حضورهم";
        if (!await dialogs.ConfirmAsync("حذف مجموعة", "سيتم حذف " + group.FullName + what + ". لا يمكن التراجع عن ذلك.", "حذف المجموعة", danger: true))
            return;
        if (group.Id == Current?.Id && CanLeave != null && !await CanLeave()) return;
        try { await Task.Run(() => store.DeleteGroup(group.Id)); }
        catch (Exception e) { toasts.Show(e.Message, error: true); return; }
        bool wasCurrent = group.Id == Current?.Id;
        Reload();
        toasts.Show("تم حذف " + group.FullName);
        if (wasCurrent) SetCurrent(all.FirstOrDefault(g => g.Shift == group.Shift) ?? all.FirstOrDefault());
    }
}
