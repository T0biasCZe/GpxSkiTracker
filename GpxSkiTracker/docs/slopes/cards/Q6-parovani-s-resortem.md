# Q6. Párování s daty střediska: databáze lanovek a středisek, detekce střediska, párování lanovek

Všechny číselné hodnoty jsou **orientačně zaznamenané hodnoty (ověřit na vlastních datech)**. Zdroj: statická analýza verze 2026.16 (jadx, třídy v `p611s3`, `p075F3`, `p220P3`, `p248R3`). Žádné adresy serverů, klíče ani přihlášení se zde nedokumentují; uvádím jen **odkud data jsou a v jaké formě**.

## 0. Shrnutí v pěti větách

1. Data středisek a lanovek **nejsou zabalená v aplikaci**: stahují se po střediscích (JSON) a ukládají se do **lokální SQLite databáze** (SQLDelight); původ dat jsou **OpenStreetMap-like prvky** (štítky `aerialway:*`, `piste:*`), zpracované do vlastního formátu.
2. Lanovka pro párování = **dva body (dolní a horní stanice)** + typ + kapacita + jméno; pomocná polyline "pivots" je v DB, ale **při párování se nepoužívá**.
3. Dotaz je **podle ID střediska** (`WHERE resort = ?`), žádný prostorový index: seznam lanovek vybraných středisek se načte celý do paměti a prochází se lineárně pro každý bod.
4. Střediska se detekují podle polohy: lokální tabulka středisek + dotaz na okolí (poloměr 16 094 m = 10 mil), vybere se to, do jehož **polygonu hranic** bod padne.
5. **Sjezdovky se na zařízení k jízdám nepárují**: jízda se jmenuje "Run n" (číslo v rámci dne); stopa nese jen ID lanovky (u lanovek), u jízd nic.

## 1. Odkud data jsou a v jaké formě

| Vrstva | Forma | Poznámka |
|---|---|---|
| Seznam středisek | tabulka `resort` v SQLite | jméno, lokalita, země, souřadnice středu, **`bounds` = polygon hranic (JSON)**, počty sjezdovek podle obtížnosti, nadmořská výška základny a vrcholu, příznak `hasNavigation`, `hasTrailDetails`, `partOf` (nadřazené/sousední středisko), `siblings`, podmínky a předpověď (nezajímá nás) |
| **Lanovky** | tabulka `lift` v SQLite, plněná z "detailu střediska" (pole `lifts` v JSON odpovědi) | viz schéma níže; **lanovky bez kapacity se při ukládání přeskakují** |
| Bohatá mapa středisek ("mapping") | tabulky `mapping*` (trails, liftStructures, ropes, gates, walkways, zones, stagingAreas, buildings, bases, nodes, relations, ways) | geometrie jako BLOB; atributy jsou **přímo OSM štítky** (`piste:difficulty`, `piste:type`, `piste:oneway`, `piste:area`, `piste:gladed`, `aerialway`, `aerialway:occupancy`, `aerialway:oneway`, `aerialway:heating`, `aerialway:bubble`, názvy `name`, `name_en`, `name_ja`); `ways` je **navigační graf** (délka, cena, rychlost, typ, obtížnost) pro navigaci. Slouží **jen k zobrazení a navigaci**, klasifikace jízd jej nepoužívá |
| Papírové mapy | obrázky (`trailMaps`), offline stažení (`offlineMap`: velikost papírové a digitální mapy) | mimo téma |
| Uživatelské opravy | formulář "oprava střediska/mapy" odesílaný na server (`fix resort`) | data se tedy dopracovávají externě; lokálně nic |
| Časy synchronizace | tabulka `resortInfoSyncTime(resort_id, info, fetched_at)` | typy info: website, maps, user_stats, conditions, siblings, forecast, collectives, navData |

Stahování je **po střediscích a po druzích informací**; stažené středisko zůstává v DB (tedy dostupné offline). Aplikace nabízí tlačítko "Download" (offline mapy), ale lanovky se synchronizují i při samotné detekci střediska (viz 3).

### Schéma tabulky `lift` (přesně, SQLDelight)

```sql
CREATE TABLE lift (
    id TEXT NOT NULL PRIMARY KEY,
    name TEXT NOT NULL,
    resort TEXT NOT NULL,                -- FK na resort(id), ON DELETE CASCADE
    type TEXT NOT NULL,                  -- OTHER, GROUND_ROPE_TOW, GROUND_TBAR, GROUND_JBAR, GROUND_PLATTER,
                                         -- GROUND_CARPET, CHAIR, FUNITEL, GONDOLA, HYBRID, TRAM, RAILWAY, CAGE
    capacity INTEGER NOT NULL DEFAULT 0, -- osob/hod
    start_lat REAL NOT NULL, start_long REAL NOT NULL,   -- dolní stanice
    end_lat   REAL NOT NULL, end_long   REAL NOT NULL,   -- horní stanice
    pivots TEXT                          -- JSON seznam souřadnic (polyline podpěr); při párování nepoužito
) WITHOUT ROWID
```
Co v záznamu **není**: příznak otevřeno/zavřeno, směr jízdy (odvozuje se z dolní->horní), obdélník hranic (bounding box). Typ lanovky se **nepoužívá v prahách**, jen se zobrazuje.

### Schéma tabulky `resort` (pro nás důležitá pole)
`id`, `location_name`, `locality`, `country`, `coordinate_lat/long` (střed), **`bounds`** (polygon), `partOf`, `siblings`, `baseAltitude`, `summitAltitude`, `hasNavigation`, `hasTrailDetails`, `has_lift_data` (u starších verzí), `closedOn` (datum ukončení; zavřená střediska se vynechávají).

### Dotazy (lokální)
Lanovky: `SELECT ... FROM lift WHERE id = ?` (jedna) a `... WHERE resort = ?` (všechny lanovky střediska); pro uloženou aktivitu rekurzivní rozdělení seznamu `location_id` ("a,b,c") a `WHERE resort IN (...)`. Střediska: podle `id`, `slug`, `partOf`, kolektivu, nebo celá tabulka. **Žádný dotaz podle polohy** (žádné `BETWEEN` na souřadnicích, žádný R-strom, geohash ani dlaždice).

## 2. Jak se středisko vybere (detekce střediska)

Aplikace má **vlastní lokační správce pro "jsem v areálu"** (běží nezávisle na záznamu, i v nečinnosti; používá i opravu geoidu) a třídu, která ho vyhodnocuje:

```
Při každém bodu (a po startu záznamu):
  čas od poslední úplné kontroly >= 600 s            -> úplná kontrola
  nebo vzdálenost od místa poslední úplné kontroly >= 3000 m  -> úplná kontrola
  jinak, pokud vzdálenost od místa poslední levné kontroly >= 3000 m -> levná (lokální) kontrola

úplná kontrola:
  1) ze známého seznamu a z tabulky resort vybrat střediska do 16 094 m od bodu (a nezavřená), seřadit podle vzdálenosti
  2) pro nová střediska zavolat synchronizaci (stáhne web, mapy, sousedy, kolektivy; mj. lanovky); chyby se tiše ignorují
  3) dotaz "střediska v okolí" (poloměr 16 094 m, zdroj dat OSM) přidá další střediska
  4) výsledek seřadit podle vzdálenosti od bodu
levná kontrola (m1649g):
  aktuální středisko = první ze seznamu, jehož polygon `bounds` obsahuje bod (bez polygonu: vzdálenost od středu < 8047 m)
  "opustil jsem středisko", když bod posunutý o 200 m směrem ke středu už v polygonu neleží
  "poblíž střediska" = bod nebo bod posunutý o 3218,69 m (2 míle) k středu leží v polygonu, nebo střed do 8047 m (bez polygonu)
```
Aktuální středisko se při spuštění záznamu uloží do **metadat záznamu** jako seznam `resort_ids` (jedno středisko + jeho `partOf` sourozenci, aby se pokryla propojená střediska). Uživatel může středisko při startu změnit ručně ("Pick Your Location", "Resort I'm at isn't listed"). Pokud středisko není známo, dialog při startu ("Slopes is still looking up what resort you're at") umožní začít bez střediska.

## 3. Jak se lanovky dostanou do analýzy

Při vzniku procesoru úseků (start záznamu, obnova ze zálohy, přepočet aktivity) se z `resort_ids` načtou střediska a **všechny jejich lanovky** (`WHERE resort = ?`) do jednoho seznamu v paměti (`f7816o`). Nemění se po celou dobu záznamu. Při přepočtu uložené aktivity se použije `location_id` aktivity.

## 4. Přesný postup párování lanovky (v pořadí, jak běží)

Notace: `dB` = vzdálenost bodu od dolní stanice, `dT` od horní, `L` = délka lanovky (dolní–horní), `brg` = azimut dolní->horní, `Δ(a,b)` = nejmenší úhlový rozdíl azimutů (0–180 stupňů). Všechny vzdálenosti jsou geodetické v metrech.

### 4.1 Výběr kandidátů (na každý bod úseku s rychlostí < 10 m/s)
Pro každou lanovku z paměti:
```
A) dB < 35 a dB < dT                                              -> kandidát
B) úsek zatím nemá žádného kandidáta, brg je známý, dB < dT, dB < 70, L >= 150,
   φ = Δ( azimut(dolní -> bod), brg ),  dB*cos φ > 0  a  |dB*sin φ| < 12   -> kandidát
```
Nový kandidát si uloží `nejlepší začátek` (tento bod) a "ještě nezačal sledovat". Existujícímu kandidátu se `nejlepší začátek` posune na bod blíž dolní stanici. Úsek, který už při vzniku má kandidáta, dostane typ LANOVKA.

### 4.2 Sledování kandidáta (každý nový bod)
```
dT < 45 a (nejlepší konec není nebo je tento bod blíž horní stanici)
        -> nejlepší konec = bod; "možný konec" úseku = bod
dB > 40 (od dolní stanice):
   azimut z bodu `max(index nejlepšího začátku, index aktuálního - 8)` na aktuální bod, Δ(…, brg) <= 30
   nebo brg neznámý, nebo ten bod je od aktuálního <= 50 m          -> "začal sledovat" = ano
   jinak, pokud není nejlepší konec:
       kontrola "kabelového průjezdu" (viz 4.5)  ->  ano: ponechat / ne: kandidát se zahodí ("got off course")
vzdálenost bodu od nejlepšího začátku > 50 a Δ(azimut(nejl. začátek -> bod), brg) > 45
       -> kandidát se zahodí ("Tracking away")
```
Pokud po zahození nezůstane žádný kandidát a typ nebyl určen z dat (příznak `typ z dat` je false), typ úseku se vrátí na UNKNOWN a rozhodne se znovu.
Předání mezi úseky: kandidát bez konce z předchozího úseku se přenese do pokračujícího, když navazuje do 90 s, jeho začátek je < 35 m od dolní stanice a nový bod je >= 40 m od dolní stanice, blíž k horní než k původnímu bodu a ve směru lanovky (Δ <= 45).

### 4.3 Konečné rozhodnutí při ukončení úseku (výběr jedné lanovky ze seznamu kandidátů)
Kandidát s `nejlepším začátkem` i `nejlepším koncem` je přijatelný, když:
```
Δ( azimut(nejl. začátek -> nejl. konec), brg ) < 10
   NEBO ( L < 150 a vzdálenost(nejl. začátek, dolní) < 0,5 L a vzdálenost(nejl. konec, horní) < 0,5 L )
```
Při více přijatelných vyhrává ten, jehož **součet** `|nejl. konec – horní| + |nejl. začátek – dolní|` je menší; přepíše se jen když je nový součet menší než dosavadní (nebo < 50 m) a zároveň přímá délka úseku není kratší než dosavadní o víc než 10 m. Výsledek = `lift_match` úseku (ID lanovky).

**Záložní párování ("zmeškaná lanovka")** pokud kandidáti nevedou k výsledku: z prostřední poloviny bodů (rychlost > 1 m/s) se spočte průměrný azimut; začátek a konec úseku se zpřesní (první bod, kde se azimut ustálí v ±25 stupních po >= 3 bodech/ 5 bodech, poslední bod s max výškou); pak pro **každou lanovku ze seznamu**: (začátek úseku < 50 m od dolní NEBO konec úseku < 50 m od horní) A `Δ(azimut úseku, brg) < 10` A (pokud je konec > 100 m od horní: Δ(azimut od konce k horní, brg) < 10) -> "matched missed lift based on proximity". Vyžaduje se tedy aspoň jedna stanice poblíž.

### 4.4 Co shoda změní
- skóre lanovky +0,30, jakmile kandidát "začal sledovat" (Q1);
- ořez lanovky: začátek na prvním bodu "u dolní stanice" nebo prvním bodu s rychlostí >= 1,5 m/s a směrem v ±45 stupních od brg, konec na posledním bodu do 45 m od horní stanice; u krátké lanovky (< 100 m) se konec vrací před mezeru > 60 s;
- konec lanovky: poslední bod nejblíž horní stanici (po jeho dosažení a odchodu);
- platnost krátké lanovky (< 100 m): musí mít shodu, pokrytí >= 50 % L, rychlost <= 2 m/s (cesta/čas) a převýšení >= 6 m; cesta > 3x délka = "loiter" = neplatné;
- sloučení dvou úseků téže lanovky (Q1 2.7);
- ukončení sjezdu, jestliže úsek sleduje kandidátní lanovku (> 50 m po směru, Δ < 15);
- **pojmenování**: stopa uloží `track_ids = [id lanovky]`; zobrazení jména: načte se řádek `lift` podle ID a zobrazí `name` (štítek s lanovkou v časové ose). Bez shody se zobrazí obecné "Lift". Pěší stoupání dostane "Climb".

### 4.5 Kontrola "kabelového průjezdu" (jak se ověří lanovka, která opustila osu)
Z posledních asi 200 s úseku se vezmou body; hledá se poslední souvislý pohyb (rychlost > 1,5 m/s) a mezera (pauza) >= 8 s, po které následuje pohyb alespoň určitého trvání, a porovnávají se směry (kruhový průměr azimutu) před a po (rozdíl > ~15 stupňů = zatáčka). Cílem je rozlišit zastavení a rozjetí vleku (lanovka stojí a znovu se rozjede) od odchodu z lanovky pěšky. Přesné prahy jsem nedotáhl (dekompilát poškozen): **střední jistota**.

### 4.6 Jak se ověří lanovka bez shody v DB
Pouze z dat (Q1): skóre bez složky 0,30, kritérium směru (kruhová směrodatná odchylka < 35 stupňů), stoupání > 3 m/min, rychlost 1,5–8,5 m/s, hladkost; po ukončení platí: rozpětí výšky >= 20 m a ne "mini lanovka uvnitř sjezdu" (trvání <= 60 s s průměrnou rychlostí > 6 nebo < 0,01 m/s). Dlouhý pomalý shallow úsek se přepíše na pěší stoupání.

## 5. Sjezdovky (jízdy): jména a párování

**Nenalezeno na zařízení.** Detekovaná jízda nemá ID sjezdovky (`track_ids` je u jízd prázdné), jméno je obecné "Run" + pořadové číslo daného typu v aktivitě. Tabulka `mappingTrail` (jméno, obtížnost, čára, polygon) se používá pro zobrazení mapy, vyhledávání ("Explore"), navigaci a statistiky střediska, ne pro přiřazování jízd. Zda server dodatečně páruje jízdy se sjezdovkami (např. pro "Tallest run" s jménem), v aplikaci **není vidět**.

## 6. Když chybí data (offline, neznámé středisko)

| Situace | Chování |
|---|---|
| středisko je v DB, lanovky stažené | plné párování (4.1–4.4); funguje bez internetu |
| středisko v DB, ale lanovky nestažené (nebo bez kapacity) | `lift` prázdná -> jen datová klasifikace (Q1) |
| offline, v DB žádné středisko poblíž | `resort_ids` prázdné -> procesor bez lanovek, aktivita dostane pseudo-středisko "off-piste" (nulové UUID) |
| uživatel začne dřív, než proběhla detekce | dialog nabídne začít bez střediska nebo vybrat ručně |
| střediska se překrývají / sousedí | do metadat jdou střediska se společným `partOf`, lanovky všech |

Analýza používá výhradně lanovky vybraných středisek; střediska z okolí se do záznamu **nepřidávají** po startu.

## 7. Parametry

| Parametr | Orientačně zaznamenaná hodnota (ověřit na vlastních datech) | Jednotka |
|---|---|---|
| Poloměr okolí pro hledání středisek | 16 094 (10 mil) | m |
| Interval úplné kontroly / posun pro novou kontrolu | 600 s / 3000 m | - |
| Středisko bez polygonu: poloměr | 8047 (5 mil) | m |
| "Opustil jsem": posun k středu | 200 | m |
| "Poblíž": posun k středu | 3218,69 (2 míle) | m |
| Okruh dolní stanice (A) / bokem (B) / boční odchylka | 35 / 70 / 12 | m |
| Min. délka L pro B | 150 | m |
| Okruh horní stanice | 45 | m |
| "Začal sledovat": vzdálenost / azimut | 40 m / 30 stupňů | - |
| Potvrzení: tolerance azimutu | 10 | stupňů |
| Zahození kandidáta | 45 stupňů a 50 m | - |
| Max. rychlost bodu pro vznik kandidáta | 10 | m/s |
| Vyhledání zmeškané lanovky | 50 m od stanice, 10 stupňů | - |

## 8. Slabá místa

- Přímka dolní–horní stanice: zakřivené lanovky a lanovky s mezistanicemi se párují hůř (tolerance 10–30 stupňů); polyline `pivots` je v DB, ale nepoužita (příležitost).
- Žádný prostorový index: nevadí (desítky lanovek na středisko), ale pro nás: stačí lineární průchod.
- Chybějící `capacity` v datech vyřadí lanovku (ztráta párování).
- Středisko se zafixuje při startu; dlouhé přejezdy mezi střediska během záznamu nepřidají lanovky.

## 9. Co z toho nepůjde na Lumii 1020

- Stahování z jejich DB není dostupné ani žádoucí; naše data musíme mít vlastní (OSM + ruční XML).
- Detekce střediska jde jednoduše: polygon hranic + bod v polygonu; bez sítě. Online hledání v okolí vypustit.
- Vlastní opravná zpětná vazba (server) nemáme.
- Geometrické párování samo o sobě (vzdálenosti, azimuty) je levné a přenosné.

## 10. Co by potřeboval náš formát střediska (XML) pro stejné párování

Aby šlo implementovat totéž (a více), definice střediska by měla mít:

1. **Středisko:** `id`, `name`, souřadnice středu, **polygon hranic** (volitelně; bez něj poloměr 5 mil/8 km od středu), případně `partOf` (propojená střediska).
2. **Lanovka (povinné):** `id`, `name`, `type` (chair/gondola/surface/carpet/tram...), `capacity` (nepovinné; **nesmí způsobit vyřazení**), **`start` (dolní stanice) lat/lon**, **`end` (horní stanice) lat/lon**. Směr se odvodí dolní->horní; pro obousměrné/obrátitelné vleky doplnit příznak `bidirectional` (u Slopes chybí).
3. **Lanovka (volitelné):** `polyline` (podpěry/pivots) pro přesnější test vzdálenosti od trasy (příčná odchylka od lomené čáry místo přímky), `stationsPolygon` (nástupní/výstupní polygon stanic), `openSeason`/`closed` (příznak), výška dolní/horní stanice (užitečné pro ověření stoupání), pro vleky `length` (L) pro pravidla "krátká lanovka <150 m".
4. **Sjezdovka (volitelná, naše rozšíření nad rámec Slopes):** `id`, `name`, `difficulty`, **polygon** (nebo středová čára + šířka), případně směr (`oneway`). Pro jmenování jízd: poměr bodů jízdy v polygonu >= prahu a největší překryv; na to Slopes nemá protějšek.
5. **Zóny** (nepovinné): nástupní fronty (staging area) polygony u dolních stanic; "walkway" (pěší propojení, aby se nezačlenilo do jízd), "buildings/bases" (základny: chůze u budov není jízda).
6. Tolerance ve vlastním souboru nenastavovat (patří do kódu/konfigurace analyzéru), ale mít `schemaVersion` a `source` (OSM/ruční) pro audit.

## 11. Jistota

- Schéma DB, původ dat (stahované po střediscích, OSM štítky), dotazy podle ID, detekce střediska (poloměr, polygon, intervaly): **vysoká** (přímo z SQL a kódu).
- Výběr kandidátů, sledování, potvrzení: **vysoká až střední**.
- Kontrola "kabelového průjezdu" (4.5): **střední až nízká**.
- Párování sjezdovek: **nenalezeno** (na zařízení neexistuje podle `track_ids` a názvů).
- Přesná podoba BLOB geometrie (`lineString`, `polygon`) a obsah `pivots`: **nezkoumáno do hloubky** (JSON seznam souřadnic).
