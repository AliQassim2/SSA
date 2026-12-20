using Microsoft.Data.Sqlite;

namespace SSA.Core;

/// <summary>
/// Opens the SQLite database and keeps its schema up to date. The file format is
/// the same one the WinForms version (v4) used, so existing SSA.db files keep working.
/// </summary>
public sealed class Database
{
    public string FilePath { get; }
    readonly string connectionString;

    public Database(string filePath)
    {
        FilePath = Path.GetFullPath(filePath);
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        connectionString = new SqliteConnectionStringBuilder { DataSource = FilePath }.ToString();
        EnsureSchema();
    }

    /// <summary>
    /// SSA.db next to the program if one is already there (older installs),
    /// otherwise %LOCALAPPDATA%\SSA\SSA.db, which is always writable.
    /// </summary>
    public static string DefaultPath()
    {
        string local = Path.Combine(AppContext.BaseDirectory, "SSA.db");
        if (File.Exists(local)) return local;
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SSA", "SSA.db");
    }

    public SqliteConnection Open()
    {
        var con = new SqliteConnection(connectionString);
        con.Open();
        return con;
    }

    public static SqliteCommand Command(SqliteConnection con, string sql, params object?[] args)
    {
        var cmd = con.CreateCommand();
        cmd.CommandText = sql;
        for (int i = 0; i < args.Length; i++)
            cmd.Parameters.AddWithValue("@p" + i, args[i] ?? DBNull.Value);
        return cmd;
    }

    public int Execute(string sql, params object?[] args)
    {
        using var con = Open();
        using var cmd = Command(con, sql, args);
        return cmd.ExecuteNonQuery();
    }

    public object? Scalar(string sql, params object?[] args)
    {
        using var con = Open();
        using var cmd = Command(con, sql, args);
        var v = cmd.ExecuteScalar();
        return v is DBNull ? null : v;
    }

    public List<T> Query<T>(string sql, Func<SqliteDataReader, T> map, params object?[] args)
    {
        using var con = Open();
        using var cmd = Command(con, sql, args);
        using var r = cmd.ExecuteReader();
        var list = new List<T>();
        while (r.Read()) list.Add(map(r));
        return list;
    }

    void EnsureSchema()
    {
        using var con = Open();
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS students (
              id      INTEGER PRIMARY KEY AUTOINCREMENT,
              Name    TEXT    NOT NULL,
              cardNum INTEGER NOT NULL,
              Note    TEXT,
              Type    INTEGER NOT NULL,
              UNIQUE (cardNum, Type)
            );
            CREATE TABLE IF NOT EXISTS absences (
              id    INTEGER PRIMARY KEY AUTOINCREMENT,
              stuID INTEGER NOT NULL REFERENCES students(id) ON DELETE CASCADE,
              PA    INTEGER NOT NULL,
              Note  TEXT,
              Date  TEXT    NOT NULL
            );
            CREATE INDEX IF NOT EXISTS ix_absences_date ON absences(Date);
            CREATE INDEX IF NOT EXISTS ix_absences_student ON absences(stuID);
            CREATE VIEW IF NOT EXISTS studata AS
            SELECT absences.id, absences.stuID, students.Name, students.cardNum,
                   students.Note AS snote, absences.PA, absences.Note AS anote,
                   absences.Date, students.Type
            FROM absences JOIN students ON students.id = absences.stuID;
            CREATE TABLE IF NOT EXISTS Alarms (a1 INTEGER, a2 INTEGER, a3 INTEGER, a4 INTEGER, a5 INTEGER);
            INSERT INTO Alarms SELECT 3, 5, 7, 9, 11 WHERE NOT EXISTS (SELECT 1 FROM Alarms);
            -- v4 saved dates as 'dd-MM-yyyy  <day name>'; convert them to yyyy-MM-dd.
            UPDATE absences
            SET Date = substr(Date, 7, 4) || '-' || substr(Date, 4, 2) || '-' || substr(Date, 1, 2)
            WHERE Date GLOB '[0-9][0-9]-[0-9][0-9]-[0-9][0-9][0-9][0-9]*';
            -- orphaned records of deleted students
            DELETE FROM absences WHERE stuID NOT IN (SELECT id FROM students);
            """;
        cmd.ExecuteNonQuery();

        if (Version(con) < 1) MigrateToGroups(con);
    }

    /// <summary>Schema version, kept in SQLite's user_version: 0 = v4 / v5.0, 1 = groups (v5.1).</summary>
    public const int SchemaVersion = 1;

    static long Version(SqliteConnection con)
    {
        using var cmd = Command(con, "PRAGMA user_version");
        return (long)cmd.ExecuteScalar()!;
    }

    /// <summary>
    /// v5.1: students belong to a group (shift + stage + name) instead of only a shift.
    /// The existing morning and evening lists become "مجموعة 1" of each shift, so nothing is lost.
    /// A copy of the old file is kept next to it first.
    /// </summary>
    void MigrateToGroups(SqliteConnection con)
    {
        using (var count = Command(con, "select (select count(*) from students) + (select count(*) from absences)"))
        {
            if ((long)count.ExecuteScalar()! > 0)
            {
                string backup = Path.Combine(Path.GetDirectoryName(FilePath)!,
                    Path.GetFileNameWithoutExtension(FilePath) + "-before-groups-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".db");
                using var dst = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = backup }.ToString());
                dst.Open();
                con.BackupDatabase(dst);
                dst.Close();
                SqliteConnection.ClearPool(dst);
            }
        }

        // Rebuilding the students table must not cascade into absences.
        using (var off = Command(con, "PRAGMA foreign_keys = OFF")) off.ExecuteNonQuery();
        try
        {
            using var tx = con.BeginTransaction();
            using var cmd = Command(con, """
                CREATE TABLE groups (
                  id    INTEGER PRIMARY KEY AUTOINCREMENT,
                  Shift INTEGER NOT NULL,
                  Stage INTEGER NOT NULL DEFAULT 0,
                  Name  TEXT    NOT NULL,
                  UNIQUE (Shift, Stage, Name)
                );
                INSERT INTO groups (Shift, Stage, Name) VALUES (1, 0, 'مجموعة 1'), (0, 0, 'مجموعة 1');
                CREATE TABLE students_v1 (
                  id      INTEGER PRIMARY KEY AUTOINCREMENT,
                  Name    TEXT    NOT NULL,
                  cardNum INTEGER NOT NULL,
                  Note    TEXT,
                  GroupId INTEGER NOT NULL REFERENCES groups(id),
                  UNIQUE (cardNum, GroupId)
                );
                INSERT INTO students_v1 (id, Name, cardNum, Note, GroupId)
                SELECT s.id, s.Name, s.cardNum, s.Note, g.id
                FROM students s JOIN groups g ON g.Shift = (CASE WHEN s.Type = 1 THEN 1 ELSE 0 END);
                DROP VIEW IF EXISTS studata;
                DROP TABLE students;
                ALTER TABLE students_v1 RENAME TO students;
                CREATE INDEX ix_students_group ON students(GroupId);
                CREATE VIEW studata AS
                SELECT absences.id, absences.stuID, students.Name, students.cardNum,
                       students.Note AS snote, absences.PA, absences.Note AS anote,
                       absences.Date, students.GroupId, groups.Shift AS Type
                FROM absences
                JOIN students ON students.id = absences.stuID
                JOIN groups ON groups.id = students.GroupId;
                CREATE TABLE IF NOT EXISTS settings (Key TEXT PRIMARY KEY, Value TEXT);
                PRAGMA user_version = 1;
                """);
            cmd.Transaction = tx;
            cmd.ExecuteNonQuery();
            tx.Commit();
        }
        finally
        {
            using var on = Command(con, "PRAGMA foreign_keys = ON");
            on.ExecuteNonQuery();
        }
    }
}
