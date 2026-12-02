# Plán: analyzér V2 (`SkiRunAnalyzerV2`)

Stav: plán, nic se zatím neimplementovalo. Vznikl 2026-11-22. Navazuje na `docs\slopes\ANALYSIS-PLAN.md` (clean-room postup) a karty `docs\slopes\cards\Q1–Q8`.

Cíl: z bodů GPS (1 Hz) vyrobit **souvislou časovou osu** úseků, na které se dá spolehnout:

| Typ (`SkiSectionType`) | Druh (`SkiSectionKind`, nové) | Česky v UI |
|---|---|---|
| Downhill | Run | jízda / sjezd |
| Uphill | Lift, Climb | výjezd (lanovka), výstup pěšky |
| Waiting | **LiftQueue**, TopStop, Rest | **čekání na lanovku**, zastávka nahoře, pauza |
| Transfer | Glide, Walk | **přechod** (sjezd po rovině, chůze) |
| Unknown | NoData | bez záznamu |

Čekání na lanovku a přechody zůstávají v **výsledku** jako samostatné úseky (na rozdíl od Slopes, který je z jízd jen vyřízne a zahodí).

---

## 1. Z čeho vycházím: měření na tvé stopě z 12. 4. 2026

Jediná dostupná skutečná stopa: Jasná, 9:01–13:58 místního času, 13 465 bodů. Starší formát: **bez** Doppler rychlosti, směru a akcelerometru. Změřeno skriptem, který tu stopu čte (skripty jsou ve scratchpadu, v kapitole 8 se z nich stane `tools\analyze`).

### 1.1 Vlastnosti dat

| Vlastnost | Hodnota | Co z toho plyne |
|---|---|---|
| Vzorkování | medián 1,0 s, 95 % do 2,0 s | okna a prahy musí být v **sekundách**, ne v počtu bodů (karty Slopes počítají s body vzdálenými ≥ 10 m) |
| Mezery | 36× > 5 s, 7× > 30 s, 5× > 60 s, 3× > 300 s (651, 573, **951 s**) | vyžadují vlastní pravidla (kap. 4.1, 4.6) |
| Přesnost | medián 4 m, 95 % 26 m, **251 bodů > 60 m** (až 3 078 m), 556 bodů > 30 m | bránu kvality ze Slopes (60 m) potřebujeme |
| Výška | krok 0,5 m; při stání (poloha do 10 m) p90 \|Δh\| = **6 m** za 10–20 s, 5 m za 30 s; ojedinělé skoky 30–40 m | rychlost stoupání musí jít z okna ≥ 30 s a prahy musí být ≫ 10 m/min |
| Rychlost z polohy | medián 4,1 m/s; **558 kroků > 25 m/s** (max 14 583 m/s) | bez filtru skoků je max. rychlost nesmysl |
| Mezery v kabinách | 6–30 s, 26–136 m, 4–4,7 m/s | to je **normální** jízda lanovkou, nesmí dělit úsek |
| Mezery při stání | 7–28 s, 0 m | při stání je bodů méně (zřejmě se opakované polohy neukládají), stání má řídké body |

### 1.2 Co dělá dnešní `SkiRunAnalyzer` na té stopě

86 úseků: 19× Sjezd (99 min), 21× Výjezd (130 min), 23× Čekání (42 min), 23× Transfer (26 min). „Vertikála“ jako součet \|Δh\| = 8 761 m.

| # | Vada | Důkaz ve stopě |
|---|---|---|
| D1 | **Přízračná jízda přes díru.** Mezera 951 s, po ní tři body s přesně stejnou souřadnicí (zastaralý fix po obnovení), pak buňkový fix s přesností 3 078 m o 1 458 m dál a další o 897 m dál. Telefon mezitím nezaznamenával (sjezd z 1 945 m na 1 367 m) | „Sjezd“ 11:41:32–11:58:24, 1 012 s, **2 392 m**, −587 m, 38 bodů |
| D2 | Mezery při stání (650 s a 573 s, 0 m) se přemostí jako pohyb | „Transfer“ 719 s (10:56–11:08), „Čekání“ 617 s (11:18–11:28) |
| D3 | Konec lanovky se zdržuje o stání nahoře (po vystoupení 30–75 s stání u horní stanice), začátek jízdy je o to pozdě | A2 nahoře: stání 09:15:15 75 s, 09:44:51 75 s, … Skutečná jízda A2 mezi zónami stanic trvá **4:50** (medián 7 jízd, 289–312 s), starý analyzér ukazuje **5:41–6:16** |
| D4 | Dojezd k lanovce po rovině se jmenuje „Transfer“ a stojí mezi jízdou a čekáním; stání ve frontě dělí „Transfer“ na kousky | 10:10:56 Transfer 29 s, 115 m, 4 m/s; 10:22:48 19 s, 109 m, 5,7 m/s |
| D5 | Krátký „Výjezd“ při loudání ve frontě | 09:50:29 Výjezd 44 s, 31 m výšky, obklopený Čekáním |
| D6 | Výjezdy začínají/končí mimo stanici, protože se špatně ořezal začátek (nahrávání začalo uprostřed lanovky; ořez fronty) | 6 z 21 výjezdů nemá obě stanice žádné lanovky do 90 m |
| D7 | Nepoužívá se mapa střediska: lanovky se hledají jen v celé stopě („pokrytí polyline ≥ 70 %“), ne u konkrétního úseku | `DetectSlopesAndLifts` |

### 1.3 Ověřeno: stanice lanovek ze Slopes sedí

Pro 21 výjezdů starého analyzéru jsem porovnal začátek a konec se stanicemi z `resorts\…mapping` (Slopes, Jasná, 24 lanovek, vedené odspodu nahoru, takže `start` = dolní, `end` = horní stanice):

- **13 výjezdů** má obě stanice do 55 m (A2 Kosodrevina–Chopok opakovaně: dolní 13–27 m, horní 2–19 m),
- **2 další** do 90 m,
- **6** je vadných vinou starého analyzéru (D5, D6): nahrávání začalo uprostřed A6 (342 m od stanice), junk fix u A1, 44 s „výjezd“ ve frontě, dvakrát zkrácená A2.

Stanice jsou tedy dostatečné pro párování lanovek a dá se jim věřit (toleranci 35/45 m ze Slopes potvrzuje i toto měření).

### 1.4 Ověřeno: shluky stání (dwell) na datech 1 Hz

Prototyp „shluku stání“ (všechny body do poloměru R od těžiště po dobu ≥ T) na bodech po bráně kvality:

| R / T | Počet shluků | Celkem | Poznámka |
|---|---|---|---|
| 25 m / 15 s | 141 | 109 min | zachytí i pomalé lanovky (vlek 2 m/s) jako stání: nepoužitelné |
| 15 m / 20 s | 79 | 81 min | rozumné; dlouhé shluky = fronty u A2 (40–140 s), stání nahoře (30–75 s), oběd |
| 15 m / 30 s | 56 | 73 min | vynechá krátká stání |

Čísla ze Slopes (3 body v 30 m) jsou nastavena pro body po ≥ 10 m a pro nás by znamenala 3 s stání. Přenést je můžeme jen jako **myšlenku**, hodnoty bereme z této tabulky (hypotéza k doladění).

---

## 2. Co vzít odkud

| Oblast | Z dnešního kódu | Ze Slopes (karty) | Vlastní / nové |
|---|---|---|---|
| Časová okna místo bodů | ✔ (okno ±45 s, prahy v m/s) | ✘ (okno 10 bodů, nepřenositelné) | okna v sekundách |
| Brána kvality bodů a skoků | ✘ (jen prahy čekání podle přesnosti) | ✔ Q3 (60 m, test skoku výšky/rychlosti) | + test skoku polohy, zastaralý fix po obnovení |
| Výška | vyhlazení klouzavým průměrem 5 bodů (zpožděné) | surová GPS výška + testy věrohodnosti (Q2) | **medián ±3 s + průměr**, regrese pro sklon |
| Stání/fronta | vzor „Transfer+Waiting+Transfer před Uphill ≤ 4 min/160 m, po Downhill ≤ 10 min/220 m“ (`NormalizeStationAreaSections`) | shluk stání se **vyřízne** (Q1 2.1) | shluk stání se **ponechá a pojmenuje** (fronta, zastávka nahoře, pauza); starý vzor zůstane záložní pro střediska bez map |
| Klasifikace | prahy rychlosti a převýšení na každý úsek, většinové vyhlazení ±2 body | **skóre + stupně jistoty + hystereze** (Q1 2.2) | skóre počítaná **zpětně i dopředu** (offline), časová okna, zpětné datování přirozeně |
| Konec jízdy | sloučení krátkých úseků | konec = „možný konec“ + pravidlo phantom run 7 m/100 m (Q1 2.4) | totéž, jen offline (lokální minimum/maximum výšky) |
| Platnost | min. délka 8 s | 100 m, pokles > 0, rychlost/pokles, trvání > 20 s (Q1 2.6, Q8) | neplatný úsek se **přetypuje**, nemizí (časová osa je bez děr) |
| Slučování | `MergeAdjacentSameType` | osm pravidel (Q1 2.7) | šest z nich (kap. 4.6) |
| Lanovky | pokrytí polyline v celé stopě | dolní/horní stanice + azimut (Q6) | stanice + čára lanovky, párování **podle úseku**, nové: čára jako záloha |
| Mezery | přemostí se | dělí při ≥ 1 200 s (Q8) | stacionární mezera = pauza, pohybová dlouhá mezera = **NoData** (kap. 4.1) |
| Statistiky | součet kroků, převýšení konec−začátek | vertikála = rozpětí výšky, kroky > 1 m, vážený průměr, max rychlost s odkladem (Q2, Q4, Q5) | totéž; navíc počítadla front a lanovek |
| Akcelerometr | nepoužit | nepoužit | volitelný signál (kap. 4.8), až po základní verzi |

Clean-room: V2 se píše **jen z tohoto plánu a karet**, ne z dekompilátu. Čísla ze Slopes jsou hypotézy a každé je v kapitole 5 uvedeno spolu s vlastní hodnotou a zdůvodněním.

---

## 3. Výstup

### 3.1 Model

`SkiSectionType` zůstává (Unknown, Downhill, Uphill, Waiting, Transfer), aby se nerozbilo UI. Nové:

```csharp
public enum SkiSectionKind { None, Run, Lift, Climb, LiftQueue, TopStop, Rest, Glide, Walk, NoData }
```

`SkiSection` dostane: `Kind`, `LiftId`, `LiftName`, `LiftMatch` (None / Stations / Line), `VerticalMeters` (rozpětí výšky pro Run/Climb a nastoupané pro Lift), `MaxSpeedMetersPerSecond`, `AverageMovingSpeedMetersPerSecond`, `PausedSeconds` (stání uvnitř jízdy), `Confidence` (0–1), `IsProvisional` (živý režim) a `Notes` (seznam textů „pravidlo X zasáhlo“, jen pro diagnostiku).

Indexy `StartPointIndex`/`EndPointIndex` zůstávají **indexy do původního seznamu bodů** (DetailPage páruje úseky podle času, ale ostatní kód podle indexů).

### 3.2 Součty dne (definice)

| Hodnota | Definice | Zdroj |
|---|---|---|
| Počet jízd | počet úseků Run (jízda přerušená krátkým stáním = jedna) | Q1 |
| Vertikála | součet `VerticalMeters` jízd | Q2 |
| Vzdálenost | jízdy + výstupy pěšky (bez lanovek a bez přechodů); zvlášť „celkem“ | Q5 |
| Max. rychlost | maximum přes jízdy | Q4 |
| Čas na lanovce | součet délek Lift | |
| **Čas ve frontě** | součet LiftQueue, **po lanovkách** (např. „A2: 14× / 22 min“) | nové |
| Čas stání jinde | součet TopStop + Rest | nové |

---

## 4. Postup (kroky S0–S9)

Celé je to **dávkový** výpočet nad seznamem bodů (offline). Živý režim ho jen opakuje nad koncem záznamu (kap. 6). Důvod: dávkově se dá dívat dopředu i dozadu, takže „zpětné datování“ a hystereze ze Slopes jsou triviální a výsledek je deterministický a testovatelný.

### S0. Příprava bodů (`TrackPreparer`)

Vstup: `IList<TrackPoint>` (nová pole: `SpeedMps?`, `CourseDeg?`, `IsRepeat`). Výstup: `PreparedTrack` s poli na bod: čas `t` (s od začátku), poloha `x,y` v metrech (lokální rovina kolem středu stopy), kvalita, výška, rychlost, směr, mapování na původní index.

1. **Pořadí a duplicity:** stabilní řazení podle času; bod se stejným časem a polohou jako předchozí, nebo `IsRepeat`, se **přeskočí** (zůstane v indexech, ale nepočítá se).
2. **Zastaralý fix po obnovení:** po mezeře > 5 s je bod s přesně stejnou polohou a přesností jako poslední před mezerou (a bez `IsRepeat`) zastaralý → přeskočit (viz D1, tři takové body za sebou).
3. **Brána kvality (Q3):** `Bad` při přesnosti > 60 m nebo při neznámé přesnosti a skoku; `Weak` při 25–60 m (smí do dwell a času, ne do max. rychlosti ani vertikály); jinak `Good`.
4. **Test skoku polohy:** `Bad`, pokud implikovaná rychlost k poslednímu `Good` > 35 m/s a mezera < 60 s. Po `Bad` se znovu kotvíme až po **5 po sobě jdoucích navzájem věrohodných bodech** (myšlenka „SETTLING/RECOVERING“ z Q3, bez 40 m, protože u stání nejde splnit).
5. **Výška (Q2):** mezi sousedními `Good` body se výška odmítne, když vertikální rychlost > 22 m/s, nebo při horizontální rychlosti > 1 m/s je poměr vertikální/horizontální > 3, nebo při stání (≤ 1 m/s) skáče > 2 m/s. Odmítnutá výška se nahradí interpolací, bod zůstane pro polohu. Pak **medián ±3 s** a z mediánů **průměr ±2 s** (centrované, bez zpoždění; dnešní průměr posledních 5 bodů zpožďuje o ~2 s).
6. **Rychlost:** je-li `SpeedMps` ≥ 0 (nové stopy), použít; jinak z polohy `|P(t+2 s) − P(t−2 s)| / 4 s`. Max. rychlost se počítá zvlášť (kap. S9).
7. **Směr:** z `CourseDeg`, jinak z polohy v okně ±3 s, jen při rychlosti > 1 m/s.
8. **Mezery** mezi sousedními nepřeskočenými body s `dt > 4 s`:

| Druh | Podmínka | Zacházení |
|---|---|---|
| Stacionární | vzdálenost ≤ 25 m | součást stání (dwell), nikdy pohyb |
| Pohybová | `dt ≤ 60 s`, implikovaná rychlost 0,5–20 m/s | **přemostit** (kabina, les); do vzdálenosti se nepočítá krok přes mezeru, jen se pamatuje |
| Dlouhá s přesunem | `dt > 60 s` a vzdálenost > 100 m | tvrdé přerušení: vznikne úsek `NoData` (Unknown/NoData) s výškou a vzdáleností začátek–konec, nesčítá se do statistik |

### S1. Stání (dwell; `DwellDetector`)

Maximální časový interval `[a,b]` nad `Good/Weak` body takový, že všechny body leží do R = **15 m** od těžiště, `t_b − t_a ≥ T = 20 s`, a průměrná rychlost podle posunu těžiště ≤ 1 m/s. Stacionární mezery se počítají jako stání bez ohledu na délku (body před a po leží uvnitř R).

Průchod dvěma ukazateli, O(n). Následné sloučení: dwell oddělené < 15 s a s těžišti do 30 m jsou jeden.

Proti Slopes: nevyřezává se, **zůstává jako blok**, jen se z něj nedělá jízda ani lanovka.

### S2. Rysy pohybu (`MotionFeatures`) v okně ±15 s kolem každého bodu mimo dwell

| Rys | Výpočet | Smysl |
|---|---|---|
| `rate` [m/min] | sklon regresní přímky vyhlazené výšky na čase; chybí-li ≥ 60 % bodů okna, NaN | hlavní znak: lanovka +, jízda − (lanovka +80 m/min, jízda −100 m/min, šum p90 ≈ 10) |
| `v` | průměr rychlosti | pásmo lanovky/jízdy/chůze |
| `smooth` | variační koeficient délky kroku (jen kroky s `dt ≤ 2,5 s`; kroky přes mezery se vynechají!) | lanovka je hladká |
| `headSD` | kruhová směrodatná odchylka směru | lanovka jede rovně |
| `nearLift` | je-li známé středisko: vzdálenost od čáry nějaké lanovky ≤ 30 m **a** směr v ±35° od osy **a** `rate > 0` | +0,30 ke skóre lanovky; až po prvním průchodu (S7) |
| `onPiste` | uvnitř sjezdovky nebo do 25 m od osy | +0,10 ke skóre jízdy (volitelné) |

### S3. Skóre (podle Q1 2.2, přepočteno)

Pro každý bod tři skóre 0–1 (váhy = počáteční hypotézy ze Slopes, prahy `rate` přepočtené na naše okno a šum):

```
S_run   = 0,45 · min(−rate / 60, 1)  [pouze když rate < −15]
        + 0,35 · speedRun            [lineárně od 0,8 do 1,5 m/s; 1,5+ = plných 0,35]
        + 0,20 · [žádná lanovka poblíž]
        + 0,10 · onPiste

S_lift  = 0,30 · nearLift
        + 0,25 · (1 − headSD / 35°)       [headSD < 35°]
        + 0,25 · [rate > 15]
        + 0,20 · podíl bodů v pásmu 1,5–8,5 m/s  [≥ 0,55]
        + 0,15 · (1 − smooth / 0,45)      [smooth < 0,45]

S_climb = 0,45 · min(rate / 45, 1)        [rate ≥ 15]
        + 0,35 · podíl bodů 0,5–1,5 m/s   [≥ 0,55]
        + 0,20 · [žádná lanovka poblíž]
  brány (jako Q1): bez shody s lanovkou, smooth ≥ 0,15, v průměr ≤ 1,5 m/s, dráha ≥ 30 m, přímá vzdálenost ≥ 18 m
```

Součet může přesáhnout 1 (S_lift až 1,15, S_run až 1,1); před rozhodováním se skóre ořízne na 1.

### S4. Úseky ze skóre (`SectionBuilder`)

1. Pracuje se po **souvislých intervalech pohybu** (mezi dwell a tvrdými mezerami).
2. Třída bodu = ta, jejíž skóre je nejvyšší a ≥ 0,4 („tentative“). Jinak `Move`.
3. **Potvrzení:** souvislý běh třídy je potvrzený, když skóre ≥ potvrzovací práh po dobu ≥ 15 s (Run, 0,65), 25 s (Lift, 0,60) nebo 30 s (Climb, 0,65). Slopes dává 20/25/30 s. Hystereze: úsek drží, dokud skóre ≥ práh − 0,1.
4. **Zpětné datování:** potvrzený úsek se rozšíří na začátek a konec, kde skóre ještě ≥ 0,4 (v dávce je to bezplatné; ve Slopes je to „přehrání bodů“ po zpoždění 20–40 s).
5. **Konec jízdy** leží v lokálním minimu vyhlazené výšky; **konec lanovky** v lokálním maximu nebo při příjezdu k horní stanici (S7).
6. **Pravidlo phantom run (Q1 2.4):** stoupání uvnitř jízdy jízdu nerozdělí, pokud po minimu vystoupá méně než 7 m **nebo** dráha po minimu je < 100 m. Jinak se jízda v minimu končí a po ní následuje další úsek.
7. **Ořez začátku/konce jízdy (Q1 2.5):** začátek se posune na poslední bod s rychlostí < 2,0 m/s před prvním bodem s > 2,5 m/s (člověk se rozjíždí); konec na první bod < 2,0 m/s v ocase.

### S5. Platnost (Q1 2.6, Q8): neplatný úsek se přetypuje

| Úsek | Platí, pokud | Jinak |
|---|---|---|
| Run | přímá vzdálenost ≥ 100 m, pokles > 0, **ne** (pokles < 20 m a vzdálenost < 200 m), a aspoň jedno z: max rychlost > 6 m/s, průměr > 3 m/s, pokles > 50 m; trvání ≥ 20 s | → Transfer (Glide/Walk) |
| Lift | trvání ≥ 20 s; bez shody s lanovkou: rozpětí výšky ≥ 20 m; krátká (< 100 m) jen se shodou, pokrytím ≥ 50 % a stoupáním ≥ 6 m; bez shody a **ne** „mini lanovka uvnitř jízdy“ (≤ 60 s a rychlost > 6 nebo < 0,01 m/s) | → Transfer |
| Climb | rozpětí výšky ≥ 40 m, nebo (≥ 25 m, přímá vzdálenost ≥ 60 m, max 3,5 m/s, čisté stoupání ≥ 5 m) | → Transfer (Walk) |

Dlouhý pomalý mělký „Lift“ bez shody (> 100 m, ≥ 25 m výšky, sklon < 0,15, ≤ 2,5 m/s, ≥ 240 s) se přetypuje na Climb.

### S6. Slučování (z osmi pravidel Q1 2.7 zůstává šest)

Všechna jen když mezi úseky není tvrdá mezera.

1. Stejný typ za sebou a výškový skok mezi koncem a začátkem < 100 m (u lanovek bez omezení) → sloučit.
2. Dvě lanovky stejného jména (`LiftId`) → sloučit (lanovka se zastavila).
3. Krátká neznámá/Transfer < 8 s se vstřebá do souseda (dnešní `MergeShortSections`).
4. **Rozříznutá akce:** `C` a `PP` stejný typ, mezi nimi `P` jiný a neplatný nebo < 15 s → sloučit.
5. **Lanovka rozříznutá propadem:** `P` = Lift, konec `C` do 20 m od maxima `P`, rozdíl směru < 20° → sloučit.
6. **Seříznutý konec jízdy** (Q1 pravidlo 4): Lift delší než 40 m hned po neplatné Run, obě rychlejší než 2 m/s a konec Run není víc než 10 m pod koncem Lift → sloučit do Run.

Vynecháno: pravidla jen pro backcountry a snowcat.

**Stání uvnitř jízdy:** pokud dwell leží uvnitř jízdy, trvá < 3 min, není do 80 m od žádné stanice a výškový rozdíl před/po je < 100 m, výsledkem je **jedna** Run s `PausedSeconds`, dwell se samostatně neukáže. Delší stání rozdělí jízdu (nová jízda). (Výchozí volba, viz otázka O3.)

### S7. Párování lanovek (`LiftMatcher`, jen když je k dispozici středisko)

Pro každý úsek Lift/Climb a pro dwell před/po:

```
B = dolní stanice (první bod čáry), T = horní, L = délka čáry, brg = směr B→T
kandidát (začátek úseku S, konec E):
   dB(S) < 35 m a dB < dT            NEBO  dB < 70 m, L ≥ 150, příčná odchylka od osy < 12 m
   dT(E) < 45 m
   rozdíl azimutu(S→E, brg) < 10°    NEBO  (L < 150 a dB < 0,5 L a dT < 0,5 L)
výběr: minimální dB(S) + dT(E)
```

**Záložní párování po čáře** (nové, jde to díky tomu, že máme celé čáry, ne jen stanice): ≥ 70 % cesty úseku do 40 m od čáry a rozdíl směru < 25° → `LiftMatch = Line` (zachrání nahrávání zahájené uprostřed lanovky, D6).

**Dvouprůchodovost:** první průchod S3–S6 bez `nearLift` → S7 → druhý průchod S3–S6 s `nearLift` (a s hranicemi úseku upravenými na stanice: začátek = poslední bod do 45 m od B před stabilním stoupáním, konec = příchod do 45 m od T). Žádná lanovka se tím nevynucuje; shoda jen zvyšuje skóre.

Paralelní lanovky se společnou stanicí (B1/B2 Zahrádky, 4 m) se rozliší podle horní stanice a směru, ne podle dolní.

### S8. Kontextové pojmenování mezi úseky (`ContextTyper`)

| Z čeho | Pravidlo | Výsledek |
|---|---|---|
| dwell | do 80 m od dolní stanice a do 5 min následuje Lift (nebo je to stejná lanovka) | **LiftQueue** (Waiting) |
| dwell | do 80 m od horní stanice a předchozí úsek je Lift | TopStop (Waiting) |
| dwell | jinak | Rest (Waiting); ≥ 3 min je „pauza“ |
| posloupnost {dwell, pomalý přechod < 40 m / < 1,2 m/s, dwell}* těsně před Lift | **jedna** LiftQueue (frontové popojíždění, jinak by fronta byla rozsekaná; viz stání 09:19:05+57 s a 09:20:04+134 s u A2, které se mají sjednotit) | LiftQueue |
| záložní pravidlo bez mapy | po Run: pomalé úseky dohromady ≤ 10 min a ≤ 220 m před Lift | LiftQueue (dnešní `NormalizeStationAreaSections`) |
| Transfer, průměr ≥ 2,5 m/s | | Glide |
| Transfer, jinak | | Walk |
| NoData | | beze změny (uživatel ho může v F10 přeměnit na jízdu) |

Důsledek pro D4: dojezd k lanovce zůstává „přechod“; v D3 skončí lanovka na příjezdu a zbytek nahoře je TopStop.

### S9. Statistiky (`SectionStats`)

| Hodnota | Výpočet |
|---|---|
| Vzdálenost | součet kroků mezi po sobě jdoucími `Good/Weak` body, **jen kroky > 1 m a `dt ≤ 5 s`** (Q5). Kroky přes mezery se do dráhy nepočítají (oprava D1: 2 392 m) |
| Vertikála (Run, Climb) | max − min vyhlazené výšky ořezaného úseku (Q2); u Lift totéž jako nastoupané |
| Změna výšky | konec − začátek (pro UI, jako dnes) |
| Průměrná rychlost pohybu | vážená vzdáleností, jen body s v ≥ 1 m/s (Q4) |
| Max. rychlost | z `SpeedMps` (3D: odmocnina z horizontální a vertikální složky, kde jsou k dispozici); bez ní z polohy v okně ±1,5 s s přesností ≤ 15 m; **statistika se začne až po 100 m po dobrém úseku** a při `Bad` se odložené body zahodí (Q4/Q3 2.5) |
| Čas | doba úseku; u Run ještě „čistý čas“ bez `PausedSeconds` |

### S10. Pojmenování jízd podle sjezdovek (později, V2.4)

Pro každý Run: sjezdovky z `ResortGeometry.Runs` s podílem cesty uvnitř osy ±25 m (nebo polygonu) ≥ 30 % nebo ≥ 150 m, seřazené podle pořadí na trase → „Přes: …“. Nahrazuje `GetSlopeNamesForSection` a `DetectSlopesAndLifts` (ty hledají v celé stopě).

---

## 5. Parametry

Všechno v jedné třídě `AnalyzerParameters` s výchozími hodnotami (a přepsání z JSON jen v testovacím nástroji). „Slopes“ je orientační hodnota z karet (hypotéza), „Naše“ je výchozí, kterou začínám.

| Parametr | Slopes | Naše | Zdroj naší hodnoty |
|---|---|---|---|
| Max. přesnost bodu (Bad) | 60 m | 60 m | Q3; 251 bodů > 60 m |
| Weak od | – | 25 m | 556 bodů > 30 m |
| Skok polohy | – | 35 m/s | pozice-rychlost p99 73 m/s |
| Dwell R / T | 30 m / 3 body | **15 m / 20 s** | tabulka 1.4 |
| Dwell rychlost | 2,5 m/s uzly | 1 m/s (těžiště) | vleky 1,5–2,5 m/s nesmí být stání |
| Okno rysů | 10 bodů | **±15 s** | šum výšky p90 10 m/min při 30 s |
| `rate` minimum / plné | −2 / −6 m/min | **15 / 60 m/min** | šum výšky |
| Skóre: práh / doba Run | 0,65 / 20 s | 0,65 / 15 s | |
| Skóre: práh / doba Lift | 0,60 / 25 s | 0,60 / 25 s | |
| Skóre: práh / doba Climb | 0,65 / 30 s | 0,65 / 30 s | |
| Tentative / hystereze | 0,4 / 0,1 | 0,4 / 0,1 | |
| Phantom: zdvih / dráha | 7 m / 100 m | 7 m / 100 m | |
| Run: min. přímá vzdálenost | 100 m | 100 m | |
| Run: min. trvání | > 20 s | 20 s | dnešní 8 s je moc málo |
| Lift stanice: dolní / horní | 35 (70) / 45 m | 35 (70) / 45 m | potvrzeno 1.3 |
| Lift azimut | 10° | 10° | |
| Fronta: vzdálenost od dolní stanice | – | 80 m | dwell u A2: 13–79 m |
| Zastávka nahoře: vzdálenost od horní | – | 80 m | 1–60 m |
| Pohybová mezera max. | – | 60 s | kabiny 6–31 s |
| Mezera → NoData | 1 200 s | 60 s + 100 m | D1 |
| Stání uvnitř jízdy | – | < 3 min, < 100 m výšky | |
| Min. délka kroku vzdálenosti | 1 m | 1 m | Q5 |

---

## 6. Živý režim

Dnes `AnalyzeLiveSessionIncrementalAsync` analyzuje posledních několik minut a spojuje s dřívějším výsledkem (`MergeIncrementalSections`). V2 to dělá čistěji:

1. Analyzuje se **od posledního stabilního bodu**: začátek posledního dwell (Waiting/Rest/LiftQueue), který je starší než 5 min; před ním se výsledek nemění.
2. Úseky nové analýzy nahradí staré od té hranice. Poslední úsek je `IsProvisional`.
3. **Zkouška stability** v testovacím nástroji: přehrát stopu po 60 s a porovnat s jednorázovým během; rozdíl smí být jen v posledním okně.
4. Pro dlouhé dny stačí lineární průchod; odhad 18 000 bodů < 1 s na PC. Na Lumii změřit (cíl < 3 s). Počítá se v `Task.Run`.

---

## 7. Architektura a integrace

Kód V2 **bez závislosti na Silverlightu** (zkompiluje se i do konzolového projektu na PC). Pozor: projekt se překládá **C# 6 (MSBuild 14)**, tedy bez n-tic, `out var`, lokálních funkcí a vzorů; a platforma nemá `String.Normalize`, `Array.ConvertAll` v některých variantách apod.

```
Analysis\V2\
  AnalyzerParameters.cs      všechny prahy
  ResortContext.cs           lanovky (dolní/horní, čára), sjezdovky; adaptéry z ResortGeometry a z ResortDefinition (jasna.xml, má jména stanic)
  TrackPreparer.cs           S0
  DwellDetector.cs           S1
  MotionFeatures.cs          S2
  ActivityScorer.cs          S3
  SectionBuilder.cs          S4–S6
  LiftMatcher.cs             S7
  ContextTyper.cs            S8
  SectionStats.cs            S9
  SkiRunAnalyzerV2.cs        orchestrace + ISkiTrackAnalyzer
```

Úpravy stávajícího:

- `TrackPoint` +`SpeedMps`, `CourseDeg`, `IsRepeat`; `MainViewModel.ToTrackPoints` je **jediné** místo, kde se tvoří (dnes se `TrackPoint` skládá ještě na čtyřech dalších místech ve `MainViewModel`, vždy kopií stejných sedmi polí).
- `SkiSection` +pole z kap. 3.1; `SkiSectionKind`.
- `ISkiTrackAnalyzer` s metodou `Analyze(points, resort, parameters, progress)`; `SkiRunAnalyzer` (V1) zůstane, dokud se V2 neověří.
- `ResortForPoints` vrací `ResortContext`; `DetectSlopesAndLifts` se pro V2 nepoužije.
- **Pořadí s F9:** ve `MainViewModel` jsou stovky řádků jen pro starou `MainPage` (`ApplyAnalysisSummary`, `AnalysisRideItem`, texty cílů/lanovek, `MergeIncrementalSections`). Doporučuju F9 před integrací V2, aby se V2 napojilo na 4 místa: `EnsureArchiveStatsAsync`, `DetailPage`, `FinishPage`/`RecordPage` (počet jízd, vertikála) a živou analýzu.
- UI: barvy a názvy podle `Kind` v `DetailPage` (fronta jantarová, pauza šedá, přechod světle šedá, bez záznamu čárkovaně), legenda, seznam „jízda 7“, „výjezd A2 Kosodrevina–Chopok“, „fronta na A2 (1:36)“; souhrn „fronty celkem 22 min“.
- Nastavení → Ladění: „Analyzér: starý / V2 / porovnat“ (porovnat ukáže počty obou vedle sebe).

---

## 8. Ověření

### 8.1 Testovací nástroj `tools\analyze`

Konzolový projekt (net8+, soubory z `Analysis\` jen odkazované, jako můj dnešní scratchpadový): načte archivní XML nebo GPX, pustí V1 i V2, vypíše úseky (text a CSV), metriky a kontroly níž. Skripty, kterými vznikla čísla v kap. 1, se do něj přesunou jako „zprávy o datech“. Stopy s polohou uživatele **nepatří do gitu** (`tools\analyze\data\` do `.gitignore`).

### 8.2 Kontroly na stopě z 12. 4. (zlatý test)

| # | Kontrola | Dnešní stav |
|---|---|---|
| G1 | Žádný Run/Lift nepřemosťuje mezeru > 60 s s přesunem > 100 m; 951 s mezera = NoData (~16 min), **ne jízda** | D1 |
| G2 | Body > 60 m (vč. 3 078 m) nevytvoří jízdu, lanovku ani skok vzdálenosti | D1 |
| G3 | Stacionární mezery 650 s a 573 s = Rest, ne Transfer/Čekání v řadě | D2 |
| G4 | ≥ 17 z 21 výjezdů má `LiftId`; A2 aspoň 9× | 13 + 2 |
| G5 | Před každou jízdou lanovkou A2 je LiftQueue u dolní stanice (počet a čas sedí s ruční kontrolou na mapě) | |
| G6 | Po lanovce TopStop, lanovka končí na příjezdu: délka A2 ≈ 4:50 ± 0:20 (změřeno: 289–312 s), ne 5:41–6:16 | D3 |
| G7 | Počet jízd ≈ počet lanovek ± 2; vertikála jednoho kolečka A2 480–540 m | |
| G8 | Odolnost: náhodně vyřadit 5 % bodů, posunout čas o ±1 s → počet jízd ±1 | |
| G9 | Živé přehrání == dávka mimo poslední okno | |
| G10 | Rychlost: 18 000 bodů < 1 s na PC; Lumia změřit | |

### 8.3 Reference

Bez „pravdy“ jde o odhady. Potřebuji aspoň pro jeden den z těchto: počet jízd, vertikála, max. rychlost, použité lanovky (ze Slopes nebo z paměti). Viz otázky.

---

## 9. Fáze

| Fáze | Obsah | Velikost |
|---|---|---|
| **V2-0** | Nové pole v `TrackPoint`/`SkiSection`, `ISkiTrackAnalyzer`, `AnalyzerParameters`, `tools\analyze` s V1 a zprávou o datech | S |
| **V2-1** | S0–S6 bez střediska (příprava, dwell, rysy, skóre, úseky, platnost, slučování); G1–G3, G8 | L |
| **V2-2** | S7–S9 (lanovky, kontextová jména, statistiky); G4–G7 | M |
| **V2-3** | Integrace (po F9): `EnsureArchiveStatsAsync`, Detail, Finish, Record, přepínač v Nastavení, živý režim; G9–G10 | M |
| **V2-4** | Akcelerometr (kap. 10), pojmenování jízd podle sjezdovek (S10), odstranění V1 | S–M |

---

## 10. Akcelerometr (V2-4, volitelné)

Dostupný jen když byl při záznamu zapnutý (`.acclog`, 50 Hz, výchozí vypnuto). Rysy po sekundách: rozptyl zrychlení po filtru horní propusti (jízda rozvibruje, lanovka je klidná, stání nulové), perioda kroků (2 Hz = chůze). Použití: (a) jako páté kritérium skóre s malou vahou; (b) rozhodnutí při stání bez bodů GPS (zastavení vs. kabina); (c) kontrola mezer. Přidává se až po V2-3 a jen když ho data prokazatelně zlepší (měřeno na stopě s `.acclog`, kterou zatím nemáme).

---

## 11. Rizika

| Riziko | Řešení |
|---|---|
| Ladění na jedné stopě (přeučení) | G8 a víc stop; všechny prahy v `AnalyzerParameters`; v harnessu hledat citlivost |
| Šum GPS výšky (p90 6 m za 30 s) | okna ≥ 30 s pro `rate`, medián, regrese; ploché úseky nechat jako přechody |
| Paralelní lanovky a společné stanice (B1/B2) | rozhodovat podle horní stanice a směru |
| Čáry lanovek v OSM jsou přímky | záloha podle čáry s vyšší tolerancí; hodnotit shodu, ne ji vynucovat |
| Střediska bez map | záloha: heuristika fronty ze starého kódu, skóre bez `nearLift` |
| Škálování dwell při 1 Hz vs. řídké body při stání | časová definice, stacionární mezery jako stání |
| Živý režim přeskakuje hranice | stabilní bod na dwell, zkouška G9 |
| Právní: V2 vznikne z popisu, ne z dekompilátu | pracovat jen s kartami a tímto plánem |

---

## 12. Otevřené otázky (s mou výchozí volbou)

| # | Otázka | Výchozí |
|---|---|---|
| O1 | Máš statistiky ze Slopes (nebo aspoň počet jízd a lanovek) pro 12. 4. 2026 nebo jiný den? | bez referencí jen G1–G10 |
| O2 | Další stopy: nová s rychlostí a směrem; jiné středisko; den s hodně vleky a sněhovým parkem; **s `.acclog`**; jedna GPS logger (ne lyže) | zatím jedna |
| O3 | Stání uvnitř jízdy (< 3 min, mimo stanici): jedna jízda s pauzou, nebo dvě jízdy? | jedna jízda s pauzou |
| O4 | Jak pojmenovat: „čekání na lanovku“, „zastávka nahoře“, „pauza“, „přechod“. Chceš zastávku nahoře zvlášť, nebo sloučit do přechodu? | zvlášť |
| O5 | F9 před integrací V2? | ano |

---

## 13. Stav implementace

### V2-0 (hotovo 2026-11-22)
Pole v `TrackPoint`, `SkiSectionKind`, `AnalyzerParameters`, `ISkiTrackAnalyzer`, `tools\analyze` (`report`, `v1`, `v2`).

### V2-1 (hotovo 2026-11-22, bez dat střediska)
`TrackPreparer` (S0), `DwellDetector` (S1), `ActivityScorer` (S2–S3), `SectionBuilder` (S4–S6 a záložní pojmenování S8), `SkiRunAnalyzerV2`. Překládá se i pro telefon (C# 6).

**Co se při implementaci ukázalo jinak než v plánu**

- **Mezera 650 s (10:56–11:07) nebyla stání.** Zastaralé souřadnice po obnovení skrývaly přesun o 335 m a pokles o 155 m. V2 ji správně dává jako `NoData`; do `Rest` (stání) padla jen mezera 573 s u stejného místa. Oprava bodu D2 v kap. 1.2: stacionární byla jen jedna ze dvou.
- **Zamrzlá výška ve Slopes exportech.** Výška zůstane na jedné hodnotě i při jízdě 15 m/s (Saalbach: 57 úseků ≥ 8 s, 3 063 s; Jasná 2026: 96 úseků, 4 942 s). Nové pravidlo v S0: stejná výška ≥ 8 s při ≥ 3 m/s se zahodí a díra (do 120 s) se doplní interpolací. Bez toho se z jízd stávaly „Glide“ s 0 m výšky.
- **Slučování lanovek bez stanic** (dočasná pravidla, ve V2-2 je nahradí „stejná lanovka“): lanovka přerušená stáním < 60 s při obou částech pomalejších než 2,5 m/s (vlek) a lanovka přerušená krátkým rovným úsekem < 120 s ve stejném směru.
- Zlatý test G4–G7 čeká na V2-2.

**Výsledky (bez referencí, jen počty)**

| Stopa | Jízd | Lanovek | Front | Pauz | NoData | Stará verze: jízd / výjezdů |
|---|---|---|---|---|---|---|
| Jasná 12. 4. 2026 (Lumia, 1 Hz) | 19 | 22 | 17× (39 min) | 29 min | 3 | 19 / 21 |
| Saalbach 19. 12. 2023 (Zenfone) | 23 | 30 | 13× | 65 min | 2 | |
| Jasná 9. 2. 2026 (Zenfone) | 29 | 26 | 5× | 35 min | 19 | |

G1 (žádná jízda přes díru) a G2 (špatné fixy nevytvoří jízdu) platí na Jasné 12. 4.; G3 platí (573 s = pauza). Otevřené: Saalbach má víc lanovek než jízd (kabiny s dlouhou ztrátou GPS), Jasná 9. 2. má 19 NoData (v exportu jsou přestávky mezi segmenty).

### V2-2 (hotovo 2026-11-22, data lanovek se používají)
`ResortContext` (lanovky z `ResortGeometry` nebo z `jasna.xml`), `LiftMatcher` (stanice + směr, záloha po čáře), napojení do skóre (`nearLift`: +0,30 lanovce, ruší +0,20 jízdě), do platnosti (lanovka mezi svými stanicemi platí i krátká, pokud stoupá ≥ 6 m), slučování (stejná lanovka = jedna jízda, dvě různé nikdy) a pojmenování (fronta u dolní stanice do 80 m, zastávka u horní do 80 m, daleko od všeho = pauza). `SkiSection` nese `LiftId`, `LiftName`, `LiftMatch`; fronta a zastávka nesou jméno své lanovky. `tools\analyze`: `v2` (se střediskem z `data\resorts`), `v2n` (bez), `perturb` (G8).

| Stopa | Jízd | Lanovek spárováno | Fronty | Zastávky nahoře | NoData |
|---|---|---|---|---|---|
| Jasná 12. 4. 2026 | 18 | 21 z 22 (A2 10×) | 17× / 44 min | 16 | 3 |
| Saalbach 19. 12. 2023 | 19 | 28 z 28 | 23× / 35 min | 13 | 2 |
| Jasná 9. 2. 2026 | 25 | 23 z 23 | 7× / 25 min | 12 | 19 |

Kontroly: **G4** ≥ 17 z 21 se jménem: splněno (21 z 22); **G6** jízda A2 296–311 s (změřeno 289–312 s): splněno; **G8** vyřazení 5 % bodů mění počet jízd o ±1 (Saalbach 19–20, Jasná 12. 4. 18, Jasná 9. 2. 24–26): splněno. **G5** (fronta před každou jízdou A2): 8 z 10 jízd má frontu; zbylé dvě následují po `NoData` a po začátku záznamu. **G7** (počet jízd ≈ počet lanovek ± 2): Jasná 18 / 22; Saalbach 19 / 28 a Jasná 9. 2. 25 / 23. V Saalbachu to dělají zřetězené lanovky (Schattberg I+II, Westgipfel I+II, Kogel I+II) bez jízdy mezi nimi, takže rozdíl je skutečný a ne chyba.

Neřešeno: souběžné lanovky se společnou trasou (B4 a C1 Koliesko–Luková) se někdy spárují se sousední; první lanovka záznamu zahájeného uprostřed jízdy zůstává bez jména, když nesedí ani čára.

**Oprava párování souběžných a zkrácených lanovek (2026-11-22):** jízda se páruje, když začíná u dolní stanice a její **konec leží na čáře lanovky** (≤ 45 m) a je buď u horní stanice, nebo aspoň ve 30 % délky (vlek běží jen zčásti, když není sníh; např. C6 v Jasné 9. 2. jela 1 135 m z 1 480 m). Pořadí kandidátů: vyhrává lanovka, jejíž horní stanice je nejblíž konci jízdy. Dlouhá lanovka B4 tak nejde spárovat s kratším vlekem C1 vedle ní, protože konec jízdy leží 348 m od čáry C1.

### S10 a V2-3 (hotovo 2026-11-22, build prochází, na telefonu neověřeno)

**Jména sjezdovek (S10):** `RunNamer` bere osy sjezdovek ze střediska (`ResortContext.Runs`) a pro každou jízdu spočítá, kolik její cesty leží do 25 m od osy; sjezdovky s ≥ 150 m (nebo ≥ 30 % cesty) se vypíšou v pořadí, jak je jízda protnula, stejná jména se sčítají. `SkiSection.RunName` (hlavní, „Connector“ jen když nic jiného nesedí), `RunNames`, `RunDifficulty`. Na stopě z 12. 4.: např. „33a Zjazdárska Chopok – Predné Dereše“, „34c Panoráma Chopok – Predné Dereše › 35 Derešská › 34b Panoráma Predné Dereše – Kosodrevina“. Slabé místo: spojky se jmenují jen „Connector“, a když jízda zasáhne víc sjezdovek najednou, je jména dlouhý seznam.

**Napojení:**
- `Analysis\AnalysisService` je jediné místo, kde aplikace analyzuje: vybere analyzér podle `AppSettings.Analyzer` (výchozí V2, v Nastavení → Ladění „analýza jízd: nová (V2) / stará“), V2 dostane lanovky a sjezdovky všech stažených středisek, kterých se stopa dotýká (Skicircus = tři střediska), jinak vestavěnou Jasnou, jen pokud v ní stopa leží.
- Volá se z `DetailPage`, z deníku (`EnsureArchiveStatsAsync`) a ze tří analýz v `MainViewModel`; živá analýza s V2 bere celou relaci a nespojuje části. Čísla dne se u starších záznamů přepočítají jednou na pozadí (`ArchivedTrackItem.AnalyzerVersion`).
- `SkiSection.EffectiveVerticalMeters` (rozpětí výšky u V2, jinak starý rozdíl) je teď základ vertikály v Detailu, Dokončení, Záznamu a deníku.
- Detail dne: názvy a barvy podle druhu (výjezd · jméno lanovky, fronta · jméno, zastávka nahoře, pauza, přechod, bez záznamu), seznam obsahuje i fronty a úseky bez záznamu, u jízdy řádek s názvy sjezdovek, dlaždice „čas ve frontách“.
- Čas analýzy na PC: 150 ms pro 13 465 bodů. Na Lumii neměřeno; živá analýza běží po 60 s v `Task.Run`.

Zbývá: ověření na telefonu, F9 (stará `MainPage` ještě používá texty z `ApplyAnalysisSummary`), úprava hodnot po sjezdovkách, přepočet po stažení střediska u už uložených dnů.

### Opravy po revizi (2026-11-30, build prochází, na telefonu neověřeno)

Revize zjistila pět vad (měřeno na třech stopách a na umělém skialpovém dni, `tools\analyze synth`). Opraveno:

| # | Vada | Oprava |
|---|---|---|
| 1 | Stání hlídalo jen kruh 15 m / 20 s, takže rovnoměrný pohyb pod 1,5 m/s byl „stání“: umělý výstup na pásech (40 min, +390 m) vyšel jako jedna pauza 48 min | `DwellDetector.IsStill`: Doppler rychlost nesmí většinu času ukazovat pohyb; když se poloha posouvá rychleji než 0,35 m/s a stejný pomalý postup pokračuje minutu před nebo po, je to pohyb. Mezera bez posunu (Slopes při stání body neukládá) je stání. Výška se nepoužívá (na Lumii skáče o 30–80 m) |
| 2 | Kroky kratší než 1 m se do vzdálenosti nepočítaly (z karet Slopes, kde jsou body po ≥ 10 m): pomalá chůze za 1/3 | `PreparedTrack.PathLength`: poloha se počítá, až je 5 m od poslední započtené; umělý den 5,57 km proti skutečným 5,52 km |
| 3 | Výpadek GPS na lanovce > 60 s ji rozdělil úsekem „bez záznamu“ (A3 92 s 12. 4., B1 300 s 9. 2.) | `SectionBuilder.BridgeLiftGaps`: oba konce na čáře téže lanovky, výš po čáře a tempem 0,8–9 m/s (do 15 min) = jedna jízda |
| 4 | Hladkost rychlosti s prahem 0,45 nerozlišovala (Doppler: lanovky 0,02–0,07, jízdy 0,1–0,3) | práh 0,12 s Dopplerem, 0,45 bez něj (`SmoothMaxDoppler`/`SmoothMaxPositional`) |
| 5 | Analyzér neznal režim; stoupání pěšky potřebovalo ≥ 15 m/min (pásy dělají 5–10) | `AnalysisService.Analyze(points, mode, …)`, `SkiRunAnalyzerV2.Touring`; stoupání z okna ±45 s od 4 m/min; skialpy: stoupání i podél lanovky, pomalá nespárovaná „lanovka“ = výstup, stání u výstupu = nový druh `Transition` („přezouvání“); krátké stání nebo minuta pomalé chůze uvnitř výstupu výstup nedělí |

`AnalysisService.Version` = 3, takže se čísla dnů v deníku přepočítají. Lyžařské dny po opravě: Saalbach a Jasná 9. 2. beze změny počtů (kromě spojených lanovek B1), Lumia 12. 4.: A3 jedna jízda místo dvou, o jeden úsek bez dat méně, jízdy končí o 20–40 s později (pomalý dojezd s klesáním už není stání). Test odolnosti (5 % bodů pryč): jízdy beze změny.

### Živá analýza během záznamu (2026-11-30, build prochází, na telefonu neověřeno)

Dřív: každých 60 s celý den analyzérem V2 a k tomu na hlavním vlákně starý `DetectSlopesAndLifts` nad celým dnem a texty staré `MainPage`, i se zamčenou obrazovkou. Teď (jen V2; stará volba v Ladění jede postaru):

- **Kdy:** po změně živého stavu (skončila jízda, začala lanovka, fronta …), nejpozději po 10 min, pokud přibyly body. Při zamčené obrazovce (`RootFrame.Obscured`, `IsLocked`) se nepočítá; změna počká a spočítá se po odemčení nebo návratu do aplikace, Záznam mezitím ukazuje „…“ a „probíhá analýza…“. Na pozadí (start, jiná aplikace) se stav obrazovky nepozná, tam se počítá po změně stavu, tedy asi jednou za jízdu, kvůli dlaždici.
- **Co:** `IncrementalDayAnalyzer` drží výsledek a znovu analyzuje jen body od začátku jízdy lanovkou (s frontou před ní) nebo výstupu (s přezouváním), který je aspoň 30 min a dvě jízdy zpět. `tools\analyze inc` (přehrání po 2 min): výsledek stejný jako jednorázová analýza (99,7–100 % času stejný druh, stejné počty), průměrně 20–26 % bodů.
- **Cache:** `LiftProximityCache` si pamatuje test „bod jede po čáře lanovky“ (podle času, směru a střediska), zásah ~95 %; navíc se lanovky mimo obdélník kolem bodu přeskočí (dávka 13 465 bodů 109 → 44 ms na PC, úseky beze změny).
- **Dokončení:** spočítá celý den jednou znovu (stejně jako deník), mezitím „…“.
- Nastavení → Ladění ukazuje délku a počet bodů poslední živé analýzy.

### První lyžařský den s novým formátem (Jasná 30. 11. 2026, Lumia, 6,9 h, 19 810 bodů)

- **Výška po studeném startu GPS:** 3 min kolem 9 500 m (přesnost 44–100 m). Protože to byla první výška, test skoků pak odmítal ty správné a vznikla „jízda“ s vertikálou 8 269 m (polovina dne). Oprava: výšky dál než 3 000 m od mediánu dne se zahodí (`TrackPreparer.DropImpossibleAltitude`). Den: 22 jízd, 8 492 m, 21 lanovek (B5 11×, A3 8×), 18 front.
- **Polohy po dávkách:** 17 % bodů přišlo po několika najednou (až ~15 s pozdě, nejnovější první) se stejným časem zápisu a analyzér z dávky použil jen jeden. Oprava: analýza i Detail berou čas fixu (`MainViewModel.TimeOf`, `FixTimestampUtc`), body jsou seřazené podle něj; `tools\analyze` čte totéž. `AnalysisService.Version` = 4.
- **Výpadek záznamu:** 12:37–12:52 UTC bez fixů, z toho ~8 min aplikace nezapsala nic (ani opakované body po 2 s) = systém ji zastavil. Ostatní mezery: 11:38 (290 s), 13:15 (147 s).
- **Doppler** u 98 % bodů. **Akcelerometr** (okamžitá hodnota u každého bodu) po celý den; .acclog 50 Hz s gyroskopem od 11:02 UTC. Akcelerometr se ořezává na ±2 g.
- **Vibrace (50 Hz, směrodatná odchylka |a| za sekundu):** jízda medián 0,34 g (p10 0,11), lanovka 0,031 g (p90 0,09); gyroskop jízda 39 °/s, lanovka 4 °/s. Průměr za 10 s s prahem 0,12 g: 92 % jízd nad, 96 % lanovek pod. Fronty a stání kolísají (přešlapování). Silný příznak pro další krok (vibrace za sekundu do bodu).

### Akcelerometr, statistika, mapa a km na lyžích (2026-11-30 večer, build prochází, na telefonu neověřeno)

- **Vibrace v analyzéru:** `TrackPoint.AccelG` (velikost zrychlení z okamžité hodnoty u bodu) a `VibrationG` (rozptyl za sekundu, nově ukládaný jako `GpsSample.AccelVibrationG` ze všech čtení akcelerometru, 10 Hz, s logem 50 Hz). Okno ±15 s: průměr `VibrationG`, jinak rozptyl `AccelG`. Lanovka +0,15 za klid (≤ 0,06 g), strop 0,5 při > 0,25 g; jízda +0,10 při ≥ 0,12 g, −0,15 při < 0,04 g. 30. 11.: s mapou střediska beze změny (100 %), bez mapy shoda s referencí 88,0 → 93,4 % času (`tools\analyze vib`). Tramvaj 13. 11.: o jednu „jízdu“ méně.
- **Statistika během záznamu (`LiveSessionStats`):** max. rychlost jen z bodů s přesností ≤ 20 m a jako medián tří po sobě (30. 11.: 99 → 83,7 km/h; 99 km/h vzniklo dopočítáváním přijímače při přesnosti 60–77 m); výška jen z přesných bodů a až když ji další bod potvrdí (nejvyšší bod 9 574 → 2 009 m); krok rychlejší než 40 m/s se do vzdálenosti nepočítá.
- **Mapa (`ViewModels\TrackPath`):** body podle času fixu, bez nepřesných, čára se přeruší při skoku > 35 m/s nebo díře > 60 s s posunem > 100 m. 30. 11.: úseků > 150 m z 29 zbyly 2 (skutečný pohyb). Záznam barví čáru podle úseků jako Detail (jízda červeně, lanovka modře, fronta jantarově …), konec, kam analýza ještě nedošla, podle živého stavu.
- **Km na lyžích:** součet `DistanceMeters` jízd; Záznam („na lyžích“ + „vzdálenost celkem“), Dokončení, Detail, řádek a sezóna v Deníku (`ArchivedTrackItem.SkiDistanceMeters`). 30. 11.: 48,7 km na lyžích, 33,6 km lanovkami, 99,5 km celkem. `AnalysisService.Version` = 5.
