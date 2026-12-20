using ClosedXML.Excel;
using Microsoft.Data.Sqlite;
using SSA.Core;
using Xunit;

namespace SSA.Core.Tests;

public sealed class StoreTests : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), "ssa-tests-" + Guid.NewGuid().ToString("N"));
    readonly SsaStore store;
    readonly ExcelService excel;
    readonly ClassGroup morning, evening;
    const string Today = "2026-12-19", Yesterday = "2026-12-18";

    public StoreTests()
    {
        store = new SsaStore(new Database(Path.Combine(dir, "SSA.db")));
        excel = new ExcelService(store);
        morning = store.Groups().Single(g => g.Shift == Shift.Morning);
        evening = store.Groups().Single(g => g.Shift == Shift.Evening);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(dir, true); } catch { }
    }

    long Add(string name, long card, ClassGroup? g = null) => store.AddStudent(name, card, "", (g ?? morning).Id);

    [Fact]
    public void Schema_is_created_with_defaults_and_is_idempotent()
    {
        _ = new Database(store.Db.FilePath); // second open must not duplicate rows
        Assert.Equal(1L, store.Db.Scalar("select count(*) from Alarms"));
        Assert.Equal(Thresholds.Default, store.GetThresholds());
        Assert.Equal((long)Database.SchemaVersion, store.Db.Scalar("PRAGMA user_version"));
        Assert.Equal(2, store.Groups().Count);
        Assert.Equal("صباحي · مجموعة 1", morning.FullName);
    }

    [Fact]
    public void Old_v4_dates_are_migrated_and_orphans_removed()
    {
        long id = Add("قديم", 9001);
        store.Db.Execute("insert into absences(stuID,PA,Note,Date) values(@p0,0,'','05-02-2024  Monday')", id);
        store.Db.Execute("PRAGMA foreign_keys = OFF; insert into absences(stuID,PA,Note,Date) values(999,0,'','2024-02-05')"); // as v4 left them
        _ = new Database(store.Db.FilePath);
        Assert.Equal("2024-02-05", store.Db.Scalar("select Date from absences where stuID=@p0", id));
        Assert.Equal(0L, store.Db.Scalar("select count(*) from absences where stuID=999"));
    }

    [Fact]
    public void A_v4_database_moves_each_shift_into_a_group_and_keeps_a_backup()
    {
        string old = Path.Combine(dir, "old", "SSA.db");
        Directory.CreateDirectory(Path.GetDirectoryName(old)!);
        using (var con = new SqliteConnection("Data Source=" + old))
        {
            con.Open();
            using var cmd = con.CreateCommand();
            cmd.CommandText = """
                CREATE TABLE students (id INTEGER PRIMARY KEY AUTOINCREMENT, Name TEXT NOT NULL, cardNum INTEGER NOT NULL, Note TEXT, Type INTEGER NOT NULL, UNIQUE (cardNum, Type));
                CREATE TABLE absences (id INTEGER PRIMARY KEY AUTOINCREMENT, stuID INTEGER NOT NULL REFERENCES students(id) ON DELETE CASCADE, PA INTEGER NOT NULL, Note TEXT, Date TEXT NOT NULL);
                CREATE VIEW studata AS SELECT absences.id, absences.stuID, students.Name, students.cardNum, students.Note AS snote, absences.PA, absences.Note AS anote, absences.Date, students.Type FROM absences JOIN students ON students.id = absences.stuID;
                INSERT INTO students VALUES (1, 'صباحي أ', 500, 'x', 1), (2, 'مسائي ب', 500, '', 0);
                INSERT INTO absences (stuID, PA, Note, Date) VALUES (1, 1, '', '19-12-2026  Saturday'), (2, 0, 'مريض', '2026-12-19');
                """;
            cmd.ExecuteNonQuery();
        }
        SqliteConnection.ClearAllPools();

        var s = new SsaStore(new Database(old));
        var groups = s.Groups();
        var m = groups.Single(g => g.Shift == Shift.Morning);
        var e = groups.Single(g => g.Shift == Shift.Evening);
        Assert.Equal(1, m.StudentCount);
        Assert.Equal(1, e.StudentCount);
        Assert.Equal("صباحي أ", s.Students(m.Id).Single().Name);
        Assert.True(s.LoadDay(Today, m.Id).Single().Present);
        Assert.Equal("مريض", s.SavedDay(Today, e.Id).Single().Note);
        Assert.Equal(2L, s.Db.Scalar("select count(*) from absences"));
        Assert.Single(Directory.GetFiles(Path.GetDirectoryName(old)!, "SSA-before-groups-*.db"));

        // a student can be added after migration with a new id
        Assert.True(s.AddStudent("جديد", 501, "", m.Id) > 2);
    }

    [Fact]
    public void Groups_can_be_added_renamed_and_deleted_with_their_students()
    {
        long g = store.AddGroup(Shift.Morning, 1, "مجموعة 1");
        Assert.Throws<DuplicateGroupException>(() => store.AddGroup(Shift.Morning, 1, " مجموعة 1 "));
        store.AddGroup(Shift.Evening, 1, "مجموعة 1"); // same name in the other shift is fine
        Assert.Equal("مجموعة 2", store.NextGroupName(Shift.Morning, 1));

        var group = store.GroupById(g)!;
        Assert.Equal("صباحي · المرحلة الأولى · مجموعة 1", group.FullName);
        long a = Add("علي", 1, group);
        store.SaveDay(Today, store.LoadDay(Today, g));
        Assert.Equal(1, store.GroupById(g)!.StudentCount);

        store.UpdateGroup(g, Shift.Morning, 2, "مجموعة A");
        Assert.Equal("المرحلة الثانية · مجموعة A", store.GroupById(g)!.Title);
        Assert.Single(store.Students(g));

        store.DeleteGroup(g);
        Assert.Null(store.GroupById(g));
        Assert.Null(store.StudentById(a));
        Assert.Equal(0L, store.Db.Scalar("select count(*) from absences"));
    }

    [Fact]
    public void Groups_are_ordered_morning_first_then_by_stage()
    {
        store.AddGroup(Shift.Morning, 3, "مجموعة 1");
        store.AddGroup(Shift.Morning, 1, "مجموعة 2");
        store.AddGroup(Shift.Morning, 1, "مجموعة 1");
        var titles = store.Groups().Select(g => g.FullName).ToList();
        Assert.Equal(
        [
            "صباحي · المرحلة الأولى · مجموعة 1", "صباحي · المرحلة الأولى · مجموعة 2", "صباحي · المرحلة الثالثة · مجموعة 1",
            "صباحي · مجموعة 1", "مسائي · مجموعة 1",
        ], titles);
    }

    [Fact]
    public void A_student_can_move_to_another_group_with_their_records()
    {
        long a = Add("علي", 1);
        store.SaveDay(Today, store.LoadDay(Today, morning.Id));
        store.UpdateStudent(a, "علي", 1, "", evening.Id);
        Assert.Empty(store.Students(morning.Id));
        Assert.Single(store.SavedDay(Today, evening.Id));
    }

    [Fact]
    public void Settings_round_trip()
    {
        Assert.Null(store.GetSetting("x"));
        store.SetSetting("x", "1");
        store.SetSetting("x", "2");
        Assert.Equal("2", store.GetSetting("x"));
    }

    [Fact]
    public void Text_with_quotes_is_stored_safely()
    {
        string evil = "O'Brien'); DROP TABLE students;--";
        long id = store.AddStudent(evil, 1, "note's", morning.Id);
        Assert.Equal(evil, store.StudentById(id)!.Name);
        Assert.Equal("note's", store.StudentById(id)!.Note);
    }

    [Fact]
    public void Duplicate_card_in_same_group_is_refused_but_allowed_in_other_group()
    {
        Add("أ", 100);
        Assert.Throws<DuplicateCardException>(() => Add("ب", 100));
        Add("ب", 100, evening);
        long id = Add("ج", 101);
        Assert.Throws<DuplicateCardException>(() => store.UpdateStudent(id, "ج", 100, ""));
    }

    [Fact]
    public void LoadDay_lists_every_student_and_merges_saved_marks()
    {
        long a = Add("علي", 1001), b = Add("زينب", 1002);
        Add("مسائي", 2001, evening);
        var day = store.LoadDay(Today, morning.Id);
        Assert.Equal(2, day.Count);
        Assert.All(day, m => Assert.False(m.Present));
        Assert.False(store.DayExists(Today, morning.Id));

        store.SaveDay(Today, day.Select(m => m with { Present = m.StudentId == a, Note = m.StudentId == b ? "مريض's" : "" }));
        Assert.True(store.DayExists(Today, morning.Id));

        long c = Add("جديد", 1003); // added after the day was saved
        day = store.LoadDay(Today, morning.Id);
        Assert.Equal(3, day.Count);
        Assert.True(day.Single(m => m.StudentId == a).Present);
        Assert.Equal("مريض's", day.Single(m => m.StudentId == b).Note);
        Assert.False(day.Single(m => m.StudentId == c).Present);
    }

    [Fact]
    public void Saving_twice_replaces_and_saving_after_delete_restores()
    {
        long a = Add("علي", 1001);
        store.SaveDay(Today, store.LoadDay(Today, morning.Id));
        store.SaveDay(Today, store.LoadDay(Today, morning.Id).Select(m => m with { Present = true }));
        Assert.Equal(1L, store.Db.Scalar("select count(*) from absences"));
        Assert.Equal(1L, store.Db.Scalar("select PA from absences where stuID=@p0", a));

        store.DeleteDay(Today, morning.Id);
        Assert.False(store.DayExists(Today, morning.Id));
        store.SaveDay(Today, store.LoadDay(Today, morning.Id));
        Assert.True(store.DayExists(Today, morning.Id));
    }

    [Fact]
    public void DeleteDay_only_touches_that_group()
    {
        Add("صباحي", 1); Add("مسائي", 2, evening);
        store.SaveDay(Today, store.LoadDay(Today, morning.Id));
        store.SaveDay(Today, store.LoadDay(Today, evening.Id));
        store.DeleteDay(Today, morning.Id);
        Assert.False(store.DayExists(Today, morning.Id));
        Assert.True(store.DayExists(Today, evening.Id));
    }

    [Fact]
    public void Days_are_newest_first()
    {
        Add("علي", 1);
        store.SaveDay(Yesterday, store.LoadDay(Yesterday, morning.Id));
        store.SaveDay(Today, store.LoadDay(Today, morning.Id));
        Assert.Equal(new[] { Today, Yesterday }, store.Days(morning.Id));
    }

    [Fact]
    public void Deleting_a_student_removes_their_records()
    {
        long a = Add("علي", 1);
        store.SaveDay(Today, store.LoadDay(Today, morning.Id));
        store.DeleteStudent(a);
        Assert.Equal(0L, store.Db.Scalar("select count(*) from absences"));
    }

    [Fact]
    public void Report_counts_absences_orders_dates_and_assigns_levels()
    {
        long a = Add("علي", 1001), b = Add("زينب", 1002);
        store.SetThresholds(new Thresholds(1, 2, 3, 4, 5));
        store.SaveDay(Yesterday, store.LoadDay(Yesterday, morning.Id)); // both absent
        store.SaveDay(Today, store.LoadDay(Today, morning.Id).Select(m => m with { Present = m.StudentId == a }));

        var report = store.Report(morning);
        Assert.Equal(new[] { Yesterday, Today }, report.Dates);
        var ali = report.Rows.Single(r => r.StudentId == a);
        var zainab = report.Rows.Single(r => r.StudentId == b);
        Assert.True(ali.Marks[Today]);
        Assert.False(ali.Marks[Yesterday]);
        Assert.Equal(1, ali.Absences);
        Assert.Equal(WarningLevel.Notice, ali.Level);
        Assert.Equal(2, zainab.Absences);
        Assert.Equal(WarningLevel.FirstWarning, zainab.Level);
    }

    [Theory]
    [InlineData(2, WarningLevel.None)]
    [InlineData(3, WarningLevel.Notice)]
    [InlineData(6, WarningLevel.FirstWarning)]
    [InlineData(7, WarningLevel.SecondWarning)]
    [InlineData(10, WarningLevel.FinalWarning)]
    [InlineData(11, WarningLevel.Dismissal)]
    public void Default_thresholds_map_to_levels(int absences, WarningLevel expected) =>
        Assert.Equal(expected, Thresholds.Default.LevelFor(absences));

    [Fact]
    public void Invalid_thresholds_are_refused()
    {
        Assert.Throws<ArgumentException>(() => store.SetThresholds(new Thresholds(3, 3, 5, 6, 7)));
        store.SetThresholds(new Thresholds(2, 4, 6, 8, 20));
        Assert.Equal(20, store.GetThresholds().Dismissal);
    }

    [Fact]
    public void Excel_day_export_lists_the_group_with_a_title()
    {
        long a = Add("علي", 1001); Add("زينب", 1002);
        Add("مسائي", 2001, evening);
        store.SaveDay(Today, store.LoadDay(Today, morning.Id).Select(m => m with { Present = m.StudentId == a }));
        string path = Path.Combine(dir, "day.xlsx");
        excel.ExportDay(morning, Today, path);
        using var wb = new XLWorkbook(path);
        var ws = wb.Worksheets.Single();
        Assert.True(ws.RightToLeft);
        Assert.Contains("صباحي · مجموعة 1", ws.Cell(2, 1).GetString());
        Assert.Equal("اسم الطالب", ws.Cell(5, 2).GetString());
        Assert.Equal(7, ws.LastRowUsed()!.RowNumber());
        Assert.Contains(ws.Rows(6, 7), r => r.Cell(2).GetString() == "علي" && r.Cell(4).GetString() == "حاضر");
    }

    [Fact]
    public void Excel_report_export_has_a_column_per_day()
    {
        Add("علي", 1001);
        store.SaveDay(Yesterday, store.LoadDay(Yesterday, morning.Id));
        store.SaveDay(Today, store.LoadDay(Today, morning.Id));
        string path = Path.Combine(dir, "report.xlsx");
        var report = store.Report(morning);
        excel.ExportReport(report, path);
        excel.ExportReport(report, path); // exporting twice is fine
        using var wb = new XLWorkbook(path);
        var ws = wb.Worksheets.First();
        Assert.Equal("18-12-2026", ws.Cell(5, 4).GetString());
        Assert.Equal("19-12-2026", ws.Cell(5, 5).GetString());
        Assert.Equal(2, ws.Cell(6, 6).GetValue<int>());
    }

    [Fact]
    public void Excel_import_reads_headers_skips_bad_rows_and_duplicates()
    {
        Add("موجود", 3001);
        string path = Path.Combine(dir, "import.xlsx");
        using (var wb = new XLWorkbook())
        {
            var ws = wb.AddWorksheet("s");
            ws.Cell(1, 1).Value = " اسم الطالب "; ws.Cell(1, 2).Value = "رقم البطاقة"; // note: no note column, extra spaces
            ws.Cell(2, 1).Value = "طالب 1"; ws.Cell(2, 2).Value = 3002;
            ws.Cell(3, 1).Value = "طالب 2"; ws.Cell(3, 2).Value = "abc";
            ws.Cell(4, 1).Value = "مكرر"; ws.Cell(4, 2).Value = 3001;
            ws.Cell(5, 1).Value = "طالب 3"; ws.Cell(5, 2).Value = 3003;
            wb.SaveAs(path);
        }
        var result = excel.ImportStudents(path, morning.Id, replaceExisting: false);
        Assert.Equal(new ImportResult(2, 1, 1), result);
        Assert.Equal(3, store.Students(morning.Id).Count);

        result = excel.ImportStudents(path, morning.Id, replaceExisting: true);
        Assert.Equal(3, result.Added);
        Assert.Equal(3, store.Students(morning.Id).Count);
        Assert.Empty(store.Students(evening.Id));
    }

    [Fact]
    public void Excel_import_finds_headers_below_a_title_and_accepts_other_spellings()
    {
        string path = Path.Combine(dir, "titled.xlsx");
        using (var wb = new XLWorkbook())
        {
            wb.AddWorksheet("فارغة");
            var ws = wb.AddWorksheet("القائمة");
            ws.Cell(1, 1).Value = "قائمة طلاب المرحلة الأولى";
            ws.Cell(3, 1).Value = "ت"; ws.Cell(3, 2).Value = "الاسم"; ws.Cell(3, 3).Value = "رقم الهوية"; ws.Cell(3, 4).Value = "ملاحظات";
            ws.Cell(4, 1).Value = 1; ws.Cell(4, 2).Value = "علي"; ws.Cell(4, 3).Value = 77; ws.Cell(4, 4).Value = "ممثل";
            wb.SaveAs(path);
        }
        Assert.Equal(new ImportResult(1, 0, 0), excel.ImportStudents(path, morning.Id, false));
        var s = store.Students(morning.Id).Single();
        Assert.Equal((77L, "ممثل"), (s.CardNumber, s.Note));
    }

    [Fact]
    public void Excel_import_without_required_header_explains_what_is_missing()
    {
        string path = Path.Combine(dir, "bad.xlsx");
        using (var wb = new XLWorkbook()) { wb.AddWorksheet("s").Cell(1, 1).Value = "اسم الطالب"; wb.SaveAs(path); }
        var e = Assert.Throws<InvalidDataException>(() => excel.ImportStudents(path, morning.Id, false));
        Assert.Contains("رقم البطاقة", e.Message);
    }

    [Fact]
    public void Import_template_has_a_guide_and_round_trips_empty()
    {
        string path = Path.Combine(dir, "template.xlsx");
        ExcelService.WriteImportTemplate(path, morning);
        using (var wb = new XLWorkbook(path))
        {
            Assert.Equal(ExcelService.StudentsSheet, wb.Worksheet(1).Name);
            Assert.Equal(ExcelService.GuideSheet, wb.Worksheet(2).Name);
            Assert.Equal(ExcelService.CardHeader, wb.Worksheet(1).Cell(1, 2).GetString());
        }
        Assert.Equal(new ImportResult(0, 0, 0), excel.ImportStudents(path, morning.Id, false));
    }

    [Fact]
    public void Exported_student_list_can_be_imported_into_another_group()
    {
        Add("علي", 11); store.AddStudent("زينب", 12, "ممثلة", morning.Id);
        string path = Path.Combine(dir, "list.xlsx");
        excel.ExportStudents(morning, path);
        Assert.Equal(new ImportResult(2, 0, 0), excel.ImportStudents(path, evening.Id, false));
        Assert.Equal("ممثلة", store.Students(evening.Id).Single(s => s.CardNumber == 12).Note);
    }
}
