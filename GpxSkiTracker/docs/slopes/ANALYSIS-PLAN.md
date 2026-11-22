# Plán: jak se inspirovat výpočetní logikou Slopes (clean-room)

Stav: pouze plán, nic se zatím nedekompilovalo. Vznikl 2026-11-21.

## 1. Proč a co chceme zjistit

Vlastní algoritmus rozdělení trasy na sjezd / výjezd / čekání / přesun (`Analysis\Services\SkiRunAnalyzer.cs`) je křehký. Chceme zjistit, **jakými postupy** Slopes řeší stejné problémy, a podle toho navrhnout vlastní lepší analyzér. Neprojdeme jejich kód, ale jejich myšlenky.

Konkrétní otázky (každá skončí jednou „kartou algoritmu“, viz fáze 2):

| # | Otázka | Proč nás to trápí |
|---|---|---|
| Q1 | Jak klasifikují úsek na sjezd / lanovku / pěší / stání (stavový automat, okno, hystereze)? | Naše prahy (0,35 m/s, 20 m v okně ±45 s…) dávají falešné jízdy a rozdělené jízdy |
| Q2 | Jak vyhlazují výšku a jak počítají vertikálu (součet kladných/záporných změn, prahy, hystereze)? | Lumia 1020 nemá barometr, jen GPS výška, která skáče |
| Q3 | Jak filtrují GPS body (accuracy, skok polohy, nereálná rychlost, ztráta fixu pod stromy)? | Špatné body zkreslují vzdálenost i max. rychlost |
| Q4 | Jak počítají rychlost a max. rychlost (GPS Doppler vs. rozdíl poloh, vyhlazení)? | Špičky max. rychlosti jsou často artefakty |
| Q5 | Jak ořezávají frontu u lanovky z jízdy a jak potlačují „phantom runs“ (krátké stoupání uvnitř sjezdu)? | Veřejné poznámky k verzím tyto dva problémy zmiňují jako dlouhodobě laděné |
| Q6 | Jak páruje dráhu na sjezdovky a lanovky ze mapových dat střediska (map matching)? | My máme jen ručně nakreslené polygony pro Jasnou |
| Q7 | Jak řeší auto-pauzu, začátek/konec záznamu a vzorkování (baterie)? | Záznam každou 1 s musí vydržet celý den |
| Q8 | Co dělají se segmenty, kde chybí data (tunel, les, restart telefonu)? | Po pádu aplikace vznikají díry |

## 2. Veřejné zdroje jako první krok (bez jakéhokoli právního rizika)

1. Veřejné poznámky k verzím a nápověda Slopes (help.getslopes.com, App Store / Google Play changelog): popisují chování, ne kód. Z toho je vidět mimo jiné filtr špatné výšky se zpětnou opravou, ořezávání čekání ve frontě a potlačení „phantom runs“ u malých stoupání.
2. Odborné a open-source zdroje o segmentaci stopy:
   - SkiVis (arXiv 2307.08570): dělení podle změny výšky na lanovku a sjezd, poté map matching.
   - „Machine Learning to Ski“ (obrhubr.github.io/skiing-ai): lanovka vs. sjezd z akcelerometru a gyroskopu, vyhlazení krátkých chybných úseků.
   - balíček `hilly` (PyPI): popisek lanovka/sjezd na GPX stopě.
   - článek PMC7435691 a podobné práce o segmentaci aktivit z GPS a IMU.
3. Naše přednost: máme akcelerometr a gyroskop v `.acclog` (50 Hz). Rozptyl zrychlení výrazně odliší sjezd od lanovky a stání, takže jsme na tom v Q1 potenciálně líp než aplikace jen s GPS. Slopes pravděpodobně stejně používá barometr, který Lumia nemá, takže část jejich postupů pro nás neplatí.

Výstup této fáze: `docs\slopes\public-sources.md` (krátké shrnutí, co se z veřejných zdrojů dá použít bez dekompilace). Tu fázi mohu udělat samostatným subagentem.

## 3. Černá skříňka: pozorování chování (nejčistší cesta)

Slopes z vašeho účtu ukazují 16 dnů a vertikálu 152 318 m, takže existují **referenční data**:

1. Ze Slopes exportovat (pokud export existuje ve vaší verzi) nebo opsat statistiky konkrétních dnů: počet jízd, vertikála, vzdálenost, max. rychlost, čas na lanovce.
2. Pokud pro stejný den máte i záznam z GpxSkiTracker, porovnat výsledky `SkiRunAnalyzer` se Slopes. Rozdíl je naše „chyba“.
3. Dál nahrát jeden lyžařský den **dvěma telefony současně** (Slopes + GpxSkiTracker) a mít tak úplný pár.
4. Z rozdílů ve statistikách se dá odvodit řada pravidel (např. od jaké délky stoupání už počítají samostatný výjezd) bez čtení kódu.

Toto je pozorování fungování programu při běžném používání a nejméně sporná cesta.

## 4. Dekompilace: clean-room postup

### 4.1 Pravidla (platí pro každou fázi)

- Dekompilujeme **jen kvůli pochopení myšlenek, postupů a matematiky**. Výstupem je popis slovy a vzorci, ne kód.
- Do repozitáře i do dokumentace **nepatří**: dekompilovaný kód ani jeho úryvky, názvy tříd/metod/proměnných ze Slopes, pořadí kroků „řádek po řádku“, jejich texty, ikony, barvy, grafika, mapové styly.
- Nesahá se na: síťové API, klíče, ověřování, předplatné/paywall (Enhanced Maps, Premium), reklamní a analytické SDK. Nic se neobchází a nic se nespouští proti jejich serverům.
- Číselné prahy ze Slopes jsou jen **orientační hypotézy**. Naše hodnoty musíme odladit na vlastních záznamech, ne převzít.
- APK/XAPK se nikam nesdílí ani nenahrává; dekompilát zůstává mimo repozitář (např. `C:\work\slopes-re\`).
- Dvě role, které se nemíchají: **analytik** čte dekompilát a píše karty algoritmů; **implementátor** vidí jen karty a testy, ne dekompilát (viz 4.4).

Právní poznámka, jen věcně a nejsem právník: autorské právo chrání konkrétní kód, ne myšlenky a algoritmy, a pozorování a studium fungování programu se obecně připouští. Výjimka pro dekompilaci v čl. 6 směrnice 2009/24/ES je ovšem úzká (jen interoperabilita) a obchodní podmínky aplikace reverzní inženýrství obvykle zakazují. Proto je celý postup navržen tak, aby z kódu nic nepřecházelo do našeho projektu. Pokud by aplikace s přejatými principy měla jít komerčně do Storu nebo veřejného repozitáře, vyplatí se krátká konzultace s právníkem.

### 4.2 Co už víme o balíčku (zjištěno jen výpisem archivu, ne dekompilací)

| Fakt | Důsledek |
|---|---|
| `com.consumedbycode.slopes`, verze 2026.16 (kód 2821), min SDK 26 | |
| Nativní Kotlin aplikace, `kotlin/*.kotlin_builtins`, žádný React Native, Flutter ani Hermes | logika je v dex souborech, jde ji číst jadx |
| `classes.dex` 6,2 MB, `classes3.dex` 8,2 MB, `classes4.dex` 3,8 MB | velký kód, hledat cíleně |
| Mapbox (`libmapbox-maps.so`, `libmapbox-common.so`) | mapa a jeho SDK nás nezajímají |
| `libnative-lib.so` (257 kB), `librenderscript-toolkit.so` | zjistit, co je v `native-lib` (symboly JNI), pravděpodobně pomocná knihovna |
| Oprávnění: poloha na pozadí, foreground service typu location, wake lock | k Q7 (vzorkování a běh na pozadí) |
| Oprávnění Health Connect (tep, kalorie), `TZDB.dat` (ThreeTen) | tep nás nezajímá |
| Zřejmě R8 přejmenování, ale Kotlin `@Metadata` (`d2`) a logovací tagy často zachovají původní názvy | pomůže zorientovat se; jména ale nepřebíráme |

### 4.3 Fáze

**Fáze 0: příprava (~30 min)**
1. Stáhnout jadx (oficiální release `skylot/jadx` na GitHubu). Java 25 je nainstalovaná (JAVA_HOME nastaveno), stačí.
2. Rozbalit `slopes\Slopes_...xapk` (je to zip) do `C:\work\slopes-re\xapk\`; `com.consumedbycode.slopes.apk` je základ s dex soubory, `config.arm64_v8a.apk` jsou nativní knihovny.
3. Dekompilace do `C:\work\slopes-re\jadx-out\` (`jadx --deobf --show-bad-code`; spustit přes PowerShell). Mimo repozitář.

**Fáze 1: průzkum (~2 h)**
Hledat podle řetězců a API, abychom našli, kde je záznam a detekce:
- polohové API: `FusedLocationProviderClient`, `LocationRequest`, `Priority`, `setMinUpdateIntervalMillis`, `Location.getSpeed`, `getVerticalAccuracyMeters`, `getAccuracy`;
- senzory: `Sensor.TYPE_PRESSURE`, `getAltitude`, `SensorManager.getAltitude`;
- doména: `lift`, `chairlift`, `gondola`, `run`, `segment`, `vertical`, `phantom`, `idle`, `pause`, `autopause`, `ActivityType`, `Kalman`, `filter`, `smooth`;
- stavové automaty: třídy se `when` nad výčtem typů úseku.
Výstup: `C:\work\slopes-re\map.md` (mimo repo) s mapou „otázka Qn -> balíček a třídy“. Zjistit hlavně, zda je detekce jízd **na zařízení** (screenshot ukazuje živý počet jízd při záznamu, takže pravděpodobně ano), nebo se přepočítává na serveru.

**Fáze 2: analytik píše karty algoritmů (~1 den, jedna karta na otázku)**
Každá karta `docs\slopes\cards\Qn-<téma>.md` má pevnou šablonu:
1. Problém a vstupy (jaká data, v jakých jednotkách, jaká frekvence).
2. Postup **vlastními slovy**: kroky, podmínky, stavy a přechody (diagram stavů).
3. Matematika: vzorce, vyhlazovací jádra, vztahy mezi veličinami.
4. Parametry: kvalitativně (řád, jednotky) a „orientačně zaznamenaná hodnota“ s poznámkou, že se musí ověřit na našich datech.
5. Slabá místa, o kterých karta ví, a které okrajové případy kód ošetřuje.
6. Co by se nám nehodilo (barometr, server, Health Connect).
Zakázáno: kód, názvy z dekompilátu, pseudo-kód psaný řádek po řádku.

**Fáze 3: implementátor (separátní session/subagent) navrhne vlastní analyzér**
- Dostane karty, naše staré `SkiRunAnalyzer`, testovací stopy a metriky. **Nedostane** dekompilát.
- Cíl: `ISkiTrackAnalyzer` + nová implementace `SkiRunAnalyzerV2` vedle staré; přepínač v nastavení pro srovnání. Navíc využije akcelerometr (rozptyl zrychlení) jako vlastní signál.
- Tím je z principu zajištěno, že kód vznikl z popisu, ne z překladu.

**Fáze 4: ověření**
- Konzolový testovací nástroj `tools\analyze` (jako `tools\accread.py`): načte archivní stopy a vypíše počet jízd, vertikálu, vzdálenost, max. rychlost, čas na lanovce pro staré a nové analyzéry vedle sebe.
- Reference: statistiky ze Slopes za stejné dny (část 3) a ruční kontrola několika stop na mapě.
- Metriky: počet jízd (rozdíl vůči referenci), vertikála (%), max. rychlost, falešné jízdy, rozdělené jízdy.

### 4.4 Rizika a překážky

| Riziko | Řešení |
|---|---|
| R8 zamlžení, názvy `a.b.c` | Kotlin metadata a logovací tagy, hledání podle řetězců a Android API (ta se nepřejmenovávají); jadx `--deobf` |
| Coroutines rozbijí tok do stavových automatů | číst jen výsledky stavů, ne celý tok; karta popíše chování, ne strukturu |
| Detekce je server-side | pak je dekompilace zbytečná, vrátíme se k části 3 (černá skříňka) |
| Barometr a Health Connect (nepoužitelné na Lumii) | označit v kartě jako „nepoužitelné“, hledat GPS-only alternativu |
| `libnative-lib.so` skrývá klíčovou logiku | nejdřív symboly (`Java_com_...`), Ghidru jen když je to nezbytné a přínos je jasný |
| Plýtvání časem na stovky tříd | harmonogram po otázkách, začít Q1 a Q2 (nejvíc bolí) |

## 5. Navržené pořadí

1. Veřejné zdroje (část 2), subagent, ~1 h: čistě na čtení.
2. Referenční data a černá skříňka (část 3): potřebuji od vás export nebo statistiky ze Slopes a případně souběžný záznam na slopě.
3. Dekompilace (část 4), jen pokud 1 a 2 nestačí na Q1 a Q2.
4. Implementace V2 a ověření.

Po vašem „jedu“ mohu hned začít krokem 1, nebo rovnou fází 0 a 1.
