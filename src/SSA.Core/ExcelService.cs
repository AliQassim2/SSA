using ClosedXML.Excel;

namespace SSA.Core;

/// <summary>Excel import of class lists and export of attendance, with right-to-left sheets.</summary>
public sealed class ExcelService(SsaStore store)
{
    public const string NameHeader = "اسم الطالب";
    public const string CardHeader = "رقم البطاقة";
    public const string NoteHeader = "الملاحظة";

    /// <summary>One day's attendance: one sheet per group.</summary>
    public void ExportDay(string day, string path)
    {
        using var wb = new XLWorkbook();
        foreach (var group in new[] { StudyGroup.Morning, StudyGroup.Evening })
        {
            var ws = NewSheet(wb, group.Arabic());
            Header(ws, NameHeader, CardHeader, "الحضور", "ملاحظة");
            int r = 2;
            foreach (var m in store.SavedDay(day, group))
            {
                ws.Cell(r, 1).Value = m.Name;
                ws.Cell(r, 2).Value = m.CardNumber;
                ws.Cell(r, 3).Value = m.Present ? "حاضر" : "غائب";
                ws.Cell(r, 3).Style.Font.FontColor = m.Present ? XLColor.FromHtml("#15803D") : XLColor.FromHtml("#B91C1C");
                ws.Cell(r, 4).Value = m.Note;
                r++;
            }
            Finish(ws);
        }
        wb.SaveAs(path);
    }

    /// <summary>The absence report: a column per day, total absences and warning level.</summary>
    public void ExportReport(AttendanceReport report, string path)
    {
        using var wb = new XLWorkbook();
        var ws = NewSheet(wb, "التقرير " + report.Group.Arabic());
        var headers = new List<string> { NameHeader, CardHeader };
        headers.AddRange(report.Dates.Select(d => Dates.FromKey(d).ToString("dd-MM-yyyy")));
        headers.Add("مجموع الغياب");
        headers.Add("الحالة");
        Header(ws, headers.ToArray());
        int r = 2;
        foreach (var row in report.Rows)
        {
            ws.Cell(r, 1).Value = row.Name;
            ws.Cell(r, 2).Value = row.CardNumber;
            int c = 3;
            foreach (var d in report.Dates)
            {
                var cell = ws.Cell(r, c++);
                if (row.Marks.TryGetValue(d, out bool present))
                {
                    cell.Value = present ? "✓" : "✗";
                    cell.Style.Font.FontColor = present ? XLColor.FromHtml("#15803D") : XLColor.FromHtml("#B91C1C");
                }
                cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            }
            ws.Cell(r, c++).Value = row.Absences;
            ws.Cell(r, c).Value = row.Level.Arabic();
            r++;
        }
        Finish(ws);
        wb.SaveAs(path);
    }

    /// <summary>
    /// Imports students from the first sheet. Required headers: اسم الطالب, رقم البطاقة;
    /// الملاحظة is optional. Rows with an empty name or a non-numeric card are skipped,
    /// and so are cards already registered in the group.
    /// </summary>
    public ImportResult ImportStudents(string path, StudyGroup group, bool replaceExisting)
    {
        using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var wb = new XLWorkbook(stream);
        var ws = wb.Worksheets.First();
        var headerRow = ws.FirstRowUsed() ?? throw new InvalidDataException("الملف فارغ");
        int Col(string header) =>
            headerRow.CellsUsed().FirstOrDefault(c => c.GetString().Trim() == header)?.Address.ColumnNumber ?? -1;
        int nameCol = Col(NameHeader), cardCol = Col(CardHeader), noteCol = Col(NoteHeader);
        if (nameCol < 0) throw new InvalidDataException($"عمود \"{NameHeader}\" غير موجود في الملف");
        if (cardCol < 0) throw new InvalidDataException($"عمود \"{CardHeader}\" غير موجود في الملف");

        if (replaceExisting) store.DeleteAllStudents(group);
        int added = 0, skipped = 0, duplicates = 0;
        foreach (var row in ws.RowsUsed().Where(r => r.RowNumber() > headerRow.RowNumber()))
        {
            string name = row.Cell(nameCol).GetString().Trim();
            string cardText = row.Cell(cardCol).GetString().Trim();
            if (name.Length == 0 || !long.TryParse(cardText, out long card)) { skipped++; continue; }
            string note = noteCol > 0 ? row.Cell(noteCol).GetString() : "";
            try { store.AddStudent(name, card, note, group); added++; }
            catch (DuplicateCardException) { duplicates++; }
        }
        return new ImportResult(added, skipped, duplicates);
    }

    /// <summary>An empty class list with the right headers, for users to fill in.</summary>
    public static void WriteImportTemplate(string path)
    {
        using var wb = new XLWorkbook();
        var ws = NewSheet(wb, "الطلاب");
        Header(ws, NameHeader, CardHeader, NoteHeader);
        Finish(ws);
        wb.SaveAs(path);
    }

    static IXLWorksheet NewSheet(XLWorkbook wb, string name)
    {
        var ws = wb.Worksheets.Add(name.Length > 31 ? name[..31] : name);
        ws.RightToLeft = true;
        return ws;
    }

    static void Header(IXLWorksheet ws, params string[] titles)
    {
        for (int i = 0; i < titles.Length; i++)
        {
            var c = ws.Cell(1, i + 1);
            c.Value = titles[i];
            c.Style.Font.Bold = true;
            c.Style.Font.FontColor = XLColor.White;
            c.Style.Fill.BackgroundColor = XLColor.FromHtml("#4F46E5");
            c.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        }
    }

    static void Finish(IXLWorksheet ws)
    {
        ws.SheetView.FreezeRows(1);
        ws.Columns().AdjustToContents(8.0, 40.0);
    }
}

public sealed record ImportResult(int Added, int Skipped, int Duplicates);
