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
    const string Today = "2026-12-19", Yesterday = "2026-12-18";

    public StoreTests()
    {
        store = new SsaStore(new Database(Path.Combine(dir, "SSA.db")));
        excel = new ExcelService(store);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(dir, true); } catch { }
    }

    long Add(string name, long card, StudyGroup g = StudyGroup.Morning) => store.AddStudent(name, card, "", g);

    [Fact]
    public void Schema_is_created_with_defaults_and_is_idempotent()
    {
        _ = new Database(store.Db.FilePath); // second open must not duplicate rows
        Assert.Equal(1L, store.Db.Scalar("select count(*) from Alarms"));
        Assert.Equal(1L, store.Db.Scalar("select count(*) from activate"));
        Assert.Equal(Thresholds.Default, store.GetThresholds());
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
    public void Text_with_quotes_is_stored_safely()
    {
        string evil = "O'Brien'); DROP TABLE students;--";
        long id = store.AddStudent(evil, 1, "note's", StudyGroup.Morning);
        Assert.Equal(evil, store.StudentById(id)!.Name);
        Assert.Equal("note's", store.StudentById(id)!.Note);
    }

    [Fact]
    public void Duplicate_card_in_same_group_is_refused_but_allowed_in_other_group()
    {
        Add("أ", 100);
        Assert.Throws<DuplicateCardException>(() => Add("ب", 100));
        Add("ب", 100, StudyGroup.Evening);
        long id = Add("ج", 101);
        Assert.Throws<DuplicateCardException>(() => store.UpdateStudent(id, "ج", 100, ""));
    }

    [Fact]
    public void LoadDay_lists_every_student_and_merges_saved_marks()
    {
        long a = Add("علي", 1001), b = Add("زينب", 1002);
        Add("مسائي", 2001, StudyGroup.Evening);
        var day = store.LoadDay(Today, StudyGroup.Morning);
        Assert.Equal(2, day.Count);
        Assert.All(day, m => Assert.False(m.Present));
        Assert.False(store.DayExists(Today, StudyGroup.Morning));

        store.SaveDay(Today, day.Select(m => m with { Present = m.StudentId == a, Note = m.StudentId == b ? "مريض's" : "" }));
        Assert.True(store.DayExists(Today, StudyGroup.Morning));

        long c = Add("جديد", 1003); // added after the day was saved
        day = store.LoadDay(Today, StudyGroup.Morning);
        Assert.Equal(3, day.Count);
        Assert.True(day.Single(m => m.StudentId == a).Present);
        Assert.Equal("مريض's", day.Single(m => m.StudentId == b).Note);
        Assert.False(day.Single(m => m.StudentId == c).Present);
    }

    [Fact]
    public void Saving_twice_replaces_and_saving_after_delete_restores()
    {
        long a = Add("علي", 1001);
        store.SaveDay(Today, store.LoadDay(Today, StudyGroup.Morning));
        store.SaveDay(Today, store.LoadDay(Today, StudyGroup.Morning).Select(m => m with { Present = true }));
        Assert.Equal(1L, store.Db.Scalar("select count(*) from absences"));
        Assert.Equal(1L, store.Db.Scalar("select PA from absences where stuID=@p0", a));

        store.DeleteDay(Today, StudyGroup.Morning);
        Assert.False(store.DayExists(Today, StudyGroup.Morning));
        store.SaveDay(Today, store.LoadDay(Today, StudyGroup.Morning));
        Assert.True(store.DayExists(Today, StudyGroup.Morning));
    }

    [Fact]
    public void DeleteDay_only_touches_that_group()
    {
        Add("صباحي", 1); Add("مسائي", 2, StudyGroup.Evening);
        store.SaveDay(Today, store.LoadDay(Today, StudyGroup.Morning));
        store.SaveDay(Today, store.LoadDay(Today, StudyGroup.Evening));
        store.DeleteDay(Today, StudyGroup.Morning);
        Assert.False(store.DayExists(Today, StudyGroup.Morning));
        Assert.True(store.DayExists(Today, StudyGroup.Evening));
    }

    [Fact]
    public void Days_are_newest_first()
    {
        Add("علي", 1);
        store.SaveDay(Yesterday, store.LoadDay(Yesterday, StudyGroup.Morning));
        store.SaveDay(Today, store.LoadDay(Today, StudyGroup.Morning));
        Assert.Equal(new[] { Today, Yesterday }, store.Days(StudyGroup.Morning));
    }

    [Fact]
    public void Deleting_a_student_removes_their_records()
    {
        long a = Add("علي", 1);
        store.SaveDay(Today, store.LoadDay(Today, StudyGroup.Morning));
        store.DeleteStudent(a);
        Assert.Equal(0L, store.Db.Scalar("select count(*) from absences"));
    }

    [Fact]
    public void Report_counts_absences_orders_dates_and_assigns_levels()
    {
        long a = Add("علي", 1001), b = Add("زينب", 1002);
        store.SetThresholds(new Thresholds(1, 2, 3, 4, 5));
        store.SaveDay(Yesterday, store.LoadDay(Yesterday, StudyGroup.Morning)); // both absent
        store.SaveDay(Today, store.LoadDay(Today, StudyGroup.Morning).Select(m => m with { Present = m.StudentId == a }));

        var report = store.Report(StudyGroup.Morning);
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
    public void Activation_key_matches_v4_algorithm_and_is_tied_to_the_machine()
    {
        // Same SHA-256(userNum + name + cpu + "SSA")[..20] as the WinForms version.
        string key = Activation.ComputeKey("1", "Test Teacher", "BFEBFBFF000406F1");
        Assert.Equal(20, key.Length);
        var a = new Activation("1", "Test Teacher", "BFEBFBFF000406F1", key);
        Assert.True(a.IsValidOn("BFEBFBFF000406F1"));
        Assert.False(a.IsValidOn("OTHER"));
        Assert.False((a with { Name = "x" }).IsValidOn("BFEBFBFF000406F1"));
        store.SetActivation(a);
        Assert.Equal(a, store.GetActivation());
    }

    [Fact]
    public void Excel_day_export_has_one_sheet_per_group()
    {
        long a = Add("علي", 1001); Add("زينب", 1002);
        store.SaveDay(Today, store.LoadDay(Today, StudyGroup.Morning).Select(m => m with { Present = m.StudentId == a }));
        string path = Path.Combine(dir, "day.xlsx");
        excel.ExportDay(Today, path);
        using var wb = new XLWorkbook(path);
        var m = wb.Worksheet("صباحي");
        Assert.True(m.RightToLeft);
        Assert.Equal("اسم الطالب", m.Cell(1, 1).GetString());
        Assert.Equal(3, m.RowsUsed().Count());
        Assert.Contains(m.RowsUsed().Skip(1), r => r.Cell(1).GetString() == "علي" && r.Cell(3).GetString() == "حاضر");
        Assert.Single(wb.Worksheet("مسائي").RowsUsed());
    }

    [Fact]
    public void Excel_report_export_has_a_column_per_day()
    {
        Add("علي", 1001);
        store.SaveDay(Yesterday, store.LoadDay(Yesterday, StudyGroup.Morning));
        store.SaveDay(Today, store.LoadDay(Today, StudyGroup.Morning));
        string path = Path.Combine(dir, "report.xlsx");
        var report = store.Report(StudyGroup.Morning);
        excel.ExportReport(report, path);
        excel.ExportReport(report, path); // exporting twice is fine
        using var wb = new XLWorkbook(path);
        var ws = wb.Worksheets.First();
        Assert.Equal("18-12-2026", ws.Cell(1, 3).GetString());
        Assert.Equal("19-12-2026", ws.Cell(1, 4).GetString());
        Assert.Equal(2, ws.Cell(2, 5).GetValue<int>());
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
        var result = excel.ImportStudents(path, StudyGroup.Morning, replaceExisting: false);
        Assert.Equal(new ImportResult(2, 1, 1), result);
        Assert.Equal(3, store.Students(StudyGroup.Morning).Count);

        result = excel.ImportStudents(path, StudyGroup.Morning, replaceExisting: true);
        Assert.Equal(3, result.Added);
        Assert.Equal(3, store.Students(StudyGroup.Morning).Count);
    }

    [Fact]
    public void Excel_import_without_required_header_explains_what_is_missing()
    {
        string path = Path.Combine(dir, "bad.xlsx");
        using (var wb = new XLWorkbook()) { wb.AddWorksheet("s").Cell(1, 1).Value = "اسم الطالب"; wb.SaveAs(path); }
        var e = Assert.Throws<InvalidDataException>(() => excel.ImportStudents(path, StudyGroup.Morning, false));
        Assert.Contains("رقم البطاقة", e.Message);
    }

    [Fact]
    public void Import_template_round_trips()
    {
        string path = Path.Combine(dir, "template.xlsx");
        ExcelService.WriteImportTemplate(path);
        Assert.Equal(new ImportResult(0, 0, 0), excel.ImportStudents(path, StudyGroup.Morning, false));
    }
}
