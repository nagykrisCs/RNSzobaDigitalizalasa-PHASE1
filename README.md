# ZEISS CALYPSO File Watcher – prototype

Minimal .NET 10 console app: watches a folder, detects new CALYPSO measurement files, parses them and
prints the result. **No NuGet packages, no database, no START/END matching, source files are never modified.**

## Run

```bash
dotnet run
```
Watches `C:\ZeissTest` (created if missing). Another folder: `dotnet run -- "D:\Some\Folder"`. Stop with **Ctrl+C**.

## File format

| | Example |
|---|---|
| File name | `45320306810000000000z09052314150853start.txt` / `…end.txt` → DMC + event type |
| Content | `14:33:51<TAB>192161` → time (HH:mm:ss) + machine number |

Fields may be separated by a TAB **or** by spaces (real CALYPSO files have been seen with both).

## Files

| File | Responsibility |
|---|---|
| `Program.cs` | Entry point: folder argument, Ctrl+C, console output |
| `MeasurementFileWatcher.cs` | Detection (FileSystemWatcher + periodic rescan), retries, duplicate protection |
| `MeasurementFileParser.cs` | File name → DMC + event type; content → time + machine |
| `MeasurementEvent.cs` | The parsed event (record) |

## Behaviour

- **Detection:** FileSystemWatcher for immediate events, plus a rescan every 5 s for anything the watcher missed
  (it can drop events, e.g. on network drives). Only files written after start-up are processed.
- **Locked / empty / half-written files:** retried every 0.5 s, up to 20 times; then a warning is printed.
  Files are read without locking them, so CALYPSO is never blocked.
- **Duplicates:** each file version is processed once, and the same content of the same file is reported once
  (touching a file does not re-report it). If the file is rewritten with new content (the same DMC measured
  again), it is reported again. The list is kept in memory, so it starts empty after a restart.

## Extending

Subscribe to `MeasurementFileWatcher.MeasurementDetected` – it delivers a `MeasurementEvent`. Saving to a
database or START/END matching can be added there without touching the detection logic.
