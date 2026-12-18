using System.Diagnostics;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Data.Sqlite;
using Microsoft.Win32;
using SSA.App.Services;
using SSA.Core;

namespace SSA.App.ViewModels;

public sealed partial class SettingsViewModel : PageViewModel
{
    public override string Title => "الإعدادات";
    readonly Action activationChanged;

    [ObservableProperty] string teacherName = "";
    [ObservableProperty] string userNumber = "";
    [ObservableProperty] string activationKey = "";
    [ObservableProperty] bool isActivated;
    [ObservableProperty] string activationError = "";

    [ObservableProperty] int notice;
    [ObservableProperty] int firstWarning;
    [ObservableProperty] int secondWarning;
    [ObservableProperty] int finalWarning;
    [ObservableProperty] int dismissal;
    [ObservableProperty] string thresholdError = "";

    public string CpuId => MachineInfo.CpuId;
    public string DatabasePath => S.Store.Db.FilePath;
    public string Version => "5.0";

    public SettingsViewModel(AppServices services, Action activationChanged) : base(services)
    {
        this.activationChanged = activationChanged;
        Load();
    }

    public override Task OnShowAsync() { Load(); return Task.CompletedTask; }

    void Load()
    {
        var a = S.Store.GetActivation();
        TeacherName = a.Name;
        UserNumber = a.UserNumber;
        ActivationKey = a.Key;
        IsActivated = a.IsValidOn(CpuId);
        var t = S.Store.GetThresholds();
        (Notice, FirstWarning, SecondWarning, FinalWarning, Dismissal) = (t.Notice, t.FirstWarning, t.SecondWarning, t.FinalWarning, t.Dismissal);
        ThresholdError = ActivationError = "";
    }

    [RelayCommand]
    void Activate()
    {
        if (string.IsNullOrWhiteSpace(TeacherName) || string.IsNullOrWhiteSpace(UserNumber) || string.IsNullOrWhiteSpace(ActivationKey))
        {
            ActivationError = "املأ الاسم ورقم المستخدم ومفتاح التفعيل";
            return;
        }
        var a = new Activation(UserNumber.Trim(), TeacherName.Trim(), CpuId, ActivationKey.Trim());
        if (!a.IsValidOn(CpuId))
        {
            ActivationError = "مفتاح التفعيل غير صحيح لهذه البيانات أو لهذه الحاسبة";
            return;
        }
        S.Store.SetActivation(a);
        ActivationError = "";
        IsActivated = true;
        activationChanged();
        S.Toasts.Show("تم تفعيل البرنامج، أهلاً " + a.Name);
    }

    [RelayCommand]
    void CopyCpuId()
    {
        System.Windows.Clipboard.SetText(CpuId);
        S.Toasts.Show("تم نسخ رمز الحاسبة");
    }

    [RelayCommand]
    void SaveThresholds()
    {
        var t = new Thresholds(Notice, FirstWarning, SecondWarning, FinalWarning, Dismissal);
        if (!t.IsValid)
        {
            ThresholdError = "يجب أن تكون الأعداد تصاعدية: كل مستوى أكبر من الذي قبله";
            return;
        }
        S.Store.SetThresholds(t);
        ThresholdError = "";
        S.Toasts.Show("تم حفظ حدود الإنذارات");
    }

    [RelayCommand]
    void OpenDataFolder() => Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + DatabasePath + "\"") { UseShellExecute = true });

    [RelayCommand]
    void Backup()
    {
        var d = new SaveFileDialog { Filter = "SQLite (*.db)|*.db", FileName = "SSA-backup-" + DateTime.Now.ToString("yyyy-MM-dd") + ".db" };
        if (d.ShowDialog() != true) return;
        try
        {
            // Online backup: safe even while the app has the database open.
            using var src = S.Store.Db.Open();
            using var dst = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = d.FileName }.ToString());
            dst.Open();
            src.BackupDatabase(dst);
            SqliteConnection.ClearPool(dst);
            S.Toasts.Show("تم حفظ نسخة احتياطية");
        }
        catch (Exception e) { S.Toasts.Show(e.Message, error: true); }
    }
}
