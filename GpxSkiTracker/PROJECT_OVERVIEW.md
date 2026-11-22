# GpxSkiTracker – přehled projektu

## 1. Co aplikace dělá

GpxSkiTracker je aplikace pro **Windows Phone 8.1 (Silverlight)**. Nahrává GPS polohu při lyžování a pak z ní zjišťuje, kolik jízd člověk udělal:

1. **Nahrává** GPS body (lat, lon, výška, přesnost, UTC čas a časová zóna v minutách) co nejhustěji a průběžně je ukládá, aby je nepřeslo ani pád aplikace nebo restart telefonu.
2. **Analyzuje** záznam a rozdělí ho na sekce: **Downhill** (sjezd), **Uphill** (výjezd lanovkou/vlekem), **Waiting** (čekání ve frontě) a **Transfer** (přesun po rovině).
3. **Rozpozná sjezdovky a lanovky** podle definice střediska v XML (zatím jen Jasná, Slovensko). U jízdy tak ukáže, jakou sjezdovkou nebo lanovkou byla.
4. **Zobrazuje výsledky** v seznamu jízd, na mapě (Mapy.com zimní dlaždice s obarvenou trasou), ve výškovém grafu a na živé dlaždici na úvodní obrazovce.
5. **Archivuje** ukončené záznamy a umožňuje je později znovu analyzovat.

Cílová platforma: `WindowsPhone v8.1`, Silverlight, C# s jazykem na úrovni C# 6 (`?.`, `=>`). Hlavní závislosti: Mapsui 0.4.1, BruTile, Newtonsoft.Json, WriteableBitmapEx. Mapsui, BruTile a Newtonsoft.Json jsou v projektu odkazované, ale kód je podle mě nevolá. Ověř to, než je odstraníš. Texty v UI jsou česky.

---

## 2. Struktura repozitáře

```
GpxSkiTracker/
├─ App.xaml(.cs)                    Vstup aplikace, životní cyklus (launch/activate/deactivate/close)
├─ MainPage.xaml(.cs)               Jediná skutečná stránka – Panorama se 4 panely
├─ MapPage.xaml(.cs)                Prázdný placeholder (není v .csproj, nepoužívá se)
├─ MapyCzWinterTileSource.cs        TileSource pro Microsoft.Phone.Maps (zbytek ze starší verze mapy)
├─ LocalizedStrings.cs, Resources/  Šablonové lokalizační soubory (AppResources.resx)
├─ Package.appxmanifest, Properties/WMAppManifest.xml   Manifesty, oprávnění
│
├─ ViewModels/                      Stav aplikace a perzistence
│   ├─ MainViewModel.cs             Celé „srdce“ aplikace (~2800 řádků)
│   ├─ GpsSample.cs                 Jeden zaznamenaný GPS bod
│   ├─ BatteryReading.cs            Záznam stavu baterie
│   ├─ TrackSessionState.cs         Serializovaný stav aktuální session (+ enum TrackingSessionStatus)
│   ├─ ArchivedTrackSession.cs      Obsah archivovaného záznamu (vzorky + baterie)
│   ├─ ArchivedTrackItem.cs         Položka seznamu v záložce „archiv“
│   ├─ AnalysisRideItem.cs          Položka seznamu v záložce „jízdy“
│   └─ ItemViewModel.cs             Šablonový zbytek
│
├─ Analysis/
│   ├─ Models/                      TrackPoint, SkiSection, SkiSectionType, SkiRunAnalysisResult,
│   │                               SkiRunAnalysisProgress, AnalysisOptions
│   ├─ ResortMetadata/Models/       ResortDefinition, LiftDefinition, SlopeDefinition, StationDefinition,
│   │                               GeoPoint, ResortBounds, SlopeGate, SlopeDetectionMode, ResortCatalog(+Item)
│   └─ Services/
│       ├─ SkiRunAnalyzer.cs        Algoritmus rozdělení trasy na sekce + detekce sjezdovek/lanovek
│       ├─ GeoDetectionHelpers.cs   Geometrie: bod v polygonu, vzdálenosti, pokrytí lanovky
│       └─ ResortMetadataLoader.cs  Načtení XML se střediskem z resource
│
├─ Controls/
│   ├─ TileMapControl.xaml(.cs)     Vlastní mapa (dlaždice + vykreslená trasa)
│   └─ TileMapControl.txt           Stručná dokumentace ovládacího prvku
│
├─ Data/Resorts/                    resorts.xml (katalog), jasna.xml (lanovky, sjezdovky), jasna.png
├─ Resources/icons/, Resources/Mii.png   Ikony typů jízd/lanovek (embedded resources), overlay na dlaždici
├─ Assets/                          Loga, tile obrázky, pozadí panoramy
│
├─ LiveAnalysisPatch.txt            Historická poznámka (patch pro živou analýzu) – už je zapracovaný
├─ RenderLiveTileImage_new.cs       Odložený experimentální kód (není v .csproj)
└─ githubcopilotchat_1.txt, _2.txt  Záznamy konverzací, jak projekt vznikal (referenční)
```

Poznámky:
- `Bin/`, `obj/` jsou build výstupy.
- `MapPage`, `RenderLiveTileImage_new.cs`, `LiveAnalysisPatch.txt` nejsou součástí kompilace. Slouží jen jako reference nebo zbytek.

---

## 3. Uživatelské rozhraní ([MainPage.xaml](MainPage.xaml))

`MainPage` je `Panorama` se čtyřmi panely. `DataContext` je statický `App.ViewModel`.

| Panel | Obsah |
|---|---|
| **Nahrávání** | Tlačítka Start / Pause / Stop / Warmup, stav, čas poslední analýzy. Aktuální GPS (lat, lon, výška, přesnost). Stav záznamu (počet bodů, čas posledního bodu, timezone). Ruční výškový graf (08:30–16:30) kreslený do `Canvas`. |
| **mapa** | Sdílená instance `TileMapControl`, ukazuje **všechny** sekce obarvené podle typu. |
| **jízdy** | Souhrn session (km, čas, počet výjezdů a sjezdů), stav analýzy, seznam jízd (`AnalysisRideItem`) a pod ním mapa vybrané jízdy. Souhrn a seznam scrollují společně. |
| **archiv** | `LongListSelector` s uloženými záznamy. Během nahrávání je v něm navíc „živý“ záznam. Klepnutím se spustí analýza. |

Důležité chování v [MainPage.xaml.cs](MainPage.xaml.cs):
- **Jedna sdílená mapa** (`sectionsMapControl`) se přesouvá mezi panely „mapa“ a „jízdy“ (`MoveSectionsMapTo`). Mapa se tak načítá jen tam, kde je potřeba, což snižuje riziko zamrznutí telefonu.
- `ViewModel.AnalysisUpdated` překreslí mapu podle toho, který panel je zrovna aktivní.
- Barvy sekcí na mapě (`GetSectionColor`): sjezd, výjezd a čekání/přesun mají každý svou barvu. Čekání a přesun jsou obojí fialové.
- `EstimateZoom` odhadne zoom podle úhlopříčky trasy.
- Stop se potvrzuje dialogem. Po potvrzení volá `StopTrackingAndArchiveCurrentSession()`.

---

## 4. ViewModel ([MainViewModel.cs](ViewModels/MainViewModel.cs))

Je to jediný velký ViewModel (`INotifyPropertyChanged`). Dá se rozdělit na tyto oblasti:

### 4.1 Nahrávání GPS
- `StartTracking / PauseTracking / StopTracking / StopTrackingAndArchiveCurrentSession` a stavový automat `TrackingSessionStatus` (Stopped / Running / Paused).
- Používá `GeoCoordinateWatcher(GeoPositionAccuracy.High)` s `MovementThreshold = 0`.
- Navíc **`forcedSampleTimer` (2 s)**: čte `watcher.Position` i když událost nepřijde, aby vznikaly body i při stání.
- `AddSample` zahazuje body, které přišly do 900 ms po předchozím a jsou blíž než 1 m. Při každém uloženém bodu se aktualizuje UI a po 30 s od poslední perzistence se uloží stav.
- **Warmup**: každých 5 s čte GPS a ukazuje polohu, ale body neukládá. Slouží k předehřátí GPS fixu před startem.
- Při nahrávání se vypíná zhasínání displeje (`UserIdleDetectionMode = Disabled`).

### 4.2 Perzistence a obnova po pádu
- Stav session se ukládá do Isolated Storage v `gps-session.xml` (`TrackSessionState`). Ukládá se přes `SaveStateAtomically` a existuje záloha se suffixem `-backup`. `LoadState` při poškození primárního souboru načte zálohu a obnoví ji jako primární.
- Autosave každou minutu (`autoSaveTimer`), po 30 s od předchozího uložení při přidání bodu a při každém ticku power monitoru (10 s).
- `App.Application_Deactivated` a `RunningInBackground` volají `SaveState()`. `LoadData`/`LoadState` při startu **automaticky obnoví nahrávání**, pokud stav byl Running.
- Po Stopu se session archivuje do `track_yyyy-MM-dd_HH_mm_ss.xml` a přidá do indexu `gpx-archive-index.xml` (seznam `ArchivedTrackItem`). Výchozí stav se vynuluje.
- `BuildGpx` umí vytvořit GPX z bodů. Archiv se ale ukládá jako vlastní XML (vzorky + baterie).

### 4.3 Baterie
`powerMonitorTimer` (10 s) zapisuje `BatteryReading` (procenta, zda je displej vzhůru). Běží i při Pause. Data se ukládají se session a do archivu, slouží k pozdější analýze spotřeby.

### 4.4 Analýza záznamu
- `AnalyzeArchivedTrackAsync(item)`: načte archiv, převede `GpsSample` na `TrackPoint`, spustí `SkiRunAnalyzer` na pozadí a ukazuje průběh (progress bar).
- `AnalyzeCurrentSessionAsync()`: totéž nad živou session.
- `DetectSlopesAndLifts` najde sjezdovky a lanovky, které trasa protíná. `ApplyAnalysisSummary` z nich postaví `AnalysisRideItems`.
- `ApplyAnalysisSummary` a pomocné funkce (`GetSlopeNamesForSection`, `GetLiftNamesForSection`, `GetBestLiftForSection`, `GetNextUphillStartStationName`, `BuildLiftRouteText`, `BuildRideSummaryText`) vyrábějí texty „Cílová destinace“, „Přes“ a trasu lanovky. Ikona jízdy se vybírá podle typu lanovky (`GetLiftIconFileName`, `LoadEmbeddedIcon`).
- **Živá inkrementální analýza** (`liveAutoAnalysisTimer`, 60 s, jen při Running): `AnalyzeLiveSessionIncrementalAsync` nepočítá celý záznam, ale jen poslední okno (5–90 min, podle délky poslední sekce a stoupání). Vypočtené sekce se sloučí s předchozími (`MergeIncrementalSections`) s překryvem 10 s, aby se jízda uprostřed nerozdělila. `ComputeIncrementalStartIndex` volí začátek okna tak, aby nikdy nepřeskočil neanalyzované vzorky. `IsDeviceAwake()` je zatím stub, který vždy vrací `true`.
- Při návratu aplikace do popředí (`HandleAppActivatedAsync`) se spustí plná analýza, pokud je poslední starší než 2 minuty.

### 4.5 Živá dlaždice (Live Tile)
`UpdateLiveTile` / `RenderLiveTileImage` / `ClearLiveTile` vykreslují obrázek 336×336 pomocí `WriteableBitmapEx`. Pozadí má barvu motivu, přes něj se vloží `Resources/Mii.png` a text (km, čas, počet jízd nahoru a dolů, stav). Obrázek se ukládá do `Shared/ShellContent/LiveTile_*.png`. Při Stopu se dlaždice vyčistí.
### 4.6 Ostatní
- `ResolveResortImagePath` – pokud je první bod záznamu uvnitř středisko (`bounds`), použije se místo ikony obrázek střediska z XML (např. `jasna.png`).
- `DisplayEndMinutes` – vlastnost pro posun konce zobrazených dat (0 = vše).
- Události: `SampleRecorded`, `AnalysisUpdated`.

---

## 5. Analytická vrstva

### 5.1 Datové modely
- `TrackPoint` – lat, lon, výška, přesnost, UTC čas, offset zóny, barva.
- `SkiSection` – typ, začátek a konec (UTC i indexy bodů), vzdálenost, změna výšky, průměrná rychlost.
- `SkiRunAnalysisResult` – seznam sekcí (`ObservableCollection`, **setter je privátní**, naplňuje se přes `Add`) a souhrnná čísla.
- `AnalysisOptions.CreateDefault()` – všechny prahy (viz níže).

### 5.2 Algoritmus [SkiRunAnalyzer.Analyze](Analysis/Services/SkiRunAnalyzer.cs)
1. **Normalizace** – volitelné ořezání začátku a konce.
2. **Vyhlazení výšky** – klouzavý průměr (okno 5 bodů).
3. **Klasifikace každého úseku** (`ClassifySegment`) mezi dvěma body podle okamžité rychlosti a „trendového okna“ (±45 s dopředu i dozadu):
   - **Waiting** – rychlost ≤ 0,35 m/s (a dobrá přesnost, nebo malá vzdálenost).
   - **Uphill** – stabilní stoupání (změna výšky ≥ 20 m v okně, svislá rychlost ≥ 0,2 m/s, sklon > 1 %) a pohyb.
   - **Downhill** – stabilní klesání (stejná změna výšky) a rychlost ≥ 1,5 m/s.
   - **Transfer** – pohyb bez výrazné změny výšky.
   - Zbytek spadá na Uphill nebo Downhill podle směru trendu, jinak na Transfer.
4. **Vyhlazení typů** (`SmoothPointTypes`) – většinové hlasování v okně ±2 body.
5. **Sestavení sekcí** (`BuildSections`) – sousední stejné typy se spojí.
6. **Sloučení krátkých** (`MergeShortSections`) – sekce kratší než 8 s se přilepí k sousedu.
7. **Normalizace oblasti stanic** (`NormalizeStationAreaSections`) – nepatrné „sjezdy“ a „výjezdy“ bez pohybu se přeřadí na Waiting. Blok Waiting/Transfer před výjezdem se sloučí do jednoho Waiting (fronta u spodní stanice).
8. `MergeAdjacentSameType` a `PopulateResult` – poslední sloučení a naplnění výsledku.

Hodnoty prahů jsou v `AnalysisOptions.CreateDefault()` a dají se ladit na jednom místě.

### 5.3 Detekce sjezdovek a lanovek (`DetectSlopesAndLifts` + `GeoDetectionHelpers`)
- **Sjezdovka** je čtyřúhelníkový polygon. Započítá se, pokud trasa uvnitř urazila aspoň `MinDistanceInside` metrů (výchozí 120 m). Test „bod v polygonu“ je ray-casting.
- **Lanovka** je čára (polyline, nebo jen start–cíl). Započítá se, když je aspoň **70 %** její délky pokryto trasou do **15 m** od čáry. Tolerance existuje kvůli horšímu GPS signálu na koncích.
- `GeoDetectionHelpers.DistanceToSegmentMeters` používá lokální ploché přiblížení, na vzdálenosti v řádu stovek metrů stačí.

### 5.4 Data středisek ([Data/Resorts](Data/Resorts))
- `resorts.xml` je katalog (id, jméno, soubor). Zatím obsahuje jen `jasna`.
- `jasna.xml` obsahuje `<bounds>`, `<lifts>` (id, jméno, typ: chairlift / gondola / train / …, start a cíl s názvem stanice a bodem, volitelně polyline a barva) a `<slopes>` (polygon sjezdovky, minimální vzdálenost uvnitř).
- Načítá se přes `Application.GetResourceStream` a `XmlSerializer` v `ResortMetadataLoader`. **Pozor:** `LoadResortMetadata()` ve ViewModelu má cestu `Data/Resorts/jasna.xml` napevno, katalog `resorts.xml` se při analýze zatím nepoužívá.

---

## 6. Mapa ([TileMapControl](Controls/TileMapControl.xaml.cs))

Vlastní mapový prvek (namespace `TobikSoft.WPControls`) pro WP8.1 Silverlight. Mapsui ani `Microsoft.Phone.Maps` se pro zobrazení nepoužívá.

- **`GpsNode`** (struct) – lat, lon, důležitost a barva.
- **`GpsTrackIndexer`** – rozdělí trasu do dlaždic na zoomu 14, takže se při posunu vykreslují jen viditelné kusy.
- **`TrackRenderer`** – vyrobí průhledný `WriteableBitmap` pro každou dlaždici (`DrawLineAa` z WriteableBitmapEx, tloušťka 3 px) a položí ho přes podkladovou dlaždici.
- **`TileMapControl`** – stahuje dlaždice zimní mapy z `api.mapy.com` přes `HttpClient` a drží diskovou cache (`MapCache`, max. 200 dlaždic).
- API: `SetTrackData(List<GpsNode>)`, `CenterOnGps(lat, lon, zoom)`.

Stručná dokumentace prvku je v [Controls/TileMapControl.txt](Controls/TileMapControl.txt).

---

## 7. Životní cyklus aplikace ([App.xaml.cs](App.xaml.cs))

| Událost | Co se stane |
|---|---|
| Launching | `ViewModel.LoadData()` – načtení stavu, případné automatické obnovení nahrávání |
| Activated | `LoadData()` + `HandleAppActivatedAsync()` (podle stáří analýzy ji obnoví) |
| Deactivated / RunningInBackground | `SaveState()` |
| Closing | `StopTracking()` |

`App.ViewModel` je líně vytvářený singleton. V manifestu jsou oprávnění `ID_CAP_LOCATION`, `ID_CAP_NETWORKING`, `ID_CAP_SENSORS` a nastavené běhu na pozadí (`BackgroundExecution` v `WMAppManifest.xml`).

---

## 8. Tok dat

```
GeoCoordinateWatcher ─┐
forcedSampleTimer(2s) ┴─► AddSample ─► Samples ─► SaveState (gps-session.xml)
                                           │
                                           ├─► UI (lat/lon/výška/přesnost)
                                           └─► liveAutoAnalysisTimer(60s)
                                                    └─► SkiRunAnalyzer ─► ArchivedTrackAnalysisSections
                                                          ├─► AnalysisRideItems (seznam jízd)
                                                          ├─► AnalysisUpdated ─► TileMapControl (mapa)
                                                          └─► UpdateLiveTile (PNG dlaždice)

Stop ─► track_*.xml + gpx-archive-index.xml ─► záložka „archiv“ ─► AnalyzeArchivedTrackAsync
```

---

## 9. Známé zvláštnosti a dluhy

Zjištěno při procházení kódu, nic z toho jsem neměnil:

- **`MainViewModel.cs` má ~2800 řádků.** Nahrávání, perzistence, analýza, texty jízd a živá dlaždice jsou v jedné třídě. Při dalším rozšiřování by se vyplatilo je rozdělit na služby.
- **Kódování českých textů.** V některých řetězcích v `MainViewModel.cs` (např. `"Vyber archivn� z�znam..."`) jsou poškozené znaky. Soubor se někdy uložil v jiném kódování než UTF-8. Při prohlížení v editoru zkontroluj, jestli jsou řádky skutečně poškozené, a případně soubor znovu ulož jako UTF-8 s BOM.
- **Načítání střediska je napevno** na Jasnou (`LoadResortMetadata`). `resorts.xml` a `ResortCatalog` jsou připravené, ale nepoužité.
- **`IsDeviceAwake()` je stub**, vždy vrací `true`. Živá analýza se proto nikdy nepřeskakuje kvůli zhasnutému displeji, přestože log o tom mluví.
- **API klíč Mapy.com je přímo v kódu** (`TileMapControl.xaml.cs`, `MapyCzWinterTileSource.cs`). Pokud repozitář půjde na veřejný GitHub, je třeba klíč vyměnit a dát jinam.
- **Nepoužívané soubory:** `MapPage`, `MapyCzWinterTileSource` (TileSource pro Microsoft Maps, nová mapa ho nepotřebuje), `RenderLiveTileImage_new.cs`, `LiveAnalysisPatch.txt`, `ItemViewModel`, `SampleProperty`/`LocalizedSampleProperty` (šablonový zbytek) a závislosti Mapsui/BruTile/Newtonsoft.Json.
- **Detekce lanovek je O(segmenty × body)**, projde pro každý segment celou trasu. Pro dlouhé záznamy to může být pomalé (analýza proto běží na pozadí).
- **Výškový graf** má pevné okno 08:30–16:30 a kreslí se ručně tlačítkem.
- **Globální stav:** `App.ViewModel` je statický singleton a `MainPage` na něj sahá přímo.
- **Spolehlivost nahrávání na pozadí** závisí na platformě (manifest, `UserIdleDetectionMode`). Proto se stav tak často ukládá a po pádu se nahrávání samo obnoví.

---

## 10. Jak přidat…

- **Nové středisko:** vytvoř `Data/Resorts/<id>.xml` (stejný formát jako `jasna.xml`), přidej ho do `resorts.xml`, do `.csproj` jako `Content` s `CopyToOutputDirectory`. Pak ještě uprav `LoadResortMetadata` tak, aby střediska vybíral podle polohy (např. podle `bounds`).
- **Ladění analýzy:** uprav hodnoty v `AnalysisOptions.CreateDefault()`. Logika klasifikace je v `SkiRunAnalyzer.ClassifySegment`, slučování v `MergeShortSections` / `NormalizeStationAreaSections`.
- **Nový typ lanovky/ikony:** přidej PNG do `Resources/icons/` jako Embedded Resource a rozšiř `GetLiftIconFileName`.
- **Jiná mapa:** URL dlaždic je v `TileMapControl.xaml.cs` (funkce stahující dlaždici, kolem řádku 371).
