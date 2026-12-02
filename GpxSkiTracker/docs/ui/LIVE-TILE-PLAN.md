# Live dlaždice: plán (2026-11-29)

Stav: jen plán, nic není implementované. Varianty k výběru mají kódy (L1, S2, H3 …), shrnutí voleb je v kapitole 12.
Cíl: dlaždice na Startu ukáže, co se právě děje, a pár čísel. Nic víc; když se něco nevejde čitelně, vynechá se.

---

## 1. Jak je to dnes

- `UpdateLiveTile` / `RenderLiveTileImage` / `ClearLiveTile` v `ViewModels\MainViewModel.cs` (kolem ř. 3418).
- Kreslí obrázek 336 × 336: modré pozadí natvrdo, maskot `Mii.png`, bílý text km, čas, ▲ výjezdy, ▼ sjezdy, v rohu štítek „Aktualizace“.
- Ukládá se jako JPEG (s příponou `.png`) a nastaví se přes `StandardTileData.BackgroundImage`. Jen střední dlaždice.
- Mění se po každé živé analýze (každých 60 s, jen lyžování a skialpy), při pauze, pokračování a obnovení; při konci se vyčistí.
- U turistiky, chůze a GPS záznamu se analýza nespouští, takže dlaždice ukazuje jen počet bodů a délku.
- `RenderLiveTileImage_new.cs` je starší nepoužitá varianta mimo projekt.

## 2. Co platforma umí (Flip šablona, WP 8.1 Silverlight)

Primární dlaždice má v manifestu `TemplateFlip`. Šablonu za běhu změnit nejde, takže zůstává Flip.

| Část | Co tam jde |
|---|---|
| přední strana | obrázek, **Title** (jeden řádek dole vlevo, na střední zhruba 15 znaků), **Count** (odznak 1–99 vpravo nahoře, 0 = skrytý) |
| zadní strana | obrázek, **BackTitle** (řádek dole), **BackContent** (text, na střední asi 3 krátké řádky) |
| malá dlaždice | jen obrázek a odznak |
| široká | totéž co střední, víc místa; jen když se v manifestu zapne `HasLarge` a uživatel dlaždici roztáhne |

- Dlaždice se otáčí sama, jen když má zadní stranu; kdy, rozhoduje systém (po několika sekundách).
- Text kreslí systém (stejné písmo jako ostatní dlaždice), obrázky dodává aplikace.
- **Zamčená obrazovka:** aplikace může dát odznak a krátký text i na zamčenou obrazovku (rozšíření `LockScreen_Notification_*` v manifestu + ikona `DeviceLockImageURI`; uživatel aplikaci musí vybrat v Nastavení → Zamčená obrazovka). Text se bere z dlaždice; z které vlastnosti u Flip šablony, ověřím na telefonu. Při lyžování by to bylo praktické: podíváš se na zamčený telefon a vidíš „A2 · 18 jízd“.

## 3. Dva způsoby kreslení

**A: systémový text + ikona stavu** (doporučuju na začátek)
- Obrázky jsou hotové ikony v balíčku (bílé na průhledném), takže dlaždice má barvu akcentu jako ostatní.
- Texty (Title, BackContent) kreslí systém. Nic se nekreslí v aplikaci, funguje to spolehlivě i na pozadí a stojí to minimum baterie.
- Nevýhoda: text je malý a rozložení je dané.

**B: kreslený obrázek** (jako dnes, ale nový vzhled)
- Velká čísla, název lanovky velkým písmem, ukazatel postupu na lanovce, barevný proužek obtížnosti sjezdovky.
- Silverlight umí uložit jen JPEG, takže bez průhlednosti: pozadí se vybarví akcentem telefonu (`PhoneAccentColor`), vypadá to skoro stejně.
- Kreslí se, když je aplikace na pozadí (dlaždici vidíš jen na Startu). Dnešní kód to dělá taky: **pokud se ti dnešní dlaždice během záznamu na Startu mění, kreslení na pozadí funguje.**

**C: mix**: přední strana kreslená (B), zadní systémový text (A).

Náčrty níž: `[ikona …]` je obrázek, číslo vpravo nahoře je odznak Count, spodní řádek je Title / BackTitle.

## 4. Stavy společné pro všechny režimy

| Stav | Přední strana | Zadní strana |
|---|---|---|
| bez záznamu | viz volby K1–K3 | – |
| záznam běží | podle režimu (kap. 5–9) | podle režimu |
| pauza | `[ikona pauzy]`, Title „pauza · 12 min“ | součty dne jako při záznamu |
| čeká na uložení | `[ikona uložit]`, Title „uložit záznam?“ | „9:02–16:40 / čeká na uložení“ |
| bez signálu (déle než 60 s bez fixu) | `[šedá ikona]`, Title „bez GPS · 2 min“ | součty |

**Bez záznamu**
- **K1** výchozí logo aplikace, nic dalšího. Nejčistší.
- **K2** poslední den: přední logo, zadní „so 28. 11. · Jasná / 18 jízd · 6 240 m“ (u turistiky „12,4 km · ↑ 820 m“).
- **K3** sezóna: zadní „sezóna 25/26 / 9 dní · 54 200 m“.

## 5. Lyžování

### 5.1 Živý stav (jízda, lanovka, fronta …)

Dnes to přímo nejde: analyzér V2 běží každých 60 s nad celým dnem a nový úsek potvrdí až zpětně, takže změna by se na dlaždici objevila se zpožděním až kolem 2 minut (lanovka trvá 4–5 min, jízda 2–3 min).

Návrh: malý **`LiveStateDetector`** (C# 6, bez Silverlightu, ve složce `Analysis\V2`). Počítá jen z posledních 30–60 s, každých 10 s, a bere data střediska stejně jako V2.

| Stav | Kdy (výchozí prahy, doladí se v `tools\analyze`) | Text |
|---|---|---|
| lanovka | stoupá a je do 40 m od linie lanovky ve směru jízdy | „A2 Kosodrevina“ + postup 0–100 % (projekce na linii) |
| fronta | stojí nebo se šine ≥ 20 s do 80 m od dolní stanice | „fronta · A2“ |
| nahoře | stojí do 80 m od horní stanice | „nahoře · A2“ |
| jízda | klesá rychleji než asi 30 m/min | „jízda“ + sjezdovka, je-li do 25 m od její osy (obecné názvy jako „Connector“ se neukazují) |
| výstup | stoupá pomalu mimo lanovku | „výstup“ |
| stání | stojí jinde déle než 2 min | „stání · 6 min“ |
| přesun | nic z toho | „přesun“ |

- Bez staženého střediska jsou stavy bez názvů („výjezd“ místo „A2“).
- Nový stav se ukáže, až platí dva tiky po sobě (20 s), aby dlaždice neblikala; lanovka hned, ta je jednoznačná.
- Test v `tools\analyze`: přehrát stopu po 10 s a porovnat se stavem z dávkového V2. Cíl: shoda víc než 90 % času, přechod do 30 s.
- Vedlejší užitek: stejný stav může ukazovat i Záznam (malý štítek nad čísly). Jen pokud budeš chtít.

### 5.2 Varianty dlaždice

**L1: stav + odznak jízd** (A)
```
 přední                    zadní
┌────────────────────┐   ┌────────────────────┐
│                 18 │   │ 6 240 m vertikála  │
│     [ikona         │   │ 42 km · 2:35 h     │
│      lanovky]      │   │ max 78 km/h        │
│                    │   │                    │
│ A2 Kosodrevina     │   │ Jasná              │
└────────────────────┘   └────────────────────┘
```
Ikona a Title se mění se stavem (jízda: `[ikona lyžaře]` + „Čertovica“; fronta: `[ikona fronty]` + „fronta · A2“).

**L2: velká vertikála** (B nebo C)
```
┌────────────────────┐
│                 18 │
│  6 240 m           │
│  vertikála         │
│                    │
│ ▲ A2 Kosodrevina   │
└────────────────────┘
```

**L3: co jedu, velkým** (B nebo C)
```
 na lanovce                na sjezdovce
┌────────────────────┐   ┌────────────────────┐
│ A2              18 │   │ ▌Čertovica      18 │   ▌ = proužek barvy obtížnosti
│ Kosodrevina–Chopok │   │                    │
│ ████████░░░░  64 % │   │ jízda 19           │
│                    │   │ 54 km/h            │
└────────────────────┘   └────────────────────┘
```

**L4: minimum** (A): jen Title se stavem a odznak jízd, bez zadní strany.

Doplňky (každý zvlášť):
- **L+a** max rychlost dne na zadní straně.
- **L+b** široká dlaždice: stav vlevo, vpravo malý výškový profil dne (B).
- **L+c** zamčená obrazovka: odznak jízd + text stavu.

## 6. Skialpy

Stavy: výstup, sjezd, stání (detektor z kap. 5.1, lanovky se tu většinou neuplatní). Pro skialpinistu je důležité tempo výstupu.

**S1: stav + tempo** (A)
```
┌────────────────────┐   ┌────────────────────┐
│     [ikona         │   │ ↑ 1 240 m ↓ 980 m  │
│      výstupu]      │   │ 2 450 m n. m.      │
│                    │   │ 3:10 h · 9,8 km    │
│ výstup · 640 m/h   │   │                    │
└────────────────────┘   └────────────────────┘
```
Při sjezdu Title „sjezd · 48 km/h“.

**S2: velké stoupání dne** (B nebo C): „1 240 m ↑“ velkým, pod tím „640 m/h · 2 450 m n. m.“.

**S3: velká výška** (B nebo C): při výstupu velká aktuální výška, při sjezdu velké „↓ 980 m“.

## 7. Turistika

**H1: vzdálenost a čas** (A)
```
┌────────────────────┐   ┌────────────────────┐
│     [ikona         │   │ ↑ 820 m  ↓ 610 m   │
│      turisty]      │   │ 1 450 m n. m.      │
│                    │   │ v pohybu 2:40      │
│ 12,4 km · 3:05     │   │                    │
└────────────────────┘   └────────────────────┘
```

**H2: velké km** (B nebo C): „12,4 km“ velkým, pod tím „3:05 · ↑ 820 m“.

**H3: velká výška** (B nebo C): „1 450 m“ velkým (aktuální výška), pod tím „↑ 820 m · 12,4 km“.

**H4: minimum** (A): jen Title „12,4 km · 3:05“.

## 8. Chůze

**W1: vzdálenost, čas a tempo** (A): Title „5,2 km · 1:04“, zadní „tempo 12:18 min/km / ↑ 85 m“.

**W2: velké km** (B nebo C).

**W3: minimum** (A): jen Title.

## 9. GPS záznam

Slouží hlavně ke geotaggingu fotek, takže je důležité, že záznam běží a poloha je čerstvá.

**G1: stav nahrávání** (A)
```
┌────────────────────┐   ┌────────────────────┐
│     [špendlík]     │   │ poslední bod 14:32 │
│                    │   │ ±6 m · po 15 s     │
│                    │   │ 512 bodů           │
│ záznam · 2:14      │   │                    │
└────────────────────┘   └────────────────────┘
```
Špendlík plný = poloha v pořádku, šedý = bez signálu.

**G2:** jako G1 + „baterie 64 %“ na zadní straně (pro dlouhé záznamy).

**G3: minimum** (A): jen Title „záznam · 2:14“.

## 10. Kdy se dlaždice mění

- Změna stavu (detektor) → hned.
- Čísla nejvýš jednou za 60 s; když se text nezměnil, dlaždice se nepřepisuje.
- Při odchodu z aplikace (`Deactivated`) → hned, ať je na Startu aktuální.
- Konec, uložení nebo zahození → stav „bez záznamu“.
- U delšího intervalu GPS (2–60 s) jen s novým bodem.

## 11. Technika

- `Tiles\TileContent`: čistá funkce (režim + stav záznamu + živý stav + čísla → Title, Count, BackTitle, BackContent, ikona). Bez Silverlightu, dá se ověřit v `tools\analyze`.
- `Tiles\LiveTileService`: `FlipTileData` místo `StandardTileData`, porovná s posledním obsahem, zavolá `ShellTile.Update`.
- `Analysis\V2\LiveStateDetector` (kap. 5.1) + test v `tools\analyze`.
- Ikony stavů `Assets\Tiles\state_*.png` (bílé na průhledném, 336 px a 159 px pro malou): lyžař, lanovka, fronta, nahoře, přesun, výstup, turista, chůze, špendlík, pauza, uložit.
- Jen pro B nebo C: `Tiles\TileRenderer` (XAML → `WriteableBitmap` → JPEG s pozadím v barvě akcentu).
- Manifest, jen když vybereš: široká dlaždice (`HasLarge`, `LargeBackgroundImageURI`), zamčená obrazovka (`Extensions` + `DeviceLockImageURI`).
- Úklid: `RenderLiveTileImage`, `TryLoadMiiBitmap`, štítek „Aktualizace“, `RenderLiveTileImage_new.cs` pryč (`Mii.png` jen pokud ho nic jiného nepoužívá).

**Fáze**
1. **T1:** `LiveTileService` + `TileContent`, společné stavy (kap. 4), čísla pro všechny režimy způsobem A. Bez živého stavu.
2. **T2:** `LiveStateDetector` + test na stopách, stav lyžování a skialpů na dlaždici.
3. **T3:** vybrané doplňky (kreslená přední strana, široká dlaždice, zamčená obrazovka).

Ověřit na telefonu: dlaždice se mění na Startu během záznamu a po zamčení; jak často systém otáčí; text na zamčené obrazovce.

## 12. K výběru

1. Způsob kreslení: **A**, **B** nebo **C** (doporučuju A, případně C pro lyžování).
2. Bez záznamu: **K1**, **K2** nebo **K3**.
3. Lyžování: **L1–L4** + doplňky **L+a/b/c**.
4. Skialpy: **S1–S3**.
5. Turistika: **H1–H4**.
6. Chůze: **W1–W3**.
7. GPS záznam: **G1–G3**.
8. Široká dlaždice a zamčená obrazovka: ano / ne.
9. Štítek živého stavu i na stránce Záznam: ano / ne.

## 13. Vybráno (2026-11-29)

| Volba | Výběr |
|---|---|
| kreslení | **C**: přední strana kreslená (JPEG, pozadí v barvě akcentu), zadní systémový text |
| bez záznamu | **K1**: výchozí logo aplikace |
| lyžování | přední **L3** (co jedu velkým: lanovka s ukazatelem postupu, sjezdovka s proužkem obtížnosti) + **Mii lyžař** (`Resources\Mii.png`), zadní **L1** (vertikála, km, čas, **max rychlost**, středisko) |
| skialpy | **S1** + malý výškový profil dne na přední straně, pokud se vejde |
| turistika | **H1** + **Mii turista** (`Resources\mii_hike.png`) na přední straně místo ikony |
| chůze | **W1**, ale vše jen na přední straně (km, čas, tempo), bez zadní strany |
| GPS záznam | **G1** |
| doplňky | **zamčená obrazovka**, **štítek živého stavu na Záznamu**; široká dlaždice ne |

**Návrh rozložení přední strany (336 × 336)**

```
 lyžování, lanovka           lyžování, sjezdovka          skialpy
┌────────────────────┐     ┌────────────────────┐     ┌────────────────────┐
│ A2              18 │     │ ▌Čertovica      18 │     │ výstup             │
│ Kosodrevina–Chopok │     │ jízda 19           │     │ 640 m/h            │
│ ███████░░░  64 %   │     │ 54 km/h            │     │ 2 450 m n. m.      │
│            [Mii    │     │            [Mii    │     │   ╱╲    ╱‾‾        │
│             lyžař] │     │             lyžař] │     │ ╱╲╱  ╲╱            │
└────────────────────┘     └────────────────────┘     └────────────────────┘
 fronta: „fronta · A2“ + čas čekání, nahoře: „nahoře · A2“, stání / přesun: jen slovo + Mii
```

- Mii vpravo dole asi 160 px vysoký, text vlevo nahoře, ukazatel postupu končí před ním. Odznak (počet jízd) kreslí systém vpravo nahoře.
- Turistika: text vlevo (km velkým, pod ním čas), vpravo Mii turista přes skoro celou výšku (obrázek je na výšku, 334 × 535):
  ```
  ┌────────────────────┐
  │ 12,4 km    [Mii    │
  │ 3:05        turista│
  │             s ba-  │
  │             tohem] │
  └────────────────────┘
  ```
  Zadní strana podle H1 (stoupání, klesání, výška, čas v pohybu). `mii_hike.png` má 217 KB; do balíčku půjde zmenšený asi na 300 px výšky, ať se na pozadí načítá rychle a s malou pamětí.
- Chůze a GPS záznam: ikona režimu nahoře, pod ní řádky textu velkým písmem; chůze má tři řádky (km, čas, tempo) a žádnou zadní stranu.
- Společné stavy (pauza, čeká na uložení, bez signálu) mají vlastní ikonu a slovo místo čísel.
- Zamčená obrazovka: odznak = počet jízd (lyžování), text = stav („A2 · 64 %“, „Čertovica“, „pauza“); u ostatních režimů „12,4 km · 3:05“.

**Riziko a záloha:** přední strana se kreslí, když je aplikace na pozadí. Hned v T1 se na telefonu ověří, že se dlaždice na Startu mění. Když kreslení na pozadí selže, přední strana spadne na způsob A (ikona + Title), zbytek se nemění.

**Stav T1 (2026-11-29, builduje pro ARM, na telefonu neověřeno):** `Tiles\TileContent.cs` (čistá logika: stavy Recording / Paused / PendingSave / bez signálu, texty podle režimu), `Tiles\LiveTileService.cs` (kreslí přední stranu do 336 × 336 JPEG, `FlipTileData` s Title, Count, BackTitle, BackContent; nezměněný obsah nepřepisuje, jinak nejvýš jednou za minutu, při změně stavu hned), glue `RefreshLiveTile` v `MainViewModel` (volá se z power monitoru po 10 s, při pauze, pokračování a při odchodu z aplikace). Lyžování zatím ukazuje vertikálu a počet jízd (živý stav L3 přijde v T2), skialpy výstup a výšku, ostatní podle kapitoly 13. Starý kód kreslení dlaždice a `Mii.png` loader z `MainViewModel` je pryč; `mii_hike_tile.png` (187 × 300) je vložený zdroj. Oprava mimo plán: `LiveSessionStats` bral mezeru mezi body > 30 s jako pauzu, takže při intervalu GPS 60 s by vyšel nulový čas a vzdálenost; limit je teď 3 × obvyklá mezera, nejméně 30 s. K ověření na telefonu: mění se dlaždice na Startu při záznamu a po zamčení, vzhled, kreslení na pozadí (když ne, zůstane systémový text + staré pozadí).

**Stav T2 (2026-11-29, builduje pro ARM, na telefonu neověřeno):**
- `Analysis\V2\LiveStateDetector.cs`: stav z posledních 30 s (jízda, lanovka s názvem a postupem, fronta, nahoře, výstup, stání, přesun), změna až po dvou shodných vyhodnoceních (kromě pojmenované lanovky), poslední 12 s rozpozná zastavení hned. Test `dotnet run -c Release -- live` v `tools\analyze` přehraje den po 10 s jen s minulostí a porovná s dávkovým V2. Výsledek na stopě z Lumie (12. 4.): shoda stavů 77 %, náběh jízdy medián 27 s, lanovky 14 s, fronty 36 s, název lanovky shodný s dávkovým v 82 % kroků, 99 % kroků jízdy má název sjezdovky. Stopy z exportů Slopes (Zenfone, zamrzlá výška a zastaralé souřadnice) vycházejí hůř (55–57 %), protože živý detektor nemá předzpracování dávkového V2; na datech z Lumie, kde se bude používat, to nevadí. Většina neshod jsou přechody (okno 30 s + dvě potvrzení = zpoždění 20–30 s) a „stání“ u dolní stanice, které dávkový V2 nazve pauzou, protože ví, že lanovka nenásledovala.
- Napojení: `MainViewModel.LiveState` (detektor se vyhodnocuje při `RefreshLiveTile`, tedy po 10 s; středisko se zjišťuje po 5 min z posledních bodů), `TileContent` (přední strana L3 podle stavu, ukazatel postupu na lanovce, skialpy S1), zamčená obrazovka (`LockText`; manifest má `Extensions` LockScreen_Notification_IconCount a TextField a ikonu `Assets\Tiles\LockIcon.png` 38 × 38), štítek stavu na Záznamu (`LiveChip`).
- K ověření na telefonu: že zamčená obrazovka bere text z `WideBackContent` (kdyby ne, ukáže se `BackContent` střední strany, tedy tři řádky); uživatel musí aplikaci zapnout v Nastavení → zamčená obrazovka (ms-settings-lock). Dlaždice se při změně stavu aktualizuje hned, jinak nejvýš jednou za 30 s.

**Stav T3 (2026-11-29, builduje pro ARM, na telefonu neověřeno):** skialpy mají na přední straně výškový profil celého záznamu (48 průměrů v čase, vodorovně přes celou šířku, světlá plocha, čára a tečka „teď“; minimálně 20 m rozsahu), Mii je kvůli němu menší a výš. Profil se počítá z bodů záznamu v `MainViewModel.AltitudeProfile`. Tím jsou T1–T3 hotové.

**Pořadí:** T1 služba dlaždice + společné stavy + všechny režimy bez živého stavu (ověřit kreslení na pozadí) → T2 `LiveStateDetector` + test na stopách + stav na dlaždici, zamčené obrazovce a štítek na Záznamu → T3 výškový profil u skialpů a doladění vzhledu.
