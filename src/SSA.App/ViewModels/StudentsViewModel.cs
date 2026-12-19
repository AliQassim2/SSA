using System.Collections.ObjectModel;
using System.ComponentModel;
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

    [ObservableProperty] bool isMorning = true;
    [ObservableProperty] string search = "";

    public StudentsViewModel(AppServices services) : base(services)
    {
        View = CollectionViewSource.GetDefaultView(Rows);
        View.Filter = o => string.IsNullOrWhiteSpace(Search) || o is StudentRow r &&
            (r.Name.Contains(Search.Trim(), StringComparison.CurrentCultureIgnoreCase) || r.CardNumber.ToString().Contains(Search.Trim()));
    }

    StudyGroup Group => IsMorning ? StudyGroup.Morning : StudyGroup.Evening;
    public int Count => Rows.Count;
    bool loaded;
    public bool IsEmpty => loaded && Rows.Count == 0;

    public override Task OnShowAsync() => LoadAsync();
    partial void OnIsMorningChanged(bool value) => _ = LoadAsync();
    partial void OnSearchChanged(string value) => View.Refresh();

    async Task LoadAsync()
    {
        var group = Group;
        var list = await Run(() => S.Store.Students(group)) ?? [];
        Rows.Clear();
        int n = 1;
        foreach (var s in list) Rows.Add(new StudentRow(s, n++));
        loaded = true;
        OnPropertyChanged(nameof(Count));
        OnPropertyChanged(nameof(IsEmpty));
    }

    [RelayCommand]
    Task Add() => EditAsync(null);

    [RelayCommand]
    Task Edit(StudentRow? row) => row == null ? Task.CompletedTask : EditAsync(row.Student);

    async Task EditAsync(Student? existing)
    {
        var form = new StudentFormViewModel
        {
            Name = existing?.Name ?? "",
            Card = existing?.CardNumber.ToString() ?? "",
            Note = existing?.Note ?? "",
        };
        var group = Group;
        var dialog = new DialogViewModel
        {
            Title = existing == null ? "إضافة طالب (" + group.Arabic() + ")" : "تعديل بيانات الطالب",
            Icon = existing == null ? "user-plus" : "edit",
            Body = form,
            Buttons = [new("إلغاء", "cancel"), new(existing == null ? "إضافة" : "حفظ", "ok", Primary: true)],
            CanClose = result =>
            {
                if (result != "ok") return true;
                if (!form.Validate(out long card)) return false;
                try
                {
                    if (existing == null) S.Store.AddStudent(form.Name, card, form.Note, group);
                    else S.Store.UpdateStudent(existing.Id, form.Name, card, form.Note);
                    return true;
                }
                catch (DuplicateCardException)
                {
                    form.Error = "رقم البطاقة " + card + " مسجّل لطالب آخر في " + group.Arabic();
                    return false;
                }
            },
        };
        if (await S.Dialogs.ShowAsync(dialog) == "ok")
        {
            S.Toasts.Show(existing == null ? "تمت إضافة " + form.Name.Trim() : "تم حفظ التعديلات");
            await LoadAsync();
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
            await LoadAsync();
        }
    }

    [RelayCommand]
    async Task Import()
    {
        string? path = S.Dialogs.OpenExcel();
        if (path == null) return;
        var group = Group;
        string? mode = "add";
        if (Rows.Count > 0)
        {
            mode = await S.Dialogs.ShowAsync(new DialogViewModel
            {
                Title = "استيراد من Excel",
                Message = "قائمة " + group.Arabic() + " فيها " + Rows.Count + " طالب. هل تريد إضافة طلاب الملف إليها، أم استبدال القائمة كاملة؟ الاستبدال يحذف الطلاب الحاليين وسجلات حضورهم.",
                Icon = "upload",
                Buttons = [new("إلغاء", "cancel"), new("استبدال القائمة", "replace", Danger: true), new("إضافة", "add", Primary: true)],
            });
            if (mode is null or "cancel") return;
        }
        try
        {
            var result = await Task.Run(() => S.Excel.ImportStudents(path, group, mode == "replace"));
            string msg = "تم استيراد " + result.Added + " طالب";
            if (result.Duplicates > 0) msg += "، وتم تخطي " + result.Duplicates + " مكرر";
            if (result.Skipped > 0) msg += "، و" + result.Skipped + " صف غير صالح";
            S.Toasts.Show(msg);
        }
        catch (System.IO.IOException)
        {
            await S.Dialogs.AlertAsync("تعذر فتح الملف", "الملف مفتوح في برنامج آخر. أغلق Excel ثم حاول مجدداً.", danger: true);
        }
        catch (Exception e)
        {
            await S.Dialogs.AlertAsync("خطأ في الملف", e.Message + "\n\nيجب أن يحتوي الصف الأول على: اسم الطالب، رقم البطاقة، و(اختيارياً) الملاحظة.", danger: true);
        }
        await LoadAsync();
    }

    [RelayCommand]
    void Template()
    {
        string? path = S.Dialogs.SaveExcel("قالب الطلاب");
        if (path == null) return;
        ExcelService.WriteImportTemplate(path);
        S.Toasts.Show("تم حفظ قالب Excel");
    }
}
