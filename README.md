# ZEISS CALYPSO – mérőszobai nyomonkövetés és mérőszobatérkép

.NET 10 webalkalmazás. A ZEISS CALYPSO által írt **`{DMC}start.txt` / `{DMC}end.txt`** fájlokból mérési ciklusokat
képez, és egy webes **mérőszobatérképen** mutatja, hogy melyik gépen mi mérődik, és mennyi idő van hátra.
**Kizárólag fiktív adatokkal fejlesztve, éles Bosch-rendszerhez nem kapcsolódik.**

## A repository tartalma

| Mappa | Projekt |
|---|---|
| gyökér (`ZeissMeasurementTracking.csproj`) | Mérőszobatérkép-prototípus (web, TV-nézet) – fázis 2 alapja |
| [`ZeissFileWatcher/`](ZeissFileWatcher/README.md) | **Fázis 1:** CALYPSO start/end fájlok → mérésindulás (T3) és mérésvég (T4), archiválás, SQL-táblaterv, nyitott kérdések |

## Indítás

**Egy projekt van, NuGet-csomag nélkül** – a vállalati proxy (HTTP 407) mellett is fordul.

| Mit | Hogyan |
|---|---|
| Webes felület | Dupla kattintás a **`run-web.cmd`**-re, vagy a gyökérben: `dotnet run` → **http://localhost:5080** |
| **TV-nézet** (mérőszobai TV) | **http://localhost:5080/?tv** – teljes képernyő, görgetés nélkül, sötét háttér, nagy számok |
| Visual Studio | `ZeissMeasurementTracking.sln` megnyitása → F5 |
| Tesztek | **`run-tests.cmd`**, vagy `dotnet run -- --selftest` |

Alapból **DEMO módban** indul: fiktív START/ZARAS fájlokat ír 6 fiktív gép mappájába, így a teljes lánc
valós időben látható. Éles használathoz az `appsettings.json`-ban: `Web.Demo.Enabled = false`, valamint a
valós gépek (`Room.Machines`), a CALYPSO-mappa (`CalypsoMonitor.WatchDirectory`) és a ciklusidő-export
(`CycleTimeDatabase.FilePath`).

A `run-*.cmd` szkriptek egy üres helyi mappát adnak meg csomagforrásnak, így a restore akkor sem
próbálkozik a nuget.org-gal, ha a gépen az be van állítva.

## Szerkezet

```text
ZeissMeasurementTracking/
├── ZeissMeasurementTracking.csproj   ← az EGYETLEN projekt (nincs PackageReference!)
├── Program.cs                        ← belépési pont: csak "összedrótozás" (Composition Root)
├── appsettings.json                  ← az EGYETLEN beállításfájl
│
├── Domain/                           ÜZLETI SZABÁLYOK – nem függ semmitől (csak Common)
│   ├── Common/          Entity (ősosztály), DomainGuard
│   ├── Entities/        Measurement (5 időbélyeg), MeasurementEvent (nyers START/ZARAS)
│   ├── Enums/           TimestampType, MeasurementStatus, MeasurementEventType, EventMatchOutcome, MeasurementIssues
│   ├── Exceptions/      DomainException és leszármazottai
│   ├── Services/        MeasurementEventMatcher (START ↔ ZARAS párosítás)
│   └── ValueObjects/    ProcessSegment, ProcessDurations, CycleTimeStatistics
│
├── Application/                      BE- ÉS KIMENETI PONTOK: használati esetek + interfészek
│   ├── Abstractions/    IMeasurementRepository, IMeasurementEventRepository, IUnitOfWork, IAppLogger, ICycleTimeSampleSource
│   ├── Contracts/       DTO-k (amit a külvilág lát)
│   ├── Exceptions/      NotFoundException
│   ├── Options/         beállítás-osztályok (párosítás, becslés, terem)
│   ├── UseCases/
│   │   ├── Measurements/       mérések lekérdezése, időbélyegek, átfutási idők
│   │   ├── CalypsoIngestion/   START/ZARAS feldolgozás, dátum-kikövetkeztetés
│   │   └── RoomMap/            térkép-állapot, hátralévő idő becslése
│   └── DependencyInjection.cs
│
├── Common/                           KÖZÖS: állandók (AppConstants), dátum/időtartam formázás
│
├── Infrastructure/                   MINDEN, AMI "KÜLSŐ": fájlrendszer, tárolás, web, tesztek
│   ├── Calypso/         START/ZARAS parser és fájlfigyelő
│   ├── Configuration/   AppSettings (appsettings.json beolvasása), WebSettings, ContentRoot
│   ├── Demo/            demo-szimulátor + fiktív ciklusidő-export (CSV)
│   ├── Estimation/      ciklusidő-adatbázis (CSV-export) olvasása
│   ├── Logging/         konzol + napi naplófájl
│   ├── Persistence/     tárolás (most JSON-fájl; később SQL Server / EF Core)
│   ├── Web/             REST API, háttérfigyelő, felhasználói felület (wwwroot: HTML/CSS/JS)
│   ├── Tests/           beépített tesztek + architektúra-teszt
│   └── DependencyInjection.cs
│
├── Properties/          launchSettings.json (Visual Studio / dotnet run)
└── (Migrations/)        később, az EF Core bevezetésekor
```

### A rétegek szabálya

A függőség mindig **befelé** mutat: `Infrastructure → Application → Domain`, a `Common`-t mindenki használhatja.
A Domain nem tud fájlokról, webről vagy tárolásról; az Application csak interfészeket lát (pl. `IMeasurementRepository`),
a megvalósítás az Infrastructure-ben van.

Mivel ez most **egyetlen projekt**, a fordító ezt már nem kényszeríti ki. Ezt a
`Infrastructure/Tests/ArchitectureTests/LayerDependencyTests` pótolja: végignézi a lefordított kódot (a metódustörzseket
is), és hibát jelez, ha pl. a Domain az Infrastructure-re vagy az Application az Infrastructure-re hivatkozik.
**Ezt a tesztet érdemes minden nagyobb módosítás után lefuttatni.**

### Tesztek – miért nem xUnit?

Az xUnit NuGet-csomag, és egyetlen projektben egy hiányzó csomag az egész alkalmazás fordítását megakasztaná.
Ezért az `Infrastructure/Tests` egy kis beépített futtatót használ (`[Fact]`, `[Theory]`, `[InlineData]`, `Assert` –
ugyanazokkal a nevekkel, mint az xUnit), így a tesztek később egyszerűen átvihetők egy külön xUnit-projektbe.
A tesztkód belekerül a lefordított programba (kis méret, futás közben nem csinál semmit).

## Hogyan működik

### 1. START/ZARAS → mérési ciklus

* **Formátum** (megerősítve, 2026.12.): a CALYPSO minden DMC-hez saját fájlokat ír a közös mappába:
  `{DMC}start.txt` és `{DMC}end.txt`, tartalmuk `14:33:51                192161` (idő, szóközök, gépszám, CRLF).
  A **DMC a fájlnévből** jön, az eseménytípus a név végéből. A mappa minden ilyen fájlját figyeljük, a többit
  (pl. `notes.txt`) figyelmen kívül hagyjuk. Minden formai elem állítható (`CalypsoMonitor`, `CalypsoMonitor.Format`);
  a régi, két fix nevű fájlos formátum (`START.txt`, DMC a tartalomban) is beállítható.
* **Dátum:** a fájl csak időt tartalmaz. A dátum a fájl utolsó módosítási idejéhez **legközelebb eső** nap
  (éjfélen átnyúló mérés is helyes). Nagy eltérésnél `DateUncertain` jelzés.
* **Biztonságos fájlkezelés:** FileSystemWatcher + 2 mp-es ellenőrzés → várakozás, amíg a fájl nem változik →
  olvasás a CALYPSO zárolása nélkül → tartós másolat a saját `calypso-work/inbox` mappába → feldolgozás →
  **csak sikeres mentés után** archiválás. A forrásfájlhoz alapból nem nyúlunk (`SourceFileHandling = KeepSource`).
* **Mit dolgoztunk már fel:** `calypso-work/captured.log` (fájlnév + méret + módosítási idő). Újraindításkor így
  semmi sem kerül be kétszer; ha ugyanazt a DMC-t újramérik és a fájlok felülíródnak, az új változat feldolgozásra kerül.
  A `MaxFileAge`-nél (2 nap) régebbi fájlokat nem dolgozzuk fel (első indításkor a mappában maradt régi fájlok).
* **Párosítás** (azonos DMC + gépszám, időrend): START→END = egy ciklus, saját `MeasurementId`-val.
  Kezeli: START END nélkül, END START nélkül, ismételt mérés, duplikátum, sorrenden kívüli érkezés, újraindítás.
* **Hálózati meghajtó (S:):** a meghajtóbetű csak a bejelentkezett felhasználónak létezik. Ha a program
  szolgáltatásként / más felhasználóval fut, a teljes hálózati utat (`\\szerver\megosztás\…`) kell megadni.
  Hálózati mappán a FileSystemWatcher kevésbé megbízható – ezért fut mellette időszakos ellenőrzés is.
* **A mappa mérete:** ha a fájlok a mappában maradnak, az idővel nőni fog (DMC-nként 2 fájl). Néhány ezer fájl nem
  gond; ha senki nem takarítja, érdemes lehet a `MoveSource` módot bekapcsolni (csak ha a CALYPSO-nak nincs szüksége
  a fájlokra).

**Korlát:** a FileSystemWatcher nem garantál minden értesítést, ezért fut mellette időszakos ellenőrzés is.
Mivel minden DMC saját fájlt kap, a gépek nem írják felül egymás eseményeit; adat csak akkor veszhet el, ha
ugyanannak a DMC-nek a fájlját az ellenőrzési perióduson belül kétszer írják felül. Ezt utólag a
`StartMissing` / `EndMissing` jelzés mutatja.

### 2. Mérőszobatérkép és hátralévő idő

* **Foglalt gép:** a legutóbbi esemény egy nyitott mérés (START van, ZARAS nincs).
* **Hátralévő idő** = várható ciklusidő − eltelt idő. A várható ciklusidő forrása:
  1. **ciklusidő-adatbázis** (CSV-export, `CycleTimeDatabase` – oszlopnevek állíthatók),
  2. ha ott nincs elég adat: **saját előzmények** (automatikusan gyűlik a lezárt ciklusokból).

  Először *alkatrész + gép*, utána *alkatrész bármely gépen*; legalább 3 minta; **átlag a kiugró értékek nélkül**.
  A felület kiírja a forrást és a mintaszámot; ha nincs adat: „nincs becslés”.
* **Állapotok:** mér / túllépés (+15%) / szabad / ismeretlen (12 óránál régebben nyitott → valószínűleg elveszett ZARAS).
* **FELTÉTELEZÉS:** a DMC első 10 számjegye a cikkszám (`Estimation.PartKeyPattern`) – **valós DMC-ken ellenőrizendő.**

### 3. API (csak olvasható – felület, később Power BI)

| Végpont | Tartalom |
|---|---|
| `GET /api/room` | térkép-pillanatkép (gépek, aktuális mérés, hátralévő idő) |
| `GET /api/events?count=25` | legutóbbi START/ZARAS események és párosításuk |
| `GET /api/measurements` (`?dmc=…`) | mérések az öt időbélyeggel és időtartamokkal |
| `GET /api/measurements/{id}` | egy mérés |
| `GET /api/lead-time-summary` | átfutási / veszteségidő-összesítés szakaszonként |
| `GET /api/status` | figyelt mappák, demo mód, adatfájl |

### Megjelenítés a mérőszobai TV-n

**Javasolt:** egy PC a mérőszobában futtatja a programot, és HDMI-n hajtja a TV-t; a böngésző teljes képernyőn a
`http://localhost:5080/?tv` címet mutatja (Chrome/Edge: `--kiosk http://localhost:5080/?tv`). Így a weboldalt
**nem kell a hálózatra kiengedni** (nincs szükség tűzfalszabályra), csak az S: meghajtót kell elérnie a PC-nek.

A TV-nézet: görgetés nélkül kitölti a képernyőt (1280×720, 1366×768, 1920×1080 kipróbálva), sötét háttér,
egérkurzor nélkül, 5 mp-enként frissül, és 6 óránként újratölti magát (programfrissítés után is az új felület fut).
Ha a szerver nem érhető el, piros sáv jelzi, és az utolsó ismert állapot marad látható.

### Hálózati elérés

Alapból csak a futtató gépen érhető el. Ha a TV saját böngészője vagy más gépek is nézik:
`Web.Urls = "http://0.0.0.0:5080"` – **IT-engedély és tűzfalszabály kell**, és **nincs bejelentkezés**, ezért csak belső hálózaton.

## Mi került ki az átszervezéskor (és hol van)

Az előző, több projektből álló változat a git-előzményekben megtalálható (`git log`).

| Kikerült | Miért | Visszahozható |
|---|---|---|
| EF Core + SQLite tároló | NuGet-csomag – egy projektben az egész fordítást megakasztaná | NuGet-hozzáférés után, SQL Serverrel, a `Migrations/` mappával együtt |
| Konzolos menü (ConsoleApp), Watcher | a webes alkalmazás az egyetlen belépési pont | – |
| Régi 8 oszlopos CSV-import, mintaadat-feltöltő | a CALYPSO-figyelő és a demo-szimulátor váltja ki | – |
| xUnit tesztprojekt | NuGet; helyette beépített futtató | külön xUnit-projektként, ha a NuGet működik |

## Következő lépések

1. A START.txt formátumának igazolása valós (anonimizált) mintán.
2. A DMC → cikkszám szabály igazolása; a ciklusidő-adatbázis exportjának oszlopai.
3. A valós gépek, elrendezésük és CALYPSO-exportmappáik.
4. CALYPSO-oldali kérdések: törölhető-e a forrásfájl; lehet-e időbélyeg a fájlnévben / hozzáfűzős napló.
5. NuGet-hozzáférés (belső NuGet-tükör), majd SQL Server + EF Core Migrations; Power BI.
6. Ha több kijelzőn kell: futtató gép + IT-engedély, szükség esetén bejelentkezés.
