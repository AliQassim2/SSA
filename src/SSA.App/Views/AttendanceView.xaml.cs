using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using SSA.App.ViewModels;

namespace SSA.App.Views;

public partial class AttendanceView : UserControl
{
    AttendanceViewModel? vm;

    public AttendanceView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (vm != null) vm.Scanned -= OnScanned;
            vm = DataContext as AttendanceViewModel;
            if (vm != null) vm.Scanned += OnScanned;
        };
        Unloaded += (_, _) => { if (vm != null) vm.Scanned -= OnScanned; };
        Loaded += (_, _) => { if (vm != null) { vm.Scanned -= OnScanned; vm.Scanned += OnScanned; } };
        SizeChanged += (_, _) => Relayout();
        // A USB barcode scanner "types" the card number. If the focus is not in a text box,
        // send the digits to the scan box so a scan works whatever was clicked last.
        PreviewTextInput += OnPreviewTextInput;
    }

    void OnPreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        if (Keyboard.FocusedElement is TextBox) return;
        if (e.Text.Length == 0 || !e.Text.All(char.IsDigit)) return;
        ScanBox.Focus();
        ScanBox.Text += e.Text;
        ScanBox.CaretIndex = ScanBox.Text.Length;
        e.Handled = true;
    }

    void OnScanned(AttendanceRow row)
    {
        StudentsGrid.ScrollIntoView(row);
        if (!ScanBox.IsKeyboardFocused) ScanBox.Focus();
    }

    /// <summary>Wide: list and scan panel side by side. Narrow: scan panel above the list.</summary>
    void Relayout()
    {
        double w = ActualWidth;
        bool narrow = w < 1000;
        if (narrow)
        {
            Grid.SetRow(SideCard, 0);
            Grid.SetColumn(SideCard, 0);
            Grid.SetColumnSpan(SideCard, 2);
            Grid.SetColumnSpan(ListCard, 2);
            SideCard.Margin = new Thickness(0, 0, 0, 16);
            SideCol.Width = new GridLength(0);
            SideCard.MaxHeight = 420;
        }
        else
        {
            Grid.SetRow(SideCard, 1);
            Grid.SetColumn(SideCard, 1);
            Grid.SetColumnSpan(SideCard, 1);
            Grid.SetColumnSpan(ListCard, 1);
            SideCard.Margin = new Thickness(16, 0, 0, 0);
            SideCol.Width = new GridLength(w > 1400 ? 400 : 340);
            SideCard.MaxHeight = double.PositiveInfinity;
        }
        Stats.Columns = w < 760 ? 2 : 4;
        Stats.Rows = w < 760 ? 2 : 1;
    }

    void PrevDay_Click(object sender, RoutedEventArgs e) { if (vm != null) vm.Date = vm.Date.AddDays(-1); }
    void NextDay_Click(object sender, RoutedEventArgs e) { if (vm != null) vm.Date = vm.Date.AddDays(1); }
    void Today_Click(object sender, RoutedEventArgs e) { if (vm != null) vm.Date = DateTime.Today; DateToggle.IsChecked = false; }

    void Calendar_SelectedDatesChanged(object sender, SelectionChangedEventArgs e)
    {
        if (DateCalendar.SelectedDate is DateTime d && vm != null) vm.Date = d;
        DateToggle.IsChecked = false;
        Mouse.Capture(null); // the calendar keeps mouse capture after a click
    }

    void DatePopup_Closed(object sender, EventArgs e) => DateToggle.IsChecked = false;
}
