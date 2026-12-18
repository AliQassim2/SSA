using Microsoft.Data.Sqlite;
using System;
using System.Data;
using System.Windows.Forms;

namespace Login
{
    /// <summary>
    /// SQLite data access. Every method takes SQL with positional placeholders
    /// (@p0, @p1, ...) and the matching values, so user input is never
    /// concatenated into SQL.
    /// </summary>
    static internal class DB_Functions
    {
        const string ConnectionString = "Data Source=SSA.db";

        static SqliteConnection Open()
        {
            var con = new SqliteConnection(ConnectionString);
            con.Open();
            return con;
        }

        static SqliteCommand Command(SqliteConnection con, string query, object[] args)
        {
            SqliteCommand cmd = con.CreateCommand();
            cmd.CommandText = query;
            for (int i = 0; i < args.Length; i++)
                cmd.Parameters.AddWithValue("@p" + i, args[i] ?? DBNull.Value);
            return cmd;
        }

        static public DataTable loadData(string query, params object[] args)
        {
            try
            {
                using (var con = Open())
                using (var cmd = Command(con, query, args))
                using (var dr = cmd.ExecuteReader())
                {
                    DataTable dt = new DataTable();
                    dt.Load(dr);
                    return dt;
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message);
                Environment.Exit(0);
                return null;
            }
        }

        static public bool checkDate(string query, params object[] args)
        {
            try
            {
                using (var con = Open())
                using (var cmd = Command(con, query, args))
                using (var dr = cmd.ExecuteReader())
                    return dr.Read();
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Error");
                return false;
            }
        }

        static public bool Excute(string query, params object[] args)
        {
            try
            {
                using (var con = Open())
                using (var cmd = Command(con, query, args))
                    cmd.ExecuteNonQuery();
                return true;
            }
            catch (SqliteException ex)
            {
                if (ex.SqliteErrorCode == 19)
                    MessageBox.Show("الادخال موجود سابقا يرجى تغيره ");
                else
                    MessageBox.Show(ex.Message, "Error");
                return false;
            }
        }

        static public string getDate(string query, params object[] args)
        {
            try
            {
                using (var con = Open())
                using (var cmd = Command(con, query, args))
                {
                    object result = cmd.ExecuteScalar();
                    return result == null || result is DBNull ? string.Empty : Convert.ToString(result);
                }
            }
            catch
            {
                return string.Empty;
            }
        }

        /// <summary>
        /// Creates the tables, view and default rows if SSA.db is new or empty.
        /// Safe to run on every start: existing data is left untouched.
        /// </summary>
        static public void EnsureSchema()
        {
            using (var con = Open())
            using (var cmd = con.CreateCommand())
            {
                cmd.CommandText = @"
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
CREATE VIEW IF NOT EXISTS studata AS
SELECT absences.id, absences.stuID, students.Name, students.cardNum,
       students.Note AS snote, absences.PA, absences.Note AS anote,
       absences.Date, students.Type
FROM absences JOIN students ON students.id = absences.stuID;
CREATE TABLE IF NOT EXISTS Alarms (a1 INTEGER, a2 INTEGER, a3 INTEGER, a4 INTEGER, a5 INTEGER);
INSERT INTO Alarms SELECT 3, 5, 7, 9, 11 WHERE NOT EXISTS (SELECT 1 FROM Alarms);
CREATE TABLE IF NOT EXISTS activate (userNum TEXT, Name TEXT, cpuID TEXT, active TEXT);
INSERT INTO activate SELECT '', '', '', '' WHERE NOT EXISTS (SELECT 1 FROM activate);
-- Older versions saved the date as 'dd-MM-yyyy  <day name>'; convert it to yyyy-MM-dd.
UPDATE absences
SET Date = substr(Date, 7, 4) || '-' || substr(Date, 4, 2) || '-' || substr(Date, 1, 2)
WHERE Date GLOB '[0-9][0-9]-[0-9][0-9]-[0-9][0-9][0-9][0-9]*';";
                cmd.ExecuteNonQuery();
            }
        }
    }

    static internal class FilterText
    {
        /// <summary>Escapes text for use inside a quoted DataView.RowFilter LIKE pattern.</summary>
        static public string Escape(string text)
        {
            var sb = new System.Text.StringBuilder(text.Length);
            foreach (char c in text)
            {
                if (c == '\'') sb.Append("''");
                else if (c == '*' || c == '%' || c == '[' || c == ']') sb.Append('[').Append(c).Append(']');
                else sb.Append(c);
            }
            return sb.ToString();
        }
    }
}
