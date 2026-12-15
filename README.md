# ZeissFileWatcher – letöltés (Windows 64-bit)

**[ZeissFileWatcher-0.1.0-win-x64.zip letöltése](https://github.com/nagykrisCs/R-NSzobaDigitalizalasa/raw/download/ZeissFileWatcher-0.1.0-win-x64.zip)** (~32 MB)

Ez a branch csak a kész programot tartalmazza. A forráskód a `main` branchen van.

## Használat
1. Csomagold ki egy mappába (pl. `C:\ZeissWatcher`).
2. Állítsd be az `appsettings.json`-t (gépmappák, archívum, adatfájl).
3. Indítsd: `ZeissFileWatcher.exe` (leállítás: Ctrl+C).
   - Próba CALYPSO nélkül: `ZeissFileWatcher.exe --create-test-files`, majd `ZeissFileWatcher.exe --list`.

Nem kell hozzá .NET-et telepíteni (a futtatókörnyezet benne van az EXE-ben).
Első indításkor a Windows figyelmeztethet („A Windows megvédte a számítógépet”), mert az EXE nincs digitálisan aláírva:
*További információ → Futtatás mindenképp*.

| Verzió | Forrás commit (main) | SHA-256 |
|---|---|---|
| 0.1.0 | 48ec1ae | `edf9d71c2eb84957470430b31c5118d0715b54cced99ab4c6ab6cc63397c75f1` |
