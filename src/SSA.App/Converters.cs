using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using SSA.App.ViewModels;

namespace SSA.App;

/// <summary>true → Visible (or Collapsed with Invert=True).</summary>
public sealed class BoolToVisibility : IValueConverter
{
    public bool Invert { get; set; }
    public object Convert(object value, Type t, object p, CultureInfo c) =>
        (value is true) ^ Invert ? Visibility.Visible : Visibility.Collapsed;
    public object ConvertBack(object value, Type t, object p, CultureInfo c) => throw new NotSupportedException();
}

/// <summary>Visible when the value is not null / not an empty string / not zero.</summary>
public sealed class HasValueToVisibility : IValueConverter
{
    public bool Invert { get; set; }
    public object Convert(object value, Type t, object p, CultureInfo c)
    {
        bool has = value switch { null => false, string s => s.Length > 0, int i => i != 0, _ => true };
        return has ^ Invert ? Visibility.Visible : Visibility.Collapsed;
    }
    public object ConvertBack(object value, Type t, object p, CultureInfo c) => throw new NotSupportedException();
}

/// <summary>value == parameter (string compare). Used for nav radio buttons.</summary>
public sealed class EqualsConverter : IValueConverter
{
    public object Convert(object value, Type t, object p, CultureInfo c) => string.Equals(value?.ToString(), p?.ToString());
    public object ConvertBack(object value, Type t, object p, CultureInfo c) => Binding.DoNothing;
}

public sealed class InverseBool : IValueConverter
{
    public object Convert(object value, Type t, object p, CultureInfo c) => value is not true;
    public object ConvertBack(object value, Type t, object p, CultureInfo c) => value is not true;
}

static class Brushes2
{
    public static Brush Get(string key) => (Brush)Application.Current.Resources[key];
}

/// <summary>Scan feedback colours. Parameter "soft" gives the background tint.</summary>
public sealed class ScanStatusBrush : IValueConverter
{
    public object Convert(object value, Type t, object p, CultureInfo c)
    {
        bool soft = p as string == "soft";
        return value switch
        {
            ScanStatus.Success => Brushes2.Get(soft ? "SuccessSoft" : "Success"),
            ScanStatus.Already => Brushes2.Get(soft ? "WarningSoft" : "Warning"),
            ScanStatus.Unknown => Brushes2.Get(soft ? "DangerSoft" : "Danger"),
            _ => Brushes2.Get(soft ? "AccentSoft" : "Accent"),
        };
    }
    public object ConvertBack(object value, Type t, object p, CultureInfo c) => throw new NotSupportedException();
}

public sealed class ScanStatusIcon : IValueConverter
{
    public object Convert(object value, Type t, object p, CultureInfo c) => value switch
    {
        ScanStatus.Success => "user-check",
        ScanStatus.Already => "repeat",
        ScanStatus.Unknown => "user-x",
        _ => "scan",
    };
    public object ConvertBack(object value, Type t, object p, CultureInfo c) => throw new NotSupportedException();
}

/// <summary>Warning level text → colour. Parameter "soft" gives the background tint.</summary>
public sealed class LevelBrush : IValueConverter
{
    public object Convert(object value, Type t, object p, CultureInfo c)
    {
        bool soft = p as string == "soft";
        string text = value is Core.WarningLevel l ? Core.WarningLevelExtensions.Arabic(l) : value as string ?? "";
        return text switch
        {
            "تنبيه" => soft ? new SolidColorBrush(Color.FromRgb(0xE0, 0xF2, 0xFE)) : new SolidColorBrush(Color.FromRgb(0x02, 0x84, 0xC7)),
            "انذار اول" => Brushes2.Get(soft ? "WarningSoft" : "Warning"),
            "انذار ثاني" => soft ? new SolidColorBrush(Color.FromRgb(0xFF, 0xED, 0xD5)) : new SolidColorBrush(Color.FromRgb(0xEA, 0x58, 0x0C)),
            "انذار نهائي" => Brushes2.Get(soft ? "DangerSoft" : "Danger"),
            "فصل" => soft ? new SolidColorBrush(Color.FromRgb(0x7F, 0x1D, 0x1D)) : Brushes.White,
            _ => Brushes.Transparent,
        };
    }
    public object ConvertBack(object value, Type t, object p, CultureInfo c) => throw new NotSupportedException();
}

/// <summary>✓ green, ✗ red.</summary>
public sealed class MarkBrush : IValueConverter
{
    public object Convert(object value, Type t, object p, CultureInfo c) => (value as string) switch
    {
        "✓" => Brushes2.Get("Success"),
        "✗" => Brushes2.Get("Danger"),
        _ => Brushes2.Get("TextMuted"),
    };
    public object ConvertBack(object value, Type t, object p, CultureInfo c) => throw new NotSupportedException();
}

/// <summary>DialogKind.Danger → red, else accent.</summary>
public sealed class DialogKindBrush : IValueConverter
{
    public object Convert(object value, Type t, object p, CultureInfo c)
    {
        bool soft = p as string == "soft";
        return value is Services.DialogKind.Danger ? Brushes2.Get(soft ? "DangerSoft" : "Danger") : Brushes2.Get(soft ? "AccentSoft" : "Accent");
    }
    public object ConvertBack(object value, Type t, object p, CultureInfo c) => throw new NotSupportedException();
}

/// <summary>Shift → "sun" / "moon".</summary>
public sealed class ShiftIcon : IValueConverter
{
    public object Convert(object value, Type t, object p, CultureInfo c) => value is SSA.Core.Shift.Evening ? "moon" : "sun";
    public object ConvertBack(object value, Type t, object p, CultureInfo c) => throw new NotSupportedException();
}

/// <summary>Shift colours: warm amber for morning, indigo for evening. Parameter: (none) text colour, "soft" background, "grad" tile gradient.</summary>
public sealed class ShiftBrush : IValueConverter
{
    static Brush Freeze(Brush b) { b.Freeze(); return b; }
    static LinearGradientBrush Grad(string a, string b) =>
        new((Color)ColorConverter.ConvertFromString(a), (Color)ColorConverter.ConvertFromString(b), new Point(0, 0), new Point(1, 1));
    static SolidColorBrush Solid(string a) => new((Color)ColorConverter.ConvertFromString(a));

    static readonly Brush MorningFg = Freeze(Solid("#C2610C")), MorningSoft = Freeze(Solid("#FFF3E0")), MorningGrad = Freeze(Grad("#FBBF24", "#F97316"));
    static readonly Brush EveningFg = Freeze(Solid("#4F46E5")), EveningSoft = Freeze(Solid("#ECEBFF")), EveningGrad = Freeze(Grad("#818CF8", "#4338CA"));

    public object Convert(object value, Type t, object p, CultureInfo c)
    {
        bool evening = value is SSA.Core.Shift.Evening;
        return (p as string) switch
        {
            "soft" => evening ? EveningSoft : MorningSoft,
            "grad" => evening ? EveningGrad : MorningGrad,
            _ => evening ? EveningFg : MorningFg,
        };
    }
    public object ConvertBack(object value, Type t, object p, CultureInfo c) => throw new NotSupportedException();
}
