using System.Globalization;

namespace SSA.Core;

/// <summary>Attendance days are stored as yyyy-MM-dd text.</summary>
public static class Dates
{
    public static string ToKey(DateTime day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static DateTime FromKey(string key) => DateTime.ParseExact(key, "yyyy-MM-dd", CultureInfo.InvariantCulture);

    static readonly CultureInfo Arabic = CreateArabic();

    static CultureInfo CreateArabic()
    {
        var c = (CultureInfo)CultureInfo.GetCultureInfo("ar-IQ").Clone();
        c.DateTimeFormat.Calendar = new GregorianCalendar(); // avoid Hijri on some systems
        return c;
    }

    /// <summary>For display, e.g. "السبت 19-12-2026".</summary>
    public static string Display(string key)
    {
        var d = FromKey(key);
        return d.ToString("dddd", Arabic) + "  " + d.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture);
    }
}
