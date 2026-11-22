# Struktura dekompilované aplikace Slopes (mapa pro orientaci)

Cíl: kdo se později vrátí k analýze, najde rychle správné soubory. Dekompilát je **mimo repozitář**, v `C:\work\slopes-re\`. Název tříd je zamlžený (R8); významy jsem odvodil z `toString()`, logovacích řetězců, SQL a chování. Stejná mapa je (stručněji) v `C:\work\slopes-re\map.md`.

## 1. Jak dekompilaci zopakovat

Nástroje a adresáře (všechno mimo repozitář):
```
C:\work\slopes-re\tools\jadx\bin\jadx.bat          jadx 1.5.7 (z oficiálního release skylot/jadx, jadx-1.5.7.zip)
C:\work\slopes-re\app.zip                          kopie .xapk (je to zip)
C:\work\slopes-re\xapk\                            rozbalený xapk: com.consumedbycode.slopes.apk (základ), config.*.apk
C:\work\slopes-re\xapk_arm\lib\arm64-v8a\          nativní knihovny (libnative-lib.so: jen JNI pro API klíče, nezkoumáno)
C:\work\slopes-re\jadx-out\sources , \resources    hlavní dekompilát (Java + XML/rozbalené zdroje)
C:\work\slopes-re\single1\                         jednotlivé třídy dekompilované "simple" módem
C:\work\slopes-re\clean\                           kopie vybraných souborů bez Kotlin @Metadata, pro čtení
C:\work\slopes-re\scripts\                         pomocné skripty (strs.py, nav.py, lay.py, schema.py)
C:\work\slopes-re\schema_all.txt                   všechna nalezená CREATE TABLE (SQLDelight + knihovny)
```
Příkazy (PowerShell; Java 25 stačí; paměť 6 GB):
```powershell
# rozbalení balíčku
Copy-Item "<cesta>\Slopes_+Ski+&+Snowboard_2026.16_APKPure.xapk" C:\work\slopes-re\app.zip
Expand-Archive C:\work\slopes-re\app.zip C:\work\slopes-re\xapk -Force
Expand-Archive C:\work\slopes-re\xapk\config.arm64_v8a.apk C:\work\slopes-re\xapk_arm -Force   # (jen knihovny; apk je zip)

# hlavní dekompilace (trvá cca 5 minut; 159 chyb v těžkých metodách je normální)
$env:JAVA_OPTS = "-Xmx6g"
C:\work\slopes-re\tools\jadx\bin\jadx.bat -d C:\work\slopes-re\jadx-out --deobf -j 4 --show-bad-code `
    C:\work\slopes-re\xapk\com.consumedbycode.slopes.apk

# trik pro třídu, kterou hlavní běh neumí (např. P3.z = p220P3.C2568z, zpracování událostí clusterů)
C:\work\slopes-re\tools\jadx\bin\jadx.bat --deobf --single-class p220P3.C2568z `
    --single-class-output C:\work\slopes-re\single1 -m simple `
    C:\work\slopes-re\xapk\com.consumedbycode.slopes.apk
```
`-m simple` vypíše bytekód-podobný zápis s `goto` místo strukturovaného kódu; je to čitelné, i když nehezké. Jména ve `--single-class` mají tvar `balíček.Třída` z `jadx-out` (např. `p220P3.C2568z`).
Zdroje pro UI: `jadx-out\resources\res\{navigation,layout,menu,values}`. Řetězce (anglicky) `jadx-out\resources\res\values\strings.xml`.
Čtení bez šumu: soubory z `jadx-out\sources` jsem pro čtení filtroval (`grep -v "^@Metadata\|m11526d1\|^import \|JADX INFO\|^$"`) do `clean\`.

Poznámka k názvům: v `jadx-out\sources\com\consumedbycode\slopes\` je část balíčků nezamlžená (`recording`, `location\p400vo`, `p402ui`, `p403vo`, `navigation`, `data`); logika je ve zamlžených balíčcích `pNNNXx` (číslo = pořadí z `--deobf`).

## 2. Tabulka: téma -> kde je

Všechny cesty jsou pod `C:\work\slopes-re\jadx-out\sources\` (pokud není uvedeno jinak). Zkratka "jadx-ná jména": `p220P3\C2564v.java` atd.

| Téma | Cesta / třída | Význam |
|---|---|---|
| **Služba záznamu** | `com\consumedbycode\slopes\recording\RecordingService.java` | foreground service: příkazy record/pause/resume/end/discard, stavy (INACTIVE, STARTING, RECORDING, RECORDING_PAUSED, UNSAVED, INACTIVE_WITH_UNFINISHED, DISCARDING), wake lock, notifikace, zálohy, obnova, filtrování bodů z jiného dne, ignorování mezery po pauze |
| Stavový enum záznamu | `p345Y4\EnumC3886d.java` | stavy záznamu |
| Zdroj GPS | `p075F3\C0964K.java` | `LocationManager.requestLocationUpdates("gps", 0, 10 m)`, `getCurrentLocation`; varianty: `C0961H` (simulátor z CSV), `C0962I` (experimentální barometr) |
| Obal bodu | `p075F3\C0967c.java` | Android `Location` + metody: hAcc, vAcc, rychlost, azimut, čas, `m1675k` = "dobrý bod" (<=60, <=60, speed>=0), posun výšky |
| Posun výšky / geoid z NMEA | `p075F3\C0966b.java`, `C0965a.java` | NMEA GGA pole 11 -> offset platný 30 min |
| Barometr (experimentální) | `p075F3\C0970f.java`, `C0962I.java`, `p070Ec\C0902d.java` | tlak -> výška (std. atmosféra), kalibrace s GPS |
| Detekce střediska | `p075F3\C0956C.java`, `C0989y.java`, `C0990z.java`, `C0979o.java` | radius 16 094 m, polygon bounds, intervaly 600 s / 3000 m; `C0979o.m1707b` = bod v polygonu střediska |
| **Filtr bodů** | `p287U3\C3302f.java`, `EnumC3300d.java` (Settling/TrackingContinuous/RecoveringInaccurate), `p287U3\AbstractC3301e.java` | stavový automat, doplnění odložených bodů, 3D rychlost |
| Testy skoků / interpolace | `p691y7\AbstractC9873b.java` (`m15722y`, `m15723z`) | testy vertikální rychlosti a polohy |
| **Fasáda procesoru + události** | `p252R7\C2865c.java` (sloučená třída; část je cizí kód - ignorovat), `p220P3\C2545c.java`, `C2546d.java` | složení filtru a procesoru, auto-ořez jízdy autem, mezera po pauze |
| **Procesor úseků** | `p220P3\C2538C.java` | vstup bodu (`m3657a`), ukončení (`m3659c`), cluster, přepsání ručních úseků, výběr typu sportu a parametrů clusteru |
| Obsluha clusterů/událostí úseků | `p220P3\C2568z.java` (nedekompilovatelná běžně: `single1\C2568z.java`) | vyříznutí clusteru, nové úseky, eager merge |
| Cluster (dwell) detektor | `p220P3\C2552j.java`, `C2553k.java`, `C2549g.java`, `C2550h.java` | uzly, sousedé, poloměry 30/20 m, ukončení 80 m |
| **Úsek (state machine, statistiky)** | `p220P3\C2564v.java` | typ, stupeň jistoty, přechody, ukončení, ořez, statistiky (vzdálenost, výška, rychlost), kandidáti lanovek |
| Ruční úsek (override) | `p220P3\C2554l.java`, `com\...\recording\processor\SegmentOverride.java` | úsek zadaný uživatelem/ignorovací |
| Typy úseku | `p220P3\EnumC2540E.java` (UNKNOWN, LIFT, RUN, USER_ASCENT, USER_MIXED), `p248R3\EnumC2841l.java` (UNKNOWN<TENTATIVE<PROVISIONAL<CONFIRMED), `EnumC2844o.java` (STAY/RECLASSIFY/END_SEGMENT) | |
| **Skórovače** | `p248R3\C2837h.java` (SJEZD + ořez), `C2838i.java` (LANOVKA + párování), `C2832c.java` (PĚŠÍ STOUPÁNÍ), `C2843n.java` (snowcat), `C2831b.java` (sestava detektorů) | skóre, hystereze, ořez, platnost |
| Prahy | `p248R3\C2840k.java` (lanovka), `C2834e.java` (stoupání) | `toString()` prozrazuje váhy |
| Pomocné vzorce | `p502k2\AbstractC7315u.java` (`m11299b` m/min, `m11302d0` podíl v pásmu rychlostí, `m11334v` CoV, `m11306g` kruhová směrodatná odchylka azimutu, `m11287N` průměr rychlosti) | |
| Geometrie | `p489j2\AbstractP7096P.java` (`m11054N` vzdálenost, `m11053M` azimut, `m11055O` úhlový rozdíl, `m11074j` posun bodu, `m11051K` test "kabel") | |
| **Slučovací pravidla** | `p261S3\C3034d.java` (8 pravidel), `C3035e.java` (kontext), `C3031a/b/c.java` (akce) | |
| Zálohy a log bodů | `p220P3\C2543a.java`, `C2544b.java` (soubory `ActivityBuffers`) ; JSON stav: `com\...\location\p400vo\*Json.java` (`ActivityProcessorJson`, `SegmentProcessorJson`, `LocationFilterJson`, `ClusterDetectorJson`, `SegmentJson`, `DriveDetectorJson`) | serializace stavu |
| Přepočet z uložených bodů | `p221P4\C2570B.java`; `com\...\recording\processor\*Worker.java` (`ReclassifyHikesWorker`, `ReclassifySnowCatWorker`, `RefilterActivityWorker`) | opakované zpracování |
| Detektor jízdy autem | `p273T3\C3114c.java`, `C3115d.java` | auto-ořez na konci |
| **Statistiky -> aktivita** | `p234Q3\C2720c.java` | vertical = max-min výšky jízdy, vzdálenost, top speed, pořadová čísla, denní doba |
| Datový model akce | `p611s3\C8879a.java`, tabulky `action`, `activity` | |
| **Databáze (SQLDelight)** | schéma: `p159L1\C1861u.java`; dotazy: `p611s3\*.java` (`C8842O0` = lift, `C8902f2` = resort); přehled všech tabulek: `C:\work\slopes-re\schema_all.txt` | `lift`, `resort`, `mapping*`, `activity`, `action`, `season`, `trip`, `photo`, `friend` |
| Lanovka (model) | `p611s3\C8814H0.java` | id, jméno, středisko, typ, kapacita, start, konec, pivots |
| Středisko (model) | `p611s3\C8847P1.java` | `f33761P` = polygon bounds |
| Repozitář středisek, stahování | `p596r3\C8558X1.java`, `InterfaceC8640s2.java`, `EnumC8632q2.java` | druhy informací (website, maps, siblings, collectives, navData ...); **adresy neevidujeme** |
| Mapový "mapping" a synchronizace | `com\...\navigation\MappingSyncWorker.java`, `com\...\p403vo\ResortMapping*.java` | OSM štítky (piste/aerialway) |
| JSON modely | `com\consumedbycode\slopes\p403vo\*` (`ResortLift`, `ResortDetail`, `ResortMapping_*`, `ActionResponse`...) | |
| **UI: navigace** | `jadx-out\resources\res\navigation\{nav_graph,logbook,resorts,record,friends,account,onboarding}.xml`; spodní lišta: `res\menu\bottom_nav_menu.xml`; hostitel: `res\layout\activity_main.xml`; `com\consumedbycode\slopes\MainActivity.java` | |
| UI: Logbook | `com\...\p402ui\logbook\LogbookFragment.java` + `*Item*.java` | |
| UI: souhrn dne | `...\p402ui\logbook\summary\SummaryFragment.java` | pořadí položek (header, stats, quote, map overview, stat cards, rode with, fitness) |
| UI: časová osa, editor | `...\p402ui\logbook\timeline\*`, `...\logbook\edit\TimelineEditorFragment.java`, `res\layout\fragment_timeline*.xml` | |
| UI: záznam | `...\p402ui\record\RecordFragment.java`, `...\record\active\*`, `res\layout\fragment_record.xml`, `layout_active_recording_view.xml`, `layout_inactive_recording_view.xml` | |
| UI: střediska | `...\p402ui\resorts\ResortsFragment.java`, `ResortFragment.java`, `map\ResortMapsFragment.java`, `res\layout\fragment_map_with_bottom_sheet_recycler_view.xml` | |
| UI: účet / nastavení | `...\p402ui\account\*`, `res\navigation\account.xml` | |
| **Nastavení (preference)** | `p463h3\C6885q0.java` (obsluha `SharedPreferences`; klíče `pref_*`) | jednotky, téma, simulované GPS, režim sledování mapy, aj. |
| Řetězce | `jadx-out\resources\res\values\strings.xml` | |

## 3. Tok od aktualizace polohy ke statistikám

```
Android GPS ("gps", 0 ms / 10 m)
   |  C0964K (p075F3)  --- onLocationChanged ---> C0967c (obal bodu; zahazuje NaN rychlost)
   v
RecordingService.m7191e  (zahodit hAcc<0, mimo pořadí, jiný den; mezera po pauze -> ignorovací úsek;
   |                       dopsat bod do souboru ActivityBuffers)
   v
C2865c.m4109w  ->  C3302f (filtr: SETTLING/TRACKING/RECOVERING; doplnění odložených bodů; 3D rychlost)
   |                 emituje "čistý bod" (událost C3298b)
   v
C2538C.m3657a(bod)     (procesor)
   |-- C2552j  dwell cluster ("stání") ----> C2568z: začátek/konec clusteru, vyříznutí bodů
   |-- C2564v  (aktuální úsek)  mo3677a -> mo3679c():
   |        C2831b: { C2837h  skóre SJEZD, C2838i skóre LANOVKA (+ kandidáti lanovek z DB),
   |                 C2832c skóre STOUPÁNÍ, C2843n snowcat }  -> stupně jistoty + hystereze
   |        politika přechodů (STAY / RECLASSIFY / END_SEGMENT), "možný konec" (zpětné datování)
   |        mo3681h(konec): ořez (mo4055a), platnost (mo3685s / mo4059e), přehrání zbytku do nového úseku
   |-- C3034d  osm slučovacích pravidel (eager merge po revizi typu; po ukončení úseku)
   v
Událost "úsek dokončen"  -> seznam úseků (RUN / LIFT / USER_ASCENT) ; živé statistiky (počet jízd, vertical...)
   v
Konec záznamu (m3659c): dokončit úseky; auto-ořez jízdy autem (C3114c); dialog dokončení
   v
C2720c (p234Q3): z oříznutých bodů úseků spočítá
      vertical = max(alt) - min(alt) po jízdě, vzdálenost = součet kroků > 1 m, top speed, avg speed (vážený),
      pořadová čísla typů, denní doba; track_ids = [id lanovky]
   v
SQLite: activity + action (+ gps_data); zálohovaný surový log umožní později přepočítat (Worker úlohy)
```

## 4. Pravidla pro orientaci v zamlžených názvech

- Třída `C#### ` v balíčku `pNNN?` ~ původní `X` (např. `p220P3` = původně `P3`): v hlavičce souboru je komentář `renamed from: P3.C`. Podle něj se dá hledat i v logu.
- Jména polí `f7914u`, `f7910q`... jsou zkratky: v `C2564v` např. `f7914u` = ujetá dráha, `f7915v` = přímá vzdálenost první-poslední, `f7910q/f7911r` = max/min výška, `f7912s` = max rychlost, `f7884E` = "možný konec", `f7885F` = mapa kandidátů lanovek, `f7917x` = přiřazená lanovka, `f7890K` = body úseku, `f7891L` = doporučené (oříznuté) body, `f7895b` = typ, `f7896c` = stupeň jistoty.
- Nejlepší vodítko významu: `toString()` (např. `LiftThresholds(...)`, `AscentThresholds(...)`, `SegmentLiftMatchData(...)`, `DwellCluster(...)`) a logovací řetězce ("Run ended", "Matched to lift", "Cluster started at"...). Vyhledat je: `grep -rn "Run ended" jadx-out\sources`.

## 5. Co ve zdrojích **není** (a nezkoumalo se)

Síťová volání, klíče, přihlášení, předplatné/paywall, reklamní a analytické knihovny, DRM; jejich třídy (`com\google\android\gms`, `com\helpscout`, Crashlytics, apod.) jsou v dekompilátu, ale mimo rozsah. `libnative-lib.so` obsahuje jen JNI funkce pro předávání klíčů.
