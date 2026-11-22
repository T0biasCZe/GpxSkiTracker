# Q1. Klasifikace úseků: sjezd / lanovka / čekání / pěší stoupání / přesun

Poznámka k číslům: všechny číselné hodnoty v této kartě jsou **orientačně zaznamenané hodnoty (ověřit na vlastních datech)**. Zdroj je statická analýza dekompilátu verze 2026.16, ne měření.
Pojmy: "bod" = jeden GPS vzorek, "úsek" = segment (souvislá jízda/lanovka/stoupání), "okno" = posledních 10 bodů (ne sekund).

## 1. Problém a vstupy

Cíl: z proudu GPS bodů průběžně (online, při záznamu) vyrábět seznam úseků typu SJEZD (run), LANOVKA (lift), PĚŠÍ STOUPÁNÍ (user ascent = hike/skin). Vše ostatní (stání, fronta, přesun po rovině, chůze na rovině, jízda busem) **není samostatný typ úseku**: je to buď vyříznuto jako "dwell cluster" (viz níže), nebo zůstane úsek typu neznámý, který je zahozen jako neplatný nebo pohlcen sousedem.

Vstup na jeden bod (z Android Location):
- čas, lat/lon, nadmořská výška z GPS (m), horizontální přesnost hAcc (m), vertikální přesnost vAcc (m), Doppler rychlost (m/s), azimut pohybu (°), případně přesnost azimutu;
- v procesoru už neprochází surový bod, ale bod po filtru (Q3), jehož rychlost je "3D" (viz Q4);
- frekvence: požadavek na GPS je 0 ms / 10 m (Q7), tj. v klidu bodů málo, při jízdě zhruba 0,3 až 1 Hz;
- databáze resortu: u lanovek jen **počáteční a koncový bod** (přímka dolní stanice -> horní stanice), typ a kapacita. Dráha (polyline) lanovky ani sjezdovek se při klasifikaci nepoužívá.

Kde Slopes rozhoduje: ve třech vrstvách, v tomto pořadí na každý nový bod:
1. detektor stacionárního clusteru (stání) - předfiltr;
2. úsek (state machine) s několika nezávislými "skórovači" typů a hysterezí;
3. po dokončení úseku: ořez začátku/konce, kontrola platnosti, slučovací pravidla.

## 2. Postup krok za krokem

### 2.1 Stacionární cluster ("dwell")

Pomalé body (Doppler rychlost <= 2,5 m/s) tvoří uzly; rychlejší bod cluster rovnou ukončí/nezakládá. Uzel s alespoň N sousedy v okruhu R spustí cluster.
- sjezd/lyže: R = 30 m, N = 3; backcountry: R = 20 m, N = 8;
- konec clusteru: nový bod je dál než 80 m od všech "kvalifikovaných" uzlů; nebo bod je rychlý (> 2,5 m/s) a cluster běžel; nebo více než třetina uzlů má průměrnou rychlost sousedů > 0,5 m/s a nový bod je dál než 80 m (lidé se rozešli/pohybuje se);
- dokud cluster běží, body se do úseku **nepodávají**;
- po skončení clusteru se body uvnitř clusteru **vyřežou ze seznamu zpracovaných bodů** (časová díra v čase). Tím mizí fronta u lanovky, oběd, focení, čekání na kamaráda. Začátek a konec clusteru se ještě upravuje podle lanovek v okolí (cluster blízko dolní stanice 35 m = fronta, konec clusteru se posune na bod, kde se začalo jít po směru lanovky v tolerance 50 stupňů);
- cluster delší než 1200 s (20 min) se zpracovává zvláštní větví (nejspíš jako pauza mezi úseky; přesné zacházení s body jsem v poškozeném dekompilátu nerozluštil, viz jistota);
- pokud uvnitř vyřezávaných bodů ležel "možný konec" běžícího sjezdu, úsek se **přepočítá od začátku z bodů bez clusteru** (konec sjezdu se tak položí před stání).

### 2.2 Úsek: čtyři skórovače + stupně jistoty

Každý úsek má jeden aktuální typ a "stupeň jistoty" `UNKNOWN < TENTATIVE < PROVISIONAL < CONFIRMED`. Souběžně běží skórovače (každý má vlastní okno posledních 10 bodů a vlastní časovač):

**a) SKÓRE SJEZDU** (součet 0 až 1,0):

```
rate   = (alt_poslední - alt_první) / (t_poslední - t_první) * 60      [m/min]   (okno 10 bodů)
S_run  = 0
pokud rate < -2:           S_run += 0,45 * min(|rate| / 6, 1)
v = průměr Doppler rychlosti v okně
pokud v >= 1,5:            S_run += 0,35
jinak pokud v >= 0,8:      S_run += 0,35 * (v - 0,8) / 0,7
pokud úsek nemá žádného kandidáta lanovky:  S_run += 0,2
```

**b) SKÓRE LANOVKY** (součet až 1,15; váhy sjezd/lyže):

```
+0,30   pokud segment už "začal sledovat" některou lanovku z DB (vzdálil se >= 40 m od dolní stanice po směru lanovky ±30 stupňů)
+0,25 * (1 - sigma_kruhová / 35)   pokud sigma_kruhová < 35 stupňů
        (kruhová směrodatná odchylka azimutů v okně; konstantní směr = lanovka)
+0,25   pokud rate > 3 m/min (stoupání)
+0,20 * f    kde f = podíl bodů s rychlostí 1,5 až 8,5 m/s v okně, pokud f >= 0,55
+0,15 * (1 - CoV / 0,45)  pokud CoV < 0,45
        (CoV = směrodatná odchylka / průměr délek mezi po sobě jdoucími body = hladkost)
```
Pro backcountry/snowcat: práh stoupání 5 m/min, bez váhy "footprint" (0), práh jistoty 0,7 a doba 40 s.

**c) SKÓRE PĚŠÍHO STOUPÁNÍ** (hike/skin):

```
+0,45 * min(rate / (3*3), 1)   pokud rate >= 3 m/min
+0,35 * f_pomalu               f = podíl bodů s rychlostí 0,5 až 1,5 m/s, pokud f >= 0,55
+0,20                          pokud nejsou kandidáti lanovky
```
Brány (sjezd/lyže všechny povinné): žádná shoda s lanovkou, CoV >= 0,15 (chodecká nepravidelnost), průměr rychlosti úseku <= 1,5 m/s, a "svahová zbroj": cesta >= 30 m, přímá vzdálenost >= 18 m, max hAcc <= 100 m a poměr převýšení/cesta >= 0,15 dvakrát po sobě. Backcountry: práh stoupání 2 m/min, jistota 0,55, 50 s, brány vypnuté.

**d) skórovač snowcat** (jen sport Snowcat): samostatná logika, nečtena do hloubky.

**Mapování skóre na stupeň jistoty (hystereze), stejné pro všechny:**

```
skóre >= prahCONFIRMED:  spustí se časovač
        časovač >= doba   -> CONFIRMED
        jinak             -> PROVISIONAL (lanovka: PROVISIONAL jen když 10 s po sobě rychlost >= 2 m/s, jinak TENTATIVE)
0,4 <= skóre < prahCONFIRMED:
        pokud už CONFIRMED a skóre >= prahCONFIRMED - 0,1 -> zůstane CONFIRMED
        jinak -> PROVISIONAL (časovač se vynuluje)
0,2 <= skóre < 0,4:   TENTATIVE (nižší stupeň se nepovyšuje; z vyššího se snižuje jen při skóre < 0,3)
skóre < 0,2:          časovač se vynuluje; skóre < 0,1 -> UNKNOWN
```
Práh CONFIRMED / doba: SJEZD 0,65 / 20 s (hystereze 0,55); LANOVKA 0,6 / 25 s (backcountry 0,7 / 40 s); STOUPÁNÍ 0,65 / 30 s (backcountry 0,55 / 50 s).

### 2.3 Počáteční typ úseku a změna typu

- nový úsek začíná jako UNKNOWN;
- pokud bod leží do 35 m od dolní stanice nějaké lanovky z DB a je blíž k dolní než k horní stanici (nebo do 70 m s velmi přesným promítnutím na osu lanovky, boční odchylka < 12 m, lanovka >= 150 m), stává se tato lanovka **kandidátem** a úsek hned dostane typ LANOVKA ("Starting close to lift");
- pokud bez kandidáta ujede úsek >100 m: stoupl-li o > 1 m, je LANOVKA, jinak SJEZD;
- politika přechodů po každém bodě (zjednodušeně):
  - typ UNKNOWN: nic;
  - aktuální typ je CONFIRMED: zůstává;
  - jinak se hledá jiný typ ze seznamu {LANOVKA, SJEZD, STOUPÁNÍ} s CONFIRMED a **vyšším** stupněm než aktuální. Úsek typu LANOVKA lze přepnout jen na STOUPÁNÍ (nikdy přímo na SJEZD);
  - nalezený cíl: pokud úsek urazil < 100 m, **překlasifikuje se** na místě; jinak se **ukončí** (END) a nový úsek začne od konce starého. Typ se tedy po 100 m už nemění, mění se jen tím, že začne další úsek;
- STOUPÁNÍ může vzniknout i "bootstrapem": ze stavu UNKNOWN/LANOVKA, když skórovač stoupání je >= 70 s v PROVISIONAL, lanovka je nižší než PROVISIONAL a průměrná rychlost úseku <= 2 m/s; nebo kumulativním důkazem (převýšení >= 25 m, cesta >= 60 m, převýšení/cesta >= 0,05, rychlost < 0,5, stoupání >= 5 m);
- dokončený úsek LANOVKA bez shody s DB, > 100 m cesty, převýšení >= 25 m, poměr převýšení/cesta < 0,15, max rychlost <= 2,5 m/s, trvání >= 240 s, stoupání >= 5 m se zpětně překlasifikuje na STOUPÁNÍ ("walking-pace shallow climb").

### 2.4 Konec úseku a zpětné datování

Úsek se neukončuje v okamžiku rozhodnutí (to by bylo o 20 až 25 s pozdě), ale v bodě, který se průběžně zaznamenává jako "možný konec":

**Sjezd:**
- "možný konec" se nastaví, jakmile je výška nového bodu **vyšší** než výška bodu o dva zpět (začíná stoupání): značka = bod o dva zpět;
- po vzdálení od značky o > 100 m: pokud je výška o > 7 m nad značkou, sjezd **skončil v bodě značky**; jinak se značka zahodí ("Run did not end. Keep going") - tím se potlačují **phantom runs** (malé stoupání uvnitř sjezdu: do 7 m a 100 m se sjezd nepřeruší);
- značka se také zruší, pokud výška klesne pod výšku značky a nejsou kandidáti lanovky;
- při pomalém bodě (< 6 m/s) do 25 m od dolní stanice lanovky se značka nastaví na aktuální bod;
- pokud úsek sleduje lanovku (od značky > 50 m ve směru lanovky ±15 stupňů), končí v bodě značky ("tracking with lift").

**Lanovka:**
- bez shody s DB: značka = bod maximální výšky úseku, nastavuje se jakmile aktuální výška klesne pod maximum; po vzdálení > 100 m a stálém poklesu skončí lanovka v bodě maxima ("Lift ended"); vrátí-li se výška k maximu, značka se zruší;
- se shodou s DB: lanovka končí, když byl bod do 45 m od horní stanice a pak se začal vzdalovat (nejbližší bod k horní stanici je konec) a segment už se hnul od dolní stanice > 40 m;
- opuštění trasy: pokud se úsek odchýlí od osy kandidátní lanovky o > 45 stupňů a > 50 m od nejlepšího začátku a není to kabelový průjezd, kandidát se zahodí ("Got off course"); bez kandidátů se typ vrací na UNKNOWN (pokud nebyl určen z dat);
- pokud úsek nemá >= 5 po sobě jdoucích bodů s azimutem v tolerance 25 stupňů od dominantního směru (40 % bodů), vnitřní ořez se nezdaří.

**Společná zásada:** po rozhodnutí o ukončení se bod konce **posune zpět** na začátek zlomu, zbylé body (od konce) se vrátí a **přehrají do nového úseku**. Takže začátek nového úseku je "zpětně datován" na skutečný zlom (cca 20 až 40 s před tím, než to systém věděl).

### 2.5 Ořez začátku a konce (po ukončení; trimování fronty)

Úsek si uchovává celý seznam bodů a navíc seznam "doporučených" bodů (ořez). Statistiky se počítají jen z doporučených bodů.

**SJEZD:**
- konec: ve smyčce od začátku hledá mezeru >= 60 s bez dat, po které je průměrná rychlost zbytku < 1,8 m/s; konec se posune před mezeru (GPS ticho dole);
- začátek: odříznou se pomalé body na začátku: začátek se posune na poslední bod s rychlostí < 2,0 m/s před prvním bodem s rychlostí > 2,5 m/s (člověk stojí/pomalu se rozjíždí);
- konec zprava dozadu: konec se posune na nejranější bod s rychlostí < 2,0 m/s v "ocase" blízko konce (do 150 m od posledního bodu, v pásmu výšky 5 m, při převýšení úseku > 100 m 20 m);
- celkově: ořez fronty na začátku a vyjetí/čekání na konci.

**LANOVKA:**
- se shodou s DB: úsek se ořízne na rozsah od prvního bodu "u dolní stanice" (nebo prvního bodu s rychlostí >= 1,5 m/s a azimutem v ±45 stupňů od osy lanovky) po poslední bod "u horní stanice" (do 45 m); pokud je lanovka krátká (< 100 m), konec se vrátí před >60 s mezeru;
- bez shody: dominantní směr (klastrování azimutů do 15 stupňů, nejpočetnější klastr s > 40 % bodů) -> začátek = první bod s 5 po sobě jdoucími body v ±25 stupních, konec = poslední bod s výškou maxima.

### 2.6 Platnost úseku (po ukončení)

Úsek je platný jen pokud:
- typ není UNKNOWN; první a poslední bod jsou od sebe > 1 s; v konečném výsledku navíc trvání > 20 s;
- **SJEZD:** přímá vzdálenost začátek-konec >= 100 m; úbytek výšky > 0; (úbytek < 20 m a vzdálenost < 200 m) = neplatné ("short shallow"); (úsek ještě ukončen, úbytek < 30 m, vzdálenost < 150 m, průměrná rychlost < 5 m/s) = neplatné; a dále musí platit alespoň jedno z: max rychlost > 6 m/s, průměrná > 3 m/s, úbytek > 50 m;
- **LANOVKA:** (trvání <= 60 s a průměrná rychlost > 6 nebo < 0,01 m/s a bez shody s DB) = "falešná mini lanovka uvnitř sjezdu"; krátká (< 100 m) lanovka vyžaduje shodu s DB, pokrytí >= 50 % délky lanovky, rychlost <= 2 m/s (cesta/čas) a převýšení >= 6 m; bez shody musí rozsah výšky >= 20 m; pokud cesta > 3x délka lanovky (<100 m), je to "carpet loiter" a neplatí;
- **STOUPÁNÍ:** rozsah výšky >= 40 m, nebo (>= 25 m, přímá vzdálenost >= 60 m, max rychlost <= 3,5 m/s a čisté převýšení >= 5 m).

### 2.7 Slučovací pravidla (osm, v tomto pořadí; první splněné vyhrává)

Po určení nebo revizi typu a po ukončení úseku se porovná aktuální úsek `C` s předchozím `P` a předpředchozím `PP`. Všechna pravidla vyžadují, aby oba úseky byly "slučitelné" a mezera mezi nimi < 1200 s:

| # | Pravidlo | Podmínka (zjednodušeně) | Akce |
|---|---|---|---|
| 1 | stejný typ za sebou | C.typ == P.typ; pokud to není lanovka, výškový skok mezi koncem P a začátkem C < 100 m | C se pohltí do P |
| 2 | dvě lanovky stejného jména | oba LIFT a shodná lanovka z DB | pohltit do P |
| 3 | UNKNOWN do předchozího | C je UNKNOWN | pohltit do P |
| 4 | "ořízli jsme konec sjezdu kvůli krátkému stoupání" | C=LIFT, P=RUN, oba rychlost > 2 m/s, P není platný, konec P ne víc než 10 m pod koncem C, C > 40 m | pohltit do P |
| 5 | "akce přeříznutá napůl" | PP a C stejný typ, P jiný a neplatný nebo (C=LIFT a rozdíly azimutu <= 20 stupňů) | P se pohltí do PP (C pokračuje) |
| 6 | "lanovka přeříznutá propadem" | P=LIFT, výška konce C do 20 m od max výšky P, rozdíl azimutů < 20 stupňů (<180 pro backcountry/cat) | pohltit |
| 7 | "stoupání přeříznuté propadem" | P=STOUPÁNÍ, konec C do 20 m od max výšky P (jen backcountry/cat) | pohltit |
| 8 | "duch snowcatu před první jízdou" | jen CAT | zaměnit za LIFT |

Slučování probíhá i "eager" (hned po revizi typu živého úseku), ne až na konci dne.

### 2.8 Přerušení mezerou

Pokud mezi posledním bodem a bodem o dva zpět uplyne >= 1200 s, úsek se ukončí na bodě před mezerou.

## 3. Stavový diagram

```
         nový bod
            |
   [dwell cluster?] --ano--> body se nepředávají; po konci clusteru se vyříznou
            |ne
            v
        +--------+   blízko dolní stanice (35 m)      +--------+
        |UNKNOWN |----------------------------------->| LIFT   |
        +--------+   >100 m a stoupl > 1 m            +--------+
            |        >100 m a nestoupl               /    ^   \
            |                                       /     |    \ (pomalá chůze, bootstrap)
            v                                      v      |     v
        +--------+   CONFIRMED jiného typu    +--------+  |   +-----------+
        |  RUN   |<-----------------------   |  END   |  |   | USER_ASC. |
        +--------+   (<100 m: překlasifikace)|SEGMENT |  |   +-----------+
            ^         (>=100 m: konec + nový) +--------+--+
            |__________ LIFT -> RUN se nikdy nepřepíná přímo; lanovka se ukončí
                          a sjezd vznikne jako nový úsek.

   Stupně jistoty každého typu:  UNKNOWN -> TENTATIVE -> PROVISIONAL -> CONFIRMED
   (nahoru jen s časovačem; dolů s hysterezí 0,1)
```

## 4. Parametry (shrnutí)

| Parametr | Orientačně zaznamenaná hodnota (ověřit na vlastních datech) | Jednotka |
|---|---|---|
| Okno skórování | 10 | bodů |
| Cluster: poloměr / min. sousedů / ukončení | 30 (20 backcountry) / 3 (8) / 80 | m / ks / m |
| Rychlost pro uzel clusteru | <= 2,5 | m/s |
| Dlouhý cluster | >= 1200 | s |
| Skóre sjezdu: práh / doba / váhy | 0,65 / 20 / 0,45+0,35+0,2 | - / s |
| Skóre lanovky: práh / doba / váhy | 0,6 / 25 / 0,3+0,25+0,25+0,2+0,15 | - / s |
| Skóre stoupání: práh / doba | 0,65 / 30 | - / s |
| Stupně (tentative/provisional/hystereze) | 0,2 / 0,4 / 0,1 | skóre |
| Rozhodnutí bez DB po uražení | 100 | m |
| Minimální cesta sjezdu | 100 | m |
| Phantom run: zdvih / vzdálenost od značky | 7 / 100 | m |
| Přerušení mezerou | 1200 | s |
| Min. délka úseku ve výsledku | 20 | s |

## 5. Okrajové případy a slabá místa

Ošetřeno: krátké stoupání v sjezdu (phantom); fronta (cluster); GPS ticho (mezera >= 60 s v ořezu); dvojice úseků přeříznutých malým propadem (merge); lanovky bez DB (heading + stoupání); pomalé hloubkové stoupání (hike); koberec/pás (krátké lanovky, kontrola pokrytí a "loiter").

Slabiny: skóre jsou odvozená z nevyhlazených výšek prvního a posledního bodu okna (šum GPS výšky ovlivní stoupání); skórování nezná akcelerometr; rozhodovací pravidla jsou hustá a navzájem provázaná; typ lanovky v DB je jen přímka mezi stanicemi, takže zakřivené lanovky se hůř párují; bez DB (neznámé středisko) funguje jen heading/stoupání.

## 6. Co z toho nepůjde na Lumii 1020

- DB resortu s lanovkami (dolní/horní stanice) máme jen pro Jasnou a ručně; pravidla s `lift_match` musíme udělat volitelná (bez DB zůstanou heading + stoupání + rate).
- Barometr se ve skórování nepoužívá (jen GPS výška), takže nic nechybí.
- 1 Hz GPS dává podobné vstupy jako Slopes (jen bez filtru 10 m). Okno 10 bodů tedy bude ~10 s, ne několik desítek sekund; prahy je třeba přepočítat na čas.
- Navíc máme akcelerometr/gyro 50 Hz: rozptyl zrychlení rozliší chůzi, sjezd a lanovku lépe než "gait jitter" ze vzdáleností.
- Doppler rychlost: ověřit, že `GeoCoordinate.Speed` na WP8.1 je doppler a ne rozdíl poloh.

## 7. Jistota

- Skórování (vzorce, váhy, prahy, hystereze): **vysoká** (vzorce přečteny přímo, texty `toString` potvrzují významy).
- Politika přechodů a merge pravidla: **vysoká až střední** (pravidla čitelná, ale podmínky jsou dlouhé a mohl jsem něco zjednodušit).
- Dwell cluster (spouštění/ukončování): **střední** (dekompilát obsluhy clusteru selhal; použita verze `simple`).
- Ořez začátku/konce sjezdu: **střední až nízká** (dekompilát silně poškozený, přečtena logika, ne přesné indexy).
- Snowcat skórovač: nečteno.
