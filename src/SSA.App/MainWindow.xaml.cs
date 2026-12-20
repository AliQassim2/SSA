using System.ComponentModel;
using System.Windows;
using SSA.App.ViewModels;

namespace SSA.App;

public partial class MainWindow : Window
{
    bool closeConfirmed;

    public MainWindow()
    {
        InitializeComponent();
        SizeChanged += (_, _) => UpdateCompact();
        StateChanged += (_, _) => MaxButton.Content = WindowState == WindowState.Maximized ? "win-restore" : "win-max";
        // Open at a comfortable size for the screen it is on.
        var area = SystemParameters.WorkArea;
        Width = Math.Min(1360, area.Width * 0.9);
        Height = Math.Min(860, area.Height * 0.9);
        if (area.Width < 1200) WindowState = WindowState.Maximized;
    }

    MainViewModel? Vm => DataContext as MainViewModel;

    void UpdateCompact()
    {
        if (Vm != null) Vm.IsCompact = ActualWidth < 1150;
    }

    protected override async void OnClosing(CancelEventArgs e)
    {
        if (closeConfirmed || Vm == null) { base.OnClosing(e); return; }
        e.Cancel = true;
        // Leave the Closing event first: calling Close() from inside it throws
        // ("Cannot ... while a Window is closing") when nothing needs saving.
        await Task.Yield();
        if (await Vm.CanCloseAsync())
        {
            closeConfirmed = true;
            Close();
        }
    }

    void Credit_Click(object sender, RoutedEventArgs e) => Services.AppInfo.OpenRepository();

    // Navigate on selection (mouse, keyboard or screen reader alike).
    void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.RadioButton { CommandParameter: string target } && Vm != null && Vm.Page != target)
            Vm.NavigateCommand.Execute(target);
    }

    void Close_Click(object sender, RoutedEventArgs e) => Close();
    void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    void Maximize_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
}
