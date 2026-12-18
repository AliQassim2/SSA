namespace SSA.Core;

/// <summary>The two separate student lists (the "Type" column in the database).</summary>
public enum StudyGroup
{
    Evening = 0,   // مسائي
    Morning = 1,   // صباحي
}

public static class StudyGroupExtensions
{
    public static string Arabic(this StudyGroup g) => g == StudyGroup.Morning ? "صباحي" : "مسائي";
}

public sealed record Student(long Id, string Name, long CardNumber, string Note, StudyGroup Group);

/// <summary>One student's mark for one day.</summary>
public sealed record AttendanceMark(long StudentId, string Name, long CardNumber, bool Present, string Note);

/// <summary>Warning levels, in increasing order of absences.</summary>
public enum WarningLevel
{
    None,
    Notice,         // تنبيه
    FirstWarning,   // انذار اول
    SecondWarning,  // انذار ثاني
    FinalWarning,   // انذار نهائي
    Dismissal,      // فصل
}

public static class WarningLevelExtensions
{
    public static string Arabic(this WarningLevel l) => l switch
    {
        WarningLevel.Notice => "تنبيه",
        WarningLevel.FirstWarning => "انذار اول",
        WarningLevel.SecondWarning => "انذار ثاني",
        WarningLevel.FinalWarning => "انذار نهائي",
        WarningLevel.Dismissal => "فصل",
        _ => "",
    };
}

/// <summary>Absence counts at which each warning level starts. Must be strictly increasing.</summary>
public sealed record Thresholds(int Notice, int FirstWarning, int SecondWarning, int FinalWarning, int Dismissal)
{
    public static readonly Thresholds Default = new(3, 5, 7, 9, 11);

    public bool IsValid =>
        Notice >= 1 && Notice < FirstWarning && FirstWarning < SecondWarning &&
        SecondWarning < FinalWarning && FinalWarning < Dismissal;

    public WarningLevel LevelFor(int absences) =>
        absences >= Dismissal ? WarningLevel.Dismissal :
        absences >= FinalWarning ? WarningLevel.FinalWarning :
        absences >= SecondWarning ? WarningLevel.SecondWarning :
        absences >= FirstWarning ? WarningLevel.FirstWarning :
        absences >= Notice ? WarningLevel.Notice : WarningLevel.None;
}

public sealed record ReportRow(long StudentId, string Name, long CardNumber, IReadOnlyDictionary<string, bool> Marks, int Absences, WarningLevel Level);

public sealed record AttendanceReport(StudyGroup Group, IReadOnlyList<string> Dates, IReadOnlyList<ReportRow> Rows);
