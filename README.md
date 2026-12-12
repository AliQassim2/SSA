# SSA — Smart Student Attendance

A Windows desktop app that takes class attendance by **scanning the barcode on each student's university ID card**, either with a USB barcode scanner or with a webcam. Built by Computer Science students at the University of Karbala to replace paper roll-calls.

> نظام حضور وغياب للطلاب بقراءة باركود الهوية الجامعية — C# WinForms + SQLite

![C#](https://img.shields.io/badge/C%23-.NET%20Framework%204.7.2-512BD4)
![WinForms](https://img.shields.io/badge/UI-WinForms-0078D6)
![SQLite](https://img.shields.io/badge/DB-SQLite-003B57)
![License](https://img.shields.io/badge/license-MIT-green)

## The problem

Calling names one by one wastes several minutes of every lecture, is easy to cheat ("present" on behalf of a friend), and leaves the lecturer with paper sheets that have to be typed into Excel later to work out who has crossed the absence limit.

SSA turns this into a few seconds per student: students show their ID card, the app marks them present, and at the end of the lecture the absences are already in the database and ready to export.

## Features

- **Barcode attendance**
  - USB / keyboard-wedge barcode scanners (the app listens for the card number followed by Enter).
  - Webcam scanning via AForge + ZXing, with camera selection.
  - Live counters for present / absent, and a guard against recording the same day twice.
- **Two student groups** — a toggle switches between two separate lists (e.g. morning and evening study), each with its own students and records.
- **Student management** — add, edit, delete students, or import a whole class list from an Excel file.
- **Daily records** — review and edit any day's attendance (with notes per student), or delete a day.
- **Absence report** — a per-student matrix of all lecture dates, with the total number of absences.
- **Warning levels** — five configurable thresholds (notice, first warning, second warning, final warning, dismissal); the report highlights students who reach each level.
- **Excel export** of daily records and the absence report (ClosedXML).
- **Arabic UI**, borderless custom-styled windows.
- **Per-machine activation** tied to the lecturer's name and the PC's CPU ID.

## Screenshots

> _Placeholders — add images to `docs/screenshots/` and update the paths._

| Scanning | Students | Absence report |
|---|---|---|
| ![Scanning](docs/screenshots/scan.png) | ![Students](docs/screenshots/students.png) | ![Report](docs/screenshots/report.png) |

## Tech stack

| Area | Library |
|---|---|
| Language / UI | C#, Windows Forms, .NET Framework 4.7.2 |
| Database | SQLite via `Microsoft.Data.Sqlite` 8.0 |
| Camera | AForge.Video.DirectShow 2.2.5 |
| Barcode decoding | ZXing.Net 0.16.9 |
| Excel import | ExcelDataReader 3.6 |
| Excel export | ClosedXML 0.102 |
| UI controls | Krypton Toolkit (ComponentFactory.Krypton) |

## Project structure

```
Login.sln
Login/
├── Program.cs            entry point → Home2
├── Home2.cs              main window: scanning, today's list, navigation, activation check
├── StudentShow.cs        student list: add / edit / delete / import from Excel
├── add_updata.cs         add / edit student dialog
├── DataShow.cs           attendance records by date, edit, delete, export
├── Student_reports.cs    absence matrix per student + warning highlighting + export
├── alarms.cs             configure the five warning thresholds
├── activate.cs           activation dialog (lecturer name + CPU ID)
├── DB_Functions.cs       SQLite data-access helpers (connection string: SSA.db)
└── Resources/            icons and images
```

## Build and run

**Requirements:** Windows, Visual Studio 2019/2022 with the ".NET desktop development" workload, .NET Framework 4.7.2, a webcam or USB barcode scanner.

1. Clone the repo and open `Login.sln` in Visual Studio.
2. Restore NuGet packages (right-click the solution → *Restore NuGet Packages*).
3. **Krypton Toolkit:** `Login.csproj` references the `ComponentFactory.Krypton.*` DLLs from a local folder outside the repo. Either install the [Krypton Toolkit](https://github.com/Krypton-Suite/Standard-Toolkit) NuGet package and update the references, or point the `HintPath`s at your own copy of the DLLs.
4. **Database:** the app expects `SSA.db` next to the executable (`Login/bin/Debug/`). The database file is not in the repo (it holds real student data). Create it with the schema below.
5. Build and run (F5). On first launch, open **التفعيل** (activation) to register the lecturer.

### Database schema

Reconstructed from the queries in the code:

```sql
CREATE TABLE students (
  id      INTEGER PRIMARY KEY AUTOINCREMENT,
  Name    TEXT NOT NULL,
  cardNum INTEGER NOT NULL,      -- number encoded in the ID-card barcode
  Note    TEXT,
  Type    INTEGER NOT NULL       -- 0 / 1: which of the two student groups
);

CREATE TABLE absences (
  id    INTEGER PRIMARY KEY AUTOINCREMENT,
  stuID INTEGER NOT NULL REFERENCES students(id) ON DELETE CASCADE,
  PA    INTEGER NOT NULL,        -- 1 = present, 0 = absent
  Note  TEXT,
  Date  TEXT NOT NULL
);

CREATE VIEW studata AS
SELECT absences.id, absences.stuID, students.Name, students.cardNum,
       students.Note AS snote, absences.PA, absences.Note AS anote,
       absences.Date, students.Type
FROM absences JOIN students ON students.id = absences.stuID;

CREATE TABLE Alarms (a1 INTEGER, a2 INTEGER, a3 INTEGER, a4 INTEGER, a5 INTEGER);
INSERT INTO Alarms VALUES (3, 5, 7, 9, 11);

CREATE TABLE activate (userNum TEXT, Name TEXT, cpuID TEXT, active TEXT);
INSERT INTO activate VALUES ('', '', '', '');
```

## Version history

The project went through four iterations. Each is kept as its own snapshot (`version-1` … `version-4`); `main` holds the latest.

| Version | Highlights |
|---|---|
| **v1** | First prototype (`SSA-2` project). Forms for stages/classes, subjects and a teacher screen, camera + barcode scanning, Excel import/export. Local SQLite through `System.Data.SQLite` / Entity Framework 6. |
| **v2** | Rewritten as the `Login` solution with a new UI. Moved to **SQL Server**. Added sign-up/login, teachers and lessons screens, `Home2` main window, `StudentShow`, `DataShow`. |
| **v3** | Experimental branch on SQL Server: a different set of screens (`Home`, `ControlUser`, `Page_Edite`, `page_show`) and a `.bacpac` database export. |
| **v4** (current) | Back to **SQLite** (`Microsoft.Data.Sqlite`) so it runs with no database server. Dropped login/teachers/lessons in favour of a single-lecturer flow with activation. Added the absence report, configurable warning levels (`alarms`), Excel import of class lists, and a redesigned `Home2`. |

## Known limitations

- SQL statements are built by string concatenation; they should be switched to parameterised queries.
- Krypton DLLs are referenced from a local path (see build step 3).
- No installer; the database must be created by hand.

## Roadmap idea

A web version (Laravel + Vue) where lecturers scan student IDs with a phone camera, with a shared database across lecturers and departments.

## License

[MIT](LICENSE) © 2025 Ali Qassim
