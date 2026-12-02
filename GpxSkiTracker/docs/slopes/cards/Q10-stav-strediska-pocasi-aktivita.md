# Q10. Aktuální stav střediska ve Slopes: sníh, počasí, provoz lanovek a sjezdovek, aktivita ostatních

Zdroj: statická analýza dekompilátu Slopes 2026.16 (`C:\work\slopes-re`) a šest obyčejných GET dotazů na veřejné API (bez hlaviček, bez přihlášení, bez tokenů). Navazuje na `Q9-strediska-data-a-api.md` (endpointy `ResortService`, TTL, tabulka `resort`), co tam stojí, neopakuji. Názvy tříd v dekompilátu jsou zkomolené, funkci tříd uvádím slovně. Klíče ani tokeny zde nejsou a nebyly hledány. Ukázky odpovědí jsou zkrácené, uložené v `scratchpad\q10live\` (mimo repozitář).

## 1. Souhrn

1. **Slopes nemá žádnou "výšku sněhu".** V odpovědi serveru ani v aplikaci není hloubka podkladu ani naměřený nový sníh. Sníh se zobrazuje třemi způsoby: (a) **komunitní popis kvality sněhu** (z hlášení lyžařů po jízdě: 8 kategorií, podíly za 48 h / 7 / 14 / 30 dní, plus věta typu "Fresh snow with a decent base."), (b) **předpověď nového sněhu v cm** po dnech (den + noc), (c) součet předpovědi na 5 dní (pole `forecast_depth_summary`, v ověřených odpovědích nebylo přítomné).
2. **Počasí = jen předpověď sněhu.** Pole `forecast_dailies` nese `day_depth`/`night_depth` (cm) a typ srážek (`snow`, `rain`, `ice`, `mixed`). Teploty (`day_temp`, `night_temp`) server posílá jen u zdroje OpenSnow; ve všech třech ověřených střediscích byl zdroj **`accuweather`** (i přes dotaz `allow=opensnow`) a teploty chyběly. Žádný vítr, žádná aktuální teplota, žádná oblačnost.
3. **Provoz má dvě úrovně.** (a) Souhrn v detailu střediska: `feature_status_lifts` a `feature_status_runs` = počet otevřených / celkem + "poslední změna" + rozpad otevřených sjezdovek podle obtížnosti. (b) **Živý stav po jednotlivých prvcích** z `GET resorts/live?resort=...`: **není JSON, ale kompaktní textový formát** (řádek na druhy prvků, jedna číslice na prvek, pořadí = pořadí prvků v mappingu střediska). Číslice znamená zavřeno / otevřeno / pozastaveno / plánováno / částečně / upraveno / neznámé, a varianty "Corrected" (opraveno daty Slopes).
4. **Dostupnost:** živý stav a souhrn otevřených prvků mají jen střediska s `supports_status` / `supports_live_status` (Slopes říká "60+ resortů"; z 10 položek seznamu populárních to měla 2). **Jasná Nízké Tatry má obě pole `false`**, `resorts/live` pro ni vrací HTTP 404 (`{"message": ""}`) a `feature_status_*` v odpovědi chybí. Stav lanovek a tratí Jasné tedy ze Slopes získat nelze.
5. **Aktivita ostatních:** žádné "kolik lidí je teď na kopci" ani přeplněnost. Existují jen (a) **průměry za den** za komunitu střediska (`user_averages_*`: vertikála, vzdálenost, čas na sjezdovkách, čas na lanovkách, průměrná rychlost, počet sjezdů), počítané dávkově (poslední `as_of` byl 31. 10.), (b) **"Who's Been Here?"** = přátelé, kteří tu nahrávali (`friends/data/resort/{id}`, vyžaduje účet), (c) **Find Me / beacon** = poloha přátel nahrávajících právě teď, posílá se každé 3 min.
6. **Obnova:** předpověď a podmínky TTL 2 h, ostatní viz Q9; živý stav jen v paměti, minimálně 60 s mezi dotazy, spouští ho změna stavu nahrávání.
7. **Zdroj dat:** předpověď AccuWeather (OpenSnow je v kódu a v textech, ale server ho v našich dotazech nevrátil), podmínky sněhu = komunita Slopes, stav provozu = oficiální stránka střediska (`status_page`) vylepšená daty Slopes ("Corrected" stavy). Pro nás je **realistické** brát z cizího zdroje (Open-Meteo apod.) a ze Slopes jen znát, co UI ukazuje; viz oddíl 7.

## 2. Volání a formáty

### 2.1 Přehled volání (základ `https://my.getslopes.com/api/v2/`)

| Volání | Co vrací | Ověřeno živě |
|---|---|---|
| `GET resorts/{id}?include=conditions,forecast,user_stats&allow=opensnow,osm` | detail střediska s poli `snow_conditions_*`, `user_averages_*`, `forecast_*`, `feature_status_*` | ano (Jasná, Breckenridge, Heavenly), HTTP 200, 9,5 / 12,7 / 11,5 kB, bez hlaviček |
| `GET resorts/live?resort={id[,id...]}` | **text/plain**, živý stav prvků | ano: Breckenridge 200 (351 B), Jasná 404 |
| `GET resorts/popular` | seznam středisek, každé s `supports_status`, `supports_live_status`, `has_lifts_data` | ano (200, 13 kB) |
| `GET resorts/{id}/mapping/{generation}` | geometrie a pořadí prvků (potřeba k přiřazení živých číslic) | ne (jen kód) |
| `GET friends/data/resort/{resortId}` | `{ "friends": [ ... ] }` přátelé, kteří tu jeli | jen kód, vyžaduje účet |
| `GET beacon/poll`, `POST beacon/track`, `DELETE beacon/clear` | poloha přátel při nahrávání | jen kód |

Klient při synchronizaci střediska na obrazovce střediska žádá `include` = `website, maps, user_stats, conditions, siblings, forecast, collectives` a `allow=opensnow,osm`, jen když je v seznamu `forecast`, jinak `allow=osm`. Stáhnou se jen druhy informací, které jsou prošlé (viz oddíl 3). Z vlastního pokusu: pole `snow_*`, `forecast_*`, `user_*` se objevila až s `include`; starší uložená odpověď z `scratchpad\slopesapi\detail.json` je neměla. Zda `feature_status_*` závisí na `include`, nezjištěno (přišlo spolu s `conditions`).

Jednotky v odpovědi serveru jsou **metrické** a převody dělá až klient podle nastavení "Units": `Metric`, `Imperial`, `Metric - UK (MPH)`. Převod sněhu na palce a teploty na °F se dělá jen u `Imperial`; "UK" varianta ukazuje cm a °C. Rychlost: m/s × 3,6 = km/h, × 2,23694 = mph.

### 2.2 Podmínky sněhu (komunitní) v detailu střediska

| JSON pole | Typ | Význam a jednotka |
|---|---|---|
| `snow_conditions_as_of` | celé číslo | čas výpočtu, **epoch sekundy** UTC (ukázka: 03:14 UTC téhož dne); v UI "Last updated: před X hodinami" |
| `snow_conditions_description` | řetězec | věta pro kartu, anglicky, generuje server (ukázky: "Anxiously awaiting snow.", "Fresh snow with a decent base.", "Fresh snow hiding some ice under it.") |
| `snow_conditions_short_description` | řetězec / null | krátké slovo ("Powder"); **tuto verzi aplikace pole nečte** (model ho nemá), server ho už posílá |
| `snow_conditions_48hrs`, `_7days`, `_14days`, `_30days` | objekt klíč -> číslo, nebo chybí | podíl hlášení, že sníh byl dané kategorie; hodnoty 0 až 1, **součet nemusí být 1** (jeden uživatel může označit až 4 kategorie, "You can pick a maximum of 4") |
| klíče objektu | | `dumping`, `fresh_powder`, `packed`, `groomed`, `granular`, `wet`, `icy`, `thin` |

Příklad (Breckenridge, 48 h): `icy` 0,47, `fresh_powder` 0,26, `thin` 0,29, `packed` 0,29, `groomed` 0,29, `dumping` 0,10, `granular` 0,05, `wet` 0,01. U Jasné (mimo sezónu) objekty **chybí**, přišel jen popis "Anxiously awaiting snow." a `snow_conditions_as_of`. Klient bere z mapy jen známé klíče v pevném pořadí a prázdnou mapu uloží jako `null`.

Texty kategorií v UI: Dumping, Fresh Powder, Packed, Groomed, Granular, Wet / Heavy, Icy, Thin Cover (ikony: `ic_conditions_dumping`, `_fresh`, `_packed`, `_groomed`, `_granular`, `_wet`, `_icy`, `_thin`, a pro předpověď `_mixed`).

### 2.3 Předpověď

| JSON pole | Typ | Význam |
|---|---|---|
| `forecast_as_of` | celé číslo | epoch s, čas stažení předpovědi serverem (ukázka 06:05 UTC) |
| `forecast_source` | řetězec | `accuweather` (výchozí v klientovi i v DB), `opensnow` podle kódu; v 3 ověřených střediscích vždy `accuweather` |
| `forecast_attribution_link` | řetězec / chybí | odkaz pro tlačítko "Open Forecast Details" (OpenSnow); v ukázkách chyběl |
| `forecast_depth_summary` | číslo (cm) | součet nového sněhu na 5 dní, výchozí 0,0; v ukázkách chyběl |
| `forecast_dailies` | pole | 9 až 10 dní (AccuWeather), UI ukáže 7 (AccuWeather) nebo 5 (OpenSnow) |
| `[].date` | ISO 8601 s posunem (`2026-11-22T07:00:00+01:00`) | den, 07:00 místního času |
| `[].day_depth`, `[].night_depth` | číslo (**cm**) | předpovězený nový sníh přes den / přes noc; hodnoty vypadají jako převedené z palců (0,2286 = 0,09 in) |
| `[].day_precipitation_type`, `[].night_precipitation_type` | `snow` / `rain` / `ice` / `mixed` / null | typ srážek |
| `[].day_temp`, `[].night_temp` | číslo (**°C**), chybí u AccuWeather | teplota; v kódu povinné číslo, při absenci se bere 0 (jen OpenSnow UI je zobrazuje) |

Zobrazení jednoho dne (kód widgetu "ForecastBar"): sloupec dne a noci, výška sloupce = hloubka / 25,5 cm (max. 1; 25,5 cm = 10 in), součet den + noc pod 1 cm se bere jako 0. Ikona: `ic_conditions_dumping` (jen režim AccuWeather, sníh a součet >= 17,5 cm), `_fresh` (sníh >= 1 cm), `_icy`, `_wet` (déšť), `_mixed` (smíšené; bez srážek je ikona skrytá). V režimu AccuWeather se pod sloupcem píše množství (např. `5 cm`, `2"` při Imperial, pod 1 cm "< 1"), v režimu OpenSnow denní teplota.

### 2.4 Souhrn provozu v detailu střediska

| JSON pole | Typ | Význam |
|---|---|---|
| `supports_status` | bool | existují souhrnné počty otevřeno / celkem |
| `supports_live_status` | bool | existuje `resorts/live` (tlačítko "What's Open" na obrazovce střediska se zřejmě řídí tímto polem, střední jistota) |
| `feature_status_as_of` | celé číslo | epoch s; **v ukázce shodné s časem `t` v živém textu** téhož střediska |
| `feature_status_lifts` | objekt | `open` (int), `total` (int), `last_change` = `{count, date}` nebo null |
| `feature_status_runs` | objekt | totéž + `breakdown` |
| `breakdown` | objekt obtížnost -> číslo, někdy prázdné pole `[]` | podíl **otevřených** sjezdovek podle obtížnosti (např. `easy` 0,667, `intermediate` 0,333); klíč `unknown` měl divné hodnoty (66,3; 10,2), klient ho ignoruje; prázdné pole klient bere jako prázdnou mapu |
| `last_change` | `{count: int, date: "YYYY-MM-DD"}` | kolik prvků se ten den přidalo; UI ukáže jen když je datum mladší než 7 dní |
| `status_page` | URL | oficiální stránka střediska se stavem (Jasná: `https://www.jasna.sk/en/resort/resort-info/lifts-and-slopes`) |

Server posílá ještě `feature_status_gates`, `_buildings`, `_nodes`, `_walkways` (stejný tvar) v ukázce Breckenridge; tato verze aplikace je nečte.

Ukázka (Breckenridge): lanovky 4 z 35, sjezdovky 3 z 226, poslední změna 2026-11-20. Pozor: počty z detailu se **neshodují přesně** s živým řádkem (živý řádek měl 30 lanovek, všechny zavřené nebo neznámé, a 202 sjezdovek, 3 otevřené), protože jde o různé množiny prvků.

### 2.5 Živý stav: `GET resorts/live?resort=...` (nestandardní text)

Parametr `resort` = ID oddělená čárkou (klient je řadí abecedně). Odpověď je `text/plain`: pro každé středisko blok o **stejném počtu řádků** (klient dělí všechny neprázdné řádky rovným dílem mezi středisky podle pořadí požadavku). Řádek se pozná podle **prvního znaku**:

| Prefix | Obsah | Použito v klientovi |
|---|---|---|
| `n` (první) | `n` + jedna nebo víc **generací mappingu** oddělených čárkou (v ukázce shodné s `mapdata_generation`) | ano, klient musí mít stejnou generaci, jinak označí "retry" |
| `l` | jedna číslice na **lanovku** | ano |
| `r` | jedna číslice na **sjezdovku** (run) | ano |
| `g` | jedna číslice na bránu (gate) | ano (jen pro okno brány) |
| `n` (druhý), `b`, `w` | uzly, budovy, pěší cesty (délky shodné s `feature_status_nodes/buildings/walkways`) | ne |
| `s` | časy `HHMM` po čtyřech znacích | ano, pro lanovky |
| `p` | šestice číslic `SSSEEE`, hodnoty / 100 (start a konec) | ano, pro sjezdovky se stavem 7 nebo 8 |
| `t` | epoch s poslední aktualizace | ano |

Číslice stavu (výčet `LiveStatus` v klientovi, názvy z kódu):

| Číslice | Stav | Doplněk | Barva a ikona v UI | Text v UI |
|---|---|---|---|---|
| 0 | Closed | | červená, křížek | Closed |
| 1 | Open | čas zavření | zelená, fajfka | Open, "until 4:00 PM" |
| 2 | Hold | | oranžová, přesýpací hodiny | On Hold |
| 3 | Scheduled | čas otevření | žlutá, hodiny | Scheduled, "for 9:00 AM" |
| 4 | ClosedCorrected | | červená + výstražný trojúhelník | Closed |
| 5 | OpenCorrected | čas | zelená + trojúhelník | Open |
| 6 | Groomed | | zelená | Groomed |
| 7 | Partial | start, konec (z `p`) | zelená | Partially Open |
| 8 | PartialCorrected | start, konec | zelená + trojúhelník | Partially Open |
| 9 | Unknown | | šedá / výchozí, otazník | "--" |
| jiná | zahodí se, bere se jako Unknown | | | |

"Provozní" (zelená či probíhající) skupina v klientu: 1, 2, 3, 5, 6, 7, 8; mimo ni 0, 4, 9. Pořadí: **i-tá číslice odpovídá i-tému prvku v uloženém seznamu lanovek / sjezdovek / bran mappingu** té generace, takže k významu čísel je nutné stáhnout i `mapping`. Časy `s` se při parsování odebírají po jednom pro každou číslici lanovek (zřejmě jeden blok `HHMM` na lanovku); partials `p` po jednom pro každou sjezdovku se stavem 7 nebo 8. **Tvar `s` a `p` jsem na živém vzorku neviděl** (obě pole byla prázdná), proto střední jistota. Význam hodnot `p` (podíl délky sjezdovky?) neověřen.

Opravné varianty (`Corrected`) vznikají na serveru z dat uživatelů Slopes (viz oddíl 5), klient jen ukazuje výstražný trojúhelník s informací.

### 2.6 Statistiky komunity střediska (`user_stats`)

| JSON pole | Jednotka (z dat a převodů v UI) | Popisek v UI |
|---|---|---|
| `user_averages_vertical` | m (do ft při Imperial) | Vertical |
| `user_averages_distance` | m | Distance |
| `user_averages_run_time` | s | Time on Runs (hodiny a minuty) |
| `user_averages_lift_time` | s | Time on Lifts |
| `user_averages_avg_speed` | m/s (klient × 3,6 nebo × 2,23694) | Avg Speed |
| `user_averages_runs` | číslo, zaokrouhlí se na celé | Recorded (počet sjezdů) |
| `user_averages_as_of` | epoch s | tato verze aplikace pole nečte |

Hlavička: "Daily Averages", podtitul "Based on the Slopes Community". Ukázka Jasná: 3 749 m vertikály, 20,8 km, 88 min na sjezdovkách, 62 min na lanovkách, 7,65 m/s (27,5 km/h), 8,7 sjezdu; Breckenridge velmi podobně (3 302 m, 20,9 km, 9,2 sjezdu). Agregát je za **jednoho uživatele a jeden den na středisku** (průměr přes dny a lidi), nejde o počet lidí na svahu ani o přeplněnost. Aktualizace dávková (`as_of` 31. 10.).

### 2.7 Přátelé a přítomnost

| Model | Pole |
|---|---|
| `FriendsResponse` | `friends` = seznam `OnlineFriend` |
| `OnlineFriend` | `id`, `name`, `shortName`, `avatar_url`, `has_premium` |
| `BeaconResponse` (poll/track) | `locations` (`UserLocation`: `coordinate`, `ele`, `heading`, `seenAt`, `state`, `id`) a `friends` |
| `BeaconTrackBody` (odesílá se) | `lat`, `lon`, `ele`, `heading`, `time`, `allow_friends`, `resort_id`, `track_id`, `session_id`, `state` |

Je to jen **seznam vašich přátel** (soukromé, jen při obou stranách se sdílením polohy); žádný veřejný počet lidí na svahu. Polohu klient při nahrávání posílá každé 3 minuty (180 000 ms), polling přátel nezjištěn.

## 3. Ukládání a obnova

### 3.1 Co se kam ukládá

- Tabulka **`resort`** (SQLDelight) nese sloupce: `userDailyVertical`, `userDailyDistance`, `userDailyRunTime`, `userDailyLiftTime`, `userDailyAvgSpeed`, `userDailyAvgRuns` (REAL), `conditionsDescription` (TEXT), `conditionsAsOf` (REAL), `conditions48Hours`, `conditions7Days`, `conditions14Days`, `conditions30Days` (TEXT = JSON mapy), `forecastAsOf` (REAL), `forecast` (TEXT = JSON seznam denních záznamů se stejnými klíči jako API, s `day_precipitation_type`), `forecastSource` (výchozí `"accuweather"`), `forecastLink`, `forecastDepthSummary` (REAL, výchozí 0), `statusPage`, `supportsStatus`, `supportsLiveStatus`, `featureStatus` (TEXT = JSON `{status_as_of, runs, lifts}`).
- Tabulka **`resortInfoSyncTime(resort_id, info, fetched_at)`**: čas posledního stažení po druhu (`conditions`, `forecast`, `user_stats`, ...).
- **Živý stav se do DB neukládá.** Drží se v paměti repozitáře: mapa `id střediska -> (čas stažení, stav)`, platnost **1 minuta**. Na disku zůstává jen souhrn `featureStatus` z detailu.

### 3.2 TTL a spouštěče

| Druh | TTL | Pozn. |
|---|---|---|
| `forecast` | 2 h | |
| `conditions` | 2 h | stejná kontrola chrání i `feature_status_*` jen nepřímo (nezjištěno) |
| `maps` | 12 h | |
| ostatní, i `user_stats` | 1 den | |
| živý stav (`resorts/live`) | 1 min v paměti, aktualizace nejdřív po 60 s | "Live data is less than 60 seconds old. Skipping update." |

- **Obrazovka střediska** i obrazovka výletu vyžádá při otevření všech 7 druhů informací (`website, maps, user_stats, conditions, siblings, forecast, collectives`). Kontrola čerstvosti stáhne **jen prošlé druhy**; jsou-li všechny čerstvé, do sítě se nejde ("Skipping sync ... all requested infos present and fresh"). Při chybě sítě se zobrazí uložená data.
- **Živý stav** obnovuje služba nahrávání při každé změně stavu nahrávání (start, pauza, pokračování) a při další události "Updating live data"; obojí přes ochranu 60 s. Bez nahrávání a bez otevřené obrazovky se nic nestahuje. Dotaz míří na všechna střediska známá při nahrávání (včetně sousedů).
- Žádné push upozornění na sníh nebo provoz v aplikaci není (jen server může poslat push o dostupné předpovědi pro naplánovaný výlet, text "Slopes can notify you ... when the snow forecast is available for the trip"). Žádný Android widget (manifest ho neobsahuje).

## 4. UI ve Slopes

### 4.1 Obrazovka střediska (hlavní místo)

Seznam sekcí shora (vše v jedné `Epoxy` obrazovce `ResortFragment`):

1. Hlavička a tlačítka: **What's Open** (jen když `supports_live_status`, otevře mapu s vrstvou stavu), Paper Map, Download (offline mapa).
2. Pruh čísel (`StatsScrollView`): **Open %** (otevřené / celkem sjezdovky, jen když `supports_status`, zelená nebo červená), Vertical (summit - base altitude), počet tratí, Base Alt, Summit Alt, Distance.
3. Sekce **Conditions** ("Current Conditions"):
   - dva prstence: lanovky (ikona sedačky, text `x / y Open`, a pod tím `datum: +N Lifts`) a sjezdovky (ikona lyžaře, text `N% Open`, prstenec rozdělený barvami obtížnosti podle `breakdown`, `datum: +N Runs`);
   - věta `snow_conditions_description`, "Powered by data from the Slopes community", "Last updated: ...", tlačítko "About this data" (vysvětlení "About Resort Operation Status" + "Visit Resort's Status Page");
   - karta "**People are Saying**" se záložkami (čipy) *Last 48 Hours / 7 Days / 14 Days / 30 Days*, pro každou podíl 8 kategorií jako vodorovné sloupce; slovní shrnutí "Mostly %s." / "Some said %s." / "Very few said %s."; při nedostatku dat "Not enough people have ridden at %s in this timeframe." (prahy "mostly/some/few" jsem nezjistil, dekompilace funkce selhala);
   - karta "**Snow Forecast**" ("Powered by AccuWeather" nebo "Powered by" + logo OpenSnow): 7 dní (AccuWeather) nebo 5 dní + text "X over the next 5 days" (OpenSnow, hodnota `forecast_depth_summary` v cm nebo palcích) a tlačítko "Open Forecast Details".
4. Sekce **Slopes Community**: karta "**Who's Been Here?**" (přátelé, "Need some tips? Ask these friends." nebo "None of your friends have recorded here.") a karta "**Daily Averages**" se šesti dlaždicemi (Vertical, Distance, Time on Runs, Time on Lifts, Avg Speed, Recorded).
5. Dále kontakty (Ski Emergency / Patrol), skupiny ("Also Accepts"), mapy.

Pokud středisko nepodporuje stav, ukáže se jen věta a odkaz na "Resort's Status Page"; bez `status_page` hlášení "No Trail Status".

### 4.2 Další místa

- **Mapa střediska, mapa nahrávání, mapa výletu, interaktivní mapa**: přepínač **Status** (vrstva živého stavu), **Hide Closed Runs**, **Friends**; po klepnutí na lanovku, sjezdovku nebo bránu **spodní karta** se `FeatureStatusLabel` (ikona, stav, čas, žlutá/červená/zelená/oranžová, výstražný trojúhelník u "Corrected" s odkazem na vysvětlení).
- **Obrazovka nahrávání**: nabídka "Lift & Runs Status", vyhledávání "Where is…? What's open…?" (u středisek s živým stavem lze hledat i stav prvků), blok "Friends" / "Nearby Friends" ("No friends are recording here (yet)", "Last seen %s", "Paused Slopes %s"), notifikace "Also Recording Nearby" při startu nahrávání přítele.
- **Výlet (Trip)**: stejná karta předpovědi a podmínek pro dny výletu; u míst mimo střediska "condition reports are only available at resorts".
- **Po dokončení nahrávání**: dialog "How Was the Snow?" (výběr až 4 kategorií) = vstup komunitních podmínek.
- **Výběr střediska a seznam (Popular / Nearby / Recent)**: žádný stav ani sníh jsem v seznamu nenašel.
- Onboarding a premium: "Live lift status & grooming reports (available at 60+ resorts)", "Unlock today's trail status and grooming report." (živý stav je v UI **prémiová funkce**; naše neověřené GET dotazy ale odpověděly bez přihlášení).

### 4.3 Barvy a ikony

Barvy stavu: zelená `#34c759`, oranžová `#ff9f0a`, červená `#ff453a`, žlutá `#ffcc00`. Barvy kategorií sněhu: dumping `#3c519d`, fresh `#5275b5`, packed `#8da4d4`, groomed `#56b062`, granular `#86b194`, wet `#929392`, icy `#e09d62`, thin `#ead263`, mixed `#7488a2`. Ikony: `ic_conditions_*` (výše), `ic_lift_chair6`, `ic_activity_ski`, `ic_check_emphasized_24dp`, `ic_close_emphasized_24dp`, `ic_schedule_emphasized_24dp`, `ic_hourglass_emphasized_24dp`, `ic_question_mark_emphasized_24dp`, `ic_warning_24dp`, `ic_live_status_24dp`.

Krátké popisky ze `strings.xml`: Open / Closed / Partially Open / Groomed / Scheduled / On Hold, "Opens At", "Closes At", "%1$d / %2$d Open", "%s Open", "%d Lifts", "%d Runs", "Current Conditions", "Snow Forecast", "Daily Averages", "Who's Been Here?".

## 5. Zdroje dat (podle toho, co aplikace prozrazuje)

| Údaj | Zdroj | Důkaz |
|---|---|---|
| předpověď sněhu | **AccuWeather** (v ověřených odpovědích všude), **OpenSnow** podle kódu a textu "Resort 5-day snow forecast is now powered by OpenSnow, and includes temperatures" | `forecast_source`, výchozí `"accuweather"`, `allow=opensnow`, texty "Powered by AccuWeather", logo OpenSnow a `forecast_attribution_link` |
| kvalita sněhu | **komunita Slopes**: uživatelé při ukončení záznamu zvolí až 4 kategorie; server je sečte do podílů za 48 h až 30 dní a vygeneruje větu | text "Powered by data from the Slopes community", dialog "How Was the Snow?", pole `conditions` v nahrávce aktivity |
| stav lanovek a sjezdovek | **oficiální stránka střediska** (`status_page`, na serveru nejspíš zpracovaná; zdroj není v aplikaci vidět) + **opravy daty Slopes** | text "All trail & lift status data sources out there are ultimately only as good as the status and grooming reports published by the resorts. We use Slopes data to improve these reports and fix errors", stavy `*Corrected`, tlačítko "Visit Resort's Status Page", korekce uživatelem "Inaccurate Status" |
| průměry uživatelů | **GPS záznamy uživatelů Slopes** na daném středisku, dávkově | `user_averages_*`, `as_of` 31. 10. |
| přátelé na svahu | soukromá síť přátel, polohy z beaconu | `BeaconService`, `OnlineFriend` |

Ruční / komunitní vstup indikují: **`snow_conditions_*` (hlasování)**, **`*Corrected` stavy** a formulář `POST resorts/{id}/fix` s typem "Inaccurate Status"/"Inaccurate Data" (oprava se posílá jako textová poznámka). Slopes sám říká, že nemůže ověřit, co středisko ohlásí. Skutečný způsob serverového sběru (scraping stránek středisek, partnerské feedy) z aplikace **nezjistitelný**.

Zdroje počasí jsou třetí strany (AccuWeather, případně OpenSnow); aplikace u nich zobrazuje označení "Powered by", takže jde o licencovaná data, ne o volná.

## 6. Ukázkové odpovědi pro Jasnou (zkrácené)

Dotaz: `GET .../resorts/6af0e45c-60e1-11e3-b75b-c42c031157e6?include=conditions,forecast,user_stats&allow=opensnow,osm` (HTTP 200, 9,5 kB, dne 22. 11. 2026). Vynecháno: `bounds`, `lifts` (24 lanovek), `smartreminder_*`, telefonní čísla.

```json
{
  "id": "6af0e45c-60e1-11e3-b75b-c42c031157e6",
  "slug": "jasna_nizke_tatry",
  "name": "Jasná Nízké Tatry",
  "coordinate": { "lat": 48.95126, "lon": 19.58794 },
  "stats_base_altitude": 943,
  "stats_summit_altitude": 2024,
  "difficulty_system": "european",
  "status_page": "https://www.jasna.sk/en/resort/resort-info/lifts-and-slopes",
  "supports_status": false,
  "supports_live_status": false,
  "snow_conditions_as_of": 1795317241,
  "snow_conditions_description": "Anxiously awaiting snow.",
  "snow_conditions_short_description": null,
  "user_averages_runs": 8.687,
  "user_averages_as_of": 1793487845,
  "user_averages_distance": 20814.4,
  "user_averages_run_time": 5276.06,
  "user_averages_vertical": 3748.7,
  "user_averages_avg_speed": 7.649,
  "user_averages_lift_time": 3709.17,
  "forecast_as_of": 1795327527,
  "forecast_source": "accuweather",
  "forecast_dailies": [
    { "date": "2026-11-22T07:00:00+01:00", "day_depth": 0, "night_depth": 0.2,
      "day_precipitation_type": null, "night_precipitation_type": "snow" },
    { "date": "2026-11-23T07:00:00+01:00", "day_depth": 0, "night_depth": 3.9624,
      "day_precipitation_type": null, "night_precipitation_type": "snow" },
    { "date": "2026-11-27T07:00:00+01:00", "day_depth": 3.3782, "night_depth": 0.0508,
      "day_precipitation_type": "mixed", "night_precipitation_type": "snow" }
  ]
}
```

Pozorování pro Jasnou:
- **Chybí:** `snow_conditions_48hrs/7days/14days/30days` (mimo sezónu nikdo nehlásil), `feature_status_*`, `forecast_depth_summary`, `forecast_attribution_link`, `day_temp`, `night_temp`. Žádná výška sněhu, žádný vítr.
- `forecast_dailies` má 10 položek (22. 11. až 1. 12.), v nich je součet předpovězeného nového sněhu za 10 dní asi 20 cm (součet jsem spočítal ze všech 10 dní, v ukázce jsou jen 3).
- `GET .../resorts/live?resort=6af0e45c-...` -> **HTTP 404**, tělo `{"message": ""}` (21 B).

Pro srovnání, středisko s plnou podporou (Breckenridge, zkrácené pole):

```json
{
  "supports_status": true, "supports_live_status": true,
  "status_page": "https://www.breckenridge.com/the-mountain/mountain-conditions/terrain-and-lift-status.aspx",
  "snow_conditions_description": "Fresh snow hiding some ice under it.",
  "snow_conditions_short_description": "Powder",
  "snow_conditions_48hrs": { "icy": 0.466, "fresh_powder": 0.260, "thin": 0.288, "packed": 0.288,
                            "groomed": 0.288, "dumping": 0.096, "granular": 0.055, "wet": 0.014 },
  "feature_status_lifts": { "open": 4, "total": 35, "last_change": { "count": 1, "date": "2026-11-20" } },
  "feature_status_runs":  { "open": 3, "total": 226, "last_change": { "count": 1, "date": "2026-11-20" },
                            "breakdown": { "easy": 0.667, "intermediate": 0.333 } },
  "feature_status_as_of": 1795307475
}
```

Živá odpověď téhož střediska (`text/plain`, 10 řádků, délky řádků zkráceny do ukázky; skutečné měly 30, 202, 33, 20, 21 a 5 číslic):

```
nvZlg4aaQ0B                 generace mappingu
l000000999000000000009000    lanovky (30 číslic: 26x 0, 4x 9)
r0000000000...0100100...     sjezdovky (202 číslic: 199x 0, 3x 1)
g999999999999                brány (33x 9)
n0000                        uzly (20x 0)
b0000                        budovy (21x 0)
w00000                       pěší cesty (5x 0)
s                            časy (prázdné)
p                            části (prázdné)
t1795307475                  epoch s poslední aktualizace
```

Tj. při tomto dotazu byly 3 sjezdovky otevřené, lanovky zavřené nebo neznámé. Při našem dotazu na středisko Heavenly byl souhrn 5 / 27 lanovek, 11 / 113 sjezdovek, popis "Fresh snow with a decent base." a také zdroj předpovědi `accuweather`.

## 7. Návrh pro naši aplikaci (Windows Phone 8.1 Silverlight, český UI)

### 7.1 Realita

- Slopes API je **soukromé a nedokumentované**, jeho podmínky neznáme a data třetích stran (AccuWeather) jsou licencovaná. Proto neplánuji na něj stavět produkt; využívám ho jako **předlohu, co a jak ukazovat**. Pro Jasnou navíc Slopes stav provozu vůbec nemá.
- Co z požadovaných údajů Slopes dodává:

| Údaj | Pole ve Slopes | Pro Jasnou |
|---|---|---|
| výška sněhu (podklad) | **neexistuje** | ne |
| nový sníh | `forecast_dailies[0].day_depth` + `night_depth` (cm, **předpověď**, ne měření) | ano (AccuWeather) |
| součet na 5 dní | `forecast_depth_summary` (cm) | chybí, spočítat z `forecast_dailies` |
| teplota | `forecast_dailies[].day_temp/night_temp` (°C, jen OpenSnow) | **chybí** |
| vítr | **neexistuje** | ne |
| počet otevřených lanovek a sjezdovek | `feature_status_lifts.open/total`, `feature_status_runs.open/total` | **ne** (`supports_status=false`) |
| stav jednotlivých lanovek | text z `resorts/live`, řádek `l`, pořadí podle mappingu | **ne** (404) |
| kvalita sněhu, komunitní hlášení | `snow_conditions_description`, `snow_conditions_48hrs` | jen věta (mimo sezónu) |
| aktivita ostatních | `user_averages_*` | ano, ale jde o denní průměr, ne aktuální obsazenost |

### 7.2 Malá sada polí pro obrazovku střediska

Doporučuji nahradit chybějící údaje **vlastním zdrojem s lokalitou** (souřadnice Jasné z `Data\Resorts\jasna.xml`, výška střediska 943 až 2 024 m) a ze Slopes přebírat jen formát a rozvržení.

| Údaj v UI | Čeština | Zdroj navrhuji | Pole |
|---|---|---|---|
| výška sněhu | "Výška sněhu" (cm) | Open-Meteo, hodinová řada se sněhovou pokrývkou pro souřadnice a výšku (z mé znalosti, **v této analýze neověřeno**) | `snow_depth` (m, přepočítat na cm) |
| nový sníh | "Nový sníh za 24 h / 3 dny" | stejný zdroj, součet srážek ve formě sněhu | `snowfall` (cm) |
| teplota | "Teplota" | stejný zdroj | `temperature_2m` (°C) |
| vítr | "Vítr" | stejný zdroj | `wind_speed_10m` (km/h) a `wind_gusts_10m` |
| předpověď | "Předpověď sněhu" 5 až 7 dní | stejný zdroj, nebo (pokud bychom směli) formát Slopes `forecast_dailies[].day_depth/night_depth` a `*_precipitation_type` | |
| otevřené lanovky a sjezdovky, per lanovka | "Otevřeno 12 / 24", seznam lanovek se stavem | oficiální stránka Jasné z `status_page` (potřeba ověřit, jestli nabízí strojově čitelná data, a smluvně) nebo ruční zadání; **zdroj zatím nemáme** | |

Pokud se rozhodneme číst Slopes přes jejich API (jen pro pokusy, na vlastní riziko), pak jsou přesné cesty v Jasné: `forecast_dailies[i].date`, `day_depth`, `night_depth`, `day_precipitation_type`, `night_precipitation_type`, `forecast_as_of`, `snow_conditions_description`, `snow_conditions_as_of`, `user_averages_vertical`/`_runs`/`_run_time`. Všechna kromě `date` a `forecast_as_of` mohou být `null` nebo chybět, kód musí tolerovat absenci (Json.NET s `NullValueHandling.Ignore`, `DateTimeOffset.Parse` pro `date`).

### 7.3 Obnova a UX

- **Interval:** počasí a předpověď 1 až 2 h (stejně jako Slopes; předpověď na serveru se obnovuje nejspíš několikrát denně, `forecast_as_of` v ukázkách 06:05 UTC); provoz lanovek (pokud najdeme zdroj) 5 až 15 min při otevřené obrazovce; v pozadí při nahrávání nic nestahovat (úspora baterie, požadavek na 1 s GPS má přednost). Živý stav ve Slopes se obnovuje nejméně po 60 s.
- Ukládat poslední odpověď do izolovaného úložiště s časem stažení a **vždy ukazovat "stav k 13:05"**; bez sítě zobrazit uloženou hodnotu s oranžovým pruhem. Slopes dělá totéž (DB + čas).
- Stavy lanovky převzít 1:1: otevřeno (zelená), zavřeno (červená), pozastaveno (oranžová), plánováno ("od 9:00", žlutá), částečně, neznámé (šedá). České popisky: Otevřeno, Zavřeno, Pozastaveno, Plánováno, Částečně otevřeno, Upraveno, Neznámé.
- Jednotky: cm a °C v metrickém nastavení, km/h; datum vždy v časové zóně střediska.

### 7.4 Upozornění

1. Pro Jasnou nemají `supports_status`/`supports_live_status` smysl; UI musí umět stav "údaj nedostupný" (Slopes ho řeší textem "No Trail Status" a odkazem na webovou stránku střediska). Jednoduchý a poctivý krok: **tlačítko "Stav lanovek na webu Jasné"** otevírající `status_page`.
2. Slopes "Sníh" neznamená naměřenou výšku. Pokud chceme "sněhovou pokrývku", potřebujeme zdroj s měřením nebo modelem (Open-Meteo je model, ne stanice).
3. Licence: AccuWeather a OpenSnow data vyžadují oznámení "Powered by ..." a nejsou k dalšímu použití; náš kód by měl mít vlastní licencovaný zdroj nebo volná data (Open-Meteo nekomerčně pod CC BY 4.0, z mé znalosti, neověřeno). Poznámka k licenci OpenSnow: jen konstatuji, že jde o placená data, ne rozebírám podmínky.
4. Komunitní hlášení (jako "How Was the Snow?") bychom mohli sbírat až s vlastním serverem; jinak vynechat.

## 8. Jistota

**Jisté (z kódu a živých odpovědí):**
- Názvy a typy polí `ResortDetail` pro podmínky, předpověď, `feature_status_*`, `user_averages_*`; výčet 8 kategorií sněhu a 4 typů srážek; jednotky předpovědi cm a °C; převody na palce, °F, mph a km/h.
- Formát `resorts/live` (řádkové prefixy, číslice stavu 0 až 9, význam `t` a `n`) včetně ověření na vzorku Breckenridge; Jasná = 404.
- Jasná: `supports_status=false`, `supports_live_status=false`, zdroj předpovědi `accuweather`, 10 dní bez teplot, bez `snow_conditions_48hrs` a spol.
- TTL: forecast 2 h, conditions 2 h; živý stav minimálně 60 s a 1 min cache v paměti; živý stav se neukládá do DB.
- Uložené sloupce tabulky `resort` pro tyto údaje; neexistence widgetů a notifikací o sněhu.
- Rozvržení obrazovky střediska a použité řetězce, barvy a ikony.

**Střední jistota:**
- Přiřazení číslic k prvkům podle pořadí v mappingu (kód porovnává podle indexu v uloženém seznamu a hlídá shodu generace); význam řádků `s` a `p` (vzorek měl prázdné).
- Že "What's Open" závisí na `supports_live_status` a otevírá mapu se stavem.
- Že `include` omezuje `snow_*`/`forecast_*`/`user_*` (potvrzeno jen porovnáním dvou odpovědí).
- Podíl 0 až 1 u `snow_conditions_*` (vzorek ano, prahy slov "Mostly/Some/Very few" neznámé).
- Význam divných hodnot `breakdown.unknown`.
- Dávková aktualizace `user_averages` (podle `as_of` 31. 10.).

**Nezjištěno / nejisté:**
- Kdy server vrací OpenSnow (v 3 dotazech vždy AccuWeather, i při `allow=opensnow`); jak často server obnovuje předpověď a podmínky; jak přesně se získávají data z oficiálních stránek středisek.
- Význam `p` (podíl délky sjezdovky?), tvar `s` u lanovek s časy.
- Interval pollingu přátel (jen odesílání polohy po 3 min).
- Zda živý stav vyžaduje u jiných středisek účet (u Breckenridge odpověděl bez přihlášení; prémiovost je jen v UI).
- Rozdíl mezi `feature_status_*` (35 lanovek) a živým řádkem (30 číslic).
- Údaje o Open-Meteo v oddílu 7 jsou z mé znalosti, nebyly ověřeny dotazem.

**Provedeno:** 6 dotazů na `my.getslopes.com` (detail Jasná, live Jasná, popular, detail Breckenridge, live Breckenridge, detail Heavenly), bez hlaviček a přihlášení; žádná další komunikace. Soubory: `C:\Users\user\AppData\Local\Temp\claude\134b59c7282354ac\c9bb70fe-a6d5-4950-adb9-47691f252879\scratchpad\q10live\` (`r1_detail.json`, `r2_live.txt`, `r3_popular.json`, `r4_breck_detail.json`, `r5_breck_live.txt`, `r6_heavenly_detail.json`).
