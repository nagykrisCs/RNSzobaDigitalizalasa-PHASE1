# ZEISS CALYPSO measurement collector – phase 1 prototype

Watches one folder per measuring machine for CALYPSO `{DMC}start.txt` / `{DMC}end.txt` files, pairs them into
measurements (**T3 start, T4 end**), saves them, and archives the TXT files.
.NET 10 console app, **no NuGet packages**. Storage is a local JSON file shaped exactly like the future MS SQL
table (`sql/CreateCalypsoMeasurement.sql`).

## Try it on your PC

1. Check `appsettings.json` (defaults: `C:\ZeissTest\192161`, `C:\ZeissTest\192162`, archive and data under `C:\ZeissTest`).
2. Start the watcher:
   ```bash
   dotnet run
   ```
3. In a second window, create a sample start + end file (or copy real CALYPSO files into a machine folder):
   ```bash
   dotnet run -- --create-test-files
   ```
4. Show what was stored:
   ```bash
   dotnet run -- --list
   ```
Stop the watcher with **Ctrl+C**. Logs: `C:\ZeissTest\Logs`.

## Files

| Folder | What | Files |
|---|---|---|
| `Domain/` | The measurement row and its rules | `CalypsoMeasurement.cs`, `MeasurementFileEvent.cs` |
| `Application/` | Pairing start/end into rows; storage interface | `MeasurementRecorder.cs`, `IMeasurementRepository.cs` |
| `Infrastructure/Files/` | Reading, watching, archiving the TXT files | `CalypsoFileParser.cs`, `FolderWatcher.cs`, `FileArchiver.cs` |
| `Infrastructure/Persistence/` | Local JSON "table" (later: MS SQL) | `JsonMeasurementRepository.cs` |
| `Infrastructure/Configuration/` | `appsettings.json` | `AppSettings.cs` |
| `sql/` | Draft table for the MS SQL database | `CreateCalypsoMeasurement.sql` |
| `docs/` | Open questions for the team | `Phase1-meeting-questions.md` |

## How it works

- **File name** → DMC + start/end. **Content** → time (or date + time) and machine number, separated by TAB or spaces.
  Without a date in the file, the date is taken from the file's last-modified time (closest day, midnight-safe).
- **Detection:** FileSystemWatcher per folder + rescan every 5 s. Files already waiting at start-up are processed.
  A missing folder (network down) is reported and picked up again when it is back.
- **Reading:** never locks the file; retries while it is locked, empty or half-written. Still invalid after
  20 tries → moved to `Archive\_errors` with a `.reason.txt`.
- **Pairing** (same DMC + same machine): start → new row (`Running`); end → completes the latest running start
  (max. 12 h earlier) → `Completed`. End without start → `EndWithoutStart`. A second start before any end →
  the first becomes `StartWithoutEnd` (aborted). Repeated files → detected as duplicates.
- **Archive only after saving:** if saving fails, the file stays in the folder and is retried automatically.
  `AfterProcessing`: `Archive` (default, → `Archive\{machine}\{date}\`), `Keep`, or `Delete`.

## Next steps (after the meeting)

- Confirm the file format (date in the file?), the folder paths and the archive location.
- Create the MS SQL table; add an SQL implementation of `IMeasurementRepository`
  (needs the `Microsoft.Data.SqlClient` package).
- Run it on the agreed PC as a scheduled task / service.
