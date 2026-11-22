# Q7. Řízení záznamu: start/stop/pauza, vzorkování, energie, restart

Všechny číselné hodnoty jsou **orientačně zaznamenané hodnoty (ověřit na vlastních datech)**.

## 1. Problém a vstupy

Záznam musí vydržet celý den s vypnutou obrazovkou, přežít zabití procesu a nesmí vyrobit nesmyslná data po zapomenutém stopnutí.

## 2. Postup

### 2.1 Stavy záznamu
```
INACTIVE -> STARTING -> RECORDING <-> RECORDING_PAUSED -> UNSAVED (po "Finish", čeká na uložení) -> INACTIVE
INACTIVE_WITH_UNFINISHED  (nalezena rozpracovaná záloha po pádu; banner "obnovit")
DISCARDING                (zahození)
```
Ovládání jde přes příkazy do služby: record, pause, resume, end, discard, discard + uložit log, attempt recovery. Stejné příkazy jsou na tlačítkách v notifikaci (Pauza/Pokračovat/Ukončit).

### 2.2 Zdroj polohy a vzorkování
- Čistý systémový poskytovatel `gps` přes `LocationManager` (ne Fused): `requestLocationUpdates("gps", minTime = 0 ms, minDistance = 10 m)`.
  Čip měří dál nepřetržitě; systém doručí bod až po posunu o 10 m od posledního doručeného. Ve stání tedy bodů skoro není (úspora energie a méně šumu), při jízdě ~0,3 až 1 Hz.
- Navíc tzv. "vynucená kontrola" (`getCurrentLocation("gps")`, od API 30) pro rychlé získání bodu.
- Vedlejší posluchač NMEA (jen pro experimentální opravu geoidu; Q2).

### 2.3 Služba a energie
- Foreground service s trvalou notifikací a živým stavem (jiná frekvence aktualizace na popředí a na pozadí).
- **Částečný wake lock** (CPU zůstane běžet; obrazovka ne) při startu a resume, časový limit 8 hodin (28 800 000 ms). Na zařízeních Huawei má jiný název/tag, aby ho nezabil správce baterie.
- Pauza: **uvolní wake lock a (podle symetrie s resume) zastaví aktualizace polohy**; resume je znovu zapne.
- Při dokončení: zastavení poloh, uzavření souborů, stav UNSAVED, zpráva uživateli.
- Nápověda aplikace má sekce "All-Day Battery Life Tips" a "Forgot to stop recording".

### 2.4 Automatika
- **Žádný auto-start ani auto-pauza podle rychlosti** jsem nenašel; pauza je uživatelská (tlačítko, notifikace).
- Automatická pauza při přechodu přes půlnoc (jiný kalendářní den).
- **Zpětný ořez po záznamu** ("Recording Trimmed", nabídka editoru): detektor jízdy autem (DriveDetector) s hysterezním skóre hledá na konci dne ("drive away") rychlou přímou jízdu (průměr >= 5 m/s, min >= 2,5 m/s, stálý azimut v průměru <= 10 stupňů, poměr přímá vzdálenost / dráha > 0,8, dráha >= 100 m, skóre >= 0,55 po >= 5 min, vzdálenost od střediska > 3 km); bere se jen pro lyže. Konec záznamu se ořízne před touto jízdou. Zahrnuje i zapomenuté stopnutí.
- Uživatel může potom editovat časovou osu: změna typu úseku, rozdělení, smazání, přidání jízdy/lanovky.

### 2.5 Zálohy a obnovení po zabití procesu
- Každý přijatý bod se dopisuje do souboru (adresář bez zálohování `ActivityBuffers`), tj. log je vždy aktuální.
- Stav procesoru (úseky, cluster, filtr, metadata) se pravidelně serializuje do JSON zálohy `InProgressActivity.backup` + zvláštní záloha metadat. (Přesnou periodu zálohy jsem nezjistil.)
- Obnovení po startu služby: pokud existuje záloha a příznak "poslední příkaz byl záznam", stav se načte a poslední bod zálohy se porovná s logem; pokud je v logu nad 10 s novějších bodů, **přehrají se** (znovu vloží se body za posledním zpracovaným). Nedojde-li k tomu, služba se zastaví.
- "Použitelnost obnovy": log musí trvat >= 300 s, souhrnná dráha po 20s krocích >= 100 m a >= 1/3 bodů musí mít hAcc a vAcc <= 60 m. Jinak se rozpracovaný záznam nabídne jen jako banner.
- Pauza a mezera: po uživatelské pauze vloží aplikace ignorující přepis pro mezeru >= 30 s (Q3).

## 3. Parametry

| Parametr | Orientačně zaznamenaná hodnota (ověřit na vlastních datech) | Jednotka |
|---|---|---|
| Požadavek GPS | 0 ms / 10 m | - |
| Wake lock | částečný, max. 8 | h |
| Mezera po pauze pro "ignore" | 30 | s |
| Min. délka použitelné obnovy | 300 s, 100 m, 1/3 dobrých bodů | - |
| Drive-away: průměr / min / dráha | >= 5 / >= 2,5 / >= 100 | m/s / m/s / m |

## 4. Okrajové případy a slabá místa

- Filtr 10 m schová drobný pohyb, ale také zpozdí rozpoznání zastavení (cluster potřebuje body).
- Výpadek služby při vysoké agresivitě správce baterie: aplikace obnovuje ze zálohy a z logu, ale bod mezi zabitím a obnovením chybí (mezera >= 20 min = dělení úseku; Q8).
- Auto-ořez se týká jen lyžování (downhill).

## 5. Co z toho nepůjde na Lumii 1020

- Android foreground service / wake lock: na WP8.1 jiné API (Silverlight běží na pozadí jen jako "location tracking app" s `RunningInBackground`); vzorkování 1 Hz (ne 10 m) si můžeme zvolit, ale 10 m filtr (`MovementThreshold` na `Geolocator`) existuje i tam a je to stejná úspora.
- Zálohování stavu: stačí průběžně zapisovat body do souboru (u nás už je) a stav analyzátoru počítat z logu při startu (levnější než serializace stavu).
- Drive-away detektor je přenositelný (čistě z GPS), ale nepotřebný pro MVP.

## 6. Jistota

- Poskytovatel, parametry, wake lock, stavy: **vysoká**.
- Zálohy/obnova: **střední** (frekvence zálohy a některé koroutinové větve nečteny).
- Pauza zastavuje GPS: **střední** (odvozeno z resume; vlastní kód koroutiny nečten).
- Absence auto-pauzy/auto-startu: **střední až vysoká** (nenalezeno, neznamená důkaz).
