<p align="center"><img src="docs/logo.svg" width="96" alt="SSA logo"></p>

# SSA — Smart Student Attendance

A Windows desktop app that takes class attendance by **scanning the barcode on each student's university ID card**, either with a USB barcode scanner or with a webcam. Built by Computer Science students at the University of Karbala to replace paper roll-calls.

> نظام حضور وغياب للطلاب بقراءة باركود الهوية الجامعية — C# WPF (.NET 10) + SQLite

![C#](https://img.shields.io/badge/C%23-.NET%2010-512BD4)
![WPF](https://img.shields.io/badge/UI-WPF-0078D6)
![SQLite](https://img.shields.io/badge/DB-SQLite-003B57)
![License](https://img.shields.io/badge/license-MIT-green)

## The problem

Calling names one by one wastes several minutes of every lecture, is easy to cheat ("present" on behalf of a friend), and leaves the lecturer with paper sheets that have to be typed into Excel later to work out who has crossed the absence limit.

SSA turns this into a few seconds per student: students show their ID card, the app marks them present, and at the end of the lecture the absences are already in the database and ready to export.

## Features

- **Barcode attendance**
  - USB / keyboard-wedge scanners: the card number goes to the scan box from anywhere on the page, Enter marks the student present.
  - Webcam scanning (FlashCap + ZXing) with camera selection and an aiming frame. Each camera is listed once and opens through DirectShow, falling back to Media Foundation.
  - Instant feedback (name, already-scanned, unknown card), live counters and attendance rate.
- **Groups** — each class list is a group of a shift and a stage, e.g. *صباحي · المرحلة الأولى · مجموعة 1*. Create, rename and delete groups from the picker in the sidebar; every page works on the chosen group and the app remembers it.
- **Students** — add, edit, delete, search, move a student (with their records) to another group, and import a class list from Excel (add to or replace the list).
- **Excel template** — one click saves a ready class-list file: a «الطلاب» sheet with the right headers (the card column only accepts numbers) and a «طريقة التعبئة» sheet that explains each column with an example. The import also finds the headers below a title row and accepts common spellings (الاسم، رقم الهوية…). The current list can be exported in the same layout, edited and imported again.
- **Records** — every saved day, newest first, with export to Excel or delete.
- **Report & warnings** — a per-student matrix of all days (✓ / ✗), total absences, and five configurable warning levels (notice → dismissal) with a summary per level.
- **Excel export** of a day and of the full report: right-to-left, with a title block, coloured present / absent and warning cells, filters, and A4 print setup.
- **Safe editing** — unsaved changes are never lost silently: switching day, group, page or closing asks to save. `Ctrl+S` saves.
- **Own visual identity** — a vector logo (a scan frame around a check: scan the card, the student is present) and a custom outline icon set drawn for SSA.
- **Modern, responsive Arabic UI** — right-to-left layout, sidebar that collapses to icons on small screens, side-by-side or stacked layout depending on width, sharp at any DPI.
- **Backup** of the database from Settings. No activation or licence key: the project is open source.

## Screenshots

> _Placeholders — add images to `docs/screenshots/` and update the paths._

| Scanning | Students | Absence report |
|---|---|---|
| ![Scanning](docs/screenshots/scan.png) | ![Students](docs/screenshots/students.png) | ![Report](docs/screenshots/report.png) |

## Tech stack

| Area | Library |
|---|---|
| Language / UI | C# 14, WPF, .NET 10 (LTS) |
| MVVM | CommunityToolkit.Mvvm |
| Database | SQLite via `Microsoft.Data.Sqlite` |
| Camera | FlashCap |
| Barcode decoding | ZXing.Net |
| Excel import / export | ClosedXML |
| Tests | xUnit |

## Project structure

```
SSA.sln
src/
├── SSA.Core/            no UI: everything testable
│   ├── Database.cs      opens SSA.db, creates/migrates the schema
│   ├── SsaStore.cs      groups, students, attendance, report, settings
│   ├── ExcelService.cs  template, import of class lists, export of lists, days and reports
│   └── Models.cs, Dates.cs
└── SSA.App/             WPF application
    ├── MainWindow       custom title bar, sidebar, dialogs and notifications
    ├── Views/           Attendance, Records, Students, Reports, Settings
    ├── ViewModels/      the logic behind each page
    ├── Controls/        Ico + IconSet: the app's vector icons
    ├── Services/        current group (ClassContext), camera, dialogs, notifications, app info
    └── Themes/          Brand (logo), colours, buttons, inputs, tables, switch
tests/
└── SSA.Core.Tests/      29 tests: schema migration, groups, data, report, Excel
tools/
└── MakeIcon/            renders app.ico and docs/logo.png from the logo in Brand.xaml
docs/                    logo.svg, logo.png
```

## Download

Get `SSA-v5.1.0-win-x64.zip` from [Releases](https://github.com/AliQassim2/SSA/releases), unzip it anywhere and run `SSA.exe`. It is self-contained: nothing else to install (no .NET, no database server).

## Build and run

**Requirements:** Windows 10/11, [.NET 10 SDK](https://dotnet.microsoft.com/download), a USB barcode scanner or a webcam.

```powershell
dotnet run --project src/SSA.App
```

```powershell
dotnet test
```

Or open `SSA.sln` in Visual Studio 2022 (17.14+) or VS Code with the C# Dev Kit.

On first start the app creates the database at `%LOCALAPPDATA%\SSA\SSA.db` (an existing `SSA.db` next to the program is used instead, so old installs keep their data). The database is never committed: it holds real student data.

### Database schema

Created and migrated automatically by `Database`. Older files (v4 / v5.0) are upgraded on first start: each morning and evening list becomes «مجموعة 1» of its shift, and a copy of the old file is kept next to it (`SSA-before-groups-<date>.db`). The schema version is kept in `PRAGMA user_version`.

```sql
CREATE TABLE groups (
  id    INTEGER PRIMARY KEY AUTOINCREMENT,
  Shift INTEGER NOT NULL,        -- 1 = صباحي, 0 = مسائي
  Stage INTEGER NOT NULL,        -- 1..6, 0 = no stage
  Name  TEXT    NOT NULL,        -- e.g. مجموعة 1
  UNIQUE (Shift, Stage, Name)
);

CREATE TABLE students (
  id      INTEGER PRIMARY KEY AUTOINCREMENT,
  Name    TEXT NOT NULL,
  cardNum INTEGER NOT NULL,      -- number encoded in the ID-card barcode
  Note    TEXT,
  GroupId INTEGER NOT NULL REFERENCES groups(id),
  UNIQUE (cardNum, GroupId)
);

CREATE TABLE absences (
  id    INTEGER PRIMARY KEY AUTOINCREMENT,
  stuID INTEGER NOT NULL REFERENCES students(id) ON DELETE CASCADE,
  PA    INTEGER NOT NULL,        -- 1 = present, 0 = absent
  Note  TEXT,
  Date  TEXT NOT NULL            -- yyyy-MM-dd
);

CREATE VIEW studata AS            -- absences with student and group columns
SELECT absences.id, absences.stuID, students.Name, students.cardNum, students.Note AS snote,
       absences.PA, absences.Note AS anote, absences.Date, students.GroupId, groups.Shift AS Type
FROM absences JOIN students ON students.id = absences.stuID JOIN groups ON groups.id = students.GroupId;

CREATE TABLE Alarms (a1 INTEGER, a2 INTEGER, a3 INTEGER, a4 INTEGER, a5 INTEGER);  -- default 3, 5, 7, 9, 11
CREATE TABLE settings (Key TEXT PRIMARY KEY, Value TEXT);                         -- e.g. the last opened group
```

### Why SQLite

SSA keeps all data on the lecturer's own computer. SQLite fits that exactly: the whole database is one file (easy to back up or copy), it ships inside the app so nothing has to be installed or kept running, it handles far more students and days than a university uses, and every save is a transaction. A database server (SQL Server, MySQL, PostgreSQL) would only add an install step and a service to manage. For the planned sync, SQLite stays on each computer and a small server is added on top.


## Version history

The project went through several iterations. v1–v4 are kept as their own snapshots (`version-1` … `version-4`); `main` holds the latest.

| Version | Highlights |
|---|---|
| **v1** | First prototype (`SSA-2` project). Forms for stages/classes, subjects and a teacher screen, camera + barcode scanning, Excel import/export. Local SQLite through `System.Data.SQLite` / Entity Framework 6. |
| **v2** | Rewritten as the `Login` solution with a new UI. Moved to **SQL Server**. Added sign-up/login, teachers and lessons screens, `Home2` main window, `StudentShow`, `DataShow`. |
| **v3** | Experimental branch on SQL Server: a different set of screens (`Home`, `ControlUser`, `Page_Edite`, `page_show`) and a `.bacpac` database export. |
| **v4** | Back to **SQLite** so it runs with no database server. Single-lecturer flow with activation, absence report, configurable warning levels, Excel import of class lists (WinForms, .NET Framework 4.7.2). |
| **v5.0** | New **WPF / .NET 10** app with a modern, responsive right-to-left design; logic moved to a tested `SSA.Core` library; parameterised SQL, ISO dates, transactional saving, faster report, safer Excel import, database backup. Reads v4 databases; activation removed (open source). |
| **v5.1** (current) | Groups by shift and stage (e.g. صباحي · المرحلة الأولى · مجموعة 1) with a picker in the sidebar; move students between groups; Excel template with an instructions sheet; export of the student list; nicer Excel reports; self-contained release build. |

## Known limitations

- No installer yet: the release is a zip with a single `SSA.exe`.

## Roadmap

- Sync between computers: keep SQLite locally and sync to a small server (e.g. Node) when online.
- A web version (Laravel + Vue) where lecturers scan student IDs with a phone camera.

## Author

Designed and developed by **Ali Qassim** ([@AliQassim2](https://github.com/AliQassim2)). The author is shown in the app (Settings → حول البرنامج), in the sidebar, and in the file details of `SSA.exe`.

If you use SSA in research or coursework, please cite it: GitHub shows a **Cite this repository** button from [`CITATION.cff`](CITATION.cff).

## License

[MIT](LICENSE) © 2025 Ali Qassim. You may use, change and share the code, as long as you keep the copyright notice and the licence.
