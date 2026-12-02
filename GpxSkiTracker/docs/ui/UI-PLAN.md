# Plán UI GpxSkiTracker (Metro, inspirace Slopes, použitelnost na sjezdovce)

Stav: plán s odsouhlasenými rozhodnutími (kap. 7), nic z toho se zatím neimplementovalo. Vznikl 2026-11-21, doplněn 2026-11-22 o strukturu UI Slopes a kompletní implementační plán.
Navazuje na uložené rozhodnutí z 2026-11-11/12 (Metro, Slopes jako inspirace, přepínač Lyžování / GPS logger, mapa jako hlavní prvek).

Podklady:
- mapový ovládací prvek: `HikeMapy\MapyCzWpSilverlight\README.md` (3D mapa `MapyMapControl`, DrawingSurface),
- příručky: `docs\ui\wp7-guide-findings.md`, `docs\ui\w81-guidelines-findings.md` (výtah s čísly stránek z obou PDF),
- screenshoty Slopes ve složce `slopes\` a rozbor jejich struktury UI `docs\slopes\ui-structure.md` (jen inspirace),
- karty logiky sledování `docs\slopes\cards\` (pro analyzér V2).

---

## 1. Zásady návrhu

1. **Použitelnost je před stylem.** Metro se použije tam, kde pomáhá (typografie, plochost, jasná hierarchie), a vynechá se tam, kde škodí (malé cíle, skryté funkce, pozor na rukavice).
2. **Slopes jsou jen inspirace, nikoli předloha k okopírování.** Přebíráme *princip informační hierarchie* (mapa jako hlavní plocha, velké číslo s malou jednotkou, deník po dnech, stavy Pauza → Pokračovat / Ukončit), ne jejich vzhled. Konkrétně **nepřebíráme**: zaoblené karty a pilulková tlačítka, plovoucí akční tlačítko, paletu, ikony, texty ani rozvržení obrazovek 1:1. Dolní panel nad mapou (rozhodnutí o Detailu dne) vezmeme jako princip, ale plochý, hranatý a s vlastním obsahem. Vše se nakreslí podle Metro příruček a pojmenuje česky po svém.
3. **Zimní provoz.** Rukavice, zima, jedna ruka, slunce, spěch: velké cíle v dosahu palce (spodní třetina obrazovky), čitelná rychlost jedním pohledem, nevratné akce (Ukončit, Smazat) vždy s potvrzením.
4. **Kontrast na mapě.** Aplikace je vždy tmavá (rozhodnutí 3). Prvky nad mapou mají poloprůhledné tmavé podklady, aby byly čitelné na zimním i turistickém stylu mapy.
5. **Barva nese význam jen spolu s tvarem nebo textem** (sjezd, výjezd, čekání, přesun mají i ikonu a popisek), kvůli slunci a barvoslepým.
6. **Jedna mapa v paměti.** Mapový prvek smí běžet jen na jedné stránce zároveň (limit paměti Silverlight aplikace, viz README sekce 8).

## 2. Architektura obrazovek

Rozhodnutí: **bez Panoramy**. Důvod: 3D mapa zachytává dotyky (posun, štípnutí, otočení, náklon), takže přes ni nejde přejíždět mezi panely. Hlavní stránka je mapa, ostatní stránky se otevírají na zásobník a vrací se tlačítkem Zpět, což je zároveň zavedený Metro vzor. Slopes mají na rozdíl od nás spodní lištu se čtyřmi záložkami a každá má vlastní zásobník; my máme jeden zásobník a domovskou stránku Záznam.

```
 ZÁZNAM (domovská stránka, mapa)
   │  ApplicationBar: [deník] [střediska] [nastavení]  ··· (o aplikaci)
   │
   ├─ po Ukončit ──► DOKONČENÍ ZÁZNAMU (souhrn, popisek, uložit / zahodit)
   │
   ├─► DENÍK ──► DETAIL DNE ──► EDITOR ÚSEKŮ (pozdější fáze)
   │                 └─ (mapa dne je součástí Detailu)
   ├─► STŘEDISKA ──► DETAIL STŘEDISKA (mapa s lanovkami a sjezdovkami)
   └─► NASTAVENÍ ──► DIAGNOSTIKA
```

| Stránka | Účel | Poznámka |
|---|---|---|
| **Záznam** (MainPage) | spustit, sledovat a ukončit záznam; přepínač Lyžování / GPS logger | mapa přes celou obrazovku; ApplicationBar vede do Deníku, Středisek a Nastavení |
| **Dokončení záznamu** | souhrn, popisek, uložit nebo zahodit | záznam se nemaže, dokud ho uživatel neuloží nebo výslovně nezahodí (stav „k uložení“) |
| **Deník** | seznam uložených dní, souhrn sezóny | seskupeno po měsících; podržení = kontextové menu |
| **Detail dne** | souhrn, časová osa, nej-hodnoty, výškový graf, seznam jízd | mapa přes celou stránku a dolní panel o dvou výškách; pro GPS logger bez analýzy jízd |
| **Editor úseků** | změnit typ, rozdělit nebo smazat úsek | až po novém analyzéru, opravuje chybnou klasifikaci |
| **Střediska** | katalog středisek, detail s lanovkami a sjezdovkami | data z našich XML (dnes Jasná); středisko se pozná podle polohy |
| **Nastavení** | záznam, akcelerometr, zobrazení, ladění | sekce; Diagnostika je podstránka |

### 2.1 Kam se přesouvá dnešní obsah

| Dnes (MainPage panely) | Nově |
|---|---|
| Ovládání (Start / Pause / Stop / Warmup) | tlačítka na obrazovce Záznam; Warmup se stává automatickým předehřátím GPS po otevření stránky |
| Aktuální GPS (lat, lon, výška, přesnost) | symbol síly GPS + výška ve stavové kartě; surové hodnoty do Diagnostiky |
| Stav záznamu (počet bodů, UTC, časová zóna) | Diagnostika (podstránka Nastavení) |
| Výškový graf (ruční, 08:30–16:30) | Detail dne (automatický, celý den) |
| Graf akcelerometru (ladění) | Diagnostika, jen když je ladění zapnuté |
| Panel mapa a jízdy | Detail dne |
| Archiv | Deník |
| `ArchiveActionsOverlay` (popisek, exporty) | kontextové menu v Deníku a nabídka ApplicationBar v Detailu |

## 3. Obrazovky (drátěné modely)

Měřítko: 480 × 800 DIP. Rozměry v závorkách jsou orientační a doplní se podle příruček (kap. 4).

### 3.1 Záznam

Stavy: **zastaveno** (Start + přepínač režimu) → **nahrává** (Pauza) → **pozastaveno** (Pokračovat + Ukončit).

```
┌────────────────────────────────┐
│ 12:41                    87 %  │ systémová lišta průhledná, mapa pod ní
│ ▂▄▆█ GPS                  [3D] │ síla GPS vlevo; vpravo svislý sloupec
│                           [ ◎] │ tlačítek: náklon 3D / vystředit na mě
│        M A P A             [N] │ / kompas (kliknutí = sever nahoře)
│        (celá plocha)           │
│                                │
│ ┌────────────────────────────┐ │
│ │ 42,3 km/h                  │ │ aktuální rychlost, velké, Semibold
│ │ výška      jízdy      čas  │ │ tři dlaždice, popisek malý, hodnota velká
│ │ 1 237 m      7     2:41:08 │ │
│ └────────────────────────────┘ │
│ ┌────────────────────────────┐ │
│ │        ●   START           │ │ celá šířka, výška nad minimem pro rukavice
│ └────────────────────────────┘ │
│   lyžování  ·  gps logger      │ přepínač režimu jen ve stavu Zastaveno
├────────────────────────────────┤
│ domů   deník   střediska   nastavení │ vlastní dolní lišta (64 DIP), ne systémová ApplicationBar
└────────────────────────────────┘
```

- **Ovládání záznamu (rozhodnuto 2026-11-22 po zkoušce na telefonu):**
  - **Zastaveno:** přepínač režimu a zelené tlačítko *start* (klepnutí).
  - **Nahrává:** jedno tlačítko *podrž pro pauzu* na místě Startu. **Podržení (cca 1 s) okamžitě pozastaví**, bez potvrzení; pauza se dá vzít zpět.
  - **Pozastaveno:** zelené *pokračovat* (klepnutí) a červené *podrž pro ukončení* (podržení). **Podržení Ukončit záznam skutečně ukončí** a otevře stránku Dokončení, kde se rozhoduje *uložit* nebo *zahodit* (3.6), takže ochranou před omylem je podržení a nic se nemaže před uložením. Původní popover „Uložit záznam a ukončit“ se u Ukončit nepoužívá; `ConfirmPopover` zůstává pro mazání a zahazování.
  - Stav je vždy napsaný textem (*zastaveno*, *nahrává*, *pozastaveno*); zelená a červená jsou jen doplněk k popiskům. Tlačítko Pauza / Start je na stejném místě (W81 s. 31). Prosté klepnutí na tlačítko s podržením jen ukáže nápovědu.
  - Velikosti (po zkoušce): tlačítka na mapě **74 DIP**, tlačítka záznamu **80 DIP**, přepínač režimu **60 DIP** (100 DIP bylo příliš).
- **Režim Lyžování:** dlaždice výška, jízdy (sjezdy), čas; po rozbalení klesání, max. rychlost, vzdálenost.
- **Režim GPS logger:** dlaždice výška, vzdálenost, čas; bez analýzy jízd.
- **Přepínač režimu:** dvě velká tlačítka vedle sebe (jedno vždy zvýrazněné, cíl ≥ 74 DIP); je to volba ze dvou pojmenovaných režimů, tedy vzor radio, ne Toggle Switch (W81 s. 178, WP7 s. 58 vylučuje Pivot).
- **GPS:** čtyři sloupky podle přesnosti (≤ 5 m = 4, ≤ 10 m = 3, ≤ 20 m = 2, ≤ 50 m = 1, jinak „hledám GPS“). Úroveň se přepne až po několika po sobě jdoucích zprávách (hystereze, W81 s. 68), aby ukazatel neblikal. Údaj nese i číslo přesnosti v metrech, ne jen tvar. Tentýž signál nahrazuje dnešní tlačítko Warmup. První fix může trvat déle než 2 s, proto „hledám GPS“ nese indikátor průběhu.
- **Ztráta signálu nebo vypnutá poloha:** trvalý pruh na obrazovce, žádný toast (W81 s. 387); vypnutá poloha otevře dialog s *nastavení* a *zkusit znovu*.
- Systémová lišta: ponechat zobrazenou s průhledností 0, aby byla vidět baterie.
- Dotyk na ovládacích prvcích má přednost před dotykem na mapu (XAML nad `DrawingSurface`, viz README).

### 3.2 Deník

```
deník
┌────────────────────────────────┐
│ sezóna 2026/27                 │ souhrn sezóny
│ 9 dnů        31 204 m ↓        │ (dlaždice: dny, klesání, jízdy, km)
│ 126 jízd     218 km            │
└────────────────────────────────┘
březen 2026                         záhlaví skupiny (skok na měsíc)
┌────┐ sobota 15. 3.
│ 15 │ Jasná, Chopok sever            popisek (barva motivu)
│BŘE │ 5:42 h · 38,2 km · 4 120 m ↓ · 11 jízd
└────┘
┌────┐ pátek 14. 3.
│ 14 │ ...
```

- Dlaždice s datem: čtverec v barvě motivu, den číslem, měsíc zkratkou.
- Klepnutí otevře Detail. Podržení otevře kontextové menu: *popisek*, *export GPX*, *export XML*, *export akcelerometr*, *smazat* (smazat s potvrzením).
- Prázdný stav: „Zatím tu nic není. Spusť první záznam na hlavní stránce.“ + tlačítko.
- Živý záznam (při nahrávání) je v seznamu nahoře s označením „probíhá“.

### 3.3 Detail dne

Mapa je podklad přes celou stránku a nad ní je **panel o dvou výškách** (malý a velký). Panel je obyčejný XAML nad `DrawingSurface`, takže mapa se nikdy nemění o velikosti a gesta panelu a mapy se nepletou. Princip je podobný Slopes (mapa dole, obsah v panelu), ale panel je plochý, bez zaoblení a bez vlastního vzhledu Slopes.

```
┌────────────────────────────────┐
│ 12:41                    87 %  │
│                           [ ◎] │ vystředit na celou trasu
│   M A P A  (celá stránka)      │ trasa obarvená podle druhu úseku,
│   zvýrazněná vybraná jízda,    │ značka na pozici ukazatele času
│   značka podle posuvníku       │
├── hlavička panelu ───── ▲ ─────┤ klepnutí (nebo tažení) mění výšku
│ sobota 15. 3.   Jasná          │
│ klesání    vzdálenost    jízdy │ MALÝ panel: tři čísla + časová osa
│ 4 120 m    38,2 km       11    │
│ ▇▇▃▇▇▂▇▇▇▁▇▇▅      ▼ 09:26:53  │ osa se posouvá pod pevným ukazatelem
└────────────────────────────────┘
 VELKÝ panel (cca ⅔ výšky, rolují se jen jeho části):
   dlaždice nej-hodnot 2×2: max. rychlost | nejdelší jízda | nejvyšší bod | největší klesání
   tři součty: čas sjezdů | čas na lanovkách | ostatní (čekání, přesuny)
   výškový graf (vodorovný, hodnota nad prstem)
   seznam jízd a lanovek: ikona, název, trvání, klesání, max. rychlost
 ApplicationBar: [export] [upravit] ··· (popisek, znovu analyzovat, smazat)
```

- **Časová osa** (inspirace Slopes): barevné bloky úseků v jedné stopě, uprostřed pevný ukazatel s časem, táhne se osa pod ním; mapa ukáže bod a statistiky se přepočítají na vybranou jízdu. Barvy: sjezd, výjezd, čekání, přesun podle palety z kap. 4.4, každý navíc s ikonou v seznamu.
- Dlaždice nej-hodnot jsou klepnutelné: klepnutí přesune ukazatel na ten okamžik a zvýrazní jízdu na mapě.
- Tři součty času pokrývají celý den (sjezdy, lanovky, ostatní).
- Klepnutí na jízdu v seznamu ji zvýrazní na mapě i v grafu.
- Mapa po změně výšky panelu **posune střed ručně**, aby trasa nezůstala pod panelem (`MapyMapControl` nemá okraj kamery, jen `CenterOn` a `FollowAnchorFraction`) [ověřit v F0].
- **GPS logger:** malý panel ukáže čas, vzdálenost, rozsah výšek; velký výškový graf a dlaždice bez jízd a lanovek.
- Příkazy z kontextového menu Deníku jsou zrcadlené v ApplicationBar (podržení nesmí být jediná cesta).

### 3.4 Nastavení

Svislé sekce s malými nadpisy: *záznam* (interval, předehřátí GPS), *akcelerometr a gyroskop* (zapnout, frekvence, filtr; dnešní stránka), *zobrazení* (styl mapy tourist/winter, jednotky km/h a m, nechat displej svítit), *ladění* (graf akcelerometru), *o aplikaci*. Přepínače jako `ToggleSwitch`, výběry jako `ListPicker`.

### 3.5 Střediska

- **Seznam:** řádek se jménem, zemí, počtem lanovek a sjezdovek a počtem vašich dnů tam (z Deníku podle hranic střediska). Dnes je v katalogu jen Jasná, další přibude přidáním XML (viz `Analysis\ResortMetadata`). Při víc než ~10 střediscích hledání nahoře (W81 s. 185).
- **Detail střediska:** mapa přes celou stránku s lanovkami (čáry) a sjezdovkami (polygony) z našich dat, dole panel jako v Detailu dne: jméno, země, čísla (lanovky, sjezdovky, převýšení), seznam lanovek s ikonou typu. Klepnutí na lanovku nebo sjezdovku ji zvýrazní.
- **Automatická detekce:** při Startu se podle polohy a hranic střediska zvolí středisko pro analýzu (dnes pevně Jasná v `LoadResortMetadata`). Mimo známé středisko běží analýza bez databáze, jen podle pohybu.
- **Rozšíření formátu:** co by XML středisko mělo umět, aby šlo párovat jako ve Slopes, je na konci karty `docs\slopes\cards\Q6-parovani-s-resortem.md`.
- Žádné stahování a offline mapy v prvním kole.

### 3.6 Dokončení záznamu a obnova

- Po podržení a potvrzení Ukončit se otevře stránka **dokončení**: souhrn (čas, klesání, jízdy, vzdálenost), pole *popisek* (dnešní popisek archivu), tlačítka *uložit* (výchozí) a *zahodit* (s potvrzením).
- Slopes dává záznam po Finish do stavu „neuloženo“ a ochranou před omylem je možnost vrátit; my to děláme taky: **do uložení se nic nemaže** a dnešní autosave (`gps-session.xml`) zůstává. Stav sezení dostane novou hodnotu „k uložení“.
- Po pádu nebo restartu nabídne Záznam pruh „Rozpracovaný záznam z 15. 3.“ s *pokračovat* nebo *uložit*; dnešní automatická obnova nahrávání zůstává, jen se stav ukáže na obrazovce.

### 3.7 Editor úseků (později)

Z Detailu (*upravit*): vybere se blok na časové ose a ApplicationBar nabídne *změnit typ* (sjezd, výjezd, čekání, přesun), *rozdělit* a *smazat* (jen tento, tento a vše před nebo po). Úpravy se ukládají do archivu jako ruční opravy a analýza je při „znovu analyzovat“ nepřepíše. Varování, když je v úseku málo přesných bodů. Dává smysl až po novém analyzéru.

### 3.8 Dva režimy: Lyžování a GPS logger

Režim se volí na Záznamu ve stavu Zastaveno (přepínač ze 3.1), zůstane zamčený po celou dobu nahrávání a uloží se se sezením i s archivem. Při dalším otevření aplikace je předvolený naposledy použitý (první spuštění: Lyžování). Staré záznamy bez příznaku jsou Lyžování.

**Rozdíl v jedné větě:** *Lyžování* je GPS záznam s analýzou jízd, lanovek a středisek; *GPS logger* je čistý záznam trasy (výlet, chůze, kolo, tramvaj) bez analýzy jízd, kde je hlavní vzdálenost, čas a výška.

| Obrazovka / věc | Lyžování | GPS logger |
|---|---|---|
| Záznam: hlavní číslo | aktuální rychlost (km/h) | aktuální rychlost (km/h) |
| Záznam: tři dlaždice | výška, jízdy, čas | výška, vzdálenost, čas |
| Záznam: rozbalené (klepnutí na kartu) | klesání, max. rychlost, vzdálenost, čas na lanovkách | průměrná rychlost za pohybu, max. rychlost, stoupání a klesání celkem, nejnižší a nejvyšší výška |
| Záznam: mapa | trasa obarvená podle druhu úseku, lanovky a sjezdovky střediska | jednobarevná trasa (akcent), bez vrstvy středisek |
| Analýza za běhu | ano (inkrementální, dnes každých 60 s) | **ne** (šetří baterii a CPU) |
| Detekce střediska při Startu | ano | ne |
| Dokončení záznamu: souhrn | čas, klesání, jízdy, vzdálenost | čas, vzdálenost, stoupání a klesání, průměrná rychlost |
| Deník: řádek | `5:42 h · 38,2 km · 4 120 m ↓ · 11 jízd` | `2:10 h · 9,4 km · 320 m ↑` |
| Deník: odlišení | text a ikona režimu (lyže / trasa); ne jen barva | totéž |
| Deník: souhrn sezóny | dny, vertikála, jízdy, km (jen dny Lyžování) | zvlášť řádek „výlety“: počet, km (jen dny GPS loggeru) |
| Detail dne | časová osa, nej-hodnoty, součty času, seznam jízd, editor úseků | souhrn, výškový graf s posuvníkem, trasa obarvená podle rychlosti nebo výšky (volba), bez časové osy úseků a bez seznamu jízd |
| Export | GPX, XML, akcelerometr | GPX (hlavní), XML, akcelerometr |
| Živá dlaždice | km, čas, počet jízd | km, čas |
| Nastavení (sekce *záznam*) | středisko podle polohy (zap / vyp), živá analýza | volitelný úsporný interval záznamu (např. 5 s) pro celodenní výlety [návrh, ověřit vliv na baterii] |

Pravidla:
- **Společné** je vše ostatní: GPS 1 Hz, akcelerometr a gyroskop (nastavení), zálohování, obnova po pádu, export a ovládání (Start, Pauza, Pokračovat, Ukončit s podržením a potvrzením).
- **Přepínač je vidět jen ve stavu Zastaveno.** Při nahrávání ukazuje stav textem („lyžování“ nebo „gps logger“) a nejde změnit.
- **Změna režimu hotového záznamu** v Detailu (nabídka *změnit režim*): přepne Lyžování ↔ GPS logger a spustí nebo zahodí analýzu. Slouží k opravě omylu (zapomenutý přepínač) [návrh].
- Režim určuje jen **zobrazení a analýzu**, nikdy surová data. Surový záznam bodů je u obou stejný, takže se dá kdykoli přepočítat.
- Slovník: v režimu GPS logger se nepoužívá „jízdy“ ani „klesání“ jako hlavní údaj, místo toho „vzdálenost“, „stoupání“ a „klesání“ (součet výšky); čísla i jednotky stejné jako jinde.

## 4. Pravidla z příruček a z nich odvozené hodnoty

Zdroje: **[WP7]** = `wp7-guide-findings.md` (69 stran, předběžná příručka z roku 2010, čísla jsou indexy PDF, tištěná strana = PDF − 4), **[W81]** = `w81-guidelines-findings.md` (447 stran, psané hlavně pro Windows Store; kapitola o škálování se na Silverlight výslovně nevztahuje, W81 s. 290). Značky: **[návrh]** = rozhodnutí tam, kde příručky mlčí; **[ověřit]** = musí se vyzkoušet na telefonu nebo v SDK.

Rozměry jsou v DIP aplikace (Lumia 1020 = 480 × 800 DIP při 160 %, ≈ 8,16 DIP na mm). Příručky zadávají dotyk v milimetrech a jejich „pixelové“ hodnoty odpovídají jiným displejům, proto se přepočítává z mm.

### 4.1 Rozměry a dotyk

| Veličina | Příručky | V aplikaci |
|---|---|---|
| Nejmenší aktivní cíl | 7 mm [WP7 s. 8–9, W81 s. 428] | 57 DIP, jen pro řídké sekundární prvky |
| Doporučený cíl | ≥ 9 mm [WP7 s. 8, W81 s. 428] | **74 DIP** u všech běžných prvků |
| Cíl včetně mezery | doporučeno 13,5 mm [W81 s. 428] | **110 DIP** rozteč mezi prvky na mapě |
| Mezera mezi cíli | ≥ 2 mm [WP7 s. 9, W81 s. 428] | 16 DIP |
| Viditelný prvek | 90–100 % cíle [W81 s. 428] (WP7 až 60 %) | viditelný tvar = cíl |
| Prvky s vážným následkem omylu, často mačkané, u okraje | větší, s větším odstupem od okraje [WP7 s. 8, W81 s. 429 „Error Consequence“] | **Start / Pauza / Pokračovat / Ukončit: výška 100 DIP** (≈ 12 mm), min. šířka 140 DIP, odstup od okraje a mezi Pokračovat a Ukončit ≥ 24 DIP [návrh, rukavice příručky nepokrývají, ověřit] |
| Řádek seznamu | rozteč v ukázkách ≈ 96 [WP7 s. 46, měřeno] | 96 DIP, aktivní plocha na celou šířku |
| Okraj stránky | 24 [WP7 s. 9, 36, měřeno] | 24 DIP (šablona Silverlight: 12 + 12) |
| Mezera mezi dlaždicemi | 12 [WP7 s. 51] | 12 DIP; dvě dlaždice (480 − 2×24 − 12) / 2 = **210 DIP** široké, ≥ 90 DIP vysoké |
| Hlavička stránky | zabírá ≈ ¼ výšky [WP7 s. 29, 48, měřeno]; 42pt nadpis se na úzkém displeji nepoužívá [W81 s. 307] | kompaktní: název aplikace VELKÝMI 15–18 px + titulek stránky malými ≈ 32 px, dohromady ≈ 90 DIP [návrh] |

Gesta: akce se provede až při zvednutí prstu, takže odtažení prstu ji zruší [WP7 s. 14, W81 s. 94]; základní úkoly jedním prstem, gesta nepoužívat jako zkratky [WP7 s. 10]; hodnota pod posuvníkem se ukazuje **nad** prstem [W81 s. 204, 434].

### 4.2 Navigace a příkazy

- Mapa ani posuvník nesmí být uvnitř Panoramy ani Pivotu a v Pivotu nesmí být textové pole [W81 s. 134, 162, 410, WP7 s. 58]. Panorama max. 4 (WP7) až 5 (W81) sekcí. Záznam i mapa v Detailu tedy zůstávají samostatné stránky (návrh v kap. 2).
- Příkazy nutné k dokončení úkolu patří na plochu, ne do ApplicationBar [W81 s. 87, 91]: **Start / Pauza / Pokračovat / Ukončit jsou na obrazovce nad mapou.**
- Pauza a Pokračovat mají **stále stejné místo** a ikona ukazuje následující akci, stav (nahrává / pozastaveno) je zvlášť textem [W81 s. 31].
- **Záznam nemá ApplicationBar** (rozhodnuto po zkoušce F0, zbytečně zabírala místo); navigace je řádek textových tlačítek v panelu. Pro ostatní stránky platí:
- ApplicationBar: nejvýš 4 tlačítka, ikony 48 × 48 bílé na průhledné (kruh kreslí lišta), text položek menu 14–20 znaků, průhlednost jen 0 / 0,5 / 1; při 1 se stránka zmenší [WP7 s. 59–60]. Na Záznamu **0,5** (nepřekládá se, `DrawingSurface` se nemění o velikosti), obsah nad lištou nechává rezervu. Dokument o minimalizovaném režimu mlčí [ověřit v SDK].
- Tlačítko Zpět vrací o jednu stránku, systém jej spravuje; v aplikaci žádné tlačítko „Zavřít“ [WP7 s. 21, W81 s. 93, 269]. Otevřený popover se zavírá nejdřív Zpět.
- Kontextové menu: podržení, nejvýš 5 položek (WP7; W81 až 6), nikdy jediná cesta k akci [WP7 s. 61, W81 s. 104]. Podržení se nemá používat k ničemu jinému než k informacím a nabídkám [W81 s. 440], proto se příkazy z Deníku zrcadlí v ApplicationBar Detailu.
- Přechody a dotyková odezva: stisk položky ji lehce zmenší (`TiltEffect`), na mapě ne [WP7 s. 11, W81 s. 21]; odezva ihned, ne po dokončení výpočtu [WP7 s. 11, W81 s. 440].
- Orientace: pouze na výšku (jako dnes); příručky počítají s více orientacemi, ale Hub je jen na výšku [W81 s. 131] [návrh].

### 4.3 Typografie a texty

- Písmo Segoe WP (v příručkách Segoe UI). Velikosti v SDK (px): Small 18,7, Normal 20, Medium 22,7, MediumLarge 25,3, Large 32, ExtraLarge 42,7, ExtraExtraLarge 54,7, Huge 72 [ověřit v ThemeResources]. Nejmenší doporučené písmo 9 pt (≈ 12 px) pro krátké texty, 15 pt u popisků na miniaturách [W81 s. 304, 309, WP7 s. 55]; popisky dlaždic **min. 18,7 px** [návrh].
- Hodnoty a rychlost: **Semibold nebo Regular, ne Light.** Řada písem je laděna pro světlý text na tmavém, na světlém pozadí Light a Semilight nevydrží [W81 s. 310, 349]; na sjezdovce hraje roli i odlesk [návrh, ověřit na slunci]. Rychlost 54,7–72 px, hodnoty dlaždic 32 px, popisky 18,7 px s neprůhledností 60 % [W81 s. 305].
- Nejvýš pár velikostí a vah [W81 s. 348]; 20pt a 16pt řádek na jedné stránce nemíchat [W81 s. 304].
- **Číslice pevné šířky** u živé rychlosti [W81 s. 346]. Silverlight 8.1 `Typography.NumeralAlignment` pravděpodobně nemá, náhrada je buňka pevné šířky zarovnaná vpravo [ověřit].
- Velká a malá písmena: titulek stránky, tlačítka, názvy seznamů a skupin **malými**, název aplikace **VELKÝMI** [WP7 s. 67]; popisky a stavové texty jako věta; jednotky ve správném tvaru (km/h, m), ne „KM/H“ [W81 s. 346]. Data píšeme česky („sobota 15. 3.“) a ne velkými [návrh, odchylka od WP7 s. 67].
- Interpunkce: bez dvojtečky za popiskem a bez výpustky v nadpisech a na tlačítkách [WP7 s. 68, W81 s. 137]; pomlčka v rozsazích, znak × [W81 s. 346]; desetinná čárka podle kultury telefonu.
- Tlačítka: jedno sloveso, nejvýš dvě slova [WP7 s. 36, W81 s. 95]; místo OK / Zrušit konkrétní odpověď [W81 s. 159].
- Slovník bez lyžařského slangu [W81 s. 258] a s rezervou +40 % délky při překladu [W81 s. 259]: místo „vertikála“ **klesání** a **stoupání**, místo „run“ **jízda**, **lanovka**, **vlek**, **čekání**, **přesun**.
- Chybové texty lidsky a s návodem, bez kódů [WP7 s. 66, W81 s. 64, 169]; např. „Poloha je vypnutá. V nastavení telefonu ji zapni.“ spolu s tlačítkem *nastavení* (`ms-settings-location:`) [ověřit].

### 4.4 Barva a motiv

- **Vždy tmavé téma** (rozhodnutí 3): tmavé štětce se nastavují ručně ve slovníku stylů, akcent zůstává systémový. Příručka vývojáři vypnutí tématu nedoporučuje [WP7 s. 31], proto se musí ověřit, jak se tmavá aplikace chová na telefonu se světlým systémovým motivem (prvky kreslené systémem, viz rizika). WP8 má 20 akcentů [vlastní znalost], takže na žádném konkrétním se nespoléháme.
- Barvy úseků (sjezd, výjezd, čekání, přesun) jsou **pevná paleta nezávislá na akcentu** a s ikonou i popiskem, protože **barva nesmí být jediným nositelem informace** [W81 s. 391] [návrh].
- Nic nebliká víc než 3× za sekundu [W81 s. 391]; indikátor nahrávání nebliká, nanejvýš pomalý puls (≤ 1 Hz).
- Prvky nad mapou mají poloprůhledný podklad z barev motivu, aby byly čitelné na zimní i turistické mapě [WP7 s. 52–55 pro text na obrázku].
- Tmavý motiv šetří baterii (AMOLED, WP7 s. 32) [vlastní znalost]; na slunci pomáhá Semibold a vysoký kontrast čísel. Mapový styl (`winter` / `tourist`) je volba v Nastavení, výchozí `winter`; tmavý podklad prvků nad mapou je pevný [návrh].

### 4.5 Seznamy, data a mapa

- Deník: `LongListSelector` se skupinami po měsících, názvy skupin malými písmeny [WP7 s. 67], skok mezi skupinami (jump list) [W81 s. 193–199 [ověřit na WP8.1]]. Řádek dvouřádkový s ikonou [WP7 s. 45–46]; všechny položky se chovají stejně [W81 s. 152].
- Smazání položky s animací [W81 s. 12]; po návratu z Detailu stejná pozice seznamu [W81 s. 154]; při načítání zástupné řádky a indeterminate pruh nahoře [W81 s. 175, 246].
- Prázdný stav: zástupný text uvnitř seznamu [W81 s. 162], obsah si určujeme sami [návrh].
- Mapa zabírá co nejvíc obrazovky [W81 s. 155]. Přesnost polohy ve třech pásmech s několika po sobě jdoucími zprávami před přepnutím, aby ukazatel neskákal [W81 s. 68–70].
- Časová osa a výškový graf: horizontální, hodnota nad prstem, aktivní plocha vyšší než jezdec [W81 s. 202–204, 434]. Velká čísla, dashboardové dlaždice a grafy příručky nepokrývají [návrh].

### 4.6 Potvrzení, chyby a průběh

- **Potvrzení vlastní akce = popover u spouštěče**, ne okno s OK / Zrušit [W81 s. 115, 117, 159]. Text je tvrzení („Uložit záznam a ukončit“), obsahuje **jen tu jednu akci**, zrušení je klepnutí mimo. Silverlight nemá `Flyout`, píše se vlastní `Popup` (nebo `CustomMessageBox` z Toolkitu) [ověřit].
- **„Podrž pro ukončení“ příručky nedoporučují** (časované interakce a podržení jen pro informace, W81 s. 431, 435, 440). Ukončit proto potvrdí popover, ne držení.
- Modální dialog jen pro naléhavé věci s trvalým následkem; titulek krátký, bezpečná volba vpravo [W81 s. 159–160].
- Toast se nepoužívá pro ztrátu GPS, nízkou baterii ani jiné přechodné události, patří tam trvalý ukazatel na obrazovce [W81 s. 387] [návrh]. Poloha vypnutá: dialog s *nastavení* a *zkusit znovu* [W81 s. 65].
- Průběh se ukazuje u operací nad 2 s; determinate pro export, indeterminate pruh nahoře pro nemodální načítání [W81 s. 166, 168, 173]; stavy textem (hledám, ukládám / pozastaveno, selhalo) [W81 s. 174]. První GPS fix trvá 1–2 s i déle [W81 s. 67], takže „hledám GPS“ je normální stav.
- Čtečka obrazovky: živá rychlost se nenastavuje jako `Assertive` [W81 s. 392].

### 4.7 Co příručky nepokrývají a rozhodujeme sami

Zimní provoz (rukavice, odlesk, jedna ruka, dosah palce), velká čísla a dashboardové dlaždice, grafy, barvy stavů, rozložení stránky Nastavení, texty prázdných stavů, ladění češtiny, chování a UX při zamčeném telefonu a záznamu na pozadí (W81 s. 67, 268 popisují životní cyklus WinRT, který se na Silverlight s `RunningInBackground` nevztahuje), akcelerometr a gyroskop. Tyto věci jsou v návrhu označené [návrh] a před dokončením se zkoušejí na telefonu.

## 5. Implementační plán

Mapa je od začátku 3D (rozhodnutí 5), takže největší riziko jde na začátek. Každá fáze je dokončená, když se sestaví pro ARM, nasadí na telefon a projde kontrolním seznamem. Velikost: S = do dne, M = pár dní, L = týden a víc (hrubý odhad).

| Fáze | Obsah | Výstup a kontrola na telefonu | Vel. |
|---|---|---|---|
| **F0. Zkouška s mapou** | Do řešení přidat `MapyCzWpSilverlight` a nativní komponentu (ARM, SharpDX 2.6.3, `Assets.targets`, manifesty: `SharpDX.WP8.Interop`, typy souborů `.mcdb .mcjournal .ini`), vše na testovací stránce. Na ní: `UpdatePosition`, trasa přes `Overlays.SetLines`; XAML tlačítka 74 / 100 / 110 DIP nad mapou; `Popup` nad `DrawingSurface`; ApplicationBar s průhledností 0,5; panel o dvou výškách nad mapou; `TiltEffect`; číslice rychlosti Semibold; tmavé štětce ručně; Toolkit (`ToggleSwitch`, `ListPicker`, `LongListSelector` s jump listem); měření paměti se záznamem a akcelerometrem | Mapa se ukáže, dotyky a popover fungují, seznam odchylek od návrhu. Kontrola v rukavicích a na slunci | M |
| **F1. Základ vzhledu** | `Styles\Dark.xaml` (tmavý slovník, systémový akcent), typografické styly (hodnota Semibold, popisek, jednotka, titulek), `StatTile`, `GpsSignalBars`, `ModeSwitch`, `HoldToConfirmButton` (výplň při držení), `ConfirmPopover`, ikony pro ApplicationBar 48 × 48 | Galerie prvků na jedné stránce | M |
| **F2. Stav a model** | `RecordingMode` (uložený v sezení i archivu, staré záznamy = Lyžování); stav sezení „k uložení“; živé hodnoty (rychlost, klesání, počet jízd, čas); úroveň GPS signálu s hysterezí; předehřátí GPS po otevření stránky; zjištění střediska podle polohy | Jednotkově ověřené na PC, hodnoty viditelné v Diagnostice | M |
| **F3. Záznam** | Nová `MainPage` bez Panoramy: mapa, HUD (GPS, tlačítka mapy), karta s rychlostí a dlaždicemi, Start / Pauza / Pokračovat / Ukončit (podržení + popover), přepínač režimu, pruhy chyb, rozpracovaný záznam, ApplicationBar | Celý den záznamu přes obrazovku, zamčení telefonu, návrat | L |
| **F4. Dokončení záznamu** | Stránka souhrn + popisek + uložit / zahodit | Záznam se po pádu neztratí | S |
| **F5. Deník** | `LongListSelector` po měsících, souhrn sezóny, řádky, prázdný stav, kontextové menu, smazání s popoverem, export (dnešní kód) | Stará data se zobrazí, export funguje | M |
| **F6. Detail dne** | Mapa přes celou stránku, panel o dvou výškách, časová osa s ukazatelem, dlaždice nej-hodnot, tři součty, výškový graf, seznam jízd, zvýraznění na mapě, varianta GPS logger | Detail Jasné z archivu je použitelný palcem | L |
| **F7. Střediska** | Seznam z katalogu, detail s lanovkami a sjezdovkami na mapě, detekce podle polohy místo pevné Jasné | Mapa Jasné s lanovkami | M |
| **F8. Nastavení a diagnostika** | Sekce, přepínače, výběry, Diagnostika (surové hodnoty, graf akcelerometru) | Přesunuté dnešní volby | S |
| **F9. Úklid** | Odstranit starou `MainPage` s Panoramou, `TileMapControl`, `MapPage`, `MapyCzWinterTileSource`, nepoužité reference (Mapsui, BruTile, Newtonsoft.Json; ověřit, že je nic nevolá), klíč Mapy.com ze zdroje, živou dlaždici v novém stylu, texty | Čistý build, menší balíček | S |
| **F10. Editor úseků** | Viz 3.7 | Opravy ručně | M |
| **Souběžně: analyzér V2** | `SkiRunAnalyzerV2` podle karet `docs\slopes\cards\` za rozhraním, aby UI zůstalo stejné; porovnání starého a nového na vašich trasách | Méně falešných a rozdělených jízd | L |

**Stav F0 (2026-11-22):** hotová je integrace a zkušební stránka, ověření na telefonu zbývá.
- Do `GpxSkiTracker.sln` jsou přidané `MapyCzWpSilverlight` a `.Native` z `..\HikeMapy` (odkaz na místě, kód v HikeMapy se nemění); „Any CPU“ hlavního projektu se v solution mapuje na ARM.
- `GpxSkiTracker.csproj`: reference na obě knihovny a SharpDX 2.6.3, import `Assets.targets`; `Package.appxmanifest`: `SharpDX.WP8.Interop` a typy souborů `.mcdb .mcjournal .ini`. Sestavení pro ARM prochází, balíček obsahuje nativní komponentu, SharpDX a assety mapy.
- Zkušební stránka `MapSpikePage` (Nastavení → Ladění → „zkouška mapy (F0)“): mapa přes celou stránku, poloha z Geolocatoru, tlačítka 74 / 100 / 110 DIP přepínaná tlačítkem *velikost*, panel o dvou výškách (klepnutí nebo tažení za hlavičku), tlačítko „podrž pro ukončení“ s výplní a `Popup` s potvrzením, test číslic (1111 vs. 8888), paměť a diagnostika mapy, ApplicationBar s průhledností 0,5, zkušební trasa z menu.
- **Zjištění z telefonu (2026-11-22):** mapa se načítá a funguje. (1) ApplicationBar bez tlačítek zabírala dole zbytečné místo, proto **Záznam nemá ApplicationBar**: panel jde až ke spodní hraně a Deník, Střediska a Nastavení jsou textová tlačítka v panelu při Zastaveno; ApplicationBar zůstane jen na stránkách, kde má opravdu ikony (např. Detail). (2) Písmo bylo příliš velké; ve zkoušce teď platí rychlost 40, hodnoty 24, popisky 14, jednotky 15, nadpisy a tlačítka 20 (příručkové „aspoň 18,7 px“ pro popisky se neukázalo jako vhodné). (3) Tlačítka na mapě 100 DIP jsou v pořádku. (4) Mapa si polohu ani kompas sama nečte: hostitel musí posílat `UpdatePosition` (poloha, přesnost, rychlost, směr) a `UpdateHeading` (kompas s kvalitou); zkušební stránka obojí dělá (Geolocator a `Compass`), reálná stránka Záznam to převezme z `MainViewModel`.
- **F1 (2026-11-22) hotová, k ověření na telefonu:** `Styles\Dark.xaml` (štětce, velikosti písma, styly textu, `GstButton` a `GstMapButton` bez focusu se stiskem v barvě akcentu), prvky `StatTile`, `GpsSignalBars` (+ `GpsSignalLevelTracker` s hysterezí 3 zpráv, ověřeno testem na PC), `ModeSwitch`, `HoldToConfirmButton`, `ConfirmPopover`, výčet `RecordingMode`. Zkušební stránka je přepsaná na galerii těchto prvků; sledování polohy se drží uprostřed viditelné části nad panelem (`FollowAnchorFraction` podle výšky panelu).
- **F2 a F3 (2026-11-22) hotové, k ověření na telefonu:** `RecordingMode` je v sezení (`TrackSessionState.Mode`) i v archivu (`ArchivedTrackItem.Mode`), poslední použitý režim se pamatuje (`RecordingModeStore`), u Loggeru se nespouští živá analýza. `LiveSessionStats` počítá vzdálenost, aktivní čas, stoupání a klesání (práh 3 m), nejnižší a nejvyšší bod, max. rychlost (test na PC prošel). Nová úvodní stránka `RecordPage` (WMAppManifest i Package.appxmanifest): mapa, GPS sloupky, tlačítka 3D a sledování, panel o dvou výškách, tři dlaždice podle režimu a rozšířené hodnoty v zvednutém panelu, tok start / podržení = pauza / pokračovat / podržení = ukončit s potvrzením, trasa nahrávání na mapě, pruh pro vypnutou polohu. Tlačítko *deník* zatím otevře starou stránku s Panoramou (do F5) a *nastavení* Nastavení. Ukončení zatím záznam rovnou uloží do deníku (stav „k uložení“ a stránka Dokončení jsou F4).
- **Úprava po zkoušce F3 (2026-11-22):** (1) navigace je **vlastní dolní lišta** `BottomNavBar` (domů, deník, střediska, nastavení; ikony kreslené vektorově, aktuální položka v barvě akcentu, výška 64 DIP) podle Slopes, ne systémová ApplicationBar a ne tlačítka v panelu; jednotlivé stránky ji budou používat postupně (zatím Záznam). (2) Panel byl příliš vysoký (přes polovinu displeje), proto je kompaktní: tenká rukojeť se stavem, rychlost a tři dlaždice v jedné řadě, přepínač režimu 48 DIP, tlačítka 80 DIP; výška panelu 264 (zastaveno) a 208 (nahrává) plus lišta 64 DIP, tedy 41 % a 34 % výšky.
- **F4, F5, F6 (2026-11-22) napsané, build pro ARM prochází, na telefonu neověřené:**
  - **F4 Dokončení:** podržení *ukončit* už nic neukládá a otevře `FinishPage` (souhrn podle režimu, nepovinný popisek, *uložit do deníku*, *zahodit záznam* s potvrzením, Zpět = záznam zůstane pozastavený). Stav „k uložení“ je `MainViewModel.PendingFinish` (ukládá se do `gps-session.xml`; `BeginFinish`, `CancelFinish`, `DiscardCurrentSession`, `StopTrackingAndArchiveCurrentSession(label)`). Po restartu ukáže Záznam pruh „Záznam čeká na uložení“ s tlačítkem *dokončit*. Popover „Opravdu ukončit?“ u Záznamu odpadl, jeho roli převzala stránka Dokončení.
  - **F5 Deník:** `DiaryPage` (souhrn sezóny srpen–červenec, řádky seskupené po měsících, popisek, export GPX / XML / akcelerometr, smazání s popoverem; klepnutí otevře Detail, podržení akce). Čísla dne (`StatsReady`, vzdálenost, stoupání, klesání, vertikála, jízdy) se počítají jednou a ukládají do indexu archivu: u nového záznamu hned, u starších a u Lyžování na pozadí (`EnsureArchiveStatsAsync`). Nové `DeleteArchivedTrack`. `TopLevelNavigation` drží zásobník Zpět krátký.
  - **F6 Detail dne:** `DetailPage` (mapa přes celou stránku, trasa obarvená podle druhu úseku, panel o dvou výškách, tři dlaždice, časová osa s klepnutím, výškový graf, seznam jízd; klepnutí na jízdu ji zvýrazní bílým lemem na mapě, v grafu i na ose). Varianta GPS logger: bez úseků, jen součty a graf. Chybí: ukazatel tažením po ose, editace (F10), vrstva středisek (F7).
- **F8 Nastavení (2026-11-22) napsané, build prochází, na telefonu neověřené:** `SettingsPage` v tmavém stylu s dolní lištou, sekce *zobrazení* (styl mapy zimní / turistická, `AppSettings.MapStyle`, čtou ho Záznam a Detail), *akcelerometr a gyroskop* (dnešní volby přepsané na vlastní `ToggleRow` a `SegmentedChoice`, protože Silverlight Toolkit není přidaný; změny se ukládají hned), *ladění* (zkouška mapy), *o aplikaci* (verze). Záměrně **není** volba „nechat displej svítit“: vypnutá detekce nečinnosti při záznamu je to, co drží aplikaci naživu pod zámkem. Volba „graf zrychlení“ zmizela, protože graf byl jen na staré stránce. Jednotky a interval záznamu nejsou (GPS musí jít po 1 s). Diagnostika (surové hodnoty, graf akcelerometru) zatím není.
- **F7 Střediska (2026-11-22) napsané, build prochází, na telefonu neověřené:** po rozhodnutí uživatele se data berou **přímo z API Slopes** (`https://my.getslopes.com/api/v2/`, bez přihlášení, zkoušeno; popis v `docs\slopes\cards\Q9-strediska-data-a-api.md`) místo vlastního XML z OSM. `Resorts\SlopesApi` (3 volání: střediska v okolí s polygony hranic, detail, mapping), `ResortService` (index v `resorts\index.json` v izolovaném úložišti, detail a mapping jako JSON, funguje offline po stažení, nabídka aktualizace při nové `mapdata_generation`), `ResortModels` (parser; převod na existující `ResortDefinition`, takže stávající rozbor jízd funguje pro každé středisko; sjezdovky bez polygonu se rozšíří z osy o 25 m na každou stranu), `ResortLayer` (lanovky světle, sjezdovky podle obtížnosti modře / červeně / černě). Stránky `ResortsPage` (seznam, hledání bez diakritiky, „najít střediska v okolí“) a `ResortPage` (mapa s vrstvou, čísla, stáhnout / aktualizovat / smazat). Záznam v režimu Lyžování po prvním fixu najde středisko podle hranic, při prvním výskytu ho stáhne a nakreslí vrstvu; v Detailu dne se vrstva kreslí pro stažené středisko. Rozbor (`MainViewModel.ResortForPoints`) bere stažené středisko podle polohy stopy, jinak vestavěnou Jasnou (offline). Neověřeno: chování `radius` (server vrátil 111 středisek), výkon rozboru s 53 polygony, lanovky se zatím nepárují po stanicích (to dělá stará logika). Rizika: nedokumentované API cizí služby se může změnit a podmínky služby takové použití asi neumožňují; data jsou ze stahování po jednom středisku, nic hromadně.
- **F7b Stav střediska (2026-11-22) napsané, build prochází, parser ověřen na uložených odpovědích (Jasná, Breckenridge, Heavenly), na telefonu neověřené:** `ResortPage` je přepsaná na mapu a panel o dvou výškách. Velká výška (podle `docs\slopes\cards\Q10-stav-strediska-pocasi-aktivita.md`) ukazuje: *provoz* (otevřené lanovky a sjezdovky, procento, rozpad podle obtížnosti, u středisek s živým stavem seznam lanovek se stavem a tlačítko **stav** na mapě, které obarví lanovky a sjezdovky podle stavu), *sníh podle komunity* (věta, výsledky hlasování za 48 h / 7 / 14 / 30 dní jako sloupce 8 kategorií, věta „většinou / část lidí / jen málo lidí“), *předpověď nového sněhu* (až 10 dní, den + noc, typ srážek, zdroj a čas), *průměrný den uživatelů* (vertikála, vzdálenost, jízdy, časy, rychlost), odkaz na stránku střediska. Stav se ukládá (`resorts\{id}.info.json`) a po 2 hodinách se obnovuje; offline se ukáže uložený s časem. Jasná má v datech Slopes `supports_status` i `supports_live_status` = false, takže tam provoz ze Slopes není a nabízí se jen odkaz na web střediska. Hodnoty „většinou / část / málo“ (50 % a 20 %) jsou moje volba, Slopes prahy nezveřejňuje.
- **F11 Účet Slopes (zatím jen záměr, rozhodl uživatel 2026-11-22):** přihlášení k vlastnímu účtu Slopes a synchronizace a záloha záznamů tam jako ve Slopes. Je potřeba nejdřív zjistit z dekompilátu přihlášení a nahrávání aktivit (formát těla, ID, verze) a udělat to nejdřív **jen čtecí** (stažení vlastních aktivit). Zápis do cizí služby je jiná kategorie než čtení veřejných dat: může poškodit účet nebo vést k jeho zablokování a formát se může kdykoli změnit. Pokud přihlášení vyžaduje klíč vložený v aplikaci (v nativní knihovně), nebudu ho vytahovat bez výslovného rozhodnutí uživatele. Heslo se nebude ukládat, jen token v izolovaném úložišti.
- **Analyzér V2 (plán 2026-11-22, nic neimplementováno):** podrobný postup je v `docs\analyzer\ANALYZER-V2-PLAN.md`. Směs dnešního kódu a karet Slopes, ověřená měřením na stopě z 12. 4. 2026 (stanice lanovek ze Slopes sedí, dwell v časových oknech, díry a špatné fixy). Výsledek zůstává souvislou osou a rozlišuje **čekání na lanovku** (`LiftQueue`), zastávku nahoře, pauzu a **přechod** (nový `SkiSectionKind` vedle stávajícího `SkiSectionType`). Doporučené pořadí: F9 → V2-0 až V2-3.
- **Účet Slopes (průzkum 2026-11-29):** `docs\slopes\cards\Q11-ucet-synchronizace-sdileni.md` (přihlášení, synchronizace, formát záznamu, podmínky sněhu, přátelé a sdílení polohy, návrh F11 A až E).
- **Live dlaždice (plán 2026-11-29, nic neimplementováno):** `docs\ui\LIVE-TILE-PLAN.md`. Vzhled podle režimu, společné stavy (pauza, čeká na uložení, bez signálu), živý stav lyžování (jízda, lanovka, fronta …) z nového `LiveStateDetector`; varianty k výběru (L1–L4, S1–S3, H1–H4, W1–W3, G1–G3).
- **Zatím neudělané:** Silverlight Toolkit (`ToggleSwitch`, `ListPicker`, `TiltEffect`), tmavé štětce ve slovníku stylů a test na telefonu se světlým systémovým motivem, `LongListSelector` s jump listem.

Pořadí a závislosti:
- F0 jde první; bez ní se nedá odhadnout F3 ani F6.
- F1 a F2 jsou potřeba pro F3; F3 → F4. F5 potřebuje jen F1 a F2, takže může jít souběžně s F3.
- F6 potřebuje F0, F5 (navigace) a ideálně stabilní model úseků; časová osa čte `SkiSection`, takže nový analyzér ji nepřepisuje.
- F7 po F6 (sdílí panel i mapu). F9 až po F3 a F5, jinak by se zlomil dnešní provoz.

Režimy (kap. 3.8) se netýkají jedné fáze: F2 přidá `RecordingMode` a výpočet hodnot obou režimů, F3 obě sady dlaždic a vypnutou analýzu u GPS loggeru, F5 řádky a souhrn Deníku pro oba režimy, F6 obě varianty Detailu, F8 nastavení režimů. Ověření ve F3 a F6 proběhne dvakrát, jednou pro každý režim.

Technické poznámky:
- Mapová knihovna je **jen ARM**: emulátor (x86) ani Any CPU nepůjdou. Řešení mapuje všechny projekty do ARM (zkušenost z `SlNativeTest`); build MSBuild 14, nativní část potřebuje toolset v120 (Visual Studio 2013).
- Silverlight Toolkit (`ToggleSwitch`, `ListPicker`, `ContextMenu`, `TiltEffect`) se přidá z NuGetu.
- Mapa je vždy nejvýš na jedné stránce. Odchod ze Záznamu do Deníku ji uvolní a návrat ji znovu postaví (README 7.6: odpojení povrchu je ošetřené).
- `MainViewModel` (~2 870 řádků) se nerozděluje; nová logika jde do malých pomocných tříd.
- Rozměry, barvy a písma patří do jednoho slovníku stylů, ne do stránek.

## 6. Rizika a co ověřit na telefonu

| Riziko | Jak ověřit / ošetřit |
|---|---|
| Integrace mapové knihovny (ARM only, dvě knihovny + nativní komponenta, zdroje v `HikeMapy`, APPX0505 a APPX1704, MSBuild 14, toolset v120) | F0 na prázdné stránce, README sekce 2 a 9 krok za krokem |
| XAML nad `DrawingSurface`: dotyky, `Popup`, ApplicationBar s průhledností 0,5 | F0; při potížích popover nahradit prvkem uvnitř stránky |
| Panel měnící výšku nad mapou: ruční posun středu, plynulost tažení | F0 a F6; při potížích jen klepnutí na hlavičku |
| **Tmavý motiv ručně:** prvky kreslené systémem (ApplicationBar, `MessageBox`, celoobrazovkový výběr `ListPicker`, klávesnice) se řídí motivem telefonu, takže při světlém systémovém motivu mohou být světlé | F0 na telefonu se světlým i tmavým motivem; v nejhorším vlastní popover místo `MessageBox` |
| Paměť: mapa + záznam + akcelerometr + analýza v jednom procesu | měřit `DeviceStatus.ApplicationCurrentMemoryUsage` po otevření mapy a po hodině záznamu; mapu uvolnit při odchodu ze stránky |
| Podržení tlačítka v rukavicích (doba, výplň) a dotyky 100 DIP | F0 a skutečný den na svahu; dobu podržení nastavit z testu |
| Vykreslování 3D mapy při zamčení | povrch se odpojí a mapa přestane kreslit (README 7.6); záznam GPS tím není dotčen |
| Baterie: kreslení mapy | knihovna sama snižuje fps v klidu (README 8); při záznamu navíc vypnout 3D, pokud se prokáže vliv |
| Časová osa a grafy jsou vlastní kreslení | jednoduchý `WriteableBitmap`, který už kreslí graf akcelerometru |
| Starý `TileMapControl` a Panorama zmizí až ve F9 | do F3 zůstává dnešní aplikace použitelná |

## 7. Rozhodnutí (odsouhlaseno 2026-11-21)

| # | Téma | Rozhodnutí |
|---|---|---|
| 1 | Navigace | Bez Panoramy, mapa jako domovská stránka |
| 2 | Systémová lišta | Zůstává viditelná nad mapou |
| 3 | Motiv | Vždy tmavý (Silverlight 8.1 nemá `RequestedTheme`, tmavé štětce se musí nastavit ručně v slovníku stylů [ověřit]) |
| 4 | Detail dne | Mapa přes celou stránku a dolní panel o dvou výškách (navrženo podle vaší připomínky ke Slopes, podrobnosti v 3.3; k potvrzení při F0) |
| 5 | Pořadí | Rovnou 3D mapa (`IMapSurface` se nedělá, starý `TileMapControl` se odstraní ve F9) |
| 6 | Střediska | Ano, v prvním kole (F7) |
| 7 | Pauza a Ukončit | **Podržení pozastaví; v pozastavení zelené pokračovat (klepnutí) a červené ukončit (podržení)**; Ukončit vede na stránku Dokončení s uložit / zahodit (změněno 2026-11-22; příručky držení nedoporučují, záměrná odchylka) |
| 8 | Rychlost | Semibold |
| 9 | Slovník | Ponechat „vertikála“ (v textech výše „klesání“ nahradit) |
| 10 | Hlasové ovládání | Ne |

K bodu 4: rozbor kódu Slopes potvrdil, že mapa je tam podkladem a obsah je v dolním panelu, který mění výšku (`docs\slopes\ui-structure.md`). U nás je panel plochý XAML nad mapou o dvou výškách, **malý** (klíčová čísla, časová osa) a **velký** (statistiky, graf, seznam jízd), přepíná se klepnutím na hlavičku nebo tažením za ni; mapa se nikdy nemění o velikosti.

### 7.1 Původní znění otázek

Moje doporučení bylo vždy první volba.

1. **Bez Panoramy, mapa jako domovská stránka** (doporučeno) vs. zachovat Panoramu s mapou v samostatné stránce.
2. **Systémová lišta zůstane viditelná nad mapou** (baterie a čas jsou na sjezdovce užitečné) vs. skrytá pro maximum místa.
3. **Motiv:** řídit se systémovým (světlý / tmavý) a styl mapy vázat na motiv (doporučeno), nebo vždy tmavý.
4. **Detail dne:** mapa pevná nahoře (doporučeno), nebo celostránková mapa a ostatní v přepínání.
5. **Pořadí:** nejdřív UI na starém `TileMapControl` (fáze A–D), 3D mapa potom (doporučeno), nebo rovnou 3D mapa.
6. **Střediska** (katalog místo pevné Jasné): zatím mimo, nebo už v prvním kole?
7. **Ukončení záznamu:** popover s jedinou akcí a klepnutí mimo = zrušit (doporučeno, odpovídá příručce), nebo i tak „podrž pro ukončení“, které příručka nedoporučuje.
8. **Hlavní číslo (rychlost):** Semibold pro čitelnost na slunci (doporučeno, příručka varuje před Light na světlém pozadí), nebo tenké Light podle Metro vzhledu; rozhodne zkouška A0.
9. **Slovník:** „klesání“ a „stoupání“ místo „vertikála“ (příručka W81 s. 258 odrazuje od slangu), jinak ponechat „vertikála“, jak ji znáte ze Slopes.
10. **Hlasové ovládání** (hands-free „pauza“, „ukončit“ v rukavicích, W81 s. 421–426): zatím mimo; podpora češtiny na WP 8.1 není ověřená.
