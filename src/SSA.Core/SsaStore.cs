using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;

namespace SSA.Core;

/// <summary>All reads and writes the app needs. Every query is parameterised.</summary>
public sealed class SsaStore
{
    public Database Db { get; }

    public SsaStore(Database db) => Db = db;

    // ---------------- students ----------------

    public List<Student> Students(StudyGroup group) => Db.Query(
        "select id, Name, cardNum, ifnull(Note,''), Type from students where Type = @p0 order by Name",
        ReadStudent, (int)group);

    public Student? StudentById(long id) => Db.Query(
        "select id, Name, cardNum, ifnull(Note,''), Type from students where id = @p0", ReadStudent, id).FirstOrDefault();

    static Student ReadStudent(SqliteDataReader r) =>
        new(r.GetInt64(0), r.GetString(1), r.GetInt64(2), r.GetString(3), (StudyGroup)r.GetInt32(4));

    /// <summary>Adds a student. Throws <see cref="DuplicateCardException"/> if the card is already used in that group.</summary>
    public long AddStudent(string name, long card, string note, StudyGroup group)
    {
        try
        {
            using var con = Db.Open();
            using var cmd = Database.Command(con,
                "insert into students (Name, cardNum, Note, Type) values (@p0, @p1, @p2, @p3); select last_insert_rowid();",
                name.Trim(), card, note ?? "", (int)group);
            return (long)cmd.ExecuteScalar()!;
        }
        catch (SqliteException e) when (e.SqliteErrorCode == 19)
        {
            throw new DuplicateCardException(card);
        }
    }

    public void UpdateStudent(long id, string name, long card, string note)
    {
        try
        {
            Db.Execute("update students set Name = @p0, cardNum = @p1, Note = @p2 where id = @p3", name.Trim(), card, note ?? "", id);
        }
        catch (SqliteException e) when (e.SqliteErrorCode == 19)
        {
            throw new DuplicateCardException(card);
        }
    }

    public void DeleteStudent(long id) =>
        Db.Execute("delete from absences where stuID = @p0; delete from students where id = @p0", id);

    public void DeleteAllStudents(StudyGroup group) =>
        Db.Execute("delete from absences where stuID in (select id from students where Type = @p0); delete from students where Type = @p0", (int)group);

    // ---------------- attendance ----------------

    /// <summary>True if attendance was already saved for this day and group.</summary>
    public bool DayExists(string day, StudyGroup group) =>
        Db.Scalar("select 1 from studata where Date = @p0 and Type = @p1 limit 1", day, (int)group) != null;

    /// <summary>
    /// Every student of the group with their mark for the day: the saved mark if there is one,
    /// otherwise absent with an empty note.
    /// </summary>
    public List<AttendanceMark> LoadDay(string day, StudyGroup group) => Db.Query(
        """
        select s.id, s.Name, s.cardNum, ifnull(a.PA, 0), ifnull(a.Note, '')
        from students s left join absences a on a.stuID = s.id and a.Date = @p0
        where s.Type = @p1
        order by s.Name
        """,
        r => new AttendanceMark(r.GetInt64(0), r.GetString(1), r.GetInt64(2), r.GetInt64(3) != 0, r.GetString(4)),
        day, (int)group);

    /// <summary>Saves the marks for a day in one transaction, replacing anything saved before.</summary>
    public void SaveDay(string day, IEnumerable<AttendanceMark> marks)
    {
        using var con = Db.Open();
        using var tx = con.BeginTransaction();
        foreach (var m in marks)
        {
            using var cmd = Database.Command(con,
                "delete from absences where stuID = @p0 and Date = @p3; insert into absences (stuID, PA, Note, Date) values (@p0, @p1, @p2, @p3)",
                m.StudentId, m.Present ? 1 : 0, m.Note ?? "", day);
            cmd.Transaction = tx;
            cmd.ExecuteNonQuery();
        }
        tx.Commit();
    }

    /// <summary>Days with saved attendance for a group, newest first.</summary>
    public List<string> Days(StudyGroup group) =>
        Db.Query("select distinct Date from studata where Type = @p0 order by Date desc", r => r.GetString(0), (int)group);

    /// <summary>Saved marks of one day (only students that have a record).</summary>
    public List<AttendanceMark> SavedDay(string day, StudyGroup group) => Db.Query(
        "select stuID, Name, cardNum, PA, ifnull(anote,'') from studata where Date = @p0 and Type = @p1 order by Name",
        r => new AttendanceMark(r.GetInt64(0), r.GetString(1), r.GetInt64(2), r.GetInt64(3) != 0, r.GetString(4)),
        day, (int)group);

    public void DeleteDay(string day, StudyGroup group) =>
        Db.Execute("delete from absences where id in (select id from studata where Date = @p0 and Type = @p1)", day, (int)group);

    // ---------------- report ----------------

    public AttendanceReport Report(StudyGroup group)
    {
        var limits = GetThresholds();
        var dates = Db.Query("select distinct Date from studata where Type = @p0 order by Date", r => r.GetString(0), (int)group);
        var rows = new Dictionary<long, (string Name, long Card, Dictionary<string, bool> Marks)>();
        foreach (var (id, name, card, date, present) in Db.Query(
                     "select stuID, Name, cardNum, Date, PA from studata where Type = @p0 order by Name",
                     r => (r.GetInt64(0), r.GetString(1), r.GetInt64(2), r.GetString(3), r.GetInt64(4) != 0), (int)group))
        {
            if (!rows.TryGetValue(id, out var row))
                rows[id] = row = (name, card, new Dictionary<string, bool>());
            row.Marks[date] = present;
        }
        var list = rows.Select(kv =>
        {
            int absences = kv.Value.Marks.Values.Count(p => !p);
            return new ReportRow(kv.Key, kv.Value.Name, kv.Value.Card, kv.Value.Marks, absences, limits.LevelFor(absences));
        }).OrderBy(r => r.Name, StringComparer.CurrentCulture).ToList();
        return new AttendanceReport(group, dates, list);
    }

    // ---------------- settings ----------------

    public Thresholds GetThresholds() =>
        Db.Query("select a1, a2, a3, a4, a5 from Alarms limit 1",
            r => new Thresholds(r.GetInt32(0), r.GetInt32(1), r.GetInt32(2), r.GetInt32(3), r.GetInt32(4))).FirstOrDefault()
        ?? Thresholds.Default;

    public void SetThresholds(Thresholds t)
    {
        if (!t.IsValid) throw new ArgumentException("Thresholds must be increasing and at least 1.");
        Db.Execute("update Alarms set a1 = @p0, a2 = @p1, a3 = @p2, a4 = @p3, a5 = @p4",
            t.Notice, t.FirstWarning, t.SecondWarning, t.FinalWarning, t.Dismissal);
    }

    public Activation GetActivation() =>
        Db.Query("select ifnull(userNum,''), ifnull(Name,''), ifnull(cpuID,''), ifnull(active,'') from activate limit 1",
            r => new Activation(r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3))).First();

    public void SetActivation(Activation a) =>
        Db.Execute("update activate set userNum = @p0, Name = @p1, cpuID = @p2, active = @p3", a.UserNumber, a.Name, a.CpuId, a.Key);
}

public sealed class DuplicateCardException(long card) : Exception($"Card {card} is already registered in this group.")
{
    public long Card { get; } = card;
}

/// <summary>Per-machine activation, compatible with keys issued for the v4 app.</summary>
public sealed record Activation(string UserNumber, string Name, string CpuId, string Key)
{
    public static string ComputeKey(string userNumber, string name, string cpuId)
    {
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(userNumber + name + cpuId + "SSA"));
        return Convert.ToHexString(hash).ToLowerInvariant()[..20];
    }

    /// <summary>Valid only on the machine whose CPU id it was issued for.</summary>
    public bool IsValidOn(string machineCpuId) =>
        Key.Length > 0 && CpuId == machineCpuId && ComputeKey(UserNumber, Name, CpuId) == Key;
}
