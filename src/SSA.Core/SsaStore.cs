using Microsoft.Data.Sqlite;

namespace SSA.Core;

/// <summary>All reads and writes the app needs. Every query is parameterised.</summary>
public sealed class SsaStore
{
    public Database Db { get; }

    public SsaStore(Database db) => Db = db;

    // ---------------- groups ----------------

    /// <summary>Every group with its number of students, morning first, then by stage and name.</summary>
    public List<ClassGroup> Groups() => Db.Query(
        """
        select g.id, g.Shift, g.Stage, g.Name, (select count(*) from students s where s.GroupId = g.id)
        from groups g
        order by g.Shift desc, case when g.Stage = 0 then 99 else g.Stage end, g.Name
        """,
        r => new ClassGroup(r.GetInt64(0), (Shift)r.GetInt32(1), r.GetInt32(2), r.GetString(3), r.GetInt32(4)));

    public ClassGroup? GroupById(long id) => Groups().FirstOrDefault(g => g.Id == id);

    /// <summary>Adds a group. Throws <see cref="DuplicateGroupException"/> if the same shift, stage and name exists.</summary>
    public long AddGroup(Shift shift, int stage, string name)
    {
        name = CheckGroup(stage, name);
        try
        {
            using var con = Db.Open();
            using var cmd = Database.Command(con,
                "insert into groups (Shift, Stage, Name) values (@p0, @p1, @p2); select last_insert_rowid();", (int)shift, stage, name);
            return (long)cmd.ExecuteScalar()!;
        }
        catch (SqliteException e) when (e.SqliteErrorCode == 19)
        {
            throw new DuplicateGroupException();
        }
    }

    /// <summary>Renames a group or moves it to another shift or stage. Its students and records stay with it.</summary>
    public void UpdateGroup(long id, Shift shift, int stage, string name)
    {
        name = CheckGroup(stage, name);
        try
        {
            Db.Execute("update groups set Shift = @p0, Stage = @p1, Name = @p2 where id = @p3", (int)shift, stage, name, id);
        }
        catch (SqliteException e) when (e.SqliteErrorCode == 19)
        {
            throw new DuplicateGroupException();
        }
    }

    /// <summary>Deletes a group with its students and all their attendance records.</summary>
    public void DeleteGroup(long id) => Db.Execute(
        """
        delete from absences where stuID in (select id from students where GroupId = @p0);
        delete from students where GroupId = @p0;
        delete from groups where id = @p0;
        """, id);

    static string CheckGroup(int stage, string name)
    {
        if (stage < 0 || stage > Stages.Max) throw new ArgumentOutOfRangeException(nameof(stage));
        name = (name ?? "").Trim();
        if (name.Length == 0) throw new ArgumentException("Group name is empty.", nameof(name));
        return name;
    }

    /// <summary>A free name for a new group of that shift and stage: مجموعة 1, مجموعة 2, ...</summary>
    public string NextGroupName(Shift shift, int stage)
    {
        var used = Groups().Where(g => g.Shift == shift && g.Stage == stage).Select(g => g.Name).ToHashSet();
        int n = 1;
        while (used.Contains("مجموعة " + n)) n++;
        return "مجموعة " + n;
    }

    // ---------------- students ----------------

    public List<Student> Students(long groupId) => Db.Query(
        "select id, Name, cardNum, ifnull(Note,''), GroupId from students where GroupId = @p0 order by Name",
        ReadStudent, groupId);

    public Student? StudentById(long id) => Db.Query(
        "select id, Name, cardNum, ifnull(Note,''), GroupId from students where id = @p0", ReadStudent, id).FirstOrDefault();

    static Student ReadStudent(SqliteDataReader r) =>
        new(r.GetInt64(0), r.GetString(1), r.GetInt64(2), r.GetString(3), r.GetInt64(4));

    /// <summary>Adds a student. Throws <see cref="DuplicateCardException"/> if the card is already used in that group.</summary>
    public long AddStudent(string name, long card, string note, long groupId)
    {
        try
        {
            using var con = Db.Open();
            using var cmd = Database.Command(con,
                "insert into students (Name, cardNum, Note, GroupId) values (@p0, @p1, @p2, @p3); select last_insert_rowid();",
                name.Trim(), card, note ?? "", groupId);
            return (long)cmd.ExecuteScalar()!;
        }
        catch (SqliteException e) when (e.SqliteErrorCode == 19)
        {
            throw new DuplicateCardException(card);
        }
    }

    /// <summary>Updates a student; pass another group id to move the student (with their records) there.</summary>
    public void UpdateStudent(long id, string name, long card, string note, long? groupId = null)
    {
        try
        {
            Db.Execute("update students set Name = @p0, cardNum = @p1, Note = @p2, GroupId = ifnull(@p4, GroupId) where id = @p3",
                name.Trim(), card, note ?? "", id, groupId);
        }
        catch (SqliteException e) when (e.SqliteErrorCode == 19)
        {
            throw new DuplicateCardException(card);
        }
    }

    public void DeleteStudent(long id) =>
        Db.Execute("delete from absences where stuID = @p0; delete from students where id = @p0", id);

    public void DeleteAllStudents(long groupId) =>
        Db.Execute("delete from absences where stuID in (select id from students where GroupId = @p0); delete from students where GroupId = @p0", groupId);

    // ---------------- attendance ----------------

    /// <summary>True if attendance was already saved for this day and group.</summary>
    public bool DayExists(string day, long groupId) =>
        Db.Scalar("select 1 from studata where Date = @p0 and GroupId = @p1 limit 1", day, groupId) != null;

    /// <summary>
    /// Every student of the group with their mark for the day: the saved mark if there is one,
    /// otherwise absent with an empty note.
    /// </summary>
    public List<AttendanceMark> LoadDay(string day, long groupId) => Db.Query(
        """
        select s.id, s.Name, s.cardNum, ifnull(a.PA, 0), ifnull(a.Note, '')
        from students s left join absences a on a.stuID = s.id and a.Date = @p0
        where s.GroupId = @p1
        order by s.Name
        """,
        r => new AttendanceMark(r.GetInt64(0), r.GetString(1), r.GetInt64(2), r.GetInt64(3) != 0, r.GetString(4)),
        day, groupId);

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
    public List<string> Days(long groupId) =>
        Db.Query("select distinct Date from studata where GroupId = @p0 order by Date desc", r => r.GetString(0), groupId);

    /// <summary>Saved marks of one day (only students that have a record).</summary>
    public List<AttendanceMark> SavedDay(string day, long groupId) => Db.Query(
        "select stuID, Name, cardNum, PA, ifnull(anote,'') from studata where Date = @p0 and GroupId = @p1 order by Name",
        r => new AttendanceMark(r.GetInt64(0), r.GetString(1), r.GetInt64(2), r.GetInt64(3) != 0, r.GetString(4)),
        day, groupId);

    public void DeleteDay(string day, long groupId) =>
        Db.Execute("delete from absences where id in (select id from studata where Date = @p0 and GroupId = @p1)", day, groupId);

    // ---------------- report ----------------

    public AttendanceReport Report(ClassGroup group)
    {
        var limits = GetThresholds();
        var dates = Db.Query("select distinct Date from studata where GroupId = @p0 order by Date", r => r.GetString(0), group.Id);
        var rows = new Dictionary<long, (string Name, long Card, Dictionary<string, bool> Marks)>();
        foreach (var (id, name, card, date, present) in Db.Query(
                     "select stuID, Name, cardNum, Date, PA from studata where GroupId = @p0 order by Name",
                     r => (r.GetInt64(0), r.GetString(1), r.GetInt64(2), r.GetString(3), r.GetInt64(4) != 0), group.Id))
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

    /// <summary>A small key/value store for app preferences (e.g. the last opened group).</summary>
    public string? GetSetting(string key) => Db.Scalar("select Value from settings where Key = @p0", key) as string;

    public void SetSetting(string key, string? value) =>
        Db.Execute("insert into settings (Key, Value) values (@p0, @p1) on conflict(Key) do update set Value = excluded.Value", key, value);
}

public sealed class DuplicateCardException(long card) : Exception($"Card {card} is already registered in this group.")
{
    public long Card { get; } = card;
}

public sealed class DuplicateGroupException() : Exception("A group with the same shift, stage and name already exists.");
