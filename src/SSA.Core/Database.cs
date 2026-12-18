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
            CREATE TABLE IF NOT EXISTS activate (userNum TEXT, Name TEXT, cpuID TEXT, active TEXT);
            INSERT INTO activate SELECT '', '', '', '' WHERE NOT EXISTS (SELECT 1 FROM activate);
            -- v4 saved dates as 'dd-MM-yyyy  <day name>'; convert them to yyyy-MM-dd.
            UPDATE absences
            SET Date = substr(Date, 7, 4) || '-' || substr(Date, 4, 2) || '-' || substr(Date, 1, 2)
            WHERE Date GLOB '[0-9][0-9]-[0-9][0-9]-[0-9][0-9][0-9][0-9]*';
            -- orphaned records of deleted students
            DELETE FROM absences WHERE stuID NOT IN (SELECT id FROM students);
            """;
        cmd.ExecuteNonQuery();
    }
}
