# Q2. Nadmořská výška a "vertical" (sjetá vertikála)

Všechny číselné hodnoty jsou **orientačně zaznamenané hodnoty (ověřit na vlastních datech)**.

## 1. Problém a vstupy

Chceme spolehlivě spočítat vertikálu jedné jízdy a celého dne, i když GPS výška skáče o desítky metrů a hlavně se rychle mění šum. Vstupem je výška z Android `Location` (m), její přesnost vAcc (m), čas a rychlost.

Hlavní zjištění: **produkční zpracování používá surovou GPS výšku**. Barometr a oprava geoidu v kódu existují, ale jen jako **experimentální paralelní záznam** (zapisuje se do vedlejšího logu řízeného vzdálenou konfigurací), do statistik nevstupují. DEM (model terénu) jsem v zpracování jízd nenašel.

## 2. Postup (v pořadí, jak se aplikuje)

1. **Zdroj výšky:** `Location.getAltitude()` z poskytovatele GPS bez dalších úprav.
2. **Posun výšky z metadat záznamu:** každý záznam může nést "altitude offset" (číslo v m), který se od výšky odečte (`alt' = alt - offset`). Doplněno: při startu záznamu se do metadat uloží **výška geoidu z NMEA (pole GGA)**, pokud je čerstvá (do 30 minut); tedy offset je v praxi separace geoid/elipsoid a odečtem se výška převede z elipsoidní na nadmořskou. Neplatí-li, offset je 0.
3. **Brána kvality bodu:** bod je "dobrý", pokud `hAcc <= 60 m` a `vAcc <= 60 m` a rychlost je známá (>= 0). Špatné body se nezahazují natrvalo, odkládají se (viz Q3).
4. **Test věrohodnosti výšky mezi dvěma body** (spolu s polohou, viz Q3): okamžitá vertikální rychlost `vr = |Δalt|/Δt` musí být menší než mez a v souladu s horizontální rychlostí:
   ```
   vr  > 22 m/s (přísně) / 48 m/s (volně)               -> zamítnout
   vmax = max(rychlost_A, rychlost_B)
   vmax > 1 a vr/vmax > 3 (přísně) / 5 (volně)           -> zamítnout   (stoupá strměji než jede)
   vmax <= 1 a vr > 2 m/s                               -> zamítnout   (stojí, ale výška skáče)
   zrychlení výšky a_v = vr / Δt  (m/s^2):
        nahoru  < 4 (přísně) / 6 (volně)
        dolů    < 8 (přísně) / 12 (volně)
   ```
   Tento test odfiltruje typické skoky výšky při změně geometrie satelitů.
5. **Zpětná oprava (retroaktivní):** po období špatné přesnosti se body z mezidobí **dodatečně** přijmou, jen pokud jejich výška leží v rozmezí výšek sousedních přijatých bodů zvětšeném o 15 % rozdílu (`min - 0,15*|Δ| <= alt <= max + 0,15*|Δ|`) a zároveň projdou přísným testem z bodu 4 vůči oběma sousedům. Tím se dodatečně doplní díra, ale špičky ne.
6. **Vertical jízdy** se počítá jako **rozpětí výšky** doporučených (oříznutých) bodů úseku, ne jako součet poklesů:
   ```
   vertical_jízdy = max(0, alt_max - alt_min)       (přes body jízdy po ořezu, Q1 2.5)
   ```
   Maximum a minimum se sledují průběžně při přidávání bodů a přepočítají po ořezu.
7. **Vertical dne** = součet `vertical_jízdy` přes všechny **platné jízdy typu sjezd** (lanovky se nezapočítávají). Pro pěší stoupání se stejným způsobem sčítá "ascent" (součet rozpětí výšky jednotlivých stoupání). Nejvyšší bod dne = maximum výšky přes platné úseky; "nejvyšší jízda" = největší `vertical_jízdy`.
8. **Platnost jízdy** brání tomu, aby šum ve výšce tvořil vertikálu: sjezd musí mít pokles > 0, ne "short shallow" (pokles < 20 m a vzdálenost < 200 m), a splnit aspoň jedno: max rychlost > 6 m/s, průměrná rychlost > 3 m/s, pokles > 50 m (Q1 2.6).
9. **Pozdější přepočet:** v aplikaci jsou úlohy na pozadí pro opětovný filtr a překlasifikování aktivity ze surových zálohovaných bodů. Slopes tedy umí výšku/segmenty přepočítat s novější verzí algoritmu, bez nového měření.

## 3. Vzorce

- stoupání/klesání okna (pro klasifikaci): `rate = (alt_poslední - alt_první) / (t_poslední - t_první) * 60` [m/min], okno 10 bodů; není vyhlazené.
- vertical jízdy: `V = alt_max - alt_min` (přes oříznuté body).
- vertikální rychlost pro 3D rychlost (viz Q4): průměr `|Δalt|/Δt` přes posledních <= 4 dvojic (jen dvojice s Δt <= 120 s), s vynulováním při zastavení.

## 4. Experimentální (neaktivní) větve výšky - pro srovnání

- **Barometr:** tlak p z čidla se převede standardní atmosférou na výšku `h_baro = SensorManager.getAltitude(1013,25 hPa; p)`. Rozdíl GPS - baro se zkalibruje jako offset, **jen když vAcc <= 10 m**. Offset se přepočítá po 15 minutách nebo když se GPS a (baro + offset) rozejdou o > 15 m. Výsledná výška = `h_baro + offset`. Dokud čidlo nedá hodnotu, použije se GPS.
- **Oprava geoidu z NMEA:** z věty GGA se čte 11. pole (výška geoidu nad elipsoidem) a platí 30 minut; dá se odečíst od GPS výšky. V hlavním záznamu je vypnuto (příznak = false).

## 5. Okrajové případy a slabá místa

- Žádné vyhlazování výšky: rozpětí `max - min` je citlivé na jediný odlehlý bod. Obrana je jen v branách (vAcc <= 60, test skoku, platnost jízdy, ořez začátku/konce) a v nevyhlazeném `rate` jen při klasifikaci.
- Rozpětí výšky podhodnotí vertikálu, pokud jízda obsahuje mezistoupání, a nadhodnotí, pokud je v jízdě odlehlý bod.
- Při "druhém běhu" zálohy se vše přepočítá deterministicky, takže se výsledek může po aktualizaci aplikace změnit.

## 6. Co z toho nepůjde / bude jinak na Lumii 1020

- Žádný barometr: větev "barometr" nelze použít (a Slopes ji stejně nepoužívá). Naše výchozí je shodné s produkční větví Slopes: GPS výška + brány.
- Výška z WP8.1 (`GeoCoordinate.Altitude`) může být MSL nebo elipsoidní: pro relativní vertikálu jízdy nevadí; nesmí se míchat se starými daty.
- vAcc: `GeoCoordinate.VerticalAccuracy` existuje, ale kvalitu je třeba ověřit.
- Z 50 Hz akcelerometru nejde přímo výška; teoreticky šlo by na vertikální rychlost (integrace s driftem), nedoporučeno.

## 7. Jistota

- Zdroj výšky (surová GPS, barometr a geoid jen experimentálně): **vysoká**.
- Rozpětí max-min jako vertical, součet přes sjezdy: **vysoká** (viz agregační kód).
- Retroaktivní oprava/filtr skoků: **vysoká** u vzorců, **střední** u přesného pořadí (část dekompilátu byla složitá).
- "Altitude offset" v metadatech = NMEA geoid (z druhého, aplikačního správce polohy, platí 30 min): **střední až vysoká**.
- DEM: **nenalezeno**.
