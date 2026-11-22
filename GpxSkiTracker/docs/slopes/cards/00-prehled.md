# 00. Přehled: celý řetězec zpracování ze surových bodů do statistik

Všechny číselné hodnoty v kartách jsou **orientačně zaznamenané hodnoty (ověřit na vlastních datech)**. Zdroj: statická analýza verze 2026.16. Nic nebylo spuštěno.

## Klíčové zjištění

**Detekce jízd/lanovek běží na zařízení při záznamu** (procesor je ve službě záznamu; živý počet jízd tedy není ze serveru). Stav procesoru se serializuje a lze ho při obnově přehrát z logu. Úlohy na pozadí umí aktivitu později přepočítat ze surových bodů. Serverová část analýzy: nenalezena.

## Pipeline v jednom obrázku

```
 GPS čip (Android "gps", 0 ms / 10 m)                                   [Q7]
   |  Location: čas, lat/lon, alt, hAcc, vAcc, Doppler v, azimut
   v
 Služba záznamu: zahodit hAcc<0, mimo pořadí, NaN v, jiný den           [Q3 2.1]
   |   (pauza -> ignorovací přepis mezery >=30 s)
   v
 Filtr bodů: SETTLING -> TRACKING <-> RECOVERING                        [Q3]
   |   dobrý bod: hAcc,vAcc<=60; test skoku výšky/rychlosti; 5 bodů a 40 m
   |   odložené body se doplní, jen když leží na přímce mezi sousedy
   |   rychlost -> 3D: sqrt(vh^2 + průměr(posl. 4 vertikálních)^2)       [Q4]
   v
 Procesor úseků:
   1. dwell cluster (>=3 pomalých bodů v 30 m ... konec při >80 m)       [Q1 2.1]
        -> body clusteru se vyříznou (fronta, oběd, čekání)
   2. úsek: skórovače SJEZD / LANOVKA / STOUPÁNÍ nad oknem 10 bodů       [Q1 2.2]
        stupně UNKNOWN < TENTATIVE < PROVISIONAL < CONFIRMED + hystereze
        kandidáti lanovek z DB (dolní/horní stanice, azimut)             [Q6]
   3. přechody: <100 m překlasifikovat, jinak ukončit a začít nový       [Q1 2.3]
   4. konec = zpětně datovaný "možný konec" (phantom run: 7 m/100 m)     [Q1 2.4]
   5. ořez začátku/konce (fronta, GPS ticho), doporučené body            [Q1 2.5]
   6. platnost (100 m, pokles, rychlost, délka >20 s)                    [Q1 2.6, Q8]
   7. slučování 8 pravidly (přeříznuté úseky, krátké propady)            [Q1 2.7]
   v
 Statistiky z oříznutých bodů úseku:
   vertical = alt_max - alt_min (po jízdě)                               [Q2]
   vzdálenost = suma kroků > 1 m (2D, WGS84)                             [Q5]
   max rychlost = max 3D rychlosti, s odkladem 100 m                     [Q4]
   průměr = vážený vzdáleností, jen v >= 1 m/s                           [Q4]
   v
 Den: vertical = součet sjezdů; vzdálenost = sjezdy + stoupání (bez lanovek);
      top speed / nejdelší / nejvyšší jízda = max přes sjezdy
   v
 Po záznamu: auto-ořez jízdy autem na konci; ruční editace; přepočet     [Q7, Q8]
```

## Tabulka otázka -> karta -> jistota

| Otázka | Karta | Jistota |
|---|---|---|
| Q1 Klasifikace úseků (sjezd/lanovka/stání/chůze/přesun) | Q1-klasifikace-useku.md | vysoká (skórování, merge), střední (cluster, ořez) |
| Q2 Výška a vertical | Q2-vyska-a-vertical.md | vysoká |
| Q3 Filtrace GPS bodů | Q3-filtrace-gps-bodu.md | vysoká (automat), střední (řetězení) |
| Q4 Rychlost, max, průměr | Q4-rychlost.md | vysoká |
| Q5 Vzdálenost | Q5-vzdalenost.md | vysoká |
| Q6 Párování s DB střediska | Q6-parovani-s-resortem.md | střední až vysoká (lanovky); sjezdovky nenalezeny |
| Q7 Řízení záznamu, energie, restart | Q7-rizeni-zaznamu.md | vysoká (GPS, wake lock), střední (zálohy) |
| Q8 Mezery, okrajové případy, sporty | Q8-mezery-a-okrajove-pripady.md | vysoká; snowcat nečten |

## Čím se Slopes liší od našeho jednoduchého analyzéru

| Naše dnešní řešení | Slopes |
|---|---|
| klasifikace každého úseku zvlášť z rychlosti a výšky v okně ±45 s | **skórování** (součet vážených rysů) nad oknem 10 bodů, stupně jistoty s časovačem a hysterezí |
| Waiting při rychlosti <= 0,35 m/s | stání se **vyřízne** (dwell cluster: >=3 pomalých bodů v 30 m), nepodává se do úseku |
| většinové vyhlazení ±2 body, sloučení úseků < 8 s | **bez vyhlazování**; místo toho slučovací pravidla (osm), přeříznuté úseky se spojí |
| Transfer = pohyb bez změny výšky | **není typ**: neznámý úsek se zahodí nebo pohltí; nic se nepočítá |
| nemá zpětné datování | konec úseku se klade na "možný konec" (lokální zlom), nový úsek se přehraje ze zbytku |
| falešné/rozdělené jízdy | phantom run: mezistoupání do 7 m a 100 m jízdu nepřeruší; platnost úseku (>=100 m, pokles >0, rychlost/pokles) |
| rychlost z polohy | Doppler + 3D složka; max rychlost s odkladem 100 m |

## Deset hlavních principů

1. Skórovat typ úseku váženým součtem rysů (stoupání m/min, pásmo rychlosti, hladkost, rozptyl směru, shoda s lanovkou) místo ostrých prahů.
2. Každý typ má stupeň jistoty (tentative/provisional/confirmed) s časovačem a hysterezí 0,1; typ se potvrdí až po 20 až 40 s trvalého důkazu.
3. Stání a fronta se vyříznou předfiltrem (shluk pomalých bodů), ne klasifikací.
4. Typ po ujetí 100 m už nepřepisovat: úsek se ukončí a začne nový; konec se zpětně datuje na zlom.
5. Phantom runs potlačit pravidlem zdvihu: sjezd skončí, až když bod po 100 m leží o > 7 m nad "možným koncem".
6. Špatné GPS body odkládat a doplnit jen ty ležící na přímce mezi dobrými sousedy; start potvrdit 5 body a 40 m.
7. Výška: surová GPS výška + testy věrohodnosti (vertikální rychlost, poměr k horizontální); vertical = rozpětí výšky oříznuté jízdy, součet přes sjezdy.
8. Rychlost: Doppler + vertikální složka z posledních 4 vzorků; max rychlost s odkladem 100 m po dobrém fixu.
9. Úseky se slučují osmi pravidly (přeříznutá akce, propad uvnitř lanovky, "rychlý svah" po konci sjezdu) a dělí mezerou 20 min.
10. Platnost úseku je tvrdá (sjezd >=100 m, pokles >0, rychlost/pokles; lanovka bez DB min. rozpětí 20 m; trvání >20 s); lanovky pomáhají z DB (jen dolní/horní stanice + azimut), ale nejsou nutné.

## Co není dostupné na Lumii 1020 (souhrn)

Barometr (Slopes jej stejně nepoužívá v produkci), Health Connect, DB lanovek (musíme doplnit), systémový filtr 10 m (lze nastavit `MovementThreshold`). Výhoda: 50 Hz akcelerometr/gyro pro rozlišení chůze, jízdy a lanovky, který Slopes nemá.
