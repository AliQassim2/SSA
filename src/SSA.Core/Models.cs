namespace SSA.Core;

/// <summary>Morning or evening study (stored as 1 / 0, as in the "Type" column of v4).</summary>
public enum Shift
{
    Evening = 0,   // مسائي
    Morning = 1,   // صباحي
}

public static class ShiftExtensions
{
    public static string Arabic(this Shift s) => s == Shift.Morning ? "صباحي" : "مسائي";
}

/// <summary>Stages (المرحلة) 1 to 6. Stage 0 means the group has no stage.</summary>
public static class Stages
{
    public const int Max = 6;
    static readonly string[] Names = ["", "الأولى", "الثانية", "الثالثة", "الرابعة", "الخامسة", "السادسة"];

    /// <summary>"المرحلة الأولى", or "" for stage 0.</summary>
    public static string Arabic(int stage) => stage >= 1 && stage <= Max ? "المرحلة " + Names[stage] : "";
}

/// <summary>
/// A class list: the students of one shift, stage and group, e.g. صباحي · المرحلة الأولى · مجموعة 1.
/// Students, attendance days and reports all belong to one group.
/// </summary>
public sealed record ClassGroup(long Id, Shift Shift, int Stage, string Name, int StudentCount = 0)
{
    public string StageText => Stages.Arabic(Stage);

    /// <summary>"المرحلة الأولى · مجموعة 1", or just the name when there is no stage.</summary>
    public string Title => Stage == 0 ? Name : StageText + " · " + Name;

    /// <summary>"صباحي · المرحلة الأولى", or just the shift when there is no stage.</summary>
    public string Subtitle => Stage == 0 ? Shift.Arabic() : Shift.Arabic() + " · " + StageText;

    /// <summary>"صباحي · المرحلة الأولى · مجموعة 1".</summary>
    public string FullName => Shift.Arabic() + " · " + Title;

    public override string ToString() => FullName;
}

public sealed record Student(long Id, string Name, long CardNumber, string Note, long GroupId);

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

public sealed record AttendanceReport(ClassGroup Group, IReadOnlyList<string> Dates, IReadOnlyList<ReportRow> Rows);
