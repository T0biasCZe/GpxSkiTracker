# Windows 8.1 / Windows Phone 8.1 Design Guidelines – zjištění pro GpxSkiTracker

Zdroj: `Z:\W8_1_Guidlines.pdf` ("Windows 8 – Design and coding guidelines", aktualizace pro Windows 8.1, Microsoft, 13. 5. 2014).
Rozsah: 447 stran PDF, bez záložek (outline je prázdný), obsah na s. 3–6.
**Čísla stran = indexy PDF (od 1). Shodují se s vytištěnými čísly v patičkách** (s. 7 má v patičce 7, s. 447 má 447; titulka je s. 1, obsah s. 3–6) – žádný offset.
Text byl vytažen po stranách (PyMuPDF), diagramy s čísly (cíle dotyku, formulářová mřížka, rozestupy) jsem vykreslil do PNG a přečetl vizuálně.
Značka **[own knowledge]** = informace z mé vlastní znalosti, v PDF není. Značka **[výpočet]** = moje aritmetika z čísel v PDF.

---

## 0. Nejdůležitější zjištění předem

1. **Dokument je z ~90 % psaný pro Windows Store aplikace (WinRT, tablet/desktop).** Telefonních kapitol je jen pět: Hub (phone) s. 131–135, Pivot s. 161–164, Lens s. 33–40, Lock screen s. 356–361, Speech s. 421–426. Ostatní "obě platformy" kapitoly (ikona monitor + telefon v záhlaví) jsou formulovány z pohledu Windows Store (charms, okno, myš, klávesnice).
2. **Pro naši Silverlight 8.1 aplikaci výslovně neplatí kapitola o škálování**: "These guidelines don't apply to Windows Phone apps using Silverlight." (s. 290).
3. **Dokument NEPOKRÝVÁ:** okraje stránky a titulní oblast telefonní stránky (žádná čísla), ApplicationBar pro telefon (počet tlačítek, velikost ikon), velikosti písma pro telefon (type ramp je Windows, kapitola Fonts je označena "jen Windows"), akcenty/témata/kontrastní poměry, dashboardy/grafy, rukavice/jednoruční ovládání/sluneční svit, GPS nahrávání na pozadí (lifecycle je WinRT: suspend). Viz sekce 5.
4. **Nejcennější pro nás:** cíle dotyku v mm (s. 428–429), pravidlo "Error Consequence" pro nebezpečné cíle (s. 429), zákaz mapy/posuvníku v Pivot/Hub (s. 134, 162), potvrzení destruktivní akce přes flyout (s. 115, 117), pravidla pro polohu a přesnost GPS (s. 64–70), proporcionální čísla Segoe UI (s. 346), pravidla pro progress a stavy (s. 165–175), accessibility "barva nesmí být jediný nositel informace" (s. 391).

### Převod jednotek pro Lumia 1020 [výpočet]

Dokument zadává cíle dotyku ve **fyzických mm** (s. 427) – to je jediná jednotka přenositelná mezi Windows a naším zařízením. Lumia 1020: 768×1280 px, úhlopříčka 4,5" [own knowledge] → ≈ 332 PPI; Silverlight škálování 160 % → 480×800 DIP.

| Hodnota z PDF | mm | fyzické px (332 PPI) | DIP (160 %) |
|---|---|---|---|
| mezera (padding) mezi cíli, minimum (s. 428) | 2 | 26 | 16 |
| práh tap vs. drag (s. 427) | 2,7 | 35 | 22 |
| scrubbing cíl, minimum (s. 430) | 3,75 | 49 | 31 |
| vizuální cíl minimum (60 % ze 7 mm) (s. 428) | 4,2 | 55 | 34 |
| aktivní cíl, **absolutní minimum** (s. 428) | 7 | 91 | 57 |
| aktivní cíl, **doporučeno** (s. 428) | ≥ 9 | 118 | **≥ 73** |
| celkový cíl vč. mezery, minimum (s. 428) | 11 | 144 | 90 |
| celkový cíl vč. mezery, **doporučeno** (s. 428) | 13,5 | 176 | **110** |

(Pro kontrolu: 9 mm na 135 PPI při 1× = 48 px, jak uvádí s. 427–428.) Dokument pracuje ve "Windows px při 1×" (typicky ~135 PPI tablet) – **čísla v "px" z PDF nelze přímo přenést do DIP naší aplikace, přenášej mm.**

---

## 1. Index PDF (kapitola → strany → platforma)

**Legenda platformy:**
- **P** = jen Windows Phone (nadpis kapitoly obsahuje "Windows Phone Store apps").
- **B** = ikona "monitor + telefon" v záhlaví kapitoly = dokument ji deklaruje pro Windows i Windows Phone (WinRT). *Pozor: text je často psán z pohledu Windows Store, viz sekce 3.*
- **T** = ikona jen "monitor" = pouze Windows (tablet/desktop).
- **–** = oddělovač / bez ikony.

**Relevance pro nás:** ●●● klíčová, ●● užitečná, ● okrajová, ○ nerelevantní.

| Kapitola | Strany | Plat. | Rel. | Jednořádkový popis |
|---|---|---|---|---|
| Titulka, copyright | 1–2 | – | ○ | |
| Obsah | 3–6 | – | ○ | Jediná "mapa" dokumentu (záložky chybí) |
| Microsoft design principles | 7–10 | – | ●● | 5 principů: Pride in craftsmanship, Be fast and fluid, Authentically digital, Do more with less ("content before chrome"), Win as one |
| **Animation** (úvod) | 11 | – | ● | |
| – add and delete animations | 12 | B | ●● | Animace přidání/odebrání položky v seznamu (např. smazání jízdy z logbooku) |
| – content transition | 13 | B | ● | Výměna obsahu v kontejneru; refresh = fade |
| – drag animations | 14–15 | B | ○ | Práh zahájení tahu 20 TIPs |
| – edge-based UI | 16 | B | ● | Chybová/informační lišta u okraje |
| – fade animations | 17 | B | ● | Fade vs. crossfade |
| – page transition | 18–20 | B | ●● | Přechod stránek, 2–5 regionů, offset 100 px |
| – pointer click | 21 | B | ●●● | Press feedback: položka se "mírně zmenší" |
| – reposition | 22 | B | ○ | |
| – pop-up UI | 23 | B | ● | Kontextové menu/flyout: posun 50 px |
| – swipe | 24 | B | ● | Swipe výběr: 15/23 px |
| **Contracts and charms** (úvod) | 25 | – | ○ | Charms = Windows 8 koncept |
| App settings | 26–29 | T | ● | Settings charm a flyout; obecné zásady pro nastavení platí |
| Audio-aware apps | 30–32 | B | ● | s. 31: transportní ovládání (Play/Pause je toggle, stálé místo) |
| **Lens design guidelines (Windows Phone Store app)** | 33–40 | P | ○ | Kamerové "lens" aplikace; jediná použitelná drobnost: rozlišení WVGA/720p/WXGA (s. 38) |
| Camera UI | 41 | T | ○ | |
| Devices that access personal data | 42–50 | B | ●● | Consent prompt, jak řešit vypnutou polohu |
| File picker contracts | 51–56 | B | ○ | |
| File pickers | 57–60 | B | ● | Export/ukládání souborů (s. 57, 59) |
| Geofencing | 61–63 | B | ● | Možné pro resort (min. poloměr 50 m, max 1000 geofences) |
| **Location-aware apps** | 64–71 | B | ●●● | GPS: přesnost, výchozí zpoždění, vizualizace přesnosti, chyby |
| Printing / Print UI | 72–78 | T | ○ | |
| Proximity | 79–80 | B | ○ | |
| Sharing content | 81–85 | B | ● | Share charm (sdílení exportu) |
| **Controls** (úvod) | 86 | – | | |
| App bars | 87–92 | B | ●● | Top/bottom app bar (Windows styl), pravidla pro rozmístění příkazů |
| Back buttons | 93 | B | ● | Tlačítko zpět jen v hierarchické navigaci |
| Buttons | 94–96 | B | ●● | Pravidla pro textová tlačítka |
| Check boxes | 97–100 | B | ● | Stav vs. akce; max 2 řádky textu |
| Context menus | 101–105 | B | ●●● | Max 6 příkazů; pořadí; nedublovat příkazy |
| Date pickers | 106–107 | B | ● | |
| Drop-down lists | 108–109 | B | ● | |
| Flip view | 110–112 | B | ○ | |
| **Flyouts** | 113–118 | B | ●●● | Potvrzení destruktivní akce, kontextové menu tlačítka |
| Hub controls (Windows Store apps) | 119–130 | T | ○ | Tabletový hub s hero obrázky |
| **Hub control design guidelines (Windows Phone Store apps)** | 131–135 | P | ●●● | = Panorama ("formerly panoramic"), jen portrait, max 5 sekcí |
| Label (text block) | 136–140 | B | ● | Popisky jako podstatná jména |
| Links | 141–143 | B | ○ | |
| List boxes | 144–146 | B | ● | 3–9 položek |
| **List and grid view controls** | 147–154 | B | ●●● | List vs. grid, interakční vzory, semantic zoom |
| **Maps** | 155 | B | ●●● | Mapa na celou obrazovku (1 pravidlo) |
| **Message dialogs** | 156–160 | B | ●●● | Modální dialog, texty tlačítek, bezpečná volba vpravo |
| **Pivots (Windows Phone Store apps)** | 161–164 | P | ●●● | Max 4–5 položek, žádná mapa/slider/text input uvnitř |
| **Progress controls** | 165–175 | B | ●●● | Kdy/jak ukazovat průběh, rozhodovací strom; telefonní status bar progress |
| Radio buttons | 176–180 | B | ●● | 2–8 voleb; rozestupy 23+17 px |
| Rating control | 181–183 | B | ○ | |
| Search | 184–190 | B | ●● | Pro resort browser (g) |
| Scroll bars | 191–192 | B | ● | |
| **Semantic zoom** | 193–199 | B | ●● | Skok mezi skupinami (jump list); telefon: s. 199 |
| Sliders | 200–204 | B | ●● | Kdy slider, popisky, orientace vs. směr panningu |
| Time pickers | 205–206 | B | ● | |
| **Toggle switch** | 207–209 | B | ●●● | Okamžitě platná volba, štítky ≤ 3–4 znaky |
| Tooltips | 210–212 | B | ● | Na dotyku jen hold; ikonová tlačítka potřebují popisek |
| Web views | 213–214 | B | ● | Telefon: min. text 15 pt (s. 213) |
| **Files, data, connectivity** (úvod) | 215 | B | | |
| Connection usage data | 216–218 | B | ●● | Metered network (resort browser, stahování) |
| Custom data formats | 219–223 | B | ○ | |
| File types and URIs | 224–228 | B | ● | Asociace .gpx (otevření souboru) |
| Login | 229–232 | B | ○ | |
| Roaming app data | 233–236 | B | ○ | |
| OneDrive | 237–240 | B | ○ | |
| SSO / connected accounts | 241–245 | B | ○ | |
| Thumbnails | 246–250 | B | ● | Placeholdery než se načte náhled (s. 246) |
| User names, account pictures | 251–254 | B | ○ | |
| **Files, data, and globalization** (úvod) | 255 | B | | |
| App resources | 256 | B | ● | |
| **Globalization and localization** | 257–260 | B | ●●● | Rozšíření textu o 40 % (s. 259), jednotky, žargon |
| **Help and instructions** (úvod) | 261 | B | | |
| App help | 262 | B | ● | |
| Instructional UI | 263–266 | B | ●● | Nenápadné nápovědy v kontextu |
| **Launch, suspend, resume** (úvod) | 267 | B | | |
| App suspend and resume | 268–269 | B | ●● | WinRT lifecycle – v konfliktu s nahráváním na pozadí |
| Splash screens | 270–275 | B | ●● | Extended splash, progress ring po několika sekundách |
| **Layout and scaling** (úvod) | 276 | B | | |
| Advertising | 277–279 | B | ○ | |
| Multiple windows | 280–282 | T | ○ | |
| Projection manager | 283–284 | T | ○ | |
| Resizing to narrow layouts | 285–289 | T | ● | Úzká okna 320/500 px; pravidla 20 px okraj, 20 pt nadpis |
| Scaling to pixel density | 290–291 | B | ●● | **Neplatí pro Silverlight** (s. 290); mřížka 20/5 px |
| **Supporting multiple screen sizes** | 292–298 | B | ●●● | Tabulka telefonních rozlišení, min. šířka 384/640 px |
| **Text and input** (úvod) | 299 | B | | |
| Clipboard commands, Find-in-page | 300–303 | B | ○ | |
| **Fonts** | 304–313 | **T** | ●●● | Type ramp Segoe UI (jen Windows, dle ikony) |
| **Form layouts** | 314–325 | B | ●●● | Formuláře/nastavení; diagram s px na s. 325 |
| Password boxes | 326–327 | B | ○ | |
| Segoe UI Symbol icons | 328–337 | B | ●● | Katalog font-glyphů (ikony); AppBar glyfy 14 pt (s. 332) |
| Spell checking | 338–340 | B | ● | |
| Text input | 341–345 | B | ●● | Input scope, číselné vstupy |
| **Typography** | 346–354 | B | ●●● | Segoe UI, tabular numerals, sentence case, Unicode |
| **Tiles and notifications** (úvod) | 355 | B | | |
| **Lock screen (Windows Phone Store apps)** | 356–361 | P | ●● | Lock screen pozadí a notifikace z primární dlaždice |
| Periodic / push / raw / scheduled notifications | 362–368 | B | ○ | |
| Secondary tiles | 369–370 | B | ● | |
| Tiles and badges | 371–385 | B | ●● | Pravidla live tile (velikosti Windows) |
| Toast notifications | 386–388 | B | ●● | Co do toastu nepatří |
| **Interactions** (úvod) | 389 | B | | |
| **Designing accessible apps** | 390–393 | B | ●●● | |
| Cross-slide | 394–400 | B | ●● | Výběr položky swipem kolmo na směr posunu |
| Optical zoom and resizing | 401–403 | B | ● | Pinch pro mapu |
| **Panning** | 404–410 | B | ●●● | Vnořené posuvné oblasti, mapa + detail |
| Rotation | 411–414 | B | ● | Twist gesto |
| Selecting text and images | 415–420 | B | ○ | |
| **Speech design guidelines (Windows Phone Store apps)** | 421–426 | P | ●● | Hlasové příkazy, TTS (hands-free) |
| **Targeting** | 427–430 | B | ●●● | **Velikosti cílů dotyku v mm** |
| **Touch interactions** | 431–435 | B | ●●● | Gesta, časované interakce, okluze |
| Touch keyboard | 436–439 | B | ● | |
| **Visual feedback** | 440–447 | B | ●●● | Feedback, hold/informační UI, časové prahy |

### Kapitoly jen pro tablet/desktop (pouze název a rozsah)

App settings 26–29 · Camera UI 41 · Printing 72 · Print UI 73–78 · Hub controls (Windows Store apps) 119–130 · Multiple windows 280–282 · Projection manager 283–284 · Resizing to narrow layouts 285–289 · **Fonts 304–313** (type ramp je "jen Windows" dle ikony, přesto je to jediná velikostní řada v dokumentu).

### Kapitoly jen pro telefon

Lens 33–40 · Hub (phone) 131–135 · Pivots 161–164 · Lock screen 356–361 · Speech 421–426.

---

## 2. Pravidla podle témat

Formát: **pravidlo (strana)**; "→ Použití" = vazba na obrazovky (a) záznam, (b) logbook, (c) detail jízdy, (d) nastavení, (e) export/akční menu, (f) potvrzení a chyby, (g) resort browser.

### 2.1 Layout, mřížka, okraje, rozestupy, škálování, landscape

**Převod "Windows px při 1×" → DIP [výpočet]:** dokument ve s. 427–428 a 430 ztotožňuje 48 px = 9 mm a 20 px = 3,75 mm, tj. 1 px ≈ 0,188 mm. Na Lumia 1020 (≈ 8,16 DIP/mm) vychází **1 px z PDF ≈ 1,5 DIP**: 5 px ≈ 7,7 DIP; 20 px ≈ 31 DIP; 40 px ≈ 61 DIP; 80 px ≈ 123 DIP. Jde o přepočet na stejnou fyzickou velikost, ne o doporučení PDF.

- **Mřížka:** "typographic, grid-defined sizes of 20px for major grid-units and 5px for minor grid-units"; rozměr dělitelný 5 px se při škálování nezaokrouhluje (s. 291). Tomu odpovídá i "total target" 60 px = tři 20px jednotky (s. 428). **Pozor: kapitola o škálování výslovně neplatí pro Silverlight (s. 290).** → Použití: převezmi *princip* (jedna základní jednotka, vše jejím násobkem, všude stejné okraje), ne čísla.
- **Škálovací stupně:** Windows 1,0/1,4/1,8; Windows Phone 1,0/1,4/2,4 (s. 290). Tabulka efektivních rozlišení telefonů: 384×640 (4,5", 15:9), 400×711 (4,7"), 450×800 (5,5"), 491×873 (6") (s. 294); fyzická rozlišení WVGA 480×800, WXGA 768×1280, HD720p 720×1280 (s. 357–358). Minimální šířka telefonní WinRT aplikace "384px (portrait) and 640px (landscape)", nelze měnit (s. 295). → Použití: naše Lumia 1020 (WXGA) odpovídá v dokumentu řádku 384×640 (škála 2×); my však běžíme v Silverlight 480×800 DIP (škála 1,6×) – tabulku nepoužívat pro rozměry, jen pro vědomí, že UI nesmí předpokládat jedno rozlišení.
- **Okraje a titulní oblast telefonní stránky: v dokumentu čísla nejsou.** Screenshoty phone Hub/Pivot (s. 132, 164) ukazují malý VELKÝMI písmeny psaný název aplikace nad velkým nadpisem malými písmeny, bez kót. [own knowledge, ověřit v šabloně projektu]: výchozí Silverlight šablona stránky používá `TitlePanel Margin="12,17,0,28"` a `ContentPanel Margin="12,0,12,0"` (tj. vizuální okraj 24 DIP po připočtení vnitřního odsazení prvků).
- **Formuláře – rytmus (diagram s. 325, Windows px při 1×):** popisek výšky 20 px, mezera 4 px, textové pole 32 px, pod polem 24 px → **80 px na jedno pole**; slider: popisek 20 px, mezera 15 px, slider 11 px, pod ním 34 px → 80 px; blok toggle switche 70 px; rating 80 px; vše zarovnané doleva. Mezi dvěma sloupci "ample gutter space" bez čísla (s. 318). → Použití (d): řádek nastavení ≈ 80 px ≈ 15 mm ≈ 120 DIP [výpočet] je přijatelný i pro rukavice; číselné vstupy a přepínače nedávat těsněji.
- **Odstup fokusovaného pole od okraje/klávesnice:** minimálně 30 px (s. 322); klávesnice zabere až 50 % obrazovky v landscape (s. 314); otestuj, že vstupní pole není zakryté (s. 295). → (d) číselné vstupy.
- **Radio buttons:** položka 23 px + mezera 17 px = rozteč 40 px (diagram s. 180; ≈ 61 DIP [výpočet]).
- **Seznamy/dropdown:** vpravo odsazení 27 px proti překryvu posuvníkem (s. 109, 146; Windows styl).
- **Úzké rozložení (Windows <500 px, indikativní recept):** menší tlačítko zpět, levý okraj 20 px, nadpis 20 pt, menší offsety animací (s. 287–288). "Page header 42pt: Do not use when the app width is 500 pixels or less" (s. 307). → telefon je vždy "úzký": **nepoužívat 42pt nadpis stránky**.
- **Safe areas:** pouze "avoid occlusion problems with the System Tray or other elements" (s. 134); u hubu se systémová lišta nemá překrývat s hlavičkou.
- **Orientace:** Hub "portrait orientation only" (s. 131, 133); jinak "Windows handles both landscape and portrait orientations automatically, as long as your app isn't using a fixed layout" (s. 296). Pevné rozložení (hry, závislé na grafice) = scale-to-fit ve `ViewBox`, letterbox barva černá/neutrální/shodná s obsahem; "Don't place adaptive controls in a ViewBox" (s. 296–298). Navrhni rozložení pro min. rozměr, pak testuj ostatní (s. 295). Pozor, "specify a minimum size for all input fields" (s. 295). Lens (kamera) startuje v landscape (s. 34) – irelevantní.
- **Obrázky/ikony:** vektory (XAML) místo bitmap; zadat width/height obrázků, aby se při načtení nepřeskládal layout (s. 291). → ikony na mapě jako vektorové `Path`/font glyph, ne PNG.
- **Mezery mezi cíli:** padding min. 2 mm (≈ 16 DIP) (s. 428); "Don't put two check box groups next to each other" (s. 100) – oddělit popisky skupin; stejná logika pro radio (s. 179).

### 2.2 Navigační model

- **Hub (phone) = Panorama:** "Hub (formerly panoramic) experiences are a part of the native Windows Phone look and feel" (s. 131). Vrstvy: pozadí, hub header, hub section headers, sekce (s. 132); header a pozadí se posouvají jinou rychlostí (parallax), sekce 1:1 s prstem (s. 132).
- **Počet sekcí:** hub "Don't create more than five sections" (s. 134); pivot "no more than four or five pivot items" (s. 162). Wrap: hub s ≥ 3 sekcemi se zacyklí, 1–2 ne (s. 133); pivot se zacyklí vždy (s. 162).
- **Při návratu:** na první návštěvě je první sekce s hlavičkou zarovnanou vlevo (výchozí sekci dokument neurčuje); při dalších návštěvách vrátit na sekci, kde uživatel skončil (s. 133–134).
- **Hub header:** text nebo obrázek, čitelný přes celé pozadí, bez animace/změny velikosti, **shodný s launch Tile** (s. 134); header má identifikovat aplikaci "no matter how the user enters" (s. 132).
- **Sekce:** střídmost v textu/obrázcích; vertikální scroll v sekci je přípustný, pokud je sekce širší než obrazovka (s. 134); "Consider hiding hub sections until they have content to display" (s. 135).
- **Pivot:** plný-screen kontejner pro filtry/pohledy téže množiny dat; hlavičky položek max. dvě slova (lokalizace, vodítko k další položce); nesmí sloužit pro task flow; prázdnou položku neodstraňovat, ukázat placeholder (příklad "No unread messages") (s. 161–162). Gesta: horizontální slide a flick; vnořené ovládací prvky zůstávají interaktivní (vertikálně posuvné seznamy) (s. 162–163). Anatomie: pivot title, pivot item headers, items control (s. 164).
- **Zákazy v obou kontejnerech:** pivot uvnitř hubu a naopak, pivot v pivotu (lze odkazem na stránku s pivotem) (s. 134, 162). **Žádné posuvné/pannable ovládací prvky: "putting a map control inside a pivot item can make it difficult to use the pivot control"; slider uvnitř je též konflikt; řešení: vlastní stránka, případně "gesture-disabled" mapa s překrytým tlačítkem, které naviguje na stránku jen s mapou; Back vrací zpět** (s. 134 hub, s. 162 pivot). **"Never use a text input box within a pivot item"** (s. 162).
- **Zpět a historie:** tlačítko zpět jen v hierarchické navigaci, ne v ploché (s. 93); na stránce s mapou "press the Back button to go back to the hub section" (s. 134, 162). Nepřidávat Close/Exit v UI – systém spravuje životní cyklus (s. 269). Stránka otevřená deep-linkem (toast, sekundární dlaždice) musí nabídnout cestu na nejvyšší stránku (s. 269).
- **Úroveň nadpisu:** page header nepoužívat u šířky ≤ 500 px (s. 307) – viz 2.1.
→ Použití: **(a) záznam jako samostatná stránka (ne sekce Panoramy/Pivotu)** – mapa polyká dotyk (s. 134, 162, 410). (b) logbook je přirozená sekce hubu/pivotu (vertikální seznam v horizontálním kontejneru je v pořádku, s. 163). (c) detail jízdy: pokud Pivot (Přehled/Jízdy/Mapa/Graf), mapa i časový slider jsou přesně ten zakázaný případ – buď jedna svisle posuvná stránka, nebo statická mapa + tlačítko na stránku s plnou mapou (s. 162). Panorama sekcí ≤ 5 (např. 3–4: Záznam/Deník/Střediska/Nastavení).

### 2.3 Příkazy: app bar, tlačítka, kontextová menu

**Dokument nemá telefonní kapitolu o ApplicationBar.** Jediné telefonní zmínky: u hubu "set the app bar's mode to minimized" (s. 133) a mikrofon jako app-bar ikona pro řeč (s. 422). Pravidla Windows app bar (s. 87–92) jsou psaná pro top/bottom bar vyvolaný swipem z okraje:

- **Příkazy nutné k dokončení workflow patří na plochu, ne do app baru** (s. 87); "Don't put critical commands on the app bar" – příklad kamery: "Take a picture" na stránku, ne do baru (s. 91). → **(a) Pause/Resume/Finish jako překryv na mapě, nikoli v ApplicationBar.**
- Nastavení, účty a zřídka používané správní příkazy (např. mazání historie) nepatří do app baru, ale do Settings (s. 91). Pro telefon neexistuje Settings charm → [own knowledge] vlastní stránka/položka menu.
- Konvence: Add/New úplně vpravo, přepínače pohledů vlevo, Accept/OK vlevo od Cancel (s. 90); příkazy na stejném místě na všech stránkách (s. 90); logické skupiny do menu (např. "Respond"), "více" = elipsa (s. 90–91); kontextové příkazy po výběru položky vlevo, aby je ruka nezakrývala (praváci) (s. 90).
- Tooltipy pro všechny příkazy a ikonová tlačítka bez textu (s. 91, 211). Na telefonu hover/tooltip není → ikonu je nutno doplnit textem/jasným symbolem [own knowledge].
- Počet tlačítek: Windows tabulka (s. 91: při šířce 320 px 5 tlačítek bez popisků nebo 3 s popisky) – pro telefon neplatí. [own knowledge, ověřit]: Silverlight ApplicationBar max. 4 ikonová tlačítka + menu, režimy Default/Minimized.
- **Tlačítko (s. 94–96):** pro okamžitou akci; text stručné sloveso; "Expose only one or two buttons to the user at a time"; výchozí tlačítko = nejběžnější/doporučená akce; stavy normal/pressed/disabled; "Usually the action is triggered when the user releases the button" (akce při uvolnění = lze ji zrušit odtažením prstu). "Don't use a command button to set state" (stav = toggle/checkbox); "Don't change button text unless for localization" (s. 96). U médií platí opačně: "Play/pause should be a toggle button with visuals that indicate the action that happens when tapped. The button should not show the current ... state" (s. 31) – tedy ikona Pause/Resume ukazuje *následující akci*, stav je třeba zobrazit zvlášť (popisek "Pozastaveno").
- **Kontextové menu (s. 101–105):** max. šest příkazů; názvy krátké (cca 50 znaků, jinak "…"); "sentence capitalization"; oddělovače skupin; příkaz se nevkládá, pokud jej lze provést přímou manipulací nebo je už jinde (app bar), a **nikdy pro pozadí stránky nebo velký objekt** (s. 104–105); vhodné pro objekt, který nelze vybrat ("can't be selected"), např. zpráva v chatu (s. 102); nemá disabled stav – nevhodné příkazy se vynechají (s. 104). Pořadí: dokument je vnitřně nejednotný – "most important at the bottom" (s. 103) vs. "most frequently used items first ..., transfer next, properties last" (s. 105).
- **Vyvolání:** press-and-hold = pravé tlačítko myši (s. 92); časový práh pro context menu ≈ 2000 ms, nejprve vizuální hint, menu se zobrazí po zvednutí prstu (s. 443–444); "Don't use the press and hold gesture for anything other than informational UI" (s. 440). Menu se pozicuje "centered above the object" (s. 103; nad dotykem kvůli okluzi, s. 434).
→ Použití: **(b) dlouhý stisk na jízdě → menu {štítek, export, smazat}** je v souladu se vzorem (s. 102, 443), ale doporučuji tytéž příkazy zrcadlit i v detailu (ApplicationBar/menu), protože hold je málo objevitelný a dokument zakazuje duplicitu *jen* tam, kde existuje jasná přímá cesta (s. 104). (e) export = položka menu, ne dlouhý hold. Mód přepínač "Lyžování/GPS logger" patří na plochu, ne do app baru.

### 2.4 Dotyk: cíle, gesta, ochrana proti omylu, dosah

- **Velikosti (s. 428):** padding min. 2 mm; viditelný cíl min. 60 % skutečného, doporučeno 90–100 %; **skutečný cíl min. 7 mm, doporučeno ≥ 9 mm (48×48 px @1× na 135 PPI)**; **celkem (cíl + mezera) min. 11×11 mm, doporučeno 13,5×13,5 mm (72×72 px @1×)**; "Avoid using touch targets that are less than 7 mm square." Na Lumia 1020 viz tabulka v sekci 0: **9 mm ≈ 73 DIP, 13,5 mm ≈ 110 DIP**. Uživatelé nepoznají, že cíl je dotykový, pokud je vizuálně < 4,2 mm (s. 428).
- **Kdy zvětšit (s. 429):** "Frequency of Touches" (často mačkané cíle nad minimum); **"Error Consequence": cíle s vážným následkem při omylu mít větší padding a dál od okraje obsahu**; dále pozice v obsahové oblasti, formfaktor, držení prstu, vizualizace dotyku, hardware digitizeru. "These target size recommendations can be adjusted as required by your particular scenario." → **rukavice/spěch jsou přesně ten scénář: jdi nad doporučení (≥ 13,5 mm celkem); Finish od ostatních odsadit a dál od okraje.** Číslo pro rukavice dokument nemá; rozumný start je horní hranice doporučení (13,5 mm celkem) a víc, ověřit testem v rukavicích [own knowledge].
- **Prahy (s. 427, 395):** tap = posun < 2,7 mm a zvednutí do 0,1 s; cross-slide threshold 2,7 mm (≈ 10 px) odlišuje swipe/pan/tap. Animace zahájení tahu (drag start) se spustí až po posunu o 20 TIPs, aby se předešlo omylnému tažení položky, kterou chtěl uživatel jen klepnout (s. 14).
- **Scrubbing (s. 429–430):** slider po cílech, akce při zvednutí; minimum scrubbing cíle 20 px (3,75 mm), cíle blízko u sebe; odtažení prstu akci ruší.
- **Okluze (s. 434):** UI dost velké, aby je prst celé nezakryl; menu a pop-upy nad bodem dotyku; offsetované tooltipy; při přesnosti uchopovací úchyty s offsetem. → (c) hodnota pod prstem na časovém scrubberu se zobrazí **nad** grafem, ne pod prstem (též s. 204: "Since the slider's thumb is covered during scrubbing, consider showing the current value some other way").
- **Přesnost:** snap points a rails pomáhají "sloppy interactions" (s. 434, 404–408) – proximity snap points pro kritické body (začátek/konec jízdy na scrubberu), ne mandatory (s. 404).
- **Časování (s. 431, 435):** "Don't use timed interactions whenever possible (example of appropriate use: touch and hold)"; interakce se nemají lišit podle času ani počtu prstů; složené manipulace (pinch + pan) mají fungovat. → "podrž pro dokončení" je dokumentem **nedoporučený** vzor; preferuj potvrzení (viz 2.8).
- **Slovník gest (s. 433, 406, 394):** tap, press-and-hold, slide (1:1 pan), swipe/flick (setrvačnost + bounce), pinch/stretch, rotate, cross-slide (swipe kolmo na směr posunu = výběr; tap zůstává pro akci); rotace: free/constrained(90°)/combined (s. 413–414).
- **Vizuální zpětná vazba (s. 440–441, 21):** na každý dotyk hned, "no matter how brief"; nenápadná; po pustí/uvolnění prstu ihned "pointer up" (s. 21); nepřizpůsobovat zpětnou vazbu vestavěných gest; při pannu/draggingu feedback netřeba. Press animace = položka se "slightly shrinks" (s. 21).
- **Dosah palcem / jedna ruka / rukavice:** dokument konkrétní zóny neuvádí. Jen: "Some areas on the touch surface of a display device can be difficult to reach due to finger posture and the user's grip" (s. 432) a kontextové příkazy vlevo pro praváky (s. 90). **Rukavice: nepokryto.**
- **Kolize gest s posuvníky:** "use a different orientation for the slider than the panning direction" (s. 202); vnořené pannable oblasti ve stejném směru zakázány, osy mají být kolmé (s. 405, 409–410); mapa/obrázek s freeform panem: stránku začít oblastí detailů a ovládacích prvků (s. 410).
→ Použití: **(a)** tlačítka na mapě ≥ 13,5 mm celkem (≈ 110 DIP), mezera ≥ 2 mm, Finish samostatně a daleko od okrajů; **(c)** scrubber horizontální, ve svisle posuvné stránce; **(b)** řádky logbooku min. 9 mm výšky aktivní plochy.

### 2.5 Typografie

- **Písmo:** Segoe UI pro prvky UI (s. 304, 346); alternativy Calibri (čtení+psaní, 13pt), Cambria (dlouhé texty) – pro nás nerelevantní. Jazyková sada Latin/Greek/Cyrillic = Segoe UI (s. 347) → čeština OK.
- **Type ramp (Windows; kapitola Fonts je označena jako "jen Windows", s. 304–310):**

| Role | Font | Velikost | Poznámka (strana) |
|---|---|---|---|
| Page header | Segoe UI Light | 42 pt | "one or two words on a single line"; ne při šířce ≤ 500 px (s. 305, 307) |
| Page subheader / interaktivní subheader | Segoe UI Light | 20 pt | jednořádkový, vyniká; mezera text–glyf 10 px (s. 304, 307) |
| Hustší seznam | Segoe UI Semilight | 16 pt | místo 20 pt; "don't use both 20 pt and 16 pt" na jedné stránce (s. 304) |
| Item title / small subheader | Segoe UI Semibold | 11 pt | (s. 308) |
| Body | Segoe UI Semilight | 11 pt | většina textu (s. 304, 308–309) |
| Tertiary info / caption | Segoe UI Regular | 9 pt | nejmenší velikost, krátké texty, popisky tlačítek (s. 304, 309) |

- **Neprůhlednost textu:** primární 100 %, sekundární 60 %, hover 80 %, stisk 40 % (černý/bílý) nebo 60 % (jiné barvy) (s. 305–306).
- **Sledování (tracking):** 42 pt Light 0,00 em; 20 pt Regular 0,01 em; ostatní 0,02 em (s. 311).
- **Tabulární číslice:** "In Segoe UI Light, Semilight, and Semibold, we made the numerals space proportionally by default." Pevnou šířku číslic zapneš `Typography.NumeralAlignment = Tabular` (XAML) / `font-feature-settings: TNUM` (s. 346). → **(a) velká živá rychlost: číslice se nesmí "plavat".** V Silverlight 8.1 není třída `Typography` zaručeně dostupná [own knowledge, ověřit]; fallback = fixní šířka buňky + zarovnání vpravo, případně font s tabulárními číslicemi.
- **Kontrast váhy a pozadí:** type ramp je "optimized for light text on dark backgrounds"; pro tmavý text na světlém pozadí použít Regular/Semibold, ne Light/Semilight (s. 310, 349). → sluneční svit/světlé téma: čísla ve váze Semibold.
- **Pravidla:** sentence case, ne ALL-CAPS ani all-lowercase kvůli mezinárodnímu použití (s. 346, 351); nepoužívat italics (s. 305); nepoužívat zarovnání do bloku (s. 346, 352); ellipsis jako U+2026 bez mezery před ním (s. 305); en-dash v rozsazích, znak × místo "x", správné uvozovky (s. 346, 350–351: U+2013, U+00D7, U+2026, U+201C/D). OpenType kern/ss20 globálně (s. 349–350) – XAML/WinRT, pro Silverlight neověřeno. Tracking jen mírně (0,01–0,02 em, s. 352).
- **Ikony jako font:** mnoho ikon Windows je glyfů Segoe UI Symbol v Private Use Area; v dlaždicích je nelze použít (s. 328, 352); AppBar glyfy jsou navrženy pro 14 pt s kruhem navíc (s. 332); katalog s. 329–337 (název+kód, včetně Settings, Download, Upload, Sync, Timer, Help; obrázky).
- **Uživatelská změna velikosti:** reader app nabízí small 11 pt / medium 14 pt / large 18 pt nezávisle na systému (s. 353); web view na telefonu min. 15 pt (s. 213).
- **Čísla – celkově:** velké číslo s malou jednotkou, tabulární číslice a kontrast velikosti dokument podporuje obecně ("Use contrast (of weight, size, and position) to distinguish page elements", s. 305; "too many type sizes and weights ... hallmark of amateur typography", s. 348) – dashboardový vzor "Slopes" ale výslovně nepopisuje.
→ Použití: (a) rychlost: váha Semibold/Regular pro čitelnost na slunci, číslice tabulární, jednotka malá sekundární (60 %); (b)/(c) 20pt (nebo 16pt, ne obojí) nadpis řádků, 11/9pt metadata; max. pár velikostí a vah (s. 348).

### 2.6 Barva a téma

Dokument **nemá kapitolu o barvách ani tématech** (žádné akcentní barvy, žádný kontrastní poměr, žádné semantické barvy). Co je k dispozici:

- Principy: "Use bold, vibrant colors." (s. 9); u dlaždic "avoid the overuse of loud colors" (s. 375).
- Hub: pozadí "dark, soft, and low-contrast"; fotografie s množstvím jasných barev se vyhýbat; polopropustná černá/bílá vrstva (s. 135); text hlaviček musí být čitelný přes celé pozadí (s. 134).
- Neprůhlednosti textu a barvy odkazů příkladem (s. 305–309; odkazy fialová, např. rgba(148,102,255) na tmavém a rgba(79,26,203) na světlém).
- **Barva jako jediný nositel informace je zakázána:** "Don't use color as the only way to convey information" – nutné doplnit text, tvar, ikonu (s. 391; také s. 390–391 zmiňují nutnost vysokého kontrastu a režim High contrast). → (c) barevný track: legenda + ikony/tvary u jízda/výtah/pauza; (a) kvalita GPS signálu nesmí být jen barva (číslo/počet proužků).
- **Žádné prvky blikající > 3× za sekundu** (s. 391) → pulzující indikátor záznamu pomalu (≤ 1 Hz).
- Dialogy: pozadí message dialogu vždy bílé, ovládací prvky v barvách aplikace (s. 160) – Windows.
- Splash: PNG s průhledností + barva pozadí (s. 271).
- Téma/OLED: **nepokryto**. [own knowledge]: Lumia 1020 má AMOLED displej – černé pozadí šetří baterii; ve slunci bývá čitelnější světlé téma s tmavým Semibold textem.
→ Použití: ponechat systémové téma + akcent (Metro), přidat nebarevné redundantní signály; barevný track mapy doplnit tloušťkou/legendou.

### 2.7 Seznamy a mřížky

- **List vs. grid (s. 148–149):** list = jeden sloupec, svislý posun, použít v úzkém okně/portrait a bez skupin; grid = horizontální posun, pro skupiny a semantic zoom. → telefon = list; Silverlight [own knowledge]: `LongListSelector` (flat/grouped).
- **Interakční vzory (s. 150–152):** *content library* (tap = akce, swipe = výběr), *master/detail*, *picker* (tap vybírá), *static*. "Items in the same list ... should have the same behavior" (s. 152). Jednovýběr bez zaškrtávátek (s. 153).
- **Zákazy:** list/grid není obecný layout kontejner ani toolbar (s. 153). → (c) dlaždice statistik složit z `Grid`, ne z ListBoxu.
- **Skupiny a semantic zoom (s. 193–199):** pro seskupené seznamy; zoomed-out max 3 stránky; stejný směr posunu a rozložení na obou úrovních; telefon: v zoomed-in "tapping a group key header zooms out" (s. 199). Řazení chronologicky pro data (s. 194). → (b) skupiny po měsících/sezónách (jump list) [own knowledge: LongListSelector IsGroupingEnabled + JumpListStyle].
- **List box (s. 145–146):** vhodné 3–9 položek; jednořádkové položky; jinak list view; méně než pět položek → raději radio/check boxy (s. 109); u radio max. 8 voleb (s. 178). Pickery: date picker max 200 let (s. 107); time picker není pro zobrazení aktuálního času (s. 206).
- **Výběr více položek:** check box skupiny (s. 99), cross-slide výběr swipem kolmo na směr posunu s prahem 2,7 mm (s. 394–396); v Silverlight není cross-slide [own knowledge: multi-select režim se zaškrtávátky v LongListSelector/Toolkit].
- **Prázdné stavy:** Pivot: nemazat prázdnou položku, ukázat placeholder (s. 162); Hub: skrýt sekci bez obsahu (s. 135); styl `ListViewEmptyStaticTextBlockStyle` existuje jen jako název (s. 139). Dokument nepopisuje obsah prázdného stavu.
- **Načítání:** velké množství dat do seznamu → indeterminate progress bar nahoře + placeholdery (s. 175); posuv/scroll musí fungovat už před načtením obsahu (s. 404); u obrázků placeholdery stejné velikosti/poměru, než se načte náhled (s. 246); obrázky zobrazovat postupně místo progress baru (s. 167).
- **Animace seznamu (s. 12):** pár add/delete; hromadná změna naráz bez zpoždění; ne pro celý set (použít content transition). → (b) smazání jízdy = delete list animace.
- **Zachování polohy:** po změně rozložení uložit/obnovit první viditelnou položku (s. 154). Uložit scroll pozici i při návratu z detailu jízdy.
- **Výška/rozestup řádků a jejich layout pro telefon: nepokryto** (jen pivot screenshot s. 164: titulek + malý podtitulek).
→ Použití: (b) řádek = datumová dlaždice + 2 řádky textu; sezónní souhrn nad seznamem (ne jako list item); (g) resort browser jako seskupený list + search box (s. 185: search box na plátno, pokud je hlavní cesta k obsahu).

---

### 2.8 Ovládací prvky, dialogy, potvrzování, oznámení, průběh

- **Toggle switch (s. 207–209):** pro binární volbu, která se projeví **okamžitě**; test "použil bych fyzický vypínač?"; check box naopak pro volbu potvrzovanou až odesláním formuláře a pro multi-výběr. Štítky On/Off lze nahradit specifičtějšími (Show/Hide), ale max. 3–4 znaky a jen když je to nutné. "Don't use a check box as an on/off control" (s. 100). → (d) přepínače (zvuk, auto-pauza...) = toggle; české štítky "Zap/Vyp" mají 3 znaky.
- **Check box (s. 97–100):** text max. 2 řádky, formulovaný jako tvrzení, které zaškrtnutí činí pravdivým; značka v `label`, aby klepnutí na text přepínalo (větší cíl).
- **Radio buttons (s. 176–180):** 2–8 voleb; **dvě vzájemně se vylučující volby, které jsou protiklady, spojit do jednoho toggle/check boxu (s. 178), ale pokud význam "odškrtnutého" stavu není jasný, použít dvě radio (příklad Landscape/Portrait, s. 100)**; v nastavení max. 5 voleb (s. 29); popisek za ovládacím prvkem; tap na popisek volí. → **(a)/(d) přepínač režimu "Lyžování" / "GPS logger" jsou dvě pojmenované režimové volby → vzor radio/segmentovaný přepínač, ne toggle s popiskem "Zap/Vyp".**
- **Slider (s. 200–204):** pro "relativní veličinu" a ≥ 4 hodnoty (jinak radio); přesná číselná hodnota → číselné textové pole, zvláště když chybí místo nebo uživatel preferuje klávesnici; **slider není indikátor průběhu**; "Don't change the size of the slider thumb from the default size"; zobrazuj rozsah/popisky (popisek nad sliderem, ne pod prstem); hodnotu s jednotkou zobrazit pod sliderem nebo jinak, protože palec zakrývá jezdec; kroky (snap points) a tick marks pokud nejsou kroky patrné (s. 203). Seek bar médií: nižší hodnota vždy vlevo (s. 203). → (c) časový scrubber = horizontální seek bar; hodnotu času/rychlosti zobrazit nad ním.
- **Textové pole (s. 341–345):** popisek nebo placeholder; **input scope** (číslo, URI, měna) volí klávesnici (s. 343); šířka o něco větší než nejdelší vstup; maximální délka; pole nesmí růst výškou během psaní (s. 345); chování při tapu na vyplněné pole: výchozí = editace; pokud se obvykle přepisuje, vybrat vše při focusu (s. 342); "Don't use placeholder text to pre-populate" (s. 344). Číselná veličina odhadovaná/relativní → slider (s. 342). Popisek nad polem je výchozí, vlevo jen u krátkých stejně dlouhých popisků (s. 320). → (d) číselné vstupy: input scope Number, select-all on focus, popisek nad polem.
- **Pickery:** date picker "year range ≤ 200 let", ne pro rozsah dat (s. 107); time picker pro výběr, ne zobrazení času (s. 206); drop-down jen pro jednořádkové položky, seřazené logicky, < 5 položek raději radio (s. 109). [own knowledge] Silverlight Toolkit: `ListPicker`, `DatePicker`, `TimePicker`, `ToggleSwitch`.
- **Message dialog (s. 156–160):** modální, vždy explicitně zavřený; pro naléhavou informaci, blokující otázku, trvalou změnu/smazání cenného objektu; **titulek krátký ("Long titles do not wrap and are truncated")**, první řádek má jasně vyjádřit cíl uživatele; text neopakuje titulek; tlačítka pojmenovat konkrétní odpovědí ("Allow"/"Block"), **vyhnout se generickému OK/Cancel**; výchozí tlačítko = akce, kterou chceme; **nejbezpečnější/nejkonzervativnější volba úplně vpravo**; pokud není výchozí určeno, je jím nejlevější (s. 159–160). Pro akce, kde by omylné zavření uškodilo, použít vlastní dialog (s. 159).
- **Potvrzení vlastní akce uživatele = flyout, ne message dialog:** "Don't use message dialogs when the app needs to confirm the user's intention for an action that the user has taken. Instead, a flyout is the appropriate surface." (s. 159). Flyout (s. 113–118): ukáže se *po tapu* vedle spouštěče; "Warnings and confirmations": text **tvrzení, ne otázka**, obsahuje **jen iniciovanou akci (např. Delete), bez Cancel** – zrušení = klepnutí mimo (s. 115, 117); světlé zavření (tap mimo, ESC); nepolohovat doprostřed obrazovky (s. 116); nepoužít flyout pro stav, který uživatel právě nevyvolal ("Internet is not available", s. 115). → **(f) Finish: potvrzení u tlačítka Finish se samostatnou destruktivní volbou; omylný tap jinam = bezpečné zrušení.** Smazání jízdy/logbooku podobně. Silverlight flyout nemá [own knowledge] – `Popup`/vlastní overlay, `CustomMessageBox` (Toolkit) nebo `MessageBox`.
- **Chyby – umístění (s. 157, 159, 47–48, 64–65):** kontextové chyby (validace) inline; chyby celé aplikace dialogem; **pokud je poloha pro aplikaci zásadní (mapové/navigační aplikace) → flyout nebo dialog, jinak inline text**; chybová zpráva nesmí "interrupt the app's flow" u nepodstatné funkce (s. 64).
- **Oznámení / toast (s. 386–388):** ne pro kritické informace ("use a flyout, dialog, app bar, or other inline element"), ne pro přechodné chyby/ztrátu spojení, ne pro vysokou frekvenci, nezobrazovat toast, když je aplikace v popředí a existuje kontextové místo; sloučit související; uživatel musí opt-in. → (f) ztráta GPS signálu/nízká baterie za běhu v popředí = inline indikátor na obrazovce záznamu, ne toast.
- **Průběh (s. 165–175):** zobrazit, pokud operace > 2 s (kolísá-li kolem 2 s, počkat 500 ms) (s. 166); **determinate bar**, když lze odhadnout; **indeterminate ring** pro modální, **indeterminate bar** (nahoře přes celou šířku) pro nemodální (s. 168, 173); modální déle než 10 s → možnost zrušit; neměnit polohu ani velikost; nikdy neklesat; jeden indikátor pro více souvisejících úloh (s. 168–170); stavový text: **gerundium za běhu ("connecting", "downloading"), příčestí při pauze/chybě ("paused", "download failed")** (s. 174; screenshot telefonu s. 165); u determinate baru neopakovat procenta, u ovládacího prvku nepsat "…" (s. 173). Telefon: status-bar progress indicator nahoře "for important cases" (s. 173), progress v System Tray při načítání/obnově hubu (s. 133). Hledání polohy: "Display a progress bar or ring while waiting to get location data" (s. 64), první fix trvá 1–2 s (s. 67). → (a) "Hledám GPS" s indikátorem, (e) export determinate, (g) načítání seznamu = bar nahoře + placeholdery (s. 175).
- **Hledání (s. 184–190):** search box na plátno, pokud je hlavní cestou k obsahu; při nedostatku místa ikona rozbalující pole (s. 185); max. 25 návrhů (s. 186). Hledání přes Search charm (Windows) pro telefon neplatí. → (g) resort browser: search box nahoře.
- **Tooltips (s. 210–212):** jen pro doplňující info, na dotyku přes press-and-hold; nepatří do nich nic nezbytného, chyby ani stavy. Na telefonu praktický význam nulový.

### 2.9 Zobrazení dat: čísla, grafy, ikony, mapa, immersive

- **Mapa (s. 155):** využít co největší část (ideálně celou) obrazovky, aby uživatel nemusel nadměrně posouvat a zoomovat; menší mapa jen pro statické informativní zobrazení. → (a) full-bleed ✓; (c) mapa s trackem může být menší/statická.
- **Mapa vs. posun stránky (s. 134, 162, 410, 404):** mapa nesmí být v hubu/pivotu; u stránky s freeform mapou a svislou oblastí s detaily "start with the details and options area" – ovládací/detailní plochu řešit mimo panovací oblast mapy, aby se gesta nepletla (s. 410).
- **Vizualizace přesnosti polohy (s. 68–70):** (1) ≈ 10 m (GPS) → tečka/pin, lze ukázat souřadnice i adresu; (2) 10–500 m (≈ 100 m Wi-Fi, ≈ 300 m mobilní síť) → tečka **s kruhem chyby**; (3) > 1 km (IP) → **nezobrazovat pin ani kruh**, zazoomovat na úroveň města/regionu. Při přechodu mezi pásmy plynulá rychlá animace a **počkat na několik po sobě jdoucích zpráv**, aby se zoom nepřepínal příliš často; polohu průběžně zpřesňovat, jak chodí přesnější měření (s. 68). Textově polohu popisovat jen do úrovně přesnosti (s. 70). → **(a) GPS signal bars: tři pásma + hystereze; pod ~1 km neukazovat polohu.** Ukázkové požadavky na přesnost: 5000 m (reklamy/počasí), 300 m, 100 m, ≈ 10 m (sdílení polohy) (s. 67).
- **Velká čísla / dashboardové dlaždice / grafy:** dokument nemá (viz sekce 5). Použitelné: 42 pt Light pro "one or two words on a single line" (s. 305), tabulární číslice (s. 346), kontrast velikosti/váhy (s. 305), "Do more with less ... content before chrome" (s. 9), omezit počet velikostí a vah (s. 348).
- **Ikony (s. 328–337, 331–332, 291):** katalog Segoe UI Symbol glyfů (obrázky, názvy + U+kódy; AppBar glyfy 14 pt, případně v kruhu); ikona zpět ve třech velikostech 16/20/42 pt, aby tloušťka kroužku zůstala stejná (s. 331); vektorová grafika preferovaná (s. 291); glyfy nejdou do dlaždic (s. 328). Tloušťka čáry/velikost pro telefon: **nepokryto**.
- **Immersive (s. 9, 132, 135, 155):** "Put content before chrome", plná plocha pro obsah, pozadí s "magazine-like feel"; ovládací prvky držet na minimu ("Reduce redundancy in your UI", s. 9). → (a) překryvné ovládání jen to, co je nutné; mode switch jen při zastavení.
- **Médiové ovladače (s. 31):** stálá poloha transportních ovladačů, tlačítko Play/Pause jako toggle zobrazující následující akci; po úvodním zobrazení mohou mizet a vracet se po tapu. → (a) Pause/Resume mít vždy na stejném místě (nemizet při záznamu — rukavice/spěch).

### 2.10 Pohyb, animace, vnímaný výkon

Dokument **neuvádí doby trvání animací v ms**; udává vzdálenosti a prahy:

| Animace | Pravidlo (s.) |
|---|---|
| Pointer down/up | položka se při stisku "slightly shrinks", po uvolnění se vrací; "pointer up" spustit okamžitě (s. 21) |
| Přechod stránky | rozdělit na 2–5 oblastí, postupné spouštění, offset 100 px (u úzké varianty menší); vcházet proti směru čtení; společné prvky (např. Back) neanimovat; nové pozadí fade; zatím nenačtený obsah vložit až po načtení + progress (s. 18) |
| Přechod obsahu | pro výměnu obsahu v kontejneru; nový obsah proti toku, "introduce the most important piece of content last"; více kontejnerů naráz (s. 13) |
| Fade / crossfade | refresh = fade; u textu fade out → fade in, **ne crossfade** (s. 13, 17) |
| Pop-up | menu/flyout se pohne o 50 px; ne pro tooltips/dialogy (fade) (s. 23) |
| Edge UI | chybová lišta u okraje, vcházet/odcházet ze stejné hrany (s. 16) |
| Add/delete v seznamu | páry add/delete; více položek naráz (s. 12) |
| Swipe select | 15 px (svisle) nebo 23 px (vodorovně) (s. 24) |
| Drag | start po 20 TIPs; mezera pro drop se rozevře o 40 px (s. 14–15) |
| Semantic zoom | cross-fade + scale, nelze upravit (s. 198) |

- **Vnímaný výkon:** okamžitá zpětná vazba na každou interakci (s. 440, 21, 31: "Design your button-press event handlers to respond with the least amount of delay possible" – jinak uživatelé mačkají víckrát); progress podle 2 s/500 ms pravidla (s. 166); obsah zobrazovat postupně (s. 167); splash hned + extended splash s ringem po několika sekundách (s. 272); startup GPS 1–2 s zohlednit v UI (s. 67).
- Časové prahy interakcí: occlusion tooltip 0 ms / 200 ms, rich tooltip, context menu a flyout ≈ 2000 ms (s. 442–443); tap ≤ 0,1 s (s. 427).
→ Použití: (a) záznam = minimum animací (baterie, soustředění) [own knowledge: neanimovat nepřetržitě]; ostatní stránky přechody dle Metro; tilt/press efekt na řádcích logbooku (s. 21).

### 2.11 Systém: status bar, lock screen, pozadí, dlaždice, splash, baterie

- **System Tray / status bar:** progress v System Tray při načítání/obnově sekcí (s. 133); status bar progress indicator nahoře u důležitých operací, determinate i indeterminate (s. 173; vzhled s. 165); nepřekrývat hlavičku se System Tray (s. 134). Zda lištu při záznamu skrýt, dokument neříká.
- **Lock screen (s. 356–361):** pozadí = statický obrázek (málo textu, jednoduché, logo malé a lehce průhledné, výchozí obrázek jako záloha, rozměry WVGA 480×800 / WXGA 768×1280 / 720p 720×1280); notifikace: *detailed status* (text z primární dlaždice – wide, jinak medium) a *quick status* (bílá ikona s průhledností + počet z primární dlaždice) (s. 360–361). Dlaždice/badge na zamykací obrazovce max. 7 badgů; aplikace s přítomností na lock screen smí spouštět background tasks; uživatel rozhoduje (s. 380–381). "Information displayed on the lock screen should be as easy to take in ... as the cell phone display" (s. 381). → lock screen **nepopisuje běžící UI/záznam**, jen status z dlaždice.
- **Životní cyklus (s. 268–269) – WinRT:** po opuštění se aplikace pozastaví; timeout 5 s ekvivalent (Windows) / 1–10 s (telefon) (s. 268); při suspendu uložit data, uvolnit exkluzivní zdroje; po krátkém návratu stejný stav, po dlouhém výchozí stránka; po pádu/ukončení uživatelem neobnovovat; "Don't include Close buttons" (s. 269). **Poloha se v suspendu nedoručuje a po návratu chodí jen nová data (s. 67)** → tohle je pro nás zásadní konflikt (sekce 3).
- **Dlaždice (s. 371–385; Windows velikosti 70×70 / 150×150 / 310×150 / 310×310, s. 376):** bez live updatů jen small + medium; **"Don't use live tiles if the only interesting thing to communicate is the user's last state"** (s. 371); logo vystředěné, název aplikace dole, průhledné okolí logo ukáže barvu značky (s. 372); nepoužívat relativní časy typu "před 2 hodinami" (s. 379); velikosti a šablony telefonních dlaždic: **nepokryto**. Secondary tile: tlačítko Pin/Unpin + potvrzovací flyout (s. 369–370) → (g) připnout středisko (volitelně).
- **Splash (s. 270–275):** obrázek + barva pozadí, transparentní PNG; extended splash = stejný vzhled + progress ring po více než několika sekundách s jednou řádkou textu; žádné reklamy, "about", více obrázků (s. 271–272); Windows velikosti 620×300 / 868×420 / 1116×540 (s. 272). Telefonní rozměry: nepokryto [own knowledge: Silverlight 8.1 `SplashScreenImage.jpg` 768×1280 – ověřit].
- **Baterie a GPS (s. 65–67):** pro nepřetržité aktualizace použít continuous session (`positionChanged`), nastavit desired accuracy HIGH pro GPS; real-time aplikace `ReportInterval = 0`, jinak delší interval; na telefonu **MovementThreshold spolu s odhadovanou rychlostí řídí frekvenci výpočtu polohy** kvůli šetření energie (s. 66); fusion senzory přesnější ale energeticky dražší – "use the right sensors" (s. 67); poloha na pozadí/akcelerometr 50 Hz: nepokryto. Audio na pozadí vybíjí baterii (s. 32).
- **Síť (s. 216–217):** u měřené/limitované sítě odložit nízkoprioritní operace, snížit objem a frekvenci dotazů, žádat o souhlas před použitím sítě; neznámé = neomezené. → (g) stahování dat středisek.
- **Souhlas se senzory (s. 42–48, 64):** první použití na UI vlákně; přístup žádat až když je potřeba, "If your app requires sensitive device access for its primary function, access the device when the app starts" (s. 46); říct uživateli, jak se poloha použije (s. 64); při vypnuté poloze zpráva + UI k opětovnému zahájení (např. tlačítko obnovit) (s. 65, 46). Poloha = osobní údaj (s. 71).
- **Geofence (s. 61–63):** poloměr ≥ 50 m, ≤ 1000 geofenců, kontrolovat časové razítko události → (g) automatická detekce střediska (volitelně).

### 2.12 Hlas, mikrotexty, lokalizace

Dokument **nemá kapitolu o tónu a hlasu**; pravidla jsou rozptýlená:

- **Popisky** jsou podstatná jména/fráze, ne věty, bez dvojtečky (s. 137). **Tlačítka:** stručné sloveso (s. 95), konkrétní odpovědi místo OK/Cancel (s. 159). **Dialog:** první řádek vyjadřuje cíl uživatele; titulek krátký; obsah neopakuje titulek (s. 159). **Flyout s varováním:** tvrzení, ne otázka (s. 117). **Toast:** nejjednodušší forma, bez "click here" a bez názvu aplikace (s. 387).
- **Chyby:** popsat, co se stalo, a případně jak to opravit (s. 169, 46–47); dokument pro tisk dodává limit "two lines or less" (s. 72, Windows); bez technického žargonu (s. 258). Ukázková zpráva telefonu pro vypnutou polohu: "Location is disabled on your device. To enable location, go to Settings and select location." (s. 64).
- **Prázdné stavy:** placeholder ve stylu "No unread messages" (s. 162). Dokument jinak žádné vzorové texty prázdných stavů nemá.
- **Stav průběhu:** gerundium/příčestí, bez % u baru (s. 173–174).
- **Lokalizace (s. 257–260):** formáty čísel, dat, jednotek a měn přes Globalization API (s. 257); **text se po překladu prodlužuje: plánuj délku řetězců ≈ o 40 % delší než angličtina, u jednoslovných až o 300 %**; povol zalamování/více řádků (s. 259–260); celé věty, ne skládání slov; nepoužívat tentýž řetězec v různých kontextech ("on"/"off") (s. 260); neodvozovat jazyk z polohy ani polohu z jazyka (s. 258) – **český uživatel v alpském středisku**; vyhnout se slangu, metaforám a zkratkám – dokument uvádí příklad lyžařského slangu "bluebird" jako nesrozumitelný mimo komunitu (s. 258) → pozor na lyžařský žargon v popiscích; řazení není vždy abecední (s. 258) [own knowledge: česká kolace – "ch" za "h"].
- **Instructional UI (s. 263–266):** jeden koncept najednou, učit v kontextu, neblokovat interakci, po použití zmizet, zřídka; nápověda = jedna krátká stránka (s. 262). → (a) jednorázový tip "Přepínač režimu je dostupný, když záznam stojí".
- **TTS:** vyzývat "polite and encouraging" (s. 425).

### 2.13 Explicitní DON'Ts a anti-vzory (výběr relevantní pro nás)

| Zákaz | Strana |
|---|---|
| Pivot/hub: nepoužívat posuvné ovládací prvky (mapa), slider, textové pole uvnitř | 134, 162 |
| Pivot v hubu / hub v pivotu / pivot v pivotu | 134, 162 |
| Nad pět sekcí hubu / čtyři až pět položek pivotu | 134, 162 |
| Pivot nepoužívat pro task flow; hlavičky > 2 slova | 162 |
| Kritické příkazy nepatří do app baru | 91 |
| Nastavení a správa účtu nepatří do app baru | 91 |
| Message dialog nepoužívat pro potvrzení vlastní akce uživatele (použít flyout) | 159 |
| Generické OK/Cancel; dlouhé titulky dialogů | 159 |
| Flyout uprostřed obrazovky; flyout pro stav, který uživatel nevyvolal | 115–116 |
| Press-and-hold pro cokoli jiného než informační UI | 440 |
| Časované interakce a rozlišování podle počtu prstů | 431, 435 |
| Cíle < 7 mm; vizuální cíl < 4,2 mm | 428 |
| Změna chování/feedbacku vestavěných gest | 440–441 |
| Context menu: pro pozadí stránky či velký objekt; duplicitní příkazy; příkazy vyvolatelné přímou manipulací | 104–105 |
| Check box jako on/off; indeterminate jako třetí stav | 100 |
| Dvě skupiny check/radio vedle sebe bez popisků skupin | 100, 179 |
| Slider jako indikátor průběhu; změna velikosti jezdce | 202 |
| Slider ve stejné ose jako panning stránky | 202 |
| Posuvné oblasti zanořené ve stejném směru | 405 |
| Zoom pro navigaci UI | 403 |
| Toast pro kritické/přechodné informace | 387 |
| Toast v popředí, když existuje kontextový prvek | 387 |
| Barva jako jediný nositel informace; blikání > 3×/s | 391 |
| Automatické změny kontextu/obnova celého plátna | 391–392 |
| Close/Exit tlačítko v UI; obnova uloženého stavu po pádu nebo po ukončení uživatelem; uvíznutí na deep-linkované stránce bez cesty na top | 269 |
| Splash jako reklama/about | 271 |
| Live tile jen kvůli "posledního stavu" | 371 |
| Relativní časy na dlaždicích | 379 |
| Text psaný samými VELKÝMI nebo samými malými písmeny (doporučena sentence case); kurzíva; zarovnání do bloku | 305, 346, 351–352 |
| Použití 20 pt a 16 pt na téže stránce | 304 |
| 42 pt nadpis při šířce ≤ 500 px | 307 |
| Progress: klesat, restartovat, měnit velikost; "wait cursor" | 168, 170 |
| Nepoužívat list/grid jako obecný layout či toolbar | 153 |
| Text input: růst výšky při psaní; placeholder jako předvyplnění | 345, 344 |
| Auto-spuštění klávesnice bez dotyku | 323 |
| Žargon, metafory, zkratky; skládání vět z částí; sdílení řetězců | 258, 260 |
| Zobrazovat chybu pro schopnost, kterou uživatel ještě nevyžádal (poloha) | 46 |
| Adaptivní ovládací prvky ve `ViewBox` | 298 |

### 2.14 Přístupnost a další pro záznam/outdoor/dashboard

- **Čtečka obrazovky (s. 390–393):** každý prvek má jméno, roli, popis, stav, hodnotu; dynamický obsah označit live regionem (`AutomationProperties.LiveSetting`) – Polite/Assertive (s. 390, 392) → rychlost na 1 Hz **nenastavovat Assertive**. Nepřebudovávat celé plátno při obnově, aktualizovat jen části (s. 391–392). Preferovat standardní ovládací prvky před vlastními (s. 391); ne absolutní pozicování (Canvas) kvůli pořadí čtení (s. 391).
- **Vizuální přístupnost:** vysoký kontrast textu, podpora režimu High contrast a škálování dle Ease of Access (s. 390–391); informace nikdy jen barvou (s. 391); žádné blikání > 3×/s (s. 391). Číselný poměr kontrastu a škálování textu na telefonu: nepokryto.
- **Klávesnice (s. 390–391):** Tab/šipky, mezerník/Enter, zkratky – pro telefon marginální.
- **Řeč (s. 421–426, telefon):** voice commands pro vstup do aplikace (deep link) a vykonání důležitých úloh; rozpoznávání řeči uvnitř aplikace; TTS. Doporučení: seznam akcí → příkazy → fráze; malé gramatiky; vyhnout se jednoslabičným frázím a podobně znějícím frázím (s. 424–425); **při nízké důvěře rozpoznání požádat o potvrzení** (s. 423); plán pro selhání rozpoznání; tlačítko spuštění rozpoznání v app baru s ikonou "Microphone" (s. 422); TTS lze zastavit, vyposlechnout před vydáním (s. 425). → hands-free "pauza/dokončit" s rukavicemi je zde jediný příklad; **podpora češtiny není v dokumentu uvedena** [own knowledge: ověřit dostupnost cs-CZ pro rozpoznání/TTS na WP 8.1].
- **Poloha/GPS (s. 64–71):** uživatelské UI pro ruční obnovení polohy (s. 64, 65); po zakázání uživatelem uvolnit Geolocator a vyčistit **cachované** polohy (s. 65); po opětovném povolení nepřichází upozornění – znovu vytvořit Geolocator (s. 65); při startu 1–2 s zpoždění (s. 67). → (a) "Poloha vypnutá" chybová hláška s tlačítkem "Zkusit znovu" (dialog – poloha je pro nás zásadní, s. 65).
- **Souhrn médiových zásad pro nahrávací ovladače (s. 31–32):** viz 2.3, 2.9.
- **Soukromí:** poloha je PII (s. 71); sdílení/export GPX → [own knowledge] upozornit uživatele, že soubor obsahuje přesné polohy.
- **Sdílení/export (s. 57–59, 81–85):** file picker: nastavit typy souborů, výchozí název, text potvrzovacího tlačítka; "If the user doesn't have to specify a file name ... save the file automatically in the background" (s. 59); share: poskytnout popis sdíleného obsahu, informovat o neúspěchu (s. 83). Obojí WinRT (Share charm/FileSavePicker) → pro Silverlight [own knowledge] jiné API; UX zásada (neptat se zbytečně, krátká cesta) platí.

---

## 3. Co by nás mohlo svést špatným směrem

### 3.1 Prvky jen pro WinRT a jejich ekvivalent v Silverlight 8.1

Sloupec "Silverlight" je celý **[own knowledge]** (dokument Silverlight nepopisuje; jedinou zmínkou je vyloučení kapitoly o škálování, s. 290). Názvy a limity před použitím ověřit v SDK.

| Prvek v PDF | Strany | Silverlight 8.1 ekvivalent / poznámka |
|---|---|---|
| Hub control (phone) | 131–135 | **Panorama** (sám dokument: "formerly panoramic", s. 131) |
| Pivot (phone) | 161–164 | Pivot (shodný koncept) |
| CommandBar / AppBar | 87–92 | **ApplicationBar** (ikonová tlačítka + menu; max. počet tlačítek ověřit – obvykle 4) |
| Flyout | 113–118 | není; vlastní `Popup`/overlay, Toolkit `ContextMenu`, `CustomMessageBox` |
| MessageDialog | 156–160 | `MessageBox` / Toolkit `CustomMessageBox` |
| SemanticZoom, ListView/GridView | 147–154, 193–199 | **LongListSelector** (skupiny + jump list) |
| Settings charm a Settings flyout | 26–29 | vlastní stránka/sekce nastavení |
| Search charm, SearchBox | 184–190, 344 | TextBox/AutoCompleteBox na plátně |
| ProgressRing / ProgressBar | 165–175 | `ProgressBar IsIndeterminate`, `SystemTray.ProgressIndicator` |
| Share charm, FileSavePicker | 57–60, 81–85 | jiná API; UX zásady (krátká cesta, popis, informace o chybě) platí |
| ToggleSwitch, ListPicker, DatePicker, TimePicker, ContextMenu | 100–109, 205–209 | Silverlight Toolkit |
| Tlačítko zpět (control) | 93 | hardwarové Back tlačítko; v UI není |
| `Typography.NumeralAlignment`, OpenType features | 346, 349–351 | nejistá dostupnost ve Silverlight; ověřit |
| Segoe UI Symbol PUA glyfy | 328–337 | ověřit dostupnost písma; jinak vektorové `Path` |
| Cross-slide, tooltips, hover | 394–400, 210–212 | nejsou; použít manipulation events / tlačítka s popisky |

### 3.2 Jen tablet/desktop (neřešit)

Charms (Settings, Devices, Share) 25–29, 42–44, 81–85 · snap/resize a okna 285–298 (u telefonu jen min. šířka 384/640 px, s. 295) · myš, hover, ESC, Tab/klávesové zkratky 92, 211, 390–391, 395 · top "nav bar" 87–88 a vyvolání app baru swipem z okraje · print 72–78 · multiple windows 280–282 · projection 283–284 · Hub (Windows Store) 119–130 · Proximity/Wi-Fi Direct 79 (s. 79 sám uvádí, že na telefonu není).

### 3.3 Konflikty dokumentu s lyžařským scénářem a s naším návrhem

1. **Mapa/slider uvnitř Panoramy/Pivotu je v dokumentu zakázaná (s. 134, 162; panning s. 404–410).** Naše plány (record screen s mapou, detail jízdy s mapou + scrubberem) to splňují jen tehdy, když jsou to samostatné stránky, případně statický náhled + tlačítko (s. 162). Doporučení: nezahrnovat tyto obrazovky do pivot/panorama položek.
2. **Velikost cílů:** čísla (7/9/13,5 mm) jsou pro holý prst. Dokument sám říká, že je třeba je upravit podle frekvence a následků omylu (s. 429) – rukavice, chlad a spěch na to míří; použít horní hranici a víc. Dokument ale nemá žádné číslo pro rukavice; hodnotu je nutné ověřit testem v rukavicích [own knowledge].
3. **Potvrzení "Finish":** dokument preferuje flyout s jedinou destruktivní akcí a zrušením tapem mimo (s. 115, 117, 159); současně odrazuje od časovaných interakcí (s. 431, 435) a od press-and-hold pro cokoli kromě informačního UI (s. 440). Oblíbený vzor "podrž tlačítko pro dokončení" je tedy proti doporučení dokumentu; podpora dokumentu = potvrzení + větší odstup (s. 429). Silverlight nemá Flyout; zvolit vlastní popover nebo `CustomMessageBox`.
4. **Lowercase hlavičky vs. "sentence case":** text požaduje sentence case a odmítá all-lowercase (s. 346, 351), ovšem **vlastní telefonní screenshoty dokumentu mají lowercase nadpisy** ("people", "what's new", "first second", s. 132, 164) a malý VELKÝ název aplikace nad nimi. Důvod v textu je mezinárodní (písma bez velkých/malých písmen) – pro latinku s diakritikou je lowercase pro krátké nadpisy přijatelný, ale ne pro popisky, jednotky a dlouhé texty (jednotky: km/h, m, ne "KM/H").
5. **Světlé (Light/Semilight) váhy a sluneční svit:** type ramp je laděn pro světlý text na tmavém pozadí a sám varuje, že Light/Semilight nefungují pro tmavý text na světlém (s. 310, 349). Dokument o slunci/odlescích nic neříká. Pro čísla rychlosti vybrat Regular/Semibold. 42pt page header se u úzkých rozložení nepoužívá (s. 307).
6. **Životní cyklus vs. nahrávání na pozadí/při zamčení:** WinRT lifecycle pozastaví aplikaci, uvolní zdroje a **v suspendu nedoručuje polohu** (s. 67, 268–269). To je v přímém rozporu s požadavkem 1 Hz GPS při zamčeném/minimalizovaném telefonu. [own knowledge] Silverlight 8.1 podporuje background location tracking (manifest + `RunningInBackground`, vypnutí idle detection) – tato oblast dokumentem nepokryta, a UX pro "záznam běží na pozadí" (ukazatel stavu, jak ukončit) si musíme navrhnout sami.
7. **Oznámení:** toast se nemá používat pro kritické ani přechodné události (s. 387); pro "ztráta GPS na pozadí" dokument alternativu nemá (jen inline/dialog v popředí). Lock screen zobrazuje jen text/počet z primární dlaždice (s. 360–361), ne ovládací prvky.
8. **Počet tlačítek:** "Expose only one or two buttons" (s. 96) míří na dialogy/formuláře; náš overlay s Pause/Resume, Finish, centrovat, 3D má víc – řešit odstupem a prioritou (Finish zvlášť; ostatní ikonová).
9. **Slider:** "Don't change the size of the slider thumb" (s. 202) vs. potřeba velkého jezdce v rukavicích – zvážit dostatečně vysokou aktivní plochu bez změny vzhledu jezdce.
10. **Settings v app baru:** dokument zakazuje (s. 91), ale pro telefon bez charmů nemá náhradu; nastavení musí být vlastní stránka/položka menu.
11. **Kontextové menu:** vnitřně rozporné pořadí (s. 103 "nejdůležitější dole" vs. s. 105 "nejčastější nahoře"); nevolit podle jedné věty.
12. **Dlaždice/lock screen/splash:** velikosti a šablony jsou Windows Store (70/150/310 px, s. 376; splash 620×300 s. 272); phone rozměry nejsou. Pozor, "Don't use live tiles if the only interesting thing is the user's last state" (s. 371).
13. **Rozlišení a škály:** s. 290 uvádí telefonní plateau 1,0/1,4/2,4, ale tabulka s. 294 implikuje 2,0× pro 768×1280 (→ 384×640) a 1,8× pro 720p (→ 400×711). Navzájem nekonzistentní a pro Silverlight stejně neplatné (s. 290). Pracovat v mm a v DIP naší aplikace (480×800).
14. **Hub: svislý scroll jen v sekci širší než obrazovka (s. 134)** – nejasná formulace; Panorama sekce se stejně běžně svisle posouvá.
15. **Zákaz "Don't use zoom to navigate UI" (s. 403)** a pinch/twist/tilt na 3D mapě: dokument pannable mapu/obraz považuje za legitimní freeform výjimku (s. 404, 403); gesta mapy ovšem přebijí gesta Panoramy – řeší bod 1.
16. **Ikony/glyfy** jsou font Segoe UI Symbol (PUA) – nejdou do dlaždic a bez fontu se nezobrazí (s. 328).
17. **"Settings entry points ≤ 4", "settings radio ≤ 5", "scroll ≤ 2× obrazovka"** (s. 28–29) jsou pravidla Settings flyoutu; užitečné jako orientace, ne požadavek.

---

## 4. Lookup: téma → stránky

| Téma | Hlavní strany | Související |
|---|---|---|
| Struktura/obsah dokumentu | 3–6 | |
| Design principy | 7–10 | 9 (content before chrome) |
| Layout, mřížka, okraje | 291, 292–298, 325, 180 | 287–288, 314–323, 357–358 |
| Rozlišení/škálování telefonu | 290–291, 294–297 | 357–358 |
| Orientace/landscape | 131, 133, 295–298 | 34, 296 |
| Navigace: hub/panorama | 131–135 | 119–130 (T) |
| Navigace: pivot | 161–164 | 134 |
| Back/zpět/Close | 93, 134, 162, 269 | 18–19 |
| App bar/příkazy | 87–92 | 133, 422 |
| Tlačítka | 94–96 | 31, 159–160 |
| Kontextová menu | 101–105 | 92, 442–444 |
| Dotyk: velikost cílů | **427–430** | 14, 204, 322 |
| Dotyk: gesta, časování | 431–435 | 394–396, 404–410, 411–414 |
| Vizuální feedback | 440–447 | 21 |
| Typografie | 346–354 | 304–313 (T), 213 |
| Barva/kontrast/přístupnost | 391, 135 | 9, 375, 390 |
| Seznamy/grid | 147–154 | 144–146, 12, 246 |
| Semantic zoom/jump list | 193–199 | 152–154 |
| Prázdné stavy, placeholdery | 162, 135, 175 | 246 |
| Toggle/check/radio | 207–209, 97–100, 176–180 | 29 |
| Slider | 200–204 | 203 |
| Text input/pickers | 341–345, 106–109, 205–206 | 314–325, 436–439 |
| Dialogy/flyouty/potvrzení | 156–160, 113–118 | 444–445, 369 |
| Chyby, polohové chyby | 64–65, 46–48, 157 | 169, 171 |
| Toast/notifikace | 386–388 | 360–361, 380–381 |
| Progress | 165–175 | 133, 64, 67 |
| Mapa, přesnost polohy | 155, 64–71 | 134, 162, 410 |
| Ikony | 328–337, 331–332 | 291, 352 |
| Animace/pohyb | 11–24 | 198, 442–443 |
| Status bar/System Tray | 133, 134, 173 | 165 |
| Lock screen | 356–361 | 380–381 |
| Životní cyklus/background | 268–269, 67 | 32 |
| Dlaždice | 371–385 | 369–370, 356–361 |
| Splash | 270–275 | |
| Baterie/GPS výkon | 66–67 | 32, 61 |
| Síť/data | 216–217 | |
| Souhlas/oprávnění | 42–48, 64 | 71 |
| Lokalizace/mikrotexty | 257–260 | 137, 159, 258–259, 263–266 |
| Přístupnost | 390–393 | 391, 392 |
| Řeč | 421–426 | |
| Export/sdílení | 57–60, 81–85 | 51–56 |
| Resort browser/search | 184–190 | 61–63, 216, 246 |
| Geofence | 61–63 | |

---

## 5. Co dokument NEPOKRÝVÁ ("not covered in this document")

- **Okraje stránky, titulní oblast, mezery mezi sekcemi telefonní aplikace** (žádná čísla; jen schématické screenshoty s. 132, 164); safe areas mimo zmínku o System Tray (s. 134).
- **Windows Phone ApplicationBar:** počet tlačítek, velikost ikon, rozteč, popisky, menu; jen "minimized" (s. 133) a mikrofonová ikona (s. 422).
- **Telefonní type ramp/velikosti písma** (kapitola Fonts je jen Windows, s. 304); velikosti pro Silverlight (PhoneFontSize...) – [own knowledge] existují, v PDF nejsou.
- **Barevný systém:** akcenty, světlé/tmavé téma, semantické barvy, kontrastní poměr (číslo), OLED/šetření baterie, čitelnost na slunci.
- **Rukavice, studené ruce, jednoruční ovládání, zóny dosahu palcem** (jen obecná zmínka o dosahu, s. 432).
- **Dashboard/číselné dlaždice, grafy, výškový profil, legenda, scrubber nad grafem** a "glanceable" čísla.
- **Seznamy:** výška/rozestup řádku, layout datumové dlaždice, vzor logbooku, pull-to-refresh, vzorové prázdné stavy.
- **Dlouhodobě běžící/nahrávací aplikace:** UX pozadí, ukazatel "nahrává" při zamčení, ochrana proti ukončení, obnova po pádu při nahrávání, práce s baterií při celodenním GPS (jen obecné zásady s. 66–67).
- **Senzory:** akcelerometr/gyroskop (50 Hz) mimo dvě věty s. 67.
- **Tón hlasu a vzorové mikrotexty** (jen izolovaná pravidla v 2.12); české typografické/jazykové zvláštnosti.
- **Telefonní dlaždice** (Flip/Iconic/Cycle), velikosti splash screen pro telefon, ikony aplikace.
- **Silverlight-specifické prvky** (Panorama/Pivot šablony, Toolkit, LongListSelector API).
- **Hardwarová tlačítka** (Back/Search/Start, kamera) kromě zmínek u Lens/Back (s. 35, 134).
- **Výkon animací** (ms), tilt efekty a přechody stránek telefonu (turnstile ap.).

---

## 6. 12 nejdůležitějších pravidel pro GpxSkiTracker (shrnutí)

1. Cíle dotyku: min. 7 mm, doporučeno ≥ 9 mm, s mezerou 13,5 mm (≈ 73 / 110 DIP na Lumia 1020); pro rukavice nad doporučení (s. 428–429).
2. "Error Consequence": cíle s vážným následkem (Finish) mít větší padding a dál od okraje (s. 429).
3. Mapa ani slider nepatří do Panoramy/Pivotu – samostatná stránka nebo statická mapa + tlačítko (s. 134, 162).
4. Panorama = hub: max. 5 sekcí, jen portrait; Pivot max. 4–5 položek, hlavičky ≤ 2 slova, žádný text input uvnitř (s. 131–134, 162).
5. Kritické příkazy (Pause/Resume/Finish) patří na plochu, ne do app baru (s. 87, 91).
6. Potvrzení vlastní akce = flyout s jedinou destruktivní akcí, zrušení tapem mimo; ne OK/Cancel dialog (s. 115, 117, 159–160).
7. Mapa na celou obrazovku (s. 155); přesnost polohy ve třech pásmech (≈ 10 m / ≈ 100 m s kruhem / > 1 km bez pinu) a před přepnutím čekat na několik po sobě jdoucích měření (s. 68–70).
8. Číslice rychlosti tabulárně (pevná šířka), ne proporcionálně (s. 346); tmavý text na světlém pozadí ve váze Regular/Semibold, ne Light (s. 310, 349).
9. Barva nikdy jako jediný nositel informace; nic neblikat > 3×/s (s. 391).
10. Toast ani live tile nepoužít pro kritické/přechodné události; chyby polohy: dialog, pokud je poloha zásadní, jinak inline (s. 64–65, 387).
11. Progress: > 2 s ukázat (500 ms prodleva), determinate když lze, stavový text gerundiem/příčestím; první GPS fix 1–2 s (s. 64, 67, 166, 174).
12. Lokalizace: řetězce počítat o ≥ 40 % delší (jednoslovné až 300 %), nepoužívat lyžařský slang ani sdílet řetězce mezi kontexty, nepředpokládat jazyk z polohy (s. 258–260).

*Poznámka k metodice:* dokument jsem neměnil ani nepsal žádný zdrojový kód aplikace. Vytažený text a vykreslené diagramy jsou v `C:\Users\user\AppData\Local\Temp\claude\134b59c7282354ac\c9bb70fe-a6d5-4950-adb9-47691f252879\scratchpad\pdf-w81\` (skripty v sousedním `pdf-scripts-w81`).

