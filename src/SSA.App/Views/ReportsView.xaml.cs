using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using SSA.App.ViewModels;
using SSA.Core;

namespace SSA.App.Views;

public partial class ReportsView : UserControl
{
    public ReportsView() => InitializeComponent();

    /// <summary>Styles the generated columns: dates as ✓/✗, and a coloured warning badge.</summary>
    void OnAutoGeneratingColumn(object sender, DataGridAutoGeneratingColumnEventArgs e)
    {
        string name = e.PropertyName;
        e.Column.Header = name;
        if (name == ReportsViewModel.ColName) { e.Column.Width = new DataGridLength(200); return; }
        if (name == ReportsViewModel.ColNumber) { e.Column.Width = new DataGridLength(48); return; }
        if (name == ReportsViewModel.ColCard || name == ReportsViewModel.ColAbsences) { e.Column.Width = new DataGridLength(100); return; }
        if (name == ReportsViewModel.ColLevel)
        {
            var badge = new FrameworkElementFactory(typeof(Border));
            badge.SetValue(Border.CornerRadiusProperty, new CornerRadius(999));
            badge.SetValue(Border.PaddingProperty, new Thickness(10, 3, 10, 3));
            badge.SetValue(Border.HorizontalAlignmentProperty, HorizontalAlignment.Left);
            badge.SetBinding(Border.BackgroundProperty, new Binding("[" + name + "]") { Converter = (IValueConverter)FindResource("LevelBrush"), ConverterParameter = "soft" });
            var text = new FrameworkElementFactory(typeof(TextBlock));
            text.SetBinding(TextBlock.TextProperty, new Binding("[" + name + "]"));
            text.SetBinding(TextBlock.ForegroundProperty, new Binding("[" + name + "]") { Converter = (IValueConverter)FindResource("LevelBrush") });
            text.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
            text.SetValue(TextBlock.FontSizeProperty, 12.0);
            badge.AppendChild(text);
            e.Column = new DataGridTemplateColumn { Header = name, Width = new DataGridLength(120), CellTemplate = new DataTemplate { VisualTree = badge }, SortMemberPath = name };
            return;
        }
        // date column: header dd-MM, centred coloured mark
        if (e.Column is DataGridTextColumn col)
        {
            col.Header = Dates.FromKey(name).ToString("dd-MM");
            col.Width = new DataGridLength(64);
            var style = new Style(typeof(TextBlock));
            style.Setters.Add(new Setter(TextBlock.HorizontalAlignmentProperty, HorizontalAlignment.Center));
            style.Setters.Add(new Setter(TextBlock.FontWeightProperty, FontWeights.Bold));
            style.Setters.Add(new Setter(TextBlock.ForegroundProperty, new Binding("[" + name + "]") { Converter = (IValueConverter)FindResource("MarkBrush") }));
            col.ElementStyle = style;
        }
    }
}
