using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SSA.App.Services;
using SSA.Core;

namespace SSA.App.ViewModels;

public sealed class StudentRow(Student s, int number)
{
    public Student Student { get; } = s;
    public int Number { get; } = number;
    public string Name => Student.Name;
    public long CardNumber => Student.CardNumber;
    public string Note => Student.Note;
}

/// <summary>The add/edit form shown inside a dialog.</summary>
public sealed partial class StudentFormViewModel : ObservableObject
{
    [ObservableProperty] string name = "";
    [ObservableProperty] string card = "";
    [ObservableProperty] string note = "";
    [ObservableProperty] string error = "";

    /// <summary>Groups the student can be moved to (edit only; empty when adding).</summary>
    public IReadOnlyList<ClassGroup> Groups { get; init; } = [];
    [ObservableProperty] ClassGroup? group;
    public bool CanMove => Groups.Count > 1;

    public bool Validate(out long cardNumber)
    {
        cardNumber = 0;
        if (string.IsNullOrWhiteSpace(Name)) { Error = "اكتب اسم الطالب"; return false; }
        if (!long.TryParse(Card.Trim(), out cardNumber) || cardNumber <= 0) { Error = "رقم البطاقة يجب أن يكون أرقاماً فقط"; return false; }
        Error = "";
        return true;
    }
}

public sealed partial class StudentsViewModel : PageViewModel
{
    public override string Title => "الطلاب";

    public ObservableCollection<StudentRow> Rows { get; } = [];
    public ICollectionView View { get; }

    [ObservableProperty] string search = "";

    public StudentsViewModel(AppServices services) : base(services)
    {
        View = CollectionViewSource.GetDefaultView(Rows);
        View.Filter = o => string.IsNullOrWhiteSpace(Search) || o is StudentRow r &&
            (r.Name.Contains(Search.Trim(), StringComparison.CurrentCultureIgnoreCase) || r.CardNumber.ToString().Contains(Search.Trim()));
    }

    public int Count => Rows.Count;
    bool loaded;
    public bool IsEmpty => loaded && Rows.Count == 0;

    public override Task OnShowAsync() => LoadAsync();
    partial void OnSearchChanged(string value) => View.Refresh();

    async Task LoadAsync()
    {
        long gid = Group?.Id ?? 0;
        var list = await Run(() => S.Store.Students(gid)) ?? [];
        Rows.Clear();
        int n = 1;
        foreach (var s in list) Rows.Add(new StudentRow(s, n++));
        loaded = true;
        OnPropertyChanged(nameof(Count));
        OnPropertyChanged(nameof(IsEmpty));
    }

    /// <summary>Reloads the list and the student counts shown in the group picker.</summary>
    async Task ChangedAsync()
    {
        await LoadAsync();
        S.Classes.Reload();
    }

    [RelayCommand]
    Task Add() => EditAsync(null);

    [RelayCommand]
    Task Edit(StudentRow? row) => row == null ? Task.CompletedTask : EditAsync(row.Student);

    async Task EditAsync(Student? existing)
    {
        var group = Group;
        if (group == null) return;
        List<ClassGroup> groups = existing == null ? [] : S.Store.Groups();
        var form = new StudentFormViewModel
        {
            Name = existing?.Name ?? "",
            Card = existing?.CardNumber.ToString() ?? "",
            Note = existing?.Note ?? "",
            Groups = groups,
            Group = groups.FirstOrDefault(g => g.Id == group.Id),
        };
        var dialog = new DialogViewModel
        {
            Title = existing == null ? "إضافة طالب" : "تعديل بيانات الطالب",
            Message = existing == null ? "إلى: " + group.FullName : "",
            Icon = existing == null ? "user-plus" : "edit",
            Body = form,
            Buttons = [new("إلغاء", "cancel"), new(existing == null ? "إضافة" : "حفظ", "ok", Primary: true)],
            CanClose = result =>
            {
                if (result != "ok") return true;
                if (!form.Validate(out long card)) return false;
                long target = form.Group?.Id ?? group.Id;
                try
                {
                    if (existing == null) S.Store.AddStudent(form.Name, card, form.Note, group.Id);
                    else S.Store.UpdateStudent(existing.Id, form.Name, card, form.Note, target);
                    return true;
                }
                catch (DuplicateCardException)
                {
                    form.Error = "رقم البطاقة " + card + " مسجّل لطالب آخر في " + (form.Group ?? group).FullName;
                    return false;
                }
            },
        };
        if (await S.Dialogs.ShowAsync(dialog) == "ok")
        {
            bool moved = existing != null && form.Group != null && form.Group.Id != group.Id;
            S.Toasts.Show(existing == null ? "تمت إضافة " + form.Name.Trim()
                : moved ? "تم نقل " + form.Name.Trim() + " إلى " + form.Group!.FullName
                : "تم حفظ التعديلات");
            await ChangedAsync();
        }
    }

    [RelayCommand]
    async Task Delete(StudentRow? row)
    {
        if (row == null) return;
        if (!await S.Dialogs.ConfirmAsync("حذف طالب", "سيتم حذف " + row.Name + " وكل سجلات حضوره. لا يمكن التراجع عن ذلك.", "حذف", danger: true))
            return;
        long id = row.Student.Id;
        if (await Run(() => S.Store.DeleteStudent(id)))
        {
            S.Toasts.Show("تم حذف " + row.Name);
            await ChangedAsync();
        }
    }

    [RelayCommand]
    async Task Import()
    {
        var group = Group;
        if (group == null) return;
        string? path = S.Dialogs.OpenExcel();
        if (path == null) return;
        string? mode = "add";
        if (Rows.Count > 0)
        {
            mode = await S.Dialogs.ShowAsync(new DialogViewModel
            {
                Title = "استيراد من Excel",
                Message = group.FullName + " فيها " + Rows.Count + " طالب. هل تريد إضافة طلاب الملف إليها، أم استبدال القائمة كاملة؟ الاستبدال يحذف الطلاب الحاليين وسجلات حضورهم.",
                Icon = "upload",
                Buttons = [new("إلغاء", "cancel"), new("استبدال القائمة", "replace", Danger: true), new("إضافة", "add", Primary: true)],
            });
            if (mode is null or "cancel") return;
        }
        try
        {
            var result = await Task.Run(() => S.Excel.ImportStudents(path, group.Id, mode == "replace"));
            string msg = "تم استيراد " + result.Added + " طالب إلى " + group.Title;
            if (result.Duplicates > 0) msg += "، وتم تخطي " + result.Duplicates + " مكرر";
            if (result.Skipped > 0) msg += "، و" + result.Skipped + " سطر غير صالح";
            S.Toasts.Show(msg);
        }
        catch (System.IO.IOException)
        {
            await S.Dialogs.AlertAsync("تعذر فتح الملف", "الملف مفتوح في برنامج آخر. أغلق Excel ثم حاول مجدداً.", danger: true);
        }
        catch (Exception e)
        {
            var choice = await S.Dialogs.ShowAsync(new DialogViewModel
            {
                Title = "الملف لا يطابق القالب",
                Message = e.Message + "\n\nيجب أن يحتوي الملف على عمودين بعنوان «اسم الطالب» و«رقم البطاقة» (و«الملاحظة» اختيارياً). حمّل القالب الجاهز واملأه، ثم استورده.",
                Icon = "alert-circle",
                Kind = DialogKind.Danger,
                Buttons = [new("إغلاق", "close"), new("تحميل القالب", "template", Primary: true)],
            });
            if (choice == "template") Template();
        }
        await ChangedAsync();
    }

    /// <summary>Saves an empty class list with an instructions sheet, then opens it.</summary>
    [RelayCommand]
    void Template()
    {
        var group = Group;
        string? path = S.Dialogs.SaveExcel(group == null ? "قالب الطلاب" : SafeName("قالب الطلاب - " + group.FullName));
        if (path == null) return;
        try
        {
            ExcelService.WriteImportTemplate(path, group);
            S.Toasts.Show("تم حفظ قالب Excel. املأ ورقة «الطلاب» ثم استوردها");
            OpenFile(path);
        }
        catch (Exception e) { S.Toasts.Show(e.Message, error: true); }
    }

    /// <summary>The group's students in the template layout (can be edited and imported again).</summary>
    [RelayCommand]
    async Task ExportList()
    {
        var group = Group;
        if (group == null) return;
        if (Rows.Count == 0) { S.Toasts.Show("لا يوجد طلاب للتصدير", error: true); return; }
        string? path = S.Dialogs.SaveExcel(SafeName("قائمة الطلاب - " + group.FullName));
        if (path == null) return;
        if (await Run(() => S.Excel.ExportStudents(group, path)))
            S.Toasts.Show("تم حفظ قائمة الطلاب في Excel");
    }

    static void OpenFile(string path)
    {
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
        catch { /* no program for .xlsx; the file is saved anyway */ }
    }
}
