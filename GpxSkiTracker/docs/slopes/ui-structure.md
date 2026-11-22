# Slopes: struktura uživatelského rozhraní (inspirace pro Windows Phone / Metro)

Zdroj: navigační grafy, layouty a menu z balíčku verze 2026.16 a ověření na snímcích obrazovky v `docs\..\slopes\*.jpg`. Popis je vlastními slovy. Nezahrnuje předplatné, přihlášení, API ani analytiku. Čísla (výšky, počty) jsou orientační.

## 1. Celková architektura

- **Jedna aktivita**, uvnitř jeden navigační hostitel (grafy po záložkách) a **spodní navigace**. Obrazovky jsou fragmenty.
- **Mapa je vždy podklad.** Na většině hlavních obrazovek je mapa na celé obrazovce a obsah je ve **spodním panelu (bottom sheet)** nad ní. Panel obsahuje seznam (rychle recyklovaný), mapa nad ním se při změně výšky panelu přizpůsobuje (kamera se posouvá, aby cíl nezakrýval panel).
- Spodní navigace má v menu **5 položek**: Logbook, Resorts, Record, Friends, Account. Ve skutečném UI jsou vidět **4 záložky** (Logbook, Resorts, Friends, Account) a "Record" je **rozšířené plovoucí tlačítko (FAB) s textem** vpravo nad spodní lištou, viditelné nad panelem na hlavních záložkách.

```
+--------------------------------------+
| [vrstvy]   mapa na celou obrazovku   |
| [3D/2D]                              |
| [kompas]                             |
|                                      |
|======== rukojeť panelu ==============|
| Logbook               [hledat] [ : ] |
| ...seznam...                         |
|                       ( o Record )   |  <- FAB
+--------------------------------------+
| Logbook | Resorts | Friends | Account|
+--------------------------------------+
```

## 2. Navigační graf (strom)

```
Spodní navigace
├─ Logbook (start)
│    ├─ hledání v logbooku
│    ├─ souhrn sezóny (overall) ── kalkulačka hodnoty permanentky
│    ├─ souhrn dne (summary) ──┬─ časová osa (timeline)
│    │                          │     ├─ porovnání jízd (compare)
│    │                          │     └─ fotky (karusel)
│    │                          ├─ úprava aktivity ── editor časové osy
│    │                          ├─ porovnání jízd
│    │                          └─ fotky
│    ├─ ruční vytvoření aktivity
│    └─ výlety: nadcházející / minulý / sestavit výlet
├─ Resorts
│    ├─ seznam středisek ── detail střediska ── mapy střediska (papírová mapa, prohlížeč)
│    │                          └─ sestavit výlet
│    └─ kolektivy (skupiny středisek)
├─ Record (FAB; samostatná obrazovka záznamu)
│    └─ mapy střediska
├─ Friends
└─ Account
     ├─ účet: registrace / přihlášení / správa / profil / změna hesla
     ├─ nastavení aplikace ── upozornění, volby pro vývojáře
     ├─ offline mapy
     ├─ integrace (zálohy, Strava, Garmin, Ikon)
     ├─ řešení potíží, poděkování (licence), obchod s předměty
     └─ informace o prémiové verzi / rodina
Onboarding (jen první start): uvítání -> poloha -> účet -> přátelé v okolí -> zkušební období
```
Zpětné tlačítko: vrací po zásobníku **uvnitř záložky**; každá záložka má svůj zásobník (globální akce "přejdi na záložku" přepínají mezi nimi). Detaily (souhrn dne, časová osa, detail střediska) jsou **samostatné celé obrazovky** s tlačítkem Zpět v kruhu vlevo nahoře nad mapou. Záložky jsou "kořeny".

## 3. Mapové obrazovky

### 3.1 Společné ovládací prvky nad mapou
Vpravo nahoře svisle (kruhová tmavá tlačítka): **volby mapy** (ikona vrstev: styl, budovy, trasa, přátelé, zavřené sjezdovky), **2D/3D**, **kompas** (azimut a návrat k severu). Vlevo nahoře: **zpět** (na detailech). Na obrazovkách se seznamem při pohybu mapou zhasne scrim. Dole vlevo značka mapového poskytovatele.

### 3.2 Spodní panel
Chování je standardní materiálový panel: rukojeť nahoře, zaoblené rohy, nelze úplně skrýt; má tři stavy (sbalený ukazuje hlavičku a první řádky, rozbalený plný seznam; střední stav jsem nepotvrdil). Přepíná se tažením nebo klepnutím na hlavičku; panel ignoruje tažení nad grafem nadmořské výšky (aby graf šel rolovat samostatně). Obsah:
- **Logbook:** hlavička "Logbook" + hledání + menu "tři tečky"; řádek profilu (avatar, "Recorded: N DAYS", "Vertical: N m", tlačítko grafu statistik); sekce **Upcoming** (výlety, "Add Trip", prázdný stav "No Upcoming Trips" s ikonou letadla); poté sezóny (např. "2026/27 Season") s kartami jednotlivých dní.
- **Resorts:** hlavička + hledání + řazení; seznam karet středisek (logo, jméno, země, mini sloupcový graf týdne P-Ú-S-Č-P-S-N-P s počtem dní; aktuální den zvýrazněn).
- **Resort detail:** jméno + země + menu; tři kulatá akční tlačítka (Explore, Paper Map, Download); chipy statistik (Vertical, Trails, Base Alt; vodorovně rolovatelné); sekce Conditions (počasí: dnes večer/přes den/sníh); komunita; mapa zobrazuje lanovky a sjezdovky, ikony občerstvení/WC/záchranka a pojmenované linie.

### 3.3 Co se mění podle stavu záznamu
```
 nečinný       : Record FAB; v panelu Logbook
 STARTING      : tlačítko Start (hledá se polohu), zpráva "Having Trouble Finding You" při potížích
 RECORDING     : aktivní pohled; tlačítka Pauza a Finish
 PAUSED        : tlačítko Pokračovat (resume) a Finish; notifikace s Pokračovat/Ukončit
 UNSAVED       : po Finish dialog dokončení (viz 4.3)
 finished      : záznam se objeví jako karta v Logbooku; detail = souhrn dne
```

## 4. Obrazovka záznamu (Record)

### 4.1 Prvky v pořadí (shora dolů)
1. Mapa na celou obrazovku (sleduje polohu, volitelně režim sledování: severně/po směru, 2D/3D).
2. Ukazatel **síly GPS** (malý indikátor).
3. Pravý sloupec: volby mapy, 2D/3D, režim sledování.
4. Informační karta (zprávy: poloha vypnutá, chyba polohy, potíže s nalezením) s tlačítkem akce a křížkem.
5. Dole **spodní blok**:
   - nečinný: **vodorovný pohled aktivit** + tlačítko nastavení (rychlé nastavení: radar/kompas, přepínač sdílení polohy);
   - aktivní: **vyhledávací lišta střediska** + menu tří teček (Troubleshooting, Papírové mapy, Sdílet polohu); tři dlaždice (Přátelé v okolí, **Statistika po jízdách**, Horská služba); **vodorovně rolovatelný pruh statistik**: počet jízd, vertical, (stoupání, skrytá položka u backcountry), aktuální výška, top speed.
6. Hlavní ovládání: **Start / Pauza / Pokračovat / Finish** (čtyři tlačítka, zobrazuje se jen platná dvojice).
7. Panel se **seznamem jízd** (každý řádek: název, vertical, vzdálenost, top speed, průměrná rychlost, trvání) při rozbalení.

### 4.2 Ochrana před nechtěným ukončením
Nenašel jsem podržení tlačítka ani potvrzovací dialog na samotném "Finish"; místo toho po klepnutí na Finish záznam přejde do stavu **UNSAVED** (data zůstanou, nezmizí) a uživatel dostane **dialog dokončení** (Uložit); zahodit lze samostatně. Zapomenuté stopnutí řeší automatické ořezání jízdy autem na konci (viz Q7) a obnova rozpracovaného záznamu po pádu (banner). Nástroj proti nechtěnému stopnutí je tedy **možnost vrátit/obnovit**, ne zábrana.

### 4.3 Dialog dokončení
Velký nadpis "Great job" s celoživotní vertikálou, pole poznámek, výběr **podmínek sněhu** (čipy ve zalamovaném řádku), tlačítko Uložit, konfety.

## 5. Souhrn dne, časová osa, editor

### 5.1 Souhrn dne (od shora)
```
[zpět]
hlavička (název, datum, středisko) -- menu
vodorovný pruh statistik: Recorded N RUNS | Vertical | Distance | ...
citát/popis ("Hmla")  [volitelné]
dlaždice nej-hodnot (2x2): Top Speed | Tallest Run | Peak Alt | Longest Run  (klepnutí -> časová osa na ten okamžik)
barevný pruh času dne (červené jízdy, šedé lanovky) + 3 součty: čas sjezdů, čas na lanovkách, "zzz" ostatní
tipy / fotky
přehledová mapa dne
sekce porovnání jízd (srovnání s přítelem) a "Rode With" (kamarádi, s nimiž jsem jel)
kondice (tep, kalorie, jen když je zdroj zdraví)
```
Čas sjezdů, čas na lanovkách a "ostatní" jsou **tři součty** pro celý den; zbytek ("zzz") je stání, pauzy, přesuny.

### 5.2 Časová osa (timeline)
Mapa + dolní zásobník:
- **tlačítko přehrávání** (play/pause), rychlost přehrávání, "přeskočit lanovky", zastavení, rámování trasy;
- dolní zásobník: štítek aktivní položky, sdílení, menu; **přepínač Overview / Analyze / Vitals** (segmentované tlačítko);
- **posuvná časová osa**: sloupky jízd (červené) a lanovek (šedé) v jedné vodorovné stopě, nad nimi graf (výška/rychlost); uprostřed **ukazatel času** (trojúhelník + čas "09:26:53"): táhnete osu pod pevným ukazatelem (scrubbing), mapa ukáže bod a stopu a statistiky se přepočítají na vybranou jízdu;
- statistický pruh nad osou: v Overview tři hodnoty nahoře a tři dole, v detailu dvě; u lanovky štítek s jejím jménem.
### 5.3 Editor časové osy
Samostatná obrazovka s lištou nástrojů: mapa nahoře, rolovací osa, tlačítka **Změnit typ / Rozdělit / Smazat** (aktivní po výběru úseku), nápověda "klepněte na lanovku nebo jízdu pro úpravu, nebo přidejte". Typy: jízda / lanovka / stoupání. Mazání: jen tento, tento a vše před/po. Varování, že v úseku je málo přesných GPS dat.

## 6. Account a nastavení
Seznam položek (hlavička Settings): řádek uživatele (avatar, "Edit account, friends, profile" nebo "Sign up or log in"), nastavení aplikace (téma Světlé/Tmavé/Podle úsporného režimu, jednotky, energie, soukromí), upozornění, offline mapy, integrace, řešení potíží, nápověda a podpora, "co je nového", odkazy na sociální sítě, ohodnotit. Podstránky mají klasickou lištu se šipkou zpět.

## 7. Opakující se vzory
- **Rolovatelný vodorovný pruh "chipů" se statistikou** (ikona + popisek + hodnota + jednotka malými kapitálkami).
- **Dlaždice klepnutelné** (šipka vpravo) vedou na místo na mapě/časové ose.
- **Segmentované přepínače** (Overview/Analyze/Vitals) a **čipy** (podmínky sněhu).
- **Prázdné stavy** s ikonou a jednou větou ("No Upcoming Trips", prázdný logbook s výzvou začít záznam, "No friends are recording here").
- **Dialogy a panely:** dialogy spodní lišty (výběr střediska, volby mapy, rychlé nastavení), potvrzovací dialogy s dvěma tlačítky, informační karty se zavřením.
- **Menu tří teček** v pravém horním rohu záhlaví panelů (Logbook, resort, záznam, časová osa).
- **Kruhová tmavá tlačítka nad mapou** s ikonou, bez textu.
- **Barevné kódování:** červená = jízda, šedá = lanovka, bílá/světlá = ostatní; akcent modrý; tmavé téma je výchozí.

## 8. Co z toho dává smysl pro Windows Phone aplikaci (Metro) a co ne

| Prvek Slopes | Pro WP8.1 / Metro |
|---|---|
| Mapa jako podklad a obsah v dolním panelu | **Ano, jinak:** Pivot/Panorama s mapou jako jednou stránkou, nebo mapa nahoře a pod ní seznam. Bottom sheet s třemi výškami není na WP8.1 standardní; lze udělat panel taženým Thumb/ScrollViewer nebo AppBar. |
| Spodní navigace se 4 záložkami | **Pivot nebo Panorama** (Logbook / Střediska / Záznam / Nastavení) je domácí vzor Metra; ApplicationBar nese max. 4 ikony. |
| FAB "Record" | **ApplicationBar tlačítko** "Record" (kruhová ikona) nebo velká dlaždice na stránce záznamu. |
| Obrazovka záznamu: mapa + pruh statistik + Pauza/Finish | **Ano:** velká čísla (Metro typografie), tlačítka v ApplicationBar (Pause/Finish), minimum prvků kvůli čitelnosti na slunci. |
| Pruh barevných bloků dne (jízdy červeně, lanovky šedě) | **Ano**, krásně sedí k Metru (ploché barevné bloky); časová osa se scrubováním pod pevným ukazatelem se dobře implementuje přes ScrollViewer. |
| Dlaždice nej-hodnot (Top Speed...) | **Ano:** mřížka dlaždic jako Metro; klepnutí vede na časovou osu. |
| Dialog dokončení (poznámky, podmínky sněhu) | **Ano**, jako samostatná stránka nebo ContentDialog; konfety ne. |
| Kruhová tlačítka nad mapou, 3D a kompas | Zjednodušit: jedno tlačítko "sledovat polohu", 3D ne. |
| Editor časové osy (změna typu, rozdělení, smazání) | **Ano a užitečné** (opravy chybné klasifikace); přes ApplicationBar a výběr bloku. |
| Přátelé, sdílení polohy, sociální části, obchod, integrace, onboarding | **Ne** pro MVP. |
| Papírové mapy, offline mapy, stahování, 3D budovy | **Ne** (dlouhodobě možné: offline dlaždice). |
| Ochrana proti nechtěnému stopnutí | Přidat **potvrzení** nebo "držet k ukončení" (Slopes ho nemá, ale na Lumii s rukavicemi je užitečné); obnova rozpracovaného záznamu je nutnost (viz Q7). |
| Porovnání jízd, přehrávání ("replay") | Replay jako později: stačí posun ukazatele po časové ose. |

## 9. Jistota
- Struktura navigace, položky menu a layouty: **vysoká** (přímo z XML a snímků).
- Stavy panelu (počet a výšky): **střední** (materiálové chování, přesné stavy nečteny).
- Obsah 3-tečkových menu u Logbooku a souhrnu: **nenalezeno** v rámci této analýzy.
- Chování tlačítka Finish (žádné podržení): **střední** (v layoutu žádný poslech dlouhého stisku, potvrzení se mohlo skrývat v kódu).
