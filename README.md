# ZEISS CALYPSO measurement tracking

Background service (.NET 10) that captures the **actual start and end** of every ZEISS CALYPSO measurement from
the `{DMC}start.txt` / `{DMC}end.txt` files, stores each event in **SQL Server**, pairs them into measurement cycles
and calculates the **actual measurement duration** – independent of when an operator confirms the measurement.

```text
CALYPSO folders ─► watcher + periodic rescan ─► parser ─► date resolution ─► matching ─► SQL Server (EF Core)
                     (FileSystemWatcher)          (DMC, time, machine)   (HH:mm:ss → date)  (START ↔ END)
```

Status: **local prototype**, fully tested against a local SQL Server in Docker. Production paths, schema and
hosting are not confirmed yet (see [Assumptions](#assumptions) and [Open questions](#open-questions)).

## Quick start (local)

Prerequisites: .NET 10 SDK, Docker Desktop. NuGet restore must work (not behind the corporate proxy).

1. Local SQL Server – copy `.env.example` to `.env`, choose a password, then:
   ```bash
   docker compose up -d
   ```
2. Connection string – stored outside the repository (user secrets), same password as in `.env`:
   ```bash
   dotnet user-secrets set "ConnectionStrings:MeasurementDb" "Server=localhost,1433;Database=ZeissMeasurements;User Id=sa;Password=<your password>;TrustServerCertificate=True"
   ```
3. Start the service (creates the database schema automatically in Development; Ctrl+C to stop):
   ```bash
   dotnet run
   ```
4. In a second terminal, simulate a measurement and look at the result:
   ```bash
   dotnet run -- --create-test-files
   ```
   ```bash
   dotnet run -- --list
   ```

Local folders: `local-data/calypso/192161`, `local-data/calypso/192162` (see `appsettings.Development.json`).
Any file named `{DMC}start.txt` / `{DMC}end.txt` with content `HH:mm:ss<TAB>machine` dropped there is processed.

| Command | What it does |
|---|---|
| `dotnet run` | Run the service continuously |
| `dotnet run -- --once` | Process everything currently in the folders, then exit |
| `dotnet run -- --list` | Latest 50 measurements from the database |
| `dotnet run -- --migrate` | Create/update the schema (local development only) |
| `dotnet run -- --create-test-files` | Write a sample START + END pair into the first folder |

### Tests

```bash
dotnet test
```
Unit tests always run. The SQL Server integration tests run when `ZEISS_TEST_SQL` points to a server
(each test creates and drops its own database), e.g. on Windows PowerShell:
```bash
$env:ZEISS_TEST_SQL = "Server=localhost,1433;User Id=sa;Password=<your password>;TrustServerCertificate=True"
```
Covered: parsing, date resolution (incl. midnight, late processing), all matching scenarios, restarts, duplicate
notifications, overwritten files, out-of-order events, invalid files, missing dates, stale measurements,
archiving, and database outages.

## Structure

One application project (layers as folders) + one test project.

| Folder | Responsibility |
|---|---|
| `Domain/` | `Measurement`, `MeasurementEvent`, `FileProcessingRecord`, statuses; `Services/MeasurementMatcher` (pairing rules, no database code) |
| `Application/` | `MeasurementFileProcessor` (one file = one transaction), `TimestampResolver` (date resolution), `IMeasurementStore` |
| `Infrastructure/Files/` | `FolderWatcher`, `CalypsoFileParser`, `FileArchiver` |
| `Infrastructure/Persistence/` | EF Core `MeasurementDbContext`, table mappings, `EfMeasurementStore`, migrations |
| `Infrastructure/Hosting/` | Worker service, DI registration, command-line helpers |
| `tests/ZeissFileWatcher.Tests/` | Unit + SQL Server integration tests |
| `sql/CreateSchema.sql` | Idempotent SQL script of the schema (for the database owner – nothing is applied automatically in production) |

## Database (provisional local schema)

| Table | Content |
|---|---|
| `Measurements` | One row per measurement cycle: `DmcId`, `MachineNumber`, `StartedAt`, `FinishedAt`, `ActualDurationSeconds`, `Status`, `RequiresReview` + `ReviewReason`, `PartsId` (see below) |
| `MeasurementEvents` | Every START/END exactly as read: raw CALYPSO time, resolved date-time, **how the date was resolved** (method, reference time, deviation, reliable yes/no), source file, link to its measurement |
| `FileProcessingLog` | Every handled file version (unique fingerprint = file name + content hash): makes processing idempotent across restarts |

Mapping to the production design discussed so far (`MeasurementTimeStamps` linked to `Parts.id`): the column
`PartsId` exists but is **not filled locally** – the lookup "latest `Parts` row with this `SerialNumber` (DMC),
checked in before the START" needs the real `Parts` table. Mapping to the final schema means changing
`Infrastructure/Persistence` only; the matching logic does not change.

Schema changes: `dotnet ef migrations add <Name> --output-dir Infrastructure/Persistence/Migrations`, then
`dotnet ef migrations script --idempotent -o sql/CreateSchema.sql`.

## How it works

**Dates.** CALYPSO writes only `HH:mm:ss`. The date comes from the file's **last-write time** (configurable:
creation time): the day on which the CALYPSO time is closest to it – so `23:59:50` written at `00:00:04` belongs
to the previous day, and measurements across midnight work. The current system date is never used. Every event
stores the raw time, the method, the reference timestamp and the deviation; if the deviation exceeds
`MaxDeviation` (15 min) the date is flagged **unreliable** and the measurement **requires review**. Without any
usable timestamp the event is stored without a date and not paired.

**Matching** (same DMC + same machine, chronological, max. 12 h apart):
START → new `InProgress` measurement · END → completes the latest START before it (`Completed`, duration =
END − START) · END first → `WaitingForStart`, completed when its START arrives · a newer START before any END →
the older one becomes `Incomplete` · no END within 12 h → `Incomplete` · same timestamp again → duplicate, ignored ·
two possible pairings, or a second different END → stored, linked and **flagged for review**, never guessed.

**Reliability.** FileSystemWatcher + full rescan every 5 s (also after restarts and network outages) · files read
without locking them, retried while locked/empty/half-written · each file is stored in one transaction
(event + measurement + log) · if the database is down the file stays and is retried; processing pauses
briefly · invalid files are logged once and not retried until they change · source files are **kept** by default
(`Monitoring:AfterProcessing` = `Archive`/`Delete` only once CALYPSO's workflow allows it).

## Production notes

- **Connection string:** never in `appsettings.json`. On the server use the environment variable
  `ConnectionStrings__MeasurementDb`; with a Windows service account, prefer `Integrated Security=True` (no password at all).
- **Schema:** applied by the database owner with `sql/CreateSchema.sql`. `Database:ApplyMigrationsOnStartup` stays `false`.
- **Folders:** full network paths (`\\server\share\...`). Mapped drives like `S:` do not exist for a service account.
- **Windows Service** (run from the publish folder, as administrator):
  ```bash
  sc.exe create "ZEISS Measurement Tracking" binPath= "C:\Services\ZeissTracking\ZeissFileWatcher.exe" start= delayed-auto obj= "DOMAIN\svc-account" password= "<password>"
  ```
  Without a service, `ZeissFileWatcher.exe` can run in a console for a pilot.
- **Windows EXE:** `dotnet publish -c Release -r win-x64 -o publish` (self-contained, no .NET needed on the server),
  or the GitHub Actions workflow *Release ZeissFileWatcher*.

## Assumptions

- File format: `{DMC}start.txt` / `{DMC}end.txt`, content `HH:mm:ss<TAB>machine` (spaces also accepted).
- The file's last-write time is written at (or within 15 min of) the CALYPSO event. **Not yet validated** against
  real CALYPSO output.
- A machine measures one part at a time (basis for marking an older START as `Incomplete`).
- A START and its END are at most 12 h apart (`Processing:MaxMeasurementDuration`).
- All times are local factory time without time zone (as in the existing database).
- IDs are ascending but **not gap-free** (SQL Server may skip numbers after a restart); they are not to be used as counters.

## Open questions

1. Can the authoritative calendar date be obtained, or is the file timestamp good enough? (Validate with real files.)
2. Are files of a repeated measurement of the same DMC overwritten? (Handled: a changed file is a new event.)
3. Can CALYPSO generate unique file names per measurement cycle?
4. Are files written directly to the shared folder, or copied there afterwards? (Copying changes the creation time.)
5. Does CALYPSO write files atomically? (Handled defensively: retries until the content is complete.)
6. The definitive production SQL schema and the `Parts` lookup rule.
7. Hosting: central server or dedicated measurement-room PC.
8. Service account and folder/database permissions.

Earlier meeting questions: [`docs/Phase1-meeting-questions.md`](docs/Phase1-meeting-questions.md).
