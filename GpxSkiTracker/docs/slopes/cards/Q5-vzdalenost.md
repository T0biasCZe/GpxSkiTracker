# Q5. Vzdálenost

Všechny číselné hodnoty jsou **orientačně zaznamenané hodnoty (ověřit na vlastních datech)**.

## 1. Problém a vstupy

Vstup: oříznutá posloupnost bodů jednoho úseku (po filtru Q3 a ořezu Q1 2.5). Výstup: ujetá vzdálenost jízdy a vzdálenost celého dne.

## 2. Postup

1. **Krok mezi dvěma po sobě jdoucími body**: geodetická vzdálenost na elipsoidu WGS84 (`Location.distanceBetween`), tedy **pouze horizontální (2D)**. Výška se nezapočítává.
2. **Kroky <= 1 m se ignorují** (šum ve stání): `if krok > 1 m: D += krok`.
3. **D jízdy** = součet kroků přes všechny body doporučeného (oříznutého) seznamu bodů, přepočítává se po každém ořezu od začátku.
4. **Přímá vzdálenost** (chord) = vzdálenost prvního a posledního bodu; slouží jen k testům platnosti úseku (např. sjezd >= 100 m) a k poměrům (např. převýšení / cesta).
5. **Vzdálenost dne** = součet D přes platné úseky typu **sjezd**, **pěší stoupání** a **smíšený**. **Lanovky se do vzdálenosti nepočítají.**
6. Bez vyhlazování polohy; bez 3D korekce (v kódu není), bez interpolace přes díry (díra bez bodů znamená, že se vzdálenost v ní nepočítá; mezi první a poslední bod úseku se však přímá vzdálenost přes díru počítá jako jeden krok mezi dvěma sousedními body, což zahrnuje i přímku přes vyříznutý cluster).

Důležitý důsledek: protože GPS požadavek je 10 m (Q7), jsou body řidší a kroky zhruba >= 10 m; polygonová délka tak méně nadhodnocuje cestu než při 1 Hz.

## 3. Vzorce

```
step_i = distanceBetween(p_{i-1}, p_i)               [m, WGS84]
D = sum( step_i  pro step_i > 1 m )
chord = distanceBetween(p_first, p_last)
Dist_den = sum_{úseky typu RUN, ASCENT, MIXED} D
```

## 4. Parametry

| Parametr | Orientačně zaznamenaná hodnota (ověřit na vlastních datech) | Jednotka |
|---|---|---|
| Ignorovaný krok | <= 1 | m |

## 5. Okrajové případy a slabá místa

- Přeskočí se tím nejhorší šum, ale ne zubatá trajektorie při 1 Hz; u hustšího vzorkování se vzdálenost nadhodnotí.
- Vynechání lanovek může překvapit: "distance" je jen skutečně sjetá nebo ušlá.
- Vyříznuté clustery (Q1) vzdálenost snižují (nepočítá se pohyb při stání/frontě), ale i drobný pohyb v dwellu je pryč.

## 6. Co z toho nepůjde na Lumii 1020

- Nic zásadního: vzorec jde beze změny. Při 1 Hz na Lumii je rozumné zachovat filtr kroků (> 1 m) a případně zvýšit práh podle `hAcc` nebo použít hrubší vzorkování 3 až 5 s pro součet.
- Využití akcelerometru: při stání (rozptyl nízký) kroky z GPS šumu zcela vynulovat.

## 7. Jistota

- Vzorec a rozsah typů (bez lanovek): **vysoká**.
- Neexistence 3D vzdálenosti ani vyhlazení: **vysoká** (pouze `distanceBetween`).
