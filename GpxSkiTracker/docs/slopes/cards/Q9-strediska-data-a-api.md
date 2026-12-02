# Q9. Data středisek ve Slopes: síť, formát, ukládání, zdroj a co z toho pro nás

Zdroj: statická analýza dekompilátu verze 2026.16 (`C:\work\slopes-re`, jadx). Nic nebylo spuštěno ani nebyla navázána komunikace se servery; popisuji jen to, co plyne z kódu. Klíče, tokeny ani hodnoty přihlášení zde nejsou (a v dekompilátu jsem je nehledal). Číselné hodnoty (TTL, počty) jsou orientační, ověřit na vlastních datech. Navazuje na `Q6-parovani-s-resortem.md` (párování lanovek, schéma tabulek `lift` a `resort`) a `code-structure.md`; to zde neopakuji.

## 1. Souhrn

1. Data středisek stahuje aplikace z **vlastního REST API** Slopes (JSON, Retrofit + Moshi), základ `https://my.getslopes.com/api/v2/`. Žádný CDN, S3 ani přímé čtení z Firebase pro data středisek jsem nenašel; v aplikaci **není nic zabaleno** (assets obsahují jen styl mapy a knihovní soubory).
2. Dotazování je **po ID střediska** (`GET resorts/{id}`), ne po dlaždicích ani po oblasti. Jediný prostorový dotaz je `GET resorts/bylocation?lat&lon&radius` (poloměr 16 094 m), který vrací jen lehký seznam střediska (id, jméno, souřadnice), detail se pak stahuje zvlášť.
3. Jedna odpověď `resorts/{id}` nese metadata, **polygon hranic `bounds`**, **seznam lanovek `lifts`** (jen dvě koncové stanice + volitelně `pivots`), pole pro počasí, sourozence a mapy. Bohatá geometrie (sjezdovky, lanovky jako čáry, budovy, zóny, navigační graf) se stahuje **zvlášť** jako "mapping" (`GET resorts/{id}/mapping/{generation}`), formát = rozšířené GeoJSON-like objekty s OSM štítky.
4. **Zdroj dat je dvojí:** ručně mapovaná střediska Slopes (v textech aplikace "over 750 resorts", dále "630 and counting") a pro ostatní **OpenStreetMap** (komunitní data, v UI označeno "from OpenStreetMap, not verified by Slopes"). Pole `source` v mappingu má hodnoty `slopes` / `osm`; klient posílá parametr `allow=osm` (u předpovědi `opensnow,osm`, tedy předpověď dodává OpenSnow).
5. Ukládání: SQLite (SQLDelight), tabulky `resort`, `lift`, `mapping*`, `resortInfoSyncTime`; čerstvost se hlídá **časem posledního stažení po druzích informací** (2 h / 12 h / 1 den), mapping verzí `mapdata_generation`. Po stažení vše funguje offline.
6. Pro nás: stejnou geometrii (lanovky, sjezdovky, hranice) lze získat z **OpenStreetMap / OpenSkiData** (licence ODbL, nutná atribuce a share-alike pro odvozené databáze) a vygenerovat z ní naše XML.

## 2. Síť a endpointy

### 2.1 Hosty a klienti

| Účel | Adresa (základ) | Poznámka |
|---|---|---|
| Hlavní API Slopes (středisko, aktivity, účet, přátelé, výlety...) | `https://my.getslopes.com/api/v2/` | jeden Retrofit pro všechny služby `ResortService`, `ActivityService`, `AccountService`... |
| Styly mapy | `https://api.mapbox.com/styles/v1/` (cesta `consumedbycode/{id}`, parametr `access_token`) | jen vzhled mapy; dlaždice a offline balíčky řeší Mapbox SDK |
| Terén (výškový model) | `https://api.mapbox.com/v4/mapbox.terrain-rgb/{z}/{x}/{y}` | pro 3D terén, ne data střediska |
| Merch, Ikon login | `cottonbureau.com`, `login.alterramtnco.com` | mimo téma |
| Firebase projekt (analytika, push, úložiště) | `*.firebaseio.com`, `*.firebasestorage.app` | **žádný důkaz**, že by se z něj četla data středisek |

Obrázky papírových map a miniatury (`trail_maps[].thumb_url/full_url`, `map_thumb_url_template`) přicházejí jako hotové URL v odpovědi serveru, jejich hostitel v kódu pevně zadán není.

### 2.2 Autorizace a hlavičky (jen popis)

- Společný OkHttp klient přidává: `Accept: application/json`, `Accept-Language` (seznam jazyků zařízení s vahami `q`), `User-Agent` s verzí aplikace a sestavením.
- Přihlášený uživatel má token uložený po loginu (odpověď přihlášení nese hlavičku `Authorization`) a interceptor ho posílá v hlavičce `Authorization` u klienta API. Zda koncové body středisek vyžadují přihlášení, **z kódu nelze potvrdit** (aplikace jde používat i bez účtu, takže pravděpodobně ne).
- Merch klient používá HTTP Basic s hodnotou z nativní knihovny (mimo téma). Klíče (Mapbox atd.) předává nativní knihovna `libnative-lib.so`; nezkoumáno.

### 2.3 Koncové body `ResortService`

| Metoda a cesta (vůči základu) | Parametry | Odpověď | K čemu |
|---|---|---|---|
| `GET resorts/{id}` | `include` = čárkami oddělený seznam druhů informací, `allow` = `osm` nebo `opensnow,osm` | `ResortDetail` (JSON) | detail střediska včetně `lifts`, `bounds`, `siblings`, `collectives` |
| `GET resorts/{id}/mapping/{generation}` | cesta: id střediska + verze dat mapy | velký JSON (streamovaný, `@Streaming`) | sjezdovky, lanovky jako čáry, zóny, budovy, navigační graf |
| `GET resorts/bylocation` | `lat`, `lon`, `radius` (m), `allow=osm` | `{ "data": [ResortDatum...] }` | střediska v okolí bodu (detekce střediska) |
| `GET search` | `query`, `location_query`, `collective_query`, `resort_group_name_query`, `allow=osm` | `{resorts, collectives, locations}` | textové vyhledávání ve výběru střediska |
| `GET resorts/popular` | - | `{ "data": [ResortDatum...] }` | seznam oblíbených |
| `GET collectives/{id}` | - | `CollectiveDetail` | skupina (např. permanentka) a její střediska |
| `GET resorts/live` | `resort` | JSON | živý stav lanovek a sjezdovek |
| `POST resorts/{id}/fix` | tělo `{ "user_submitted_notes": "..." }` | - | uživatelská oprava dat (data se opravují na serveru) |

Hodnoty `include` (výčet `EnumC8632q2`): `website`, `maps`, `user_stats`, `conditions`, `siblings`, `forecast`, `collectives`, `navData`. Výchozí sada při běžné synchronizaci: `website, maps, siblings, collectives`. Přesný tvar řetězce `include` (zřejmě tytéž hodnoty spojené čárkou) je **střední jistota**.

### 2.4 Dávkování a verze

- **Dávka = jedno středisko** (`resorts/{id}`), víc středisek se prochází po jednom; seznam ID pro hromadnou funkci se jen smyčkou volá. Žádné dlaždice, geohash, země ani ohraničující obdélník v dotazu.
- **"Updated since" není**. Verzování je dvojí: (a) **časové razítko stažení** na straně klienta po druhu informace; (b) **`mapdata_generation`** (řetězec) v detailu střediska: mapping se stáhne, jen když se liší od uložené generace. Cesta mappingu obsahuje generaci, takže jde zřejmě o neměnný (cache-friendly) soubor.
- Nulová ID `00000000-0000-0000-0000-000000000000` a `...0001` jsou pseudo-střediska (bez střediska, off-piste) a nikdy se nestahují.

## 3. Formát dat

Všechna pole jsou čtena z Moshi adaptérů (názvy JSON polí) a z `toString()`/modelů. Souřadnice ve "velkých" objektech (`coordinate`, `bounds`, `start`, `end`, `pivots`) jsou objekty `{ "lat": číslo, "lon": číslo }`. Souřadnice v mappingu jsou **GeoJSON pole `[lon, lat]`** (klient bere první prvek jako délku a poslední jako šířku, výška se nenačítá).

### 3.1 Středisko (`ResortDetail`, vybraná pole)

| JSON pole | Typ | Význam |
|---|---|---|
| `id` | řetězec (UUID) | ID střediska |
| `name`, `name_en`, `name_ja` | řetězec | jména (lokalizace) |
| `slug` | řetězec | URL zkratka |
| `coordinate` | `{lat, lon}` | střed |
| `bounds` | seznam `{lat, lon}` | **polygon hranic** (jedna vnější smyčka) |
| `location_name`, `country`, `country_code`, `state_or_province`, `city` | řetězec | popis polohy |
| `logo_url`, `website`, `general_phone`, `status_page`, `ski_patrol` | řetězec | kontakty a odkazy |
| `closed_on` | čas (ISO) | ukončený provoz (zavřená střediska se v detekci vynechávají) |
| `difficulty_system` | řetězec | `north_america`, `european`, `japan`, `australia` |
| `very_easy_run_count`, `easy_run_count`, `intermediate_run_count`, `expert_run_count`, `offpiste_run_count` | celé číslo | počty sjezdovek podle obtížnosti |
| `stats_base_altitude`, `stats_summit_altitude`, `stats_distance` | číslo | výšky základny a vrcholu, délka |
| `lifts` | seznam `ResortLift` | lanovky (3.2) |
| `part_of`, `siblings` | id / seznam `ResortDetail` | propojená střediska (sourozenci se ukládají včetně lanovek) |
| `collectives` | seznam | skupiny (id, name, url, logo_url, resorts) |
| `has_trail_details`, `has_navigation` | bool | je k dispozici mapping / navigace |
| `mapdata_generation` | řetězec | verze mappingu |
| `maps` | seznam `{id, thumb_url, full_url}` | papírové mapy |
| `map_thumb_url_template`, `maps_takedown_notice` | řetězec | miniatury, upozornění o stažení mapy |
| `apply_group_naming`, `use_group_naming` | bool | pojmenování ve skupině |
| `snow_conditions_*`, `forecast_*`, `user_averages_*` | různé | podmínky, předpověď (OpenSnow), statistiky uživatelů; nezajímá nás |
| `supports_status`, `supports_live_status`, `feature_status_*` | různé | stav provozu lanovek a sjezdovek (otevřeno/celkem, poslední změna) |
| `premium_maps_unlocked` | bool | obchodní příznak |

Odpověď `bylocation` / `popular` (`ResortDatum`): `id`, `name`, `name_en`, `name_ja`, `coordinate`, `location_name`, `logo_url`, `part_of`, `apply_group_naming`, `use_group_naming`, `closed_on`.

### 3.2 Lanovka v detailu (`ResortLift`)

| JSON pole | Typ | Poznámka |
|---|---|---|
| `id` | řetězec | stabilní ID |
| `name` | řetězec | |
| `type` | výčet | `OTHER, GROUND_ROPE_TOW, GROUND_TBAR, GROUND_JBAR, GROUND_PLATTER, GROUND_CARPET, CHAIR, FUNITEL, GONDOLA, HYBRID, TRAM, RAILWAY, CAGE` |
| `capacity` | celé číslo | osob za hodinu; **lanovka bez kapacity se neuloží** |
| `start`, `end` | `{lat, lon}` | dolní a horní stanice |
| `pivots` | seznam `{lat, lon}` | čára podpěr (volitelné) |

Zde **nejsou** výška stanic, směr, otevřeno/zavřeno ani polygon stanice.

### 3.3 Mapping (celé středisko, bohatší geometrie)

Kořen objektu: `source` (`slopes` nebo `osm`) a seznamy `runs`, `lifts`, `stagings`, `buildings`, `walkways`, `ways`, `nodes`, `zones`, `relations`, `bases`, `gates`, `ropes`. Každý prvek má tvar `{ "properties": {...}, "geometries": [ {GeoJSON geometrie} ] }` (u `ways` jedna `geometry`). Geometrie: `Point`, `LineString`, `Polygon` v poli `coordinates`. Atributy jsou **přímé OSM štítky** s dvojtečkami, plus `slopes_id`.

| Seznam | Pole `properties` | Geometrie |
|---|---|---|
| `runs` (sjezdovky) | `slopes_id`, `name`, `name_en`, `name_ja`, `piste:difficulty`, `piste:area`, `piste:oneway`, `piste:type`, `piste:gladed`, `piste:siblings_slopes_ids`, `relations` | `LineString` osa a/nebo `Polygon` plocha |
| `lifts` | `slopes_id`, `name`, `name_en`, `name_ja`, `aerialway`, `aerialway:occupancy`, `aerialway:oneway`, `aerialway:heating`, `aerialway:bubble`, `relations` | `LineString` trasa |
| `walkways` | `slopes_id`, jména, `highway:oneway`, `relations` | `LineString` |
| `stagings` | `slopes_id` | `Polygon` (fronta u stanice) |
| `buildings` | `slopes_id`, jména, `building`, `building:amenities`, `building:shops`, `base`, `relations` | `Polygon` |
| `bases` | `slopes_id`, jména, `base:amenities`, `base:shops`, `relations` | `Polygon` |
| `nodes` | `slopes_id`, jména, `node` (shop/amenity/poi), `node:amenities`, `node:shops`, `building`, `base`, `relations` | `Point` |
| `zones` | `slopes_id`, `zone`, `relations` | `Polygon` |
| `gates` | `slopes_id`, jména, `gate`, `ropes`, `relations` | `Point` |
| `ropes` | `slopes_id`, `relations` | `LineString` |
| `relations` | `slopes_id`, jména | (skupiny) |
| `ways` (navigační graf) | `id`, `length`, `cost`, `speed`, `type`, `avoid`, `offramps`, `difficulty` | `LineString` |

Seznamy v hodnotách (amenities, shops, relations, ropes) se zapisují jako řetězec oddělený středníkem (`;`), což je styl OSM.

**Výčty (raw hodnoty v JSON):**

| Výčet | Hodnoty |
|---|---|
| `piste:difficulty` (po normalizaci Slopes) | `very_easy`, `easy`, `intermediate_easy`, `intermediate`, `intermediate_advanced`, `advanced_intermediate`, `advanced`, `expert`, `expert_high_exposure`, `off_piste`, `unknown` |
| `aerialway` (typ lanovky v mappingu) | `gondola`, `chair_lift`, `magic_carpet`, `t-bar`, `j-bar`, `rope_tow`, `platter`, `cable_car`, `mixed_lift`, `railway`, `cage` (neznámá hodnota se bere jako `chair_lift`) |
| `zone` | `unknown`, `slow`, `private`, `hazard`, `out_of_bounds`, `conserv_area` |
| `gate` | `unknown`, `in_bounds`, `out_of_bounds` |
| `node` | `unknown`, `shop`, `amenity`, `poi` |
| `building` | `unknown`, `commercial`, `kiosk`, `toilet`, `warming_hut` |
| amenities | `bar`, `cafe`, `clinic`, `toilets`, `patrol`, `restaurant`, `fast_food`, `ski_school`, `lost_and_found`, `lockers`, `information`, `ticket_office`, `food_court` |
| shops | `rental`, `sport` |

Poznámka: obtížnost v mappingu **není** surová OSM (`novice/easy/intermediate/advanced/expert/freeride`), ale hodnoty vlastního číselníku Slopes. Převod provádí server, klient jen čte.

Pozn.: ID (`slopes_id`) jsou neprůhledná; OSM ID prvků (way/relation) se v odpovědi nevyskytují (nenalezeno), odkaz "Open in OSM" v aplikaci otevírá jen mapu OSM na souřadnici střediska.

## 4. Stahování a ukládání

### 4.1 Kdy se stahuje

- **Při detekci střediska** (lokační správce): kontrola polohy po 600 s nebo 3000 m; střediska v lokální tabulce do 16 094 m se synchronizují (výchozí sada `website, maps, siblings, collectives`), potom se zavolá `resorts/bylocation` (`allow=osm`) a nové nalezené ID se synchronizují. Chyby se tiše ignorují (offline = použijí se uložená data).
- **Při otevření střediska v UI** a při výběru v "Pick Your Location": nejdřív čtení z DB, a pokud středisko chybí, synchronizace.
- **Při kontrole čerstvosti** `m14527t`: pro dané středisko se spočítá, které druhy informací jsou čerstvé, a stahuje se jen když něco chybí nebo je prošlé; jinak log "Skipping sync ... all requested infos present and fresh".
- **Na pozadí** (WorkManager, vyžaduje síť): `MappingSyncWorker` stáhne mapping dané generace (opakuje při síťové nebo serverové chybě); pro offline mapy ještě `OfflineMapsDownloadWorker`, `OfflineCheckForUpdatesWorker` (offline mapy Mapbox, uložená metadata `KEY_MAP_DATA_GENERATION`, aktualizace se nabízí, když se generace liší), `TerrainDataRefreshWorker` (terén kanadských offline středisek).
- Nenašel jsem periodické stahování všech středisek ani stahování při prvním záznamu mimo detekci.

### 4.2 Doba platnosti (TTL) podle druhu informace

| Druh | TTL |
|---|---|
| `forecast` | 2 hodiny |
| `conditions` | 2 hodiny |
| `maps` | 12 hodin |
| ostatní (`website`, `siblings`, `collectives`, `user_stats`, `navData`) | 1 den |

Čas posledního stažení po druhu je v tabulce `resortInfoSyncTime(resort_id, info, fetched_at)` (zápis `INSERT OR REPLACE`), při prvním dotazu se načte do paměti. Lanovky se obnovují při každém stažení detailu (tedy nejvýš jednou za čerstvost nejkratšího požadovaného druhu).

### 4.3 Co se kam zapíše (jedna transakce na středisko)

1. `resort`: `UPDATE` a pak `INSERT OR IGNORE` (jména, souřadnice, `bounds` jako JSON text, `partOf`, `siblings` jako JSON, `mapDataGeneration`, příznaky, `closedOn`, atd.). Schéma viz Q6.
2. `lift`: upsert (`UPDATE ... WHERE id`, pak `INSERT OR IGNORE`); lanovky bez `capacity` se vynechají. Lanovky odstraněné na serveru se **samostatně nemažou** (nenalezen žádný `DELETE FROM lift` mimo kaskádu při smazání střediska; střední jistota).
3. `collective`, `collectiveResorts`; u `siblings` se uloží i jejich lanovky.
4. `resortInfoSyncTime`.
5. **Mapping** (`m14526s`): `INSERT OR IGNORE` do `mapping(id = generace, resort, source, ...)`, smazání dosavadních řádků `mappingTrail`, `mappingLiftStructure`, `mappingWalkway`, `mappingStagingArea`, `mappingBuilding`, `mappingWay`, `mappingBase`, `mappingGate`, `mappingNode`, `mappingRelation`, `mappingRope`, `mappingZone` podle `mappingId` a vložení nových; pořadí zachovává sloupec `sortOrder`. Geometrie jako BLOB (`lineString`, `polygon`; tvar neprozkoumán, jde o serializovaný seznam souřadnic), jména jako JSON (`localizedNames`). Sloupce `mappingTrail`: `id, mappingId, sortOrder, name, localizedNames, difficulty, pisteArea, pisteOneWay, pisteType, pisteGladed, siblings, relations, lineString, polygon`; ostatní tabulky odpovídají poli v 3.3.
6. Stažení mappingu se přeskočí, když uložená generace = `mapdata_generation` z detailu. Selhání mappingu při samostatné žádosti o `navData` se jen zaloguje.

### 4.4 Offline chování a velikost

- Po stažení čte aplikace vše z SQLite; lokální dotazy jsou podle `id`/`resort`/`partOf`, bez prostorového indexu. Bez sítě a bez uložené detekce: střediska v okolí nejsou, záznam jde bez lanovek (Q6, tabulka 6).
- Velikost dat na středisko **v kódu vidět není** (nezjištěno, jen je znám objem offline map: tabulka `offlineMap` ukládá velikost papírové a digitální mapy).
- Vyhledání "střediska poblíž" je **hybridní**: nejdřív lokální tabulka `resort`, potom online `resorts/bylocation` (poloměr 16 094 m); přesné určení střediska (polygon `bounds`) je lokální (Q6).

## 5. Zdroj dat a licence

- **Hand-mapped data Slopes** (přes 750 středisek podle textů v aplikaci) plus **OpenStreetMap** pro zbytek (v aplikaci "1,500+ New Interactive Trail Maps ... Open Street Map data fills in the gaps"). Zdroj konkrétního střediska nese pole `source` mappingu (`slopes` / `osm`). Klient posílá `allow=osm`, tedy server smí použít OSM; předpověď počasí obstarává **OpenSnow** (`allow=opensnow,osm` jen při žádosti o `forecast`).
- Štítky v mappingu (`piste:*`, `aerialway*`, `highway:oneway`, `building`, `name:*`) jsou OSM schéma; hodnoty obtížnosti jsou po normalizaci Slopes. Skimap.org, Liftopia, Epic/Ikon jako zdroj geometrie v kódu **nenalezeny** (Ikon je jen přihlášení k permanentce).
- Přístup k jejich serveru nelze (a nechceme) využít; licence jejich odvozených dat v aplikaci není popsána (pro ručně mapovaná střediska nejspíš proprietární).

Veřejné alternativy (ověřeno krátkým dotazem na veřejnou dokumentaci):

| Zdroj | Co nabízí | Licence |
|---|---|---|
| OpenStreetMap (Overpass API, extrakty) | surová data: `aerialway=*`, `piste:type=*` | ODbL 1.0, atribuce "© OpenStreetMap contributors" |
| OpenSkiData / OpenSkiMap (`openskidata.org`, soubory na `tiles.openskimap.org`) | hotové `ski_areas.geojson`, `runs.geojson`, `lifts.geojson`, `spots.geojson`, CSV a `openskidata.gpkg` (se 3D souřadnicemi, statistikami, obtížností), `metadata.json`; vzniká z OSM + Skimap.org, denní přestavba | ODbL; atribuce OSM, OpenSkiMap.org, Skimap.org, Who's On First, Mapterhorn (výšky); automatické stahování nejvýš 1x denně; přímé používání vektorových dlaždic zakázáno |
| Skimap.org | adresář středisek a mapy (zdroj pro OpenSkiData) | viz jejich podmínky; neověřeno, nepoužívat přímo |

## 6. Možnost pro nás: vygenerovat naše XML z OSM

### 6.1 Postup

1. Pro středisko určit obdélník (bounding box) nebo hranici (`landuse=winter_sports`, vztah `site=piste`).
2. Jednou stáhnout přes Overpass (nebo z denního `lifts.geojson`/`runs.geojson` OpenSkiData, filtr podle obdélníku) a **uložit do našeho XML jako statický soubor** v aplikaci (Lumia 1020 se nemá ptát online za jízdy; obnova ručně a zřídka, ať neporušíme limity Overpass).
3. Převést prvky skriptem (na PC) na `ResortDefinition`.
4. Ručně zkontrolovat: názvy stanic, směr lanovky, šířky sjezdovek, překryvy; OSM data jsou komunitní a Slopes sám říká, že nejsou ověřená.

### 6.2 Příklad dotazu Overpass (Jasná; obdélník jih, západ, sever, východ)

```
[out:json][timeout:90];
(
  way["aerialway"~"^(gondola|chair_lift|mixed_lift|cable_car|t-bar|j-bar|platter|rope_tow|magic_carpet|drag_lift)$"](48.914,19.531,48.982,19.644);
  node["aerialway"="station"](48.914,19.531,48.982,19.644);
  way["piste:type"="downhill"](48.914,19.531,48.982,19.644);
  relation["piste:type"="downhill"](48.914,19.531,48.982,19.644);
);
out body geom;
```
Pro prvky ve vztazích (sjezdovky složené z více cest) je vhodné ještě `>;` nebo `out geom` s rekurzí; kvůli šířce ploch je potřeba zvlášť `way["landuse"="winter_sports"]`. Poznámka: `out geom` vrací souřadnice uzlů přímo u cesty.

### 6.3 Mapování štítků na naše pole

| OSM | Naše pole | Poznámka |
|---|---|---|
| `name` (nebo `name:sk` / `name:cs`) | `lift/@name`, `slope/@name` | jména ponechat v místním jazyce |
| `aerialway=chair_lift` | `lift/@type="chairlift"` | |
| `aerialway=gondola`, `cable_car`, `mixed_lift` | `"gondola"` | `mixed_lift` můžeme vést zvlášť |
| `aerialway=t-bar`, `j-bar`, `platter`, `rope_tow`, `magic_carpet`, `drag_lift` | `"draglift"` | |
| `railway=funicular` / pozemní lanovka | `"train"` | náš současný typ pro Bedrunu |
| první uzel cesty / poslední uzel cesty | `start/point`, `end/point` | podle OSM konvence jde cesta lanovky od dolní stanice k horní (ověřit u každé); jinak vyměnit podle nadmořské výšky |
| uzly `aerialway=station` na koncích, jejich `name` | `start/@name`, `end/@name` | |
| `ele` na uzlech stanic nebo výšky z DEM | `point/@alt` | v našem XML je zatím všude 0 |
| všechny uzly cesty | `lift/polyline/point` | u Slopes je to `pivots`; u nás je dnes vyplněno jen u 1 z 16 lanovek |
| `aerialway:capacity` (os./h), `aerialway:occupancy`, `aerialway:bubble`, `aerialway:heating`, `aerialway:duration` | nové volitelné atributy | nemáme |
| `piste:type=downhill` + uzavřená cesta s `area=yes` | `slope/polygon` | přímo |
| `piste:type=downhill` jako čára (běžné) | `slope/polygon` | **buffer** čáry na pás šířky cca 20-40 m (`piste:width`, jinak odhad), jinak se do polygonu nic nechytí |
| `piste:difficulty` (`novice`, `easy`, `intermediate`, `advanced`, `expert`, `freeride`, `extreme`) | `slope/@difficulty` | atribut v modelu existuje, v `jasna.xml` není vyplněn |
| `piste:name`, `name` | `slope/@name` | |
| `piste:oneway`, `piste:grooming` | nová volitelná pole | nemáme |
| `piste:type=nordic`, `skitour`, `sled` | nezahrnovat | nebo zvláštní typ |
| nadřazený vztah (`site=piste`, `landuse=winter_sports`) | `resort/bounds` | obdélník stačí; pro přesnější test lze polygon |
| `ref` na lanovkách (B1, A4) | `lift/@id` | v Jasné je ID z označení, zachovat |

Nejistá místa: kvalita OSM u konkrétního střediska se liší (chybějící lanovky, sjezdovky bez polygonu); u vztahů je třeba skládat cesty; směr cesty lanovky není vždy dodržen.

## 7. Porovnání s naším XML

Náš formát (`Analysis/ResortMetadata/Models`, načítá `Analysis/Services/ResortMetadataLoader.cs` přes `XmlSerializer`, zdroj z aplikačního zdroje, `Data/Resorts/resorts.xml` = katalog `id/name/file`; `jasna.xml` ≈ 12,6 kB, 16 lanovek a 22 sjezdovek).

| Entita | Pole v našem XML |
|---|---|
| `resort` | `id`, `name`, `country` (dvoupísmenný kód), `image` (PNG s mapou); `bounds` = obdélník `topLeft`/`bottomRight` (lat, lon, alt); volitelný `center` (v modelu, v `jasna.xml` není) |
| `lift` | `id`, `name`, `type` (volný řetězec: `chairlift`, `gondola`, `train`, `draglift`), `color`; `start` a `end` (`name` stanice + `point` lat, lon, alt); `polyline` (seznam bodů, v souboru jen u jedné lanovky) |
| `slope` | `id`, `name`, `difficulty` (model ano, v souboru ne), `detection` (`Polygon`/`Gate`/`Hybrid`), `minPointsInside`, `minDistanceInside` (v souboru 150), `polygon` (4 body), `gates` (`name`, `direction`, úsečka `a`-`b`) |

Co máme navíc proti Slopes: **sjezdovky jako polygony s pravidly detekce a branami** (Slopes sjezdovky k jízdám neřadí, Q6 odst. 5), názvy stanic, barvu lanovky, obrázek mapy, výšku stanic jako pole (zatím nevyplněno).

Co ve Slopes chybí u nás (podle důležitosti pro nás):

| Chybí | Slopes | Pro nás |
|---|---|---|
| Polygon hranic střediska | `bounds` (seznam bodů) | střední: máme obdélník; stačí, polygon zpřesní detekci |
| Kapacita lanovky | `capacity` (u nich povinná) | nízká; nepovinné pole |
| Jemnější typ lanovky | 13 hodnot (kabinka, sedačka, T-bar, kobereček, lanová dráha...) | střední: u nás 4; mapování viz 6.3 |
| Obtížnost sjezdovky jako výčet | 11 hodnot + `difficulty_system` střediska | střední: vyplnit `difficulty` (např. modrá/červená/černá dle místní stupnice) |
| Stabilní ID a verze dat | `slopes_id`, `mapdata_generation`, `source` (`slopes`/`osm`) | střední: přidat `schemaVersion`, `source`, datum exportu |
| Jednosměrnost, upravenost, `piste:type` | `piste:oneway`, `piste:gladed`, `piste:type` | nízká |
| Čára sjezdovky (osa) | `lineString` u `runs` | střední: usnadní jména jízd a směr; polygon vyrobíme bufferem |
| Zóny (pomalá, soukromá, mimo hranice, nebezpečná) | `zones`, `gates` in/out of bounds | nízká, ale pomůže vyloučit falešné jízdy |
| Nástupní oblasti a pěší cesty | `stagings`, `walkways` | nízká, pomůže odlišit chůzi od jízd |
| Budovy, základny, POI | `buildings`, `bases`, `nodes` | velmi nízká |
| Navigační graf | `ways` (délka, cena, rychlost, obtížnost) | mimo cíl |
| Lokalizovaná jména, `slug`, město, stát, kontakty | `name_en`, `name_ja`, `locality`, ... | nízká |
| Skupiny a propojená střediska | `part_of`, `siblings`, `collectives` | střední, jakmile bude víc středisek (Jasná má Chopok jih/sever) |
| Stav provozu a podmínky | `feature_status_*`, `conditions`, `forecast` | mimo cíl |
| Výška stanic | (není ve `lift`, výška se bere z GPS) | u nás pole `alt` existuje, ale je 0; vyplnit z OSM `ele` nebo DEM |

Doporučení pro příští verzi formátu (shrnutí): přidat `source`, `schemaVersion`, volitelné `capacity`, `difficulty` jako výčet, osu sjezdovky (`line`) vedle polygonu a volitelný polygon hranic střediska; ostatní nepřebírat.

## 8. Jistota

**Jisté (přímo z kódu a řetězců):**
- Základ API `https://my.getslopes.com/api/v2/`; cesty a parametry `ResortService` v 2.3; použití Retrofit + Moshi; JSON.
- Tvar a názvy polí `ResortDetail`, `ResortLift`, `ResortDatum`, mapping (`properties` + `geometries`, GeoJSON `Point/LineString/Polygon`), výčty typů a obtížností, `source` = `slopes`/`osm`.
- Ukládání do SQLite (tabulky a sloupce), upsert lanovek, výmaz a vložení mappingu podle generace, TTL podle druhu informace (2 h / 2 h / 12 h / 1 den), čas stažení v `resortInfoSyncTime`.
- V aplikaci nejsou zabalená data středisek.
- Dotaz podle polohy: `resorts/bylocation` s poloměrem 16 094 m a `allow=osm`.
- Zdroj OSM a "750+ ručně mapovaných" (texty aplikace).

**Střední jistota / neověřeno:**
- Přesný řetězec parametru `include` (zřejmě raw hodnoty enumu, spojené čárkou).
- Zda se k `resorts/{id}` posílá `Authorization` (klient token přidává, ale povinnost není potvrzena).
- Že lanovky se po odstranění na serveru lokálně nemažou.
- Význam `allow=opensnow,osm` (omezení povolených poskytovatelů dat; z názvu hodnoty a kontextu).
- Předpoklad, že mapping je po generaci neměnný (kvůli generaci v cestě).
- Co spouští seznam dvojic (generace, středisko) pro `MappingSyncWorker` (zřejmě porovnání uložené generace s aktuální).

**Nenalezeno / nezkoumáno:**
- Velikost odpovědí a celé databáze, kompresní hlavičky.
- Tvar BLOB geometrie v SQLite a obsah `pivots` v reálných datech.
- Hostitel obrázků map (URL dodává server).
- Klíče a tajné hodnoty (úmyslně nehledány).
- Zda server dodatečně páruje jízdy se sjezdovkami (na zařízení ne, Q6).
- Pravidla frekvence a limitů API (jde o neveřejné rozhraní; nedoporučuji ho volat).

## 9. Zdroje (veřejné)

- https://openskidata.org (soubory ke stažení, licence a atribuce)
- https://github.com/russellporter/openskidata-processor (zpracování OSM a Skimap.org do GeoJSON/GeoPackage)
- https://wiki.openstreetmap.org/wiki/Key:aerialway a https://wiki.openstreetmap.org/wiki/Key:piste:type (štítky)
- https://www.openstreetmap.org/copyright (ODbL)
