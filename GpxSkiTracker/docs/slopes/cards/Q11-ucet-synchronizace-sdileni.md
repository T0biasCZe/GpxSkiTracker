# Q11. Účet Slopes: přihlášení, synchronizace jízd, formát záznamu, podmínky sněhu, přátelé a sdílení polohy

Zdroj: statická analýza dekompilátu Slopes 2026.16 (`C:\work\slopes-re`, jadx; rozhraní Retrofit v `com\consumedbycode\slopes\api`, modely v `...\p403vo`, synchronizační workery v `...\sync`). **Nic nebylo spuštěno a neproběhla žádná komunikace se servery.** Žádný klíč ani token jsem nevytěžil; tam, kde aplikace posílá nějaké tajemství, popisuji jen mechanismus. Názvy tříd jsou zkomolené (R8), funkci uvádím slovně, názvy polí JSON jsou přesné (anotace `@Json`). Navazuje na Q9 (středisko) a Q10 (stav, přátelé).

## 1. Souhrn

1. **Základ:** `https://my.getslopes.com/api/v2/`, JSON (Moshi), jedno Retrofit rozhraní na oblast: `AuthService`, `AccountService`, `ActivityService`, `FriendService`, `BeaconService`, `TripService`, `EventService`, `ResortService`.
2. **Přihlášení** je obyčejné: `POST account/signin` s e-mailem a heslem; server vrátí tělo s profilem a v **odpovědní hlavičce `Authorization` token**. Dál se token posílá **v hlavičce `Authorization` beze změny** (bez "Bearer"). **Žádný klíč aplikace do běžného API nejde** (JNI klíče `KeyHelper` jsou pro Mapbox, Helpscout, Google, merch).
3. **Synchronizace dávkově podle verzí:** `GET account/sync?token=<poslední>` vrátí seznamy `created/updated/deleted` (id + verze) aktivit a výletů a nový token. Detail aktivity `GET activities/{id}`.
4. **Záznam se neposílá jako GPX.** Aktivita = JSON metadata + vypočtené úseky (`actions`) + **tři až čtyři soubory CSV** (gzip) na předpodepsané adresy (S3). Stejné soubory tvoří **přenosný archiv `.slopes`** (zip).
5. **"Hlasování o stavu sněhu"** je pole `conditions` u aktivity (osm kategorií s hodnotou 0 až 1), které si lyžař vyplní po jízdě. **Hlasování o stavu lanovek a sjezdovek v API není** (stav provozu je souhrn serveru z oficiální stránky a z dat aktivit, viz Q10).
6. **Sdílení polohy:** přepínač `account/setLocationShare`, při nahrávání `POST beacon/track` každé 3 minuty, přátelé čtou `GET beacon/poll`; sdílí se jen mezi přáteli.

## 2. Přihlášení a účet

| Volání | Tělo | Odpověď |
|---|---|---|
| `POST account/emailCheck` | `{email}` | `{haspw, hassiwa, hassiwg}` (má heslo / Apple / Google) |
| `POST account/signin` | `{email, password}` nebo Google (`GoogleSignInBody`) | `LoginResponse` + **hlavička `Authorization`** |
| `POST account/register` | `{firstname, lastname, email, password, newsletter, allow_email_suggestions}` nebo Google | `RegisterResponse` + hlavička `Authorization` |
| `POST account/forgot`, `POST account/resetPassword` | e-mail / `PasswordResetBody` | prázdné |
| `GET account` | | `AccountResponse` (stejná pole jako `LoginResponse`) |
| `PATCH account` | `AccountBody` (profil) | |
| `POST account/changePassword`, `DELETE account` | | |
| `POST account/registerDevice` | `{token, timezoneoffset, analytics_id}` | push notifikace |
| `PATCH account/setSync` | `{enabled}` | vypnutí/zapnutí synchronizace |
| `PATCH account/setLocationShare` | `{enabled}` | sdílení polohy s přáteli |
| `POST account/setFavoriteResorts` | `{ids}` | oblíbená střediska |
| `PATCH account/setStrava` (kód OAuth), `PATCH account/setGarmin`, `PATCH account/setIkon` | tokeny | napojení služeb; `POST activities/{id}/uploadToStrava` |
| `GET account/family`, `account/groups`, kupóny, `account/activatePass`, `account/iapsync` | | předplatné (Pass), rodina, skupiny; mimo téma |

- `LoginResponse`: `id, email, firstname, lastname, avatar_url, strava_enabled, garmin_enabled, ikon_enabled, flags[], fav_resorts[], first_seen, legacy_user, pass_expiration, pass_ranges[], unused_passes[], pending_transfers[], messages[], iap_account_token`.
- Token se ukládá do preferencí (klíč `token`). Při odhlášení se maže. Odpověď `422` u `signin` nese text chyby.
- Google přihlášení používá Credential Manager s klientským ID serveru z `KeyHelper`; Apple podle `hassiwa` jen na jiných platformách.
- **Pro nás:** stačí e-mail + heslo; token držet v `IsolatedStorage`, heslo nikdy (viz dřívější rozhodnutí). Přihlášení přes Google/Apple by na WP nešlo (viz oddíl 11).

## 3. Synchronizace aktivit

Dva směry, každý ve vlastních workerech (fronta na pozadí s opakováním při chybě sítě):

**Stažení (server -> telefon)**
1. `GET account/sync?token=<uložený token>` -> `{activities:{created:[{id,version}], updated:[...], deleted:[...]}, trips:{...}, token}`. Při prvním přihlášení se token vynechá.
2. Pro každé `created/updated`: `GET activities/{id}` -> `ActivityResponse` (viz oddíl 4) s odkazy `asset_*_url` na soubory.
3. Stažení souborů (gzip -> rozbalení): `GPS.csv` (čistý záznam, nutný), `RawGPS.csv` (surový), případně `RawGPS-Experimental.csv`, `HRLog.csv`/`asset_heartrate_url` (tep) a fotky.
4. `deleted` -> smazání lokální kopie. Verze (`version`) rozhoduje, zda se aktivita bere znovu (`updated`).

**Nahrání (telefon -> server)**
1. `POST activities` s `ActivityBody` -> `{replacement?, data (ActivityPatchData), friends}`. `replacement` = server našel duplicitu (id existující aktivity); klient ji pak stáhne ("Reported as a duplicate ... Downloading replacement").
2. `PUT activities/requestUploadEndpoints` `{activityId, assets:["GPS.csv","RawGPS.csv", ...]}` -> `{uploadEndpoints:{ "GPS.csv": "<předpodepsaná adresa>", ... }}`.
3. `PUT <adresa>` s tělem **gzip** (`Content-Encoding: gzip`, typ `text/plain`) pro každý soubor; bez dat se soubor přeskočí.
4. `PATCH activities/{id}` (`updateActivity`) s `ActivityBody` pro pozdější změny; `DELETE activities/{id}`.
5. Aktivita nese `processed_by_build` (číslo sestavení, které úseky spočítalo) a `force_reprocess` (server může žádat o přepočet).

## 4. Formáty

### 4.1 JSON aktivity (`ActivityBody` / `ActivityResponse`)

`id, version, source, source_device, origin_device, sport_type, equipment_type, start, end, record_start, record_end, timezone_offset, center_lat, center_long, distance, vertical, ascent, descent, peak_altitude, altitude_offset, top_speed, resort_ids[], resort_names[] (jen odpověď), conditions[], notes, favorite, trip, rode_with[], friends[] (odpověď), ignored_photos, overrides, processed_by_build, force_reprocess, asset_photo_url, asset_rawlog_url, asset_cleanlog_url, asset_rawlog_experimental_url, asset_heartrate_url, actions[]`.

- Časy jsou ISO 8601, `timezone_offset` posun od UTC; vzdálenosti v metrech, rychlosti m/s.
- `sport_type` je v JSON **řetězec** (`SportTypeAdapter`), číslo je jen hodnota v databázi aplikace: `snowdownhill` (1, sjezdové lyžování ve středisku), `snowbackcountry` (2, skialpy a freeride), `snowxc` (3, běžky), `snowcat` (4, rolba), `snowshoe` (5, sněžnice), `snowdogsled` (6, psí spřežení), `cycledownhill` (50, horské kolo), `cycle` (51, kolo), `other` (0), `unknown` (-1). Neznámý řetězec se načte jako `unknown`.
- Výběr sportu v aplikaci: zimní skupina (sjezd, skialpy, rolba, ostatní, zbytek pod „Other Winter Sports“), letní skupina (horské kolo, kolo, ostatní). Turistika, chůze ani běh mezi sporty nejsou.
- `equipment_type` je také řetězec: `ski`, `snowboard`, `splitboard`, `telemark`, `monoski`, `sitski`, `snowbike`, `bike`, `other`, `unknown`. Povolené kombinace: sjezd = ski, snowboard, telemark, monoski, sitski, snowbike, other; skialpy = ski, snowboard, splitboard, other; kola = bike, other; ostatní sporty = jen other (běžky ski).
- `source` je také řetězec: `slopes`, `slopes_android`, `slopes_watch`, `slopes_manual`, `gpx`, `skiz`, `garmin`, `ikon`, `sample`.
- `actions[]` = **úseky dne** (`ActionBody`): `type` (`Lift`, `Run`, `Climb`, `Mixed`), `start, end, duration, distance, vertical, ascent, descent, average_speed, top_speed, min_speed, top_speed_location {lat,long,altitude}, min_/max_ lat, long, altitude, number_of_type` (pořadové číslo), `time_of_day` (0 ráno, 1 odpoledne, 2 večer, 3 noc), `track_ids`, `calories`. Přesně to, co počítá náš analyzér V2, takže jde zobrazit i naše jízdy ve Slopes a naopak.

### 4.2 Soubor `GPS.csv` a `RawGPS.csv`

Text, jeden bod na řádek, **bez hlavičky**, osm hodnot oddělených čárkou, desetinná tečka:

```
čas, šířka, délka, výška, azimut, rychlost, svislá_přesnost, vodorovná_přesnost
1713000000.000000,49.019875,19.587433,1487.123456,213.0,6.543210,3.0,4.5
```

- čas = **epocha v sekundách se šesti desetinnými místy**; šířka, délka, výška, rychlost 6 míst; azimut (stupně od severu), svislá a vodorovná přesnost 1 místo; **chybějící hodnota = `-1.0`**.
- `RawGPS.csv` = všechny přijaté fixy, `GPS.csv` = po filtru (skoky, nepřesné body, doplněné odložené body). Import čte oba stejným parserem. `RawGPS-Experimental.csv` = barometrická výška (experimentální). `HRLog.csv` = tep.
- Výška je GPS (WGS84 elipsoid) mínus **geoid z NMEA** (`altitude_offset` u aktivity), viz Q2.

### 4.3 Archiv `.slopes`

Zip se soubory `Metadata.xml`, `GPS.csv`, `RawGPS.csv` (+ `HRLog.csv`, `RawGPS-Experimental.csv`, případně jeden pojmenovaný soubor navíc). Import vyžaduje `Metadata.xml` a `GPS.csv` (a `RawGPS.csv`), jinak "Can't import". `Metadata.xml`: kořen `<Activity>` s prvky `centerLat, centerLong, distance, duration, end, equipment, sport, identifier, favorite|isFavorite, locationId (čárkou oddělená ID středisek, nulové GUID = mimo trať), locationName, notes, overrides, peakAltitude, altitudeOffset, processedByBuild, recordEnd, recordStart, source, start, timeZoneOffset, topSpeed, tripId, vertical, ascent, descent, conditions, sourceDevice|source_device, ignoredPhotos|ignored_photos, actions`.

## 5. Podmínky sněhu ("hlasování")

- `conditions` u aktivity = **seznam textů** z `dumping`, `fresh_powder`, `packed`, `groomed`, `granular`, `wet`, `icy`, `thin` (v dialogu po dni nejvýš 4). Dvojice `{condition, value}` (0 až 1) jsou až souhrn střediska (`resorts/{id}?include=conditions`), ne pole aktivity.
- Zadává se po záznamu (obrazovka souhrnu), odešle se spolu s aktivitou. Server z nich skládá komunitní popis střediska (podíly za 48 h / 7 / 14 / 30 dní, Q10).
- **Samostatný endpoint pro hlasování o stavu lanovek nebo sjezdovek jsem nenašel.** `POST resorts/{id}/fix` `{user_submitted_notes}` je hlášení chyby v mapě střediska (volný text).

## 6. Přátelé

| Volání | Význam |
|---|---|
| `GET account/friends` -> `{friends:[OnlineFriend]}` | seznam přátel (`id, name, shortName, avatar_url, has_premium`) |
| `GET <pozvánka>` (adresa z odkazu) / `POST <přijetí>` | pozvání do přátel přes odkaz (`@Url`, tvar odkazu v kódu není) |
| `DELETE account/friends/remove` `{id}` | odebrání |
| `GET account/friends/rodeWithOptions?Date=<čas>` | přátelé, které lze označit u aktivity ("jel s") |
| `GET friends/data/resort/{id}` | kdo tu jezdil |
| `GET friends/data/{activity|trip|month|season|year}/...` | statistiky přátel za období |

Označení přátel u aktivity: pole `rode_with` (ID uživatelů) v `ActivityBody`; server vrací `friends` v odpovědi na `POST activities`.

## 7. Sdílení polohy (beacon)

- Zapíná se v nastavení (`PATCH account/setLocationShare {enabled}`); sdílí se **jen s přáteli**, kteří sdílejí taky.
- Při nahrávání klient posílá `POST beacon/track` `{lat, lon, ele, heading, time, allow_friends, at, track_id, session_id, state}` (`at` = ID střediska, **povinné**: Slopes mimo známé středisko polohu nesdílí, „Location sharing is not supported at unlisted resorts“; `time` = epocha v sekundách jako číslo; `track_id` posílá aplikace `null``; `state` ∈ `recording`, `paused`, `ended`; interval **3 minuty**. Vidí se jen přátelé, kteří ten den nahrávají ve stejném středisku. Odpověď = `{locations:[{id, coordinate, ele, heading, seenAt, state}], friends}` (tedy poloha přátel vrací hned).
- `GET beacon/poll` vrátí stejné bez odeslání vlastní polohy; `DELETE beacon/clear` smaže moji polohu (konec nahrávání).
- Relace: `session_id` (náhodné při startu) a `location_id` (`BeaconTrackingSession`, ukládá se do stavu záznamu).
- Přátelé se na mapě zobrazují jako značky s posledním viděním a stavem ("Paused Slopes ...").

## 8. Výlety a události

- `trips`: `POST trips`, `GET/PUT/DELETE trips/{id}`, `POST trips/{id}/registered` (přidání přátel `{userIds}`), `DELETE .../registered`, `DELETE trips/{id}/leave`, pozvánka přes odkaz. `TripBody`: `id, name, start, end, timezone_offset, destinations[], registered[], version`. Výlety se synchronizují stejně jako aktivity (`account/sync` -> `trips`).
- `events`: `GET events?filter=`, `POST events/{id}`, `DELETE events/{id}/leave` (komunitní akce). Mimo téma.

## 9. Co z toho pro nás (návrh F11)

| Krok | Obsah | Odhad |
|---|---|---|
| **A. Přihlášení** | stránka v Nastavení: e-mail + heslo -> `account/signin`, token do `IsolatedStorage`, `GET account` pro jméno a avatar; odhlášení maže token | malý |
| **B. Stažení (jen čtení)** | `account/sync` -> seznam aktivit, `GET activities/{id}`, stažení `GPS.csv` (gzip), převod na `GpsSample` a uložení do archivu jako běžný záznam (zdroj "Slopes"); jízdy se přepočítají naším analyzérem, `actions` ze Slopes lze zobrazit pro porovnání | střední |
| **C. Nahrání** | `POST activities` + `requestUploadEndpoints` + PUT gzip CSV (`RawGPS.csv`, `GPS.csv` ze `GpsSample`); `actions` z našeho V2; `source` = 8 (Android) nebo 7 (ručně), `processed_by_build` nesmí lhát (server může žádat přepočet) | větší, rizikové |
| **D. Podmínky sněhu** | po konci lyžování volitelné 8 tlačítek, uloží se k záznamu a pošle v kroku C | malý |
| **E. Přátelé a poloha** | `account/friends`, beacon `track` po 3 minutách při záznamu; odpověď přidat jako značky na mapu | střední |

Poznámky a rizika:
- Je to **neveřejné API** bez dokumentace a podmínek pro třetí strany; používal bych ho jen pro vlastní účet, nejdřív jen čtení (krok B). Změna na serveru může cokoli rozbít, počítat s tím a nic z toho nedělat kritické.
- Zápis (C) může u Slopes vytvořit duplicitní nebo nesmyslné aktivity v účtu a statistikách přátel; vyzkoušet na testovacím účtu a s jedním dnem.
- `.slopes` archiv a import/export GPX by šly použít i **bez účtu** (výměna souborů); `GPS.csv` je jednoduchý, dá se vyrobit i přečíst bez potíží.
- Heslo neukládat, jen token; token chránit jako heslo. Nic z účtu nedávat do repozitáře.
- Dosud jsem **nevytěžil ani nepoužil** žádné vestavěné klíče aplikace (Mapbox, Google, Helpscout, merch). Pro kroky A až E nejsou potřeba.

## 10. Nejistoty

- Přesná podoba odpovědi `POST activities` při nové aktivitě a kdy se volá `PATCH` místo druhého `POST` (jádro workeru bylo nedekompilovatelné, četl jsem režim `simple`): pořadí create -> endpoints -> PUT -> update je odvozené z logů ("Requesting endpoints", "Uploading assets").
- Zda `GPS.csv` a `RawGPS.csv` mají shodné sloupce: stejný parser je čte oba (import), zápis jsem ověřil u vyrovnávací paměti surového záznamu; čistý log zapisuje stejná funkce, ale to jsem nesledoval do konce.
- Tvar odkazů pro pozvánky (`@Url`) a platnost předpodepsaných adres (pravděpodobně minuty).
- Kolik z `account/sync` jde najednou (stránkování nenalezeno) a jak se chová token při velkém počtu aktivit.
- Zda server vyžaduje hlavičku `Accept` a `User-Agent` (klient posílá `application/json` a `Slopes/2026.16 build 2821 <system>`).
- Metody HTTP jsou v dekompilátu skryté za zamlžené anotace; přiřadil jsem je podle abecedního pořadí anotací Retrofit (`DELETE`, `GET`, `HTTP`, `PATCH`, `POST`, `PUT`), tedy změny profilu a nastavení účtu jsou `PATCH`, `requestUploadEndpoints` je `PUT`. U tohoto přiřazení střední jistota.

## 11. Přihlášení přes Google: jak funguje a zda jde zopakovat

**Jak to dělá Slopes (Android)**
1. Aplikace si přes **Android Credential Manager** ("Sign in with Google", knihovna `googleid`) vyžádá **ID token Googlu** (JWT). Žádá ho pro **serverové (webové) klientské ID Slopes** (`KeyHelper.googleServerClient()`, hodnota je v nativní knihovně) a s náhodným nonce (32 bajtů, base64url). Nejdřív zkusí jen už autorizované účty, při neúspěchu všechny.
2. Token se pošle serveru Slopes: `POST account/signin` `{"googleToken": "<ID token>"}` nebo při první registraci `POST account/register` `{"googleToken": "...", "newsletter": bool}`.
3. Server token ověří u Googlu (podpis, `aud` = jeho klientské ID, e-mail) a vrátí totéž co při heslu: `LoginResponse` + hlavičku `Authorization` s tokenem Slopes. Od tohoto okamžiku se Google už nepoužívá.
4. `POST account/emailCheck` předem řekne, jak má e-mail účet (`haspw`, `hassiwg`, `hassiwa`); aplikace podle toho nabídne "Use Sign in with Google" nebo "Set a Password" (u Apple).

**Lze to zopakovat ve Windows Phone aplikaci? Prakticky ne.**
- ID token musí mít `aud` = klientské ID Slopes. Google ho vydá jen aplikaci, která s tímto klientským ID (nebo s Android klientem Slopes podle podpisu a názvu balíčku) o token žádá, a přesměrování OAuth je pevně zaregistrované u Slopes. Naše aplikace by musela vystupovat jako aplikace Slopes. K tomu by bylo třeba vytěžit jejich klientské ID z nativní knihovny a vyřešit přesměrování, které na WP 8.1 nemá žádný zaregistrovaný odkaz. Takové napodobení klienta bych nedělal.
- Vlastní klientské ID u Googlu by server Slopes nepřijal (jiné `aud`).
- Apple přihlášení je na tom stejně.

**Co jde místo toho (bez Googlu)**
1. **Heslo ke stávajícímu účtu.** Pokud účet vznikl přes Google a nemá heslo, vyžádat si e-mail pro nastavení hesla: `POST account/forgot {email}` -> e-mail s odkazem `https://my.getslopes.com/password/reset/<token>?...` -> `POST account/resetPassword` `{email, password, password_confirmation, token}`. U účtů vytvořených přes Apple to Slopes sám nabízí ("Set a Password"). **U účtů přes Google aplikace tuto cestu nenabízí** ("Please use Sign in with Google to continue"), takže není jisté, zda server reset pro takový účet povolí; ověřit na testovacím účtu. Odkaz z e-mailu by uživatel vložil (nebo jen token z něj) do naší aplikace.
2. **Nový účet e-mailem a heslem** (`account/register`), případně v prohlížeči na my.getslopes.com; historie ze starého účtu se tím nepřenese.
3. **Soubory bez účtu:** export `.slopes` ze Slopes (Android) a import u nás (oddíl 4.3), nebo naopak.

**Doporučení:** v kroku A (přihlášení) počítat jen s e-mailem a heslem; do nastavení přidat tlačítko "nemám heslo (účet přes Google/Apple)", které zavolá `account/emailCheck`, a podle `hassiwg`/`hassiwa` nabídne zkusit reset hesla s upozorněním, že u Googlu to může selhat.

## 12. Nahrávání aktivity: ověřený postup (2026-11-29)

Z `CreateActivityFromLocalSyncWorker` a `LocalSyncWorker` (dekompilace v režimu `simple`, třídy `p032C2.C0465B` a `sync.local.LocalSyncWorker`):

1. Klient si vymyslí **ID aktivity sám** (lokální záznam ho má od vzniku) a pošle `PUT activities/requestUploadEndpoints` `{activityId, assets:["GPS.csv","RawGPS.csv", ("RawGPS-Experimental.csv")]}` ještě **před** vytvořením aktivity na serveru. Odpověď `{uploadEndpoints:{název: adresa}}`.
2. Každý soubor `PUT <adresa>` bez hlavičky `Authorization`, tělo gzip, `Content-Type: text/plain`, `Content-Encoding: gzip`. Prázdný soubor se přeskočí.
3. `POST activities` s `ActivityBody`, kde `asset_cleanlog_url` = adresa z kroku 1 pro `GPS.csv`, `asset_rawlog_url` = pro `RawGPS.csv`, `asset_rawlog_experimental_url` = pro experimentální; **adresy se posílají tak, jak je server vrátil**. Pole `version` se při vytvoření neposílá, `actions` jsou úseky ze zápisu klienta.
4. Odpověď `2xx` = `{data: ActivityPatchData (včetně version, resort_ids, resort_names), friends}`; klient uloží `data` k aktivitě. Odpověď **`303`** s tělem `{replacement: <id>}` = server už takový den má: pokud je `replacement` jiné než naše ID, klient svůj den zahodí a stáhne ten existující; pokud je stejné, vynutí aktualizaci. (Proto HTTP klient nesmí sledovat přesměrování.)
5. Pozdější změny: `PATCH activities/{id}`; `304` = aktualizace nebyla potřeba, chyba „A newer version of this activity exists on the server.“ = stáhnout znovu.

Naše implementace: `Slopes\SlopesUpload.cs`. Odchylky a nejistoty: `source` posíláme `gpx` (den není ze Slopes), `processed_by_build` 0, `source_device` „GpxSkiTracker (Windows Phone)“; `RawGPS.csv` je u nás stejný soubor jako `GPS.csv`. Neověřeno proti serveru: zda `source: gpx` s `processed_by_build: 0` server přijme bez dalšího zpracování.
