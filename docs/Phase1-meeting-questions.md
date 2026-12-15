# Phase 1 – automatic measurement start/end from CALYPSO: open questions

## Already decided

| | Timestamp | Source |
|---|---|---|
| T1 | Registered | existing MS SQL database – unchanged |
| T2 | Checked in | existing MS SQL database – unchanged |
| T3 | **Measurement start** | **new** – automatic, CALYPSO file `{DMC}start.txt` |
| T4 | **Measurement end** | automatic, CALYPSO file `{DMC}end.txt` (today entered by the operator's OK) |

- The existing system and its tables are **not changed**. The operator's **OK press stays** (it also creates the
  PDF report) and gets a new meaning: "operator confirmed". OK − T4 = how long the operator took to react.
- T3 and T4 go into a **new, separate table** in the big MS SQL database, linked to the existing data by **DMC**.
- Each machine writes its files into **its own folder**. Processed files are **archived** (moved to an archive folder).
- A prototype exists that does all of this with a local data file instead of the database.

---

## For the CALYPSO programmer (colleague writing the TXT files)

1. **Format:** the exact content of the file. Recommended: **date + time + machine**, e.g.
   `2026-12-14 14:33:51<TAB>192161`. A time without a date works, but then the date has to be guessed from the
   file's timestamp (risky around midnight or if a file is copied later).
2. **When exactly** is the start file written: when the program starts, or when the probe starts measuring?
   And the end file: when the last feature is measured, or when the report is created?
3. **Aborted measurement:** what is written if a measurement is stopped or crashes? Nothing? A start again on restart?
   An end anyway?
4. **Same DMC measured again:** is the old file overwritten, or is a new file name used?
5. Are the start/end commands in **every measurement program**, on **every machine**, or only some (pilot)?
6. **Encoding / special characters:** plain ASCII is assumed. Can a DMC ever contain characters not allowed in
   file names (`\ / : * ? " < > |`)?

## For the database owner

7. **Primary key of the existing table:** is it the DMC? Can **the same DMC be registered more than once**
   (re-measurement, part sent back)? If yes, what identifies one registration?
8. **New table:** OK to create `dbo.CalypsoMeasurement` as in `sql/CreateCalypsoMeasurement.sql`
   (own Id as primary key, DMC as an indexed column)? Same database, or a separate one on the same server?
9. **Access:** which account will the app use? It needs **insert/update on the new table only**
   (and read on the existing table, only if reports are built from the app).
10. **Time:** are the existing timestamps stored in local factory time (not UTC)? The new table should match.

## For the measurement room / operators

11. How many measurements per day, per machine (roughly)? Which machines take part in phase 1 – all of QMM7, or a pilot?
12. Can a part be measured on one machine, then **again on another machine**? Is that one measurement or two?
13. Is there anything an operator does **between the end of the measurement and pressing OK** that should be
    counted as work (checking results, unloading)? This decides how "operator delay" is interpreted.

## For IT

14. **Folders:** the exact network path of each machine's folder (`\\server\share\…`, not only `S:`), and where
    the **archive folder** should be. Does the app's account have **read + move/delete** rights there?
15. **Which PC runs the app?** Can it stay on 24/7 (no sleep, restarts after updates), under which user account?
    Should it start automatically (scheduled task at log-on, or a Windows service)?
16. Are the clocks of the CALYPSO PCs synchronised with the domain? (T4 − T3 is only correct if they are.)
17. The MS SQL driver for C# is a NuGet package: OK to install it from a USB copy / internal source on the PC?

## Definition of done for phase 1 (proposal – to agree)

18. For **one week**, on the agreed machines, **every measurement** has T3 and T4 in the new table, linked to its
    DMC, with **no operator input**, and no files left unprocessed in the machine folders.
