using System.Windows;
using System.Windows.Threading;
using SSA.App.Services;
using SSA.App.ViewModels;
using SSA.Core;

namespace SSA.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnUnhandled;
        // Optional: SSA.exe --db <path> (used for testing with a separate database).
        string dbPath = Database.DefaultPath();
        int i = Array.IndexOf(e.Args, "--db");
        if (i >= 0 && i + 1 < e.Args.Length) dbPath = e.Args[i + 1];

        SsaStore store;
        try
        {
            store = new SsaStore(new Database(dbPath));
        }
        catch (Exception ex)
        {
            MessageBox.Show("تعذر فتح قاعدة البيانات\n" + dbPath + "\n\n" + ex.Message, "SSA", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
            return;
        }
        var window = new MainWindow();
        var dialogs = new DialogService(window);
        var toasts = new ToastService();
        var services = new AppServices(store, new ExcelService(store), dialogs, toasts, new ClassContext(store, dialogs, toasts));
        window.DataContext = new MainViewModel(services);
        MainWindow = window;
        window.Show();
    }

    void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show(e.Exception.Message, "خطأ غير متوقع", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
