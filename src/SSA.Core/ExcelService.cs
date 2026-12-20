using ClosedXML.Excel;

namespace SSA.Core;

/// <summary>Excel import of class lists and export of attendance, with right-to-left, print-ready sheets.</summary>
public sealed class ExcelService(SsaStore store)
{
    public const string NameHeader = "اسم الطالب";
    public const string CardHeader = "رقم البطاقة";
    public const string NoteHeader = "الملاحظة";
    public const string StudentsSheet = "الطلاب";
    public const string GuideSheet = "طريقة التعبئة";

    // Other spellings teachers use for the same columns.
    static readonly string[] NameAliases = [NameHeader, "الاسم", "اسم الطالب الكامل", "الاسم الكامل", "الطالب"];
    static readonly string[] CardAliases = [CardHeader, "رقم الهوية", "الباركود", "رقم الباركود", "البطاقة"];
    static readonly string[] NoteAliases = [NoteHeader, "ملاحظة", "الملاحظات", "ملاحظات"];

    static readonly XLColor Accent = XLColor.FromHtml("#5B3FD6");
    static readonly XLColor AccentDark = XLColor.FromHtml("#2E1F8A");
    static readonly XLColor AccentSoft = XLColor.FromHtml("#EFEBFF");
    static readonly XLColor Band = XLColor.FromHtml("#F8F7FD");
    static readonly XLColor Line = XLColor.FromHtml("#E2E0EE");
    static readonly XLColor Muted = XLColor.FromHtml("#6B6B85");
    static readonly XLColor Green = XLColor.FromHtml("#15803D");
    static readonly XLColor GreenSoft = XLColor.FromHtml("#E7F6EC");
    static readonly XLColor Red = XLColor.FromHtml("#B91C1C");
    static readonly XLColor RedSoft = XLColor.FromHtml("#FDECEC");
    static readonly XLColor Amber = XLColor.FromHtml("#B45309");
    static readonly XLColor AmberSoft = XLColor.FromHtml("#FEF3E2");

    // ---------------- export ----------------

    /// <summary>One day's attendance of a group.</summary>
    public void ExportDay(ClassGroup group, string day, string path)
    {
        var marks = store.SavedDay(day, group.Id);
        int present = marks.Count(m => m.Present);
        using var wb = new XLWorkbook();
        var ws = NewSheet(wb, "الحضور");
        int top = TitleBlock(ws, 5, "سجل الحضور", group.FullName + "   |   " + Dates.Display(day),
            $"الحاضرون: {present}     الغائبون: {marks.Count - present}     نسبة الحضور: {Percent(present, marks.Count)}");
        Header(ws, top, "#", NameHeader, CardHeader, "الحضور", NoteHeader);
        int r = top + 1;
        foreach (var m in marks)
        {
            ws.Cell(r, 1).Value = r - top;
            ws.Cell(r, 2).Value = m.Name;
            ws.Cell(r, 3).Value = m.CardNumber;
            var c = ws.Cell(r, 4);
            c.Value = m.Present ? "حاضر" : "غائب";
            c.Style.Font.FontColor = m.Present ? Green : Red;
            c.Style.Fill.BackgroundColor = m.Present ? GreenSoft : RedSoft;
            c.Style.Font.Bold = true;
            c.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            ws.Cell(r, 5).Value = m.Note;
            r++;
        }
        Body(ws, top, r - 1, 5, bandSkip: [4]);
        Widths(ws, 6, 34, 16, 12, 30);
        Print(ws, top, landscape: false);
        wb.SaveAs(path);
    }

    /// <summary>The absence report: a column per day, total absences and warning level.</summary>
    public void ExportReport(AttendanceReport report, string path)
    {
        using var wb = new XLWorkbook();
        var ws = NewSheet(wb, "تقرير الغياب");
        int cols = 3 + report.Dates.Count + 2;
        var t = store.GetThresholds();
        int top = TitleBlock(ws, cols, "تقرير الغياب والإنذارات", report.Group.FullName + "   |   " + report.Dates.Count + " يوم دراسي   |   " + report.Rows.Count + " طالب",
            $"حدود الإنذارات (أيام الغياب): تنبيه {t.Notice}   انذار اول {t.FirstWarning}   انذار ثاني {t.SecondWarning}   انذار نهائي {t.FinalWarning}   فصل {t.Dismissal}");
        var headers = new List<string> { "#", NameHeader, CardHeader };
        headers.AddRange(report.Dates.Select(d => Dates.FromKey(d).ToString("dd-MM-yyyy")));
        headers.Add("مجموع الغياب");
        headers.Add("الحالة");
        Header(ws, top, headers.ToArray());
        int r = top + 1;
        var dayCols = Enumerable.Range(4, report.Dates.Count).ToArray();
        foreach (var row in report.Rows)
        {
            ws.Cell(r, 1).Value = r - top;
            ws.Cell(r, 2).Value = row.Name;
            ws.Cell(r, 3).Value = row.CardNumber;
            int c = 4;
            foreach (var d in report.Dates)
            {
                var cell = ws.Cell(r, c++);
                if (row.Marks.TryGetValue(d, out bool present))
                {
                    cell.Value = present ? "✓" : "✗";
                    cell.Style.Font.FontColor = present ? Green : Red;
                    if (!present) cell.Style.Fill.BackgroundColor = RedSoft;
                }
                cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            }
            var total = ws.Cell(r, c++);
            total.Value = row.Absences;
            total.Style.Font.Bold = true;
            total.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            var level = ws.Cell(r, c);
            level.Value = row.Level.Arabic();
            level.Style.Font.Bold = true;
            level.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            var (fg, bg) = row.Level switch
            {
                WarningLevel.None => (Muted, (XLColor?)null),
                WarningLevel.Notice => (Amber, AmberSoft),
                WarningLevel.Dismissal => (XLColor.White, Red),
                _ => (Red, RedSoft),
            };
            level.Style.Font.FontColor = fg;
            if (bg != null) level.Style.Fill.BackgroundColor = bg;
            r++;
        }
        Body(ws, top, r - 1, cols, bandSkip: [.. dayCols, cols]);
        ws.Column(1).Width = 6;
        ws.Column(2).Width = 32;
        ws.Column(3).Width = 15;
        foreach (int c in dayCols) ws.Column(c).Width = 11.5;
        ws.Column(cols - 1).Width = 13;
        ws.Column(cols).Width = 14;
        ws.SheetView.FreezeColumns(3);
        Print(ws, top, landscape: true);
        wb.SaveAs(path);
    }

    /// <summary>A group's students in the import layout, so the file can be edited and imported again.</summary>
    public void ExportStudents(ClassGroup group, string path)
    {
        using var wb = new XLWorkbook();
        var ws = StudentsTemplateSheet(wb, group);
        int r = 2;
        foreach (var s in store.Students(group.Id))
        {
            ws.Cell(r, 1).Value = s.Name;
            ws.Cell(r, 2).Value = s.CardNumber;
            ws.Cell(r, 3).Value = s.Note;
            r++;
        }
        GuideSheetFor(wb, group);
        ws.SetTabActive();
        wb.SaveAs(path);
    }

    /// <summary>
    /// An empty class list for teachers to fill in: the "الطلاب" sheet with the right headers
    /// (card column accepts numbers only) and a second sheet that explains each column with an example.
    /// </summary>
    public static void WriteImportTemplate(string path, ClassGroup? group = null)
    {
        using var wb = new XLWorkbook();
        StudentsTemplateSheet(wb, group);
        var guide = GuideSheetFor(wb, group);
        guide.SetTabActive();
        wb.SaveAs(path);
    }

    static IXLWorksheet StudentsTemplateSheet(XLWorkbook wb, ClassGroup? group)
    {
        var ws = NewSheet(wb, StudentsSheet);
        ws.SetTabColor(Accent);
        Header(ws, 1, NameHeader, CardHeader, NoteHeader);
        const int lastRow = 501;
        var body = ws.Range(2, 1, lastRow, 3);
        body.Style.Border.BottomBorder = XLBorderStyleValues.Hair;
        body.Style.Border.BottomBorderColor = Line;
        ws.Range(2, 2, lastRow, 2).Style.NumberFormat.Format = "0";
        ws.Range(2, 2, lastRow, 2).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        var rule = ws.Range(2, 2, lastRow, 2).CreateDataValidation();
        rule.WholeNumber.GreaterThan(0);
        rule.ErrorTitle = "رقم البطاقة";
        rule.ErrorMessage = "رقم البطاقة يجب أن يكون أرقاماً فقط (الرقم المطبوع تحت باركود الهوية).";
        rule.InputTitle = "رقم البطاقة";
        rule.InputMessage = "أرقام فقط، ولا يتكرر داخل نفس المجموعة.";
        rule.ShowInputMessage = true;
        var nameRule = ws.Range(2, 1, lastRow, 1).CreateDataValidation();
        nameRule.TextLength.Between(2, 120);
        nameRule.InputTitle = "اسم الطالب";
        nameRule.InputMessage = group == null ? "الاسم الكامل للطالب." : "الاسم الكامل للطالب. المجموعة: " + group.FullName;
        nameRule.ShowInputMessage = true;
        nameRule.ShowErrorMessage = false;
        Widths(ws, 36, 18, 34);
        ws.SheetView.FreezeRows(1);
        return ws;
    }

    static IXLWorksheet GuideSheetFor(XLWorkbook wb, ClassGroup? group)
    {
        var ws = NewSheet(wb, GuideSheet);
        ws.SetTabColor(XLColor.FromHtml("#F59E0B"));
        ws.ShowGridLines = false;
        ws.Column(1).Width = 3;
        ws.Column(2).Width = 30;
        ws.Column(3).Width = 18;
        ws.Column(4).Width = 30;
        ws.Column(5).Width = 3;

        var title = ws.Range(2, 2, 2, 4).Merge();
        title.Value = "قالب استيراد الطلاب — SSA";
        title.Style.Font.FontSize = 18;
        title.Style.Font.Bold = true;
        title.Style.Font.FontColor = AccentDark;
        var sub = ws.Range(3, 2, 3, 4).Merge();
        sub.Value = group == null
            ? "املأ ورقة «الطلاب» ثم استوردها من البرنامج إلى المجموعة التي تختارها."
            : "هذا القالب للمجموعة: " + group.FullName;
        sub.Style.Font.FontColor = Muted;

        string[] steps =
        [
            "افتح ورقة «الطلاب» (أسفل الشاشة) واكتب كل طالب في سطر، ابتداءً من السطر الثاني.",
            "«اسم الطالب» و«رقم البطاقة» إلزاميان، و«الملاحظة» اختيارية.",
            "رقم البطاقة أرقام فقط: الرقم المطبوع تحت باركود هوية الطالب. لا يتكرر داخل نفس المجموعة.",
            "لا تغيّر عناوين الأعمدة في السطر الأول. ترتيب الأعمدة لا يهم، وأي عمود إضافي يُتجاهل.",
            "احفظ الملف بصيغة xlsx، ثم في البرنامج: اختر المجموعة ← الطلاب ← استيراد Excel.",
            "السطور الناقصة أو المكررة تُتخطى تلقائياً، ويظهر عددها بعد الاستيراد.",
        ];
        int r = 5;
        foreach (var (step, i) in steps.Select((s, i) => (s, i)))
        {
            var cell = ws.Range(r, 2, r, 4).Merge();
            cell.Value = (i + 1) + ".  " + step;
            cell.Style.Alignment.WrapText = true;
            cell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            ws.Row(r).Height = 30;
            r++;
        }

        r++;
        var exTitle = ws.Cell(r, 2);
        exTitle.Value = "مثال على التعبئة";
        exTitle.Style.Font.Bold = true;
        exTitle.Style.Font.FontSize = 13;
        exTitle.Style.Font.FontColor = AccentDark;
        r++;
        int head = r;
        Header(ws, head, 2, NameHeader, CardHeader, NoteHeader);
        (string, long, string)[] examples =
        [
            ("علي حسين كاظم", 20240001, ""),
            ("زينب محمد عباس", 20240002, "ممثلة الشعبة"),
            ("مصطفى أحمد جاسم", 20240003, "منقول من المسائي"),
        ];
        foreach (var (name, card, note) in examples)
        {
            r++;
            ws.Cell(r, 2).Value = name;
            ws.Cell(r, 3).Value = card;
            ws.Cell(r, 3).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            ws.Cell(r, 4).Value = note;
        }
        var ex = ws.Range(head + 1, 2, r, 4);
        ex.Style.Fill.BackgroundColor = Band;
        ex.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        ex.Style.Border.OutsideBorderColor = Line;
        ex.Style.Border.InsideBorder = XLBorderStyleValues.Hair;
        ex.Style.Border.InsideBorderColor = Line;
        r += 2;
        var note2 = ws.Range(r, 2, r, 4).Merge();
        note2.Value = "ملاحظة: هذا المثال للتوضيح فقط ولا يُستورد. الاستيراد يقرأ ورقة «الطلاب» فقط.";
        note2.Style.Font.FontColor = Muted;
        note2.Style.Font.Italic = true;
        return ws;
    }

    // ---------------- import ----------------

    /// <summary>
    /// Imports students into a group from the first sheet that has the headers (اسم الطالب, رقم البطاقة;
    /// الملاحظة is optional) in one of its first 20 rows. Rows with an empty name or a non-numeric card
    /// are skipped, and so are cards already registered in the group.
    /// </summary>
    public ImportResult ImportStudents(string path, long groupId, bool replaceExisting)
    {
        using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var wb = new XLWorkbook(stream);
        IXLWorksheet? ws = null;
        IXLRow? headerRow = null;
        foreach (var sheet in wb.Worksheets)
        {
            headerRow = sheet.Rows(1, 20).FirstOrDefault(row => FindCol(row, NameAliases) > 0);
            if (headerRow != null) { ws = sheet; break; }
        }
        if (ws == null || headerRow == null)
        {
            if (wb.Worksheets.All(s => s.FirstCellUsed() == null)) throw new InvalidDataException("الملف فارغ");
            throw new InvalidDataException($"عمود \"{NameHeader}\" غير موجود في الملف");
        }
        int nameCol = FindCol(headerRow, NameAliases), cardCol = FindCol(headerRow, CardAliases), noteCol = FindCol(headerRow, NoteAliases);
        if (cardCol < 0) throw new InvalidDataException($"عمود \"{CardHeader}\" غير موجود في الملف");

        if (replaceExisting) store.DeleteAllStudents(groupId);
        int added = 0, skipped = 0, duplicates = 0;
        foreach (var row in ws.RowsUsed().Where(r => r.RowNumber() > headerRow.RowNumber()))
        {
            string name = row.Cell(nameCol).GetString().Trim();
            string cardText = row.Cell(cardCol).GetString().Trim();
            if (name.Length == 0 && cardText.Length == 0) continue; // a row with only a note or formatting
            if (name.Length == 0 || !long.TryParse(cardText, out long card) || card <= 0) { skipped++; continue; }
            string note = noteCol > 0 ? row.Cell(noteCol).GetString().Trim() : "";
            try { store.AddStudent(name, card, note, groupId); added++; }
            catch (DuplicateCardException) { duplicates++; }
        }
        return new ImportResult(added, skipped, duplicates);
    }

    static int FindCol(IXLRow row, string[] names) =>
        row.CellsUsed().FirstOrDefault(c => names.Contains(c.GetString().Trim()))?.Address.ColumnNumber ?? -1;

    // ---------------- layout helpers ----------------

    static IXLWorksheet NewSheet(XLWorkbook wb, string name)
    {
        var ws = wb.Worksheets.Add(name.Length > 31 ? name[..31] : name);
        ws.RightToLeft = true;
        ws.Style.Font.FontName = "Segoe UI";
        ws.Style.Font.FontSize = 11;
        return ws;
    }

    /// <summary>Title, subtitle and an info line above a table. Returns the header row.</summary>
    static int TitleBlock(IXLWorksheet ws, int columns, string title, string subtitle, string info)
    {
        int last = Math.Max(columns, 4);
        var t = ws.Range(1, 1, 1, last).Merge();
        t.Value = title;
        t.Style.Font.FontSize = 16;
        t.Style.Font.Bold = true;
        t.Style.Font.FontColor = AccentDark;
        ws.Row(1).Height = 28;
        var s = ws.Range(2, 1, 2, last).Merge();
        s.Value = subtitle;
        s.Style.Font.FontColor = Muted;
        var i = ws.Range(3, 1, 3, last).Merge();
        i.Value = info;
        i.Style.Font.FontColor = Accent;
        i.Style.Font.FontSize = 10;
        foreach (var r in new[] { t, s, i }) r.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
        return 5;
    }

    static void Header(IXLWorksheet ws, int row, params string[] titles) => Header(ws, row, 1, titles);

    static void Header(IXLWorksheet ws, int row, int firstCol, params string[] titles)
    {
        for (int i = 0; i < titles.Length; i++)
        {
            var c = ws.Cell(row, firstCol + i);
            c.Value = titles[i];
            c.Style.Font.Bold = true;
            c.Style.Font.FontColor = XLColor.White;
            c.Style.Fill.BackgroundColor = Accent;
            c.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            c.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            c.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            c.Style.Border.OutsideBorderColor = Accent;
        }
        ws.Row(row).Height = 24;
    }

    /// <summary>Borders, banded rows (except in columns that carry their own colour) and a filter.</summary>
    static void Body(IXLWorksheet ws, int headerRow, int lastRow, int columns, int[] bandSkip)
    {
        if (lastRow > headerRow)
        {
            var body = ws.Range(headerRow + 1, 1, lastRow, columns);
            body.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            body.Style.Border.OutsideBorderColor = Line;
            body.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
            body.Style.Border.InsideBorderColor = Line;
            body.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            for (int r = headerRow + 2; r <= lastRow; r += 2)
                for (int c = 1; c <= columns; c++)
                    if (!bandSkip.Contains(c) && ws.Cell(r, c).Style.Fill.BackgroundColor == XLColor.NoColor)
                        ws.Cell(r, c).Style.Fill.BackgroundColor = Band;
            ws.Range(headerRow + 1, 1, lastRow, 1).Style.Font.FontColor = Muted;
            ws.Range(headerRow + 1, 1, lastRow, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            ws.Range(headerRow + 1, 3, lastRow, 3).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            ws.Range(headerRow + 1, 3, lastRow, 3).Style.NumberFormat.Format = "0";
            ws.Range(headerRow, 1, lastRow, columns).SetAutoFilter();
        }
        ws.SheetView.FreezeRows(headerRow);
    }

    static void Widths(IXLWorksheet ws, params double[] widths)
    {
        for (int i = 0; i < widths.Length; i++) ws.Column(i + 1).Width = widths[i];
    }

    static void Print(IXLWorksheet ws, int headerRow, bool landscape)
    {
        var p = ws.PageSetup;
        p.PageOrientation = landscape ? XLPageOrientation.Landscape : XLPageOrientation.Portrait;
        p.PaperSize = XLPaperSize.A4Paper;
        p.FitToPages(1, 0);
        p.SetRowsToRepeatAtTop(headerRow, headerRow);
        p.Margins.Left = p.Margins.Right = 0.4;
        p.Margins.Top = p.Margins.Bottom = 0.5;
        p.CenterHorizontally = true;
        p.Footer.Center.AddText("SSA - Smart Student Attendance   •   ");
        p.Footer.Center.AddText(XLHFPredefinedText.PageNumber);
    }

    static string Percent(int part, int total) => total == 0 ? "0%" : Math.Round(100.0 * part / total) + "%";
}

public sealed record ImportResult(int Added, int Skipped, int Duplicates);
