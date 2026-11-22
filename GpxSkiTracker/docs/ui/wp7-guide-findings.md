# Nálezy z „UI Design and Interaction Guide for Windows Phone 7 Series" pro GpxSkiTracker

Zdroj: `Z:\UI Design and Interaction Guide for Windows Phone 7 Series.pdf` (69 stran, 2,2 MB). Jde o předběžný dokument („pre-release", CTP, PDF vytvořeno 3/2010), tedy původní příručka Metro z éry WP7. Starší než WP8 a WP8.1 Silverlight, na kterém aplikace běží.

Vytvořeno 2026-11-21. Zdrojový kód aplikace se tímto dokumentem nemění.

## 0. Legenda a metodika

- **Čísla stran jsou index PDF stránky (1 = obálka), ne tištěné číslo.** Tištěné číslo je PDF index minus 4 (PDF s. 5 = tištěná s. 1; PDF s. 1 až 4 je obálka, právní text a obsah). Záložky v PDF používají PDF index. Obsah na PDF s. 3 až 4 uvádí tištěná čísla.
- **Značky ve zdroji tvrzení:**
  - `[s. N]` = je to v dokumentu na PDF straně N (text nebo diagram).
  - `[měřeno]` = hodnota není napsaná, změřil jsem ji z obrázků (screenshoty 480 px široké, přesnost asi ±2 px). Jde o mockupy z CTP, finální produkt se mohl lišit.
  - `[vlastní znalost]` = není v dokumentu, je to moje znalost WP8 / WP8.1 nebo vlastní výpočet. Před použitím ověřit.
- **Jednotky v dokumentu:** dotyk v mm, diagramy v px (8/26/34, 173, 358, ikony 48 × 48), písmo v pt (diagram panoramy, s. 51). **DIP se nikde nepoužívá.** Dokument počítá s displejem WVGA 480 × 800 (s. 6, s. 52 „800 x 480"), takže „px" v dokumentu odpovídají přibližně DIP v aplikaci na Lumia 1020 při měřítku 160 % (to je můj předpoklad, dokument to netvrdí).
- Text jsem vyextrahoval, diagramy renderoval do PNG a čísla z drobných popisků ověřil na zvětšených výřezech (s. 8, 51, 54, 64).
- Dokument sám říká, že jeho doporučení nejsou závazná a že „diverging from the interaction model is generally not allowed", ale existují výjimky podle požadavků aplikace [s. 5]. To dává prostor pro odchylky tam, kde to použitelnost vyžaduje.

## 1. Index PDF (kapitola -> strany)

| PDF s. | Tišť. s. | Kapitola / téma |
|---|---|---|
| 1 | | Obálka |
| 2 | | Právní text |
| 3-4 | | Obsah (uvádí tištěná čísla) |
| 5-6 | 1-2 | Úvod: princip Metro, platformní vlastnosti (hardware, UI framework, Silverlight) |
| 7-12 | 3-8 | **Input Types / Designing for Touch** |
| 7 | 3 | Přehled vstupů; doporučení používat standardní Metro ovládací prvky |
| 8-9 | 4-5 | Usable and Accessible Layout: minimální velikosti cílů, mezery, Larger / Smaller Touch Targets |
| 9 | 5 | Dealing with Sizing Constraints |
| 10 | 6 | Natural and Intuitive Interaction (Content is the Interface, Natural Response, jedna ruka) |
| 11-12 | 7-8 | Aware and Responsive Performance (Touch Feedback, Super Responsive UI, Time Consuming Processes) |
| 12 | 8 | Unique and Exciting Experience |
| 13-19 | 9-15 | **Supported Touch Gestures**: 14 Tap, 15 Double Tap, 16 Pan, 17 Flick, 18 Pinch and Stretch, 19 Touch and Hold + Touch Design Considerations |
| 20-21 | 16-17 | Hardware Buttons (Start, Search, Back, Camera, Volume, Power) |
| 22-25 | 18-21 | Keyboards (22-23 on-screen, 24 tabulka rozložení, 24-25 hardware) |
| 25-26 | 21-22 | Sensors: akcelerometr |
| 26-32 | 22-28 | **User Interface Framework** |
| 27-28 | 23-24 | Screen Orientation |
| 28-30 | 24-26 | Frame and Page Construction (29 hierarchie frame/page/content, 30 Custom Screen UI = full-screen) |
| 31 | 27 | Scroll Viewer |
| 31-32 | 27-28 | Themes |
| 33-35 | 29-31 | **Application Controls**: přehled (33 podporované, 34 nepodporované, 35 poznámky) |
| 36 | 32 | Push Button |
| 37-38 | 33-34 | Toggle Switch |
| 38-39 | 34-35 | Check Box |
| 39-40 | 35-36 | Radio Button |
| 41 | 37 | Hyperlink |
| 42 | 38 | Slider |
| 43 | 39 | Text Block |
| 44 | 40 | Text Box |
| 45-47 | 41-43 | List Box a List View Item (45 přehled, 46 příklady, 47 pravidla) |
| 47 | 43 | Progress Bar |
| 48 | 44 | Page Title |
| 49-56 | 45-52 | **Panorama Application**: 49 úvod, 50 doporučení, 51 společné prvky a měrné diagramy, 52 Background Image, 53 Panorama Title, 54 Panorama Sections, 55 Section Titles + Thumbnail Specifications, 56 Element Flow |
| 57-58 | 53-54 | **Pivot Control** |
| 58-65 | 54-61 | **Windows Phone System Controls** |
| 59-60 | 55-56 | System Tray and Application Bar |
| 61 | 57 | Context Menu |
| 62-65 | 58-61 | Notifications (62 přehled, 63 push typy a Tile, 64 anatomie Tile + Toast, 65 Raw) |
| 65 | 61 | Progress Indicator |
| 66-69 | 62-65 | **UI Text Guidelines** (66 Voice and Tone, 67 Capitalization, 68-69 Punctuation, 69 UI Text Design Considerations) |

## 2. Nálezy podle témat

### 2.1 Mřížka, okraje, titulní oblast, mezery, bezpečné oblasti

**Co dokument říká**

- Rozvržení stránky: frame control (systémová lišta) -> page control (titulek) -> content [s. 29]. Systémová lišta a ApplicationBar tvoří „chrome"; „logical client area" je mezi nimi [s. 59].
- Titulek stránky: malý název aplikace VELKÝMI písmeny nad velkým titulkem stránky malými písmeny [s. 29, 44, 48]. Titulek se neposouvá; pokud se zobrazuje, má být místo pro něj rezervované na všech stránkách, aby se „velikost okna" nelišila [s. 48]. Titulek má být název aplikace nebo popisný řádek k datům a není klikací [s. 48]. Číselné velikosti titulku dokument neuvádí.
- Mezery mezi dotykovými cíli: viz 2.4 (2 mm, v diagramu 8 px) [s. 8-9].
- Diagram panoramy [s. 51], všechno v px, písmo v pt:
  - dlaždice 358 × 358, 358 × 173 a 173 × 173, **mezera mezi dlaždicemi 12 px**;
  - rozteč položek seznamu (list item) **64 px**;
  - odsazení titulku sekce nad dlaždicemi **57 px**;
  - další kóty bez vysvětlení v textu: 125, 132, 131, 89 a „455px" (šířka první sekce se seznamem až k začátku dlaždic).
- Dlaždice na Start (Tile) 173 × 173, notifikační počítadlo 37 × 37, drobný čtverec 12 × 12 v rohu [s. 64].
- Text na miniaturách (thumbnail) je odsazen 12 px od okraje [s. 55].
- „Návnada" na další sekci: layout sekcí má nechat vykukovat kousek další sekce [s. 54]. Diagram nese popisek **24**, ale kreslený pruh další sekce vychází při přepočtu na 480 px asi 45-50 px `[měřeno]`; význam čísla 24 tedy není jasný, brát jen orientačně.
- Okraje se v textu nezmiňují. **Změřeno z mockupů** (s. 9, 36, 38, 44, 46) `[měřeno]`:
  - levý okraj obsahu i titulku **24 px** (naměřeno 23,4), pravý okraj plné šířky (text box) asi 22-24 px;
  - titulek: horní hrana verzálek názvu aplikace asi y = 56 px (výška verzálek asi 16 px), horní hrana velkého titulku stránky asi y = 94 px, první obsah (štítek skupiny nebo první řádek seznamu) asi y = 205-227 px. **Titulková oblast tedy zabírá asi čtvrtinu výšky (zhruba 205-227 z 800 px).**
  - štítek skupiny ovládacích prvků je asi 15-20 px vysoký a leží nad ovládacím prvkem.
- Plná obrazovka (Custom Screen UI): stránka může přepnout z běžného zobrazení do full-screen, bez systémové lišty a ApplicationBar; není to automatické, vývojář to řeší (vlastnost `FullScreen`) [s. 30, 59]. Příchozí vizuální notifikace včetně hovoru se zobrazí i tak [s. 30].
- Bezpečné oblasti, výřezy, zaoblené rohy: v dokumentu není.

**Přepočet dotykových veličin na Lumia 1020** `[vlastní znalost / výpočet]`: 332 ppi (768 × 1280 px) = 13,07 fyz. px/mm; při 160 % je to 8,17 DIP/mm.

| Veličina | Dokument [s. 8-9] | mm -> fyz. px (1020) | mm -> DIP (1020) |
|---|---|---|---|
| mezera mezi malými cíli | 2 mm (v diagramu „8px") | 26 px | **16 DIP** |
| minimální velikost cíle | 7 mm („26px") | 91 px | **57 DIP** |
| doporučený cíl | 9 mm („34px") | 118 px | **74 DIP** |
| šířka protáhlého cíle při výšce 7 mm | > 20 mm | 261 px | 163 DIP |
| viditelný prvek při cíli 9 mm (60-100 %) | 5,4-9 mm | 71-118 px | 44-74 DIP |

Poznámka: px v diagramu s. 8 (8/26/34) odpovídají 96 dpi (asi 3,8 px/mm), tedy žádnému skutečnému telefonu. Dokument sám říká, ať se mm přepočtou na px podle rozlišení a velikosti displeje [s. 8]. **Řiďte se milimetry a přepočtem, ne čísly 34/26/8.** Důkaz: tlačítko z mockupu s. 36 je asi 49 px vysoké, což by na 1020 bylo asi 6 mm, tedy pod minimem samotného dokumentu `[měřeno + výpočet]`. Rozměry z mockupů nekopírovat.

**Použití v aplikaci:** (a) Záznam je full-screen stránka bez titulku a bez systémové lišty (vzor s. 30) nebo s lištou průhlednou; (b)-(d), (g) mají standardní titulek (název aplikace VELKÝMI + titulek malými) s 24 DIP okraji, ale u Deníku a Detailu stojí za zvážení zmenšit titulní oblast, protože zabírá 25 % výšky; (c) dlaždice se statistikami v mřížce s mezerou 12 DIP (podle s. 51) - při okrajích 24 DIP vychází šířka obsahu 432 DIP, tedy dvě dlaždice po 210 DIP + 12 DIP mezera `[vlastní výpočet]`.

### 2.2 Navigační model: Panorama vs. Pivot, hierarchie, Back, huby

**Stránkový model** [s. 28-29]: `PhoneApplicationFrame` hostí `PhoneApplicationPage`; vpřed se naviguje mezi stránkami, zpět tlačítkem Back. Cílem je usnadnit „view-based" aplikace zapadající do navigace telefonu.

**Back button** [s. 21]: slouží k návratu v aplikaci nebo mezi aplikacemi; zavírá klávesnici, menu, dialogy, vrací na předchozí stránku, ukončuje hledání. „Principal usage" je přechod z aktuální obrazovky na předchozí. Aplikace nechává operaci na frameworku. Hardwarová tlačítka nelze programově rozšiřovat ani přepisovat [s. 20-21].

**Panorama** [s. 49-56]:
- „dlouhé horizontální plátno" přesahující obrazovku, vrstvy se pohybují různou rychlostí (paralaxa) [s. 49]; čtyři vrstvy: pozadí, titulek panoramy, sekce, titulky sekcí [s. 51].
- **Maximálně čtyři sekce** kvůli plynulosti: „maximum of four sections" [s. 54]. Layout má nechat vykukovat další sekci [s. 54]. Sekce bez obsahu zvážit schovat [s. 54].
- Svislé posouvání uvnitř sekce je v pořádku, jen ne souběžně s horizontálním [s. 54]; sekce se pohybuje stejně rychle jako prst [s. 54]; při přechodu sekce odjíždí z obrazovky [s. 54-55].
- Titulek panoramy: text nebo logo, stejný název jako dlaždice na Start, neanimovat, nesmí záviset na obrázku pozadí [s. 53]. Titulek sekce je volitelný, ideálně prostý text, nesmí záviset na pozadí; animované titulky se nedoporučují; u sekce širší než obrazovka se titulek pohybuje vodorovně jinou rychlostí, u užší stojí vlevo nahoře [s. 55].
- Pozadí: jednobarevné nebo obrázek přes celou šířku; **800 × 480 až 800 × 1024 px (výška × šířka)**, doporučení JPG, poměr 16 × 9 pro čtyři sekce, poloprůhledný černý nebo bílý filtr pro čitelnost textu; zacyklit; animovaný pohyb jen když je v pozadí obrázek [s. 52-53].
- Miniatury (thumbnails): ořezané obrázky s rozpoznatelným motivem, max. 2 řádky textu, text Segoe Semibold 15 pt, odsazení 12 px; při textu na fotce 25 % černá maska [s. 55].
- Tok: položky panoramy jsou výchozím bodem pro podrobnější pohledy (přehrávač, web, aplikace); spuštěná „aplikace" je ve skutečnosti jiný pohled téže panoramy [s. 56].
- V CTP panorama není hotový ovládací prvek, je třeba ji vytvořit vlastní [s. 49-50].

**Pivot** [s. 57-58]:
- účel: filtrování velkých sad dat, zobrazení více datových sad, přepínání pohledů; pohledy leží vedle sebe, posun flick/pan [s. 57];
- minimalizovat počet stránek; stránky jsou **cyklické**; stránky **nesmí přebírat horizontální pan a flick**; hlavička pivotu má pevnou výšku a neomezenou délku textu (omezuje ji šířka ovládacího prvku); jen pro položky stejného typu; **ne pro task flow**; používat střídmě; prázdnou stránku odebrat jen když do ní nemůže přibýt obsah [s. 58].
- Podoba hlavičky (mockup s. 57): aktivní položka tmavě, neaktivní šedě, text malými písmeny, přetéká přes okraj; velikost písma dokument neuvádí.

**Huby:** pojem „hub" v dokumentu není (panorama je nejbližší). WP8.1 WinRT `Hub` je pozdější `[vlastní znalost]`.

**Použití v aplikaci:** (a) Záznam nepatří do Pivotu ani Panoramy (mapa polyká dotyky, Pivot nesmí přebírat horizontální pan/flick [s. 58]); (b) Deník jako samostatná stránka nebo sekce hlavní stránky; (c) Detail jako samostatná stránka přes Back; (g) Pivot se hodí na filtr středisek (např. všechna / oblíbená / poblíž), jde o „filtering large datasets" [s. 57], ale ne na přepínač režimu Lyžování / GPS logger (to by byl „task flow", [s. 58]).

### 2.3 ApplicationBar

Všechno [s. 59-60], pokud neuvedeno jinak:

- Lišta je u dolního okraje, přes celou šířku, **výška pevná, nelze měnit**.
- Tlačítka se plní **vycentrovaně zleva doprava**. **Maximálně čtyři položky (tlačítka)**: „maximum of four items". Nejčastější úkony na tlačítka, méně časté do menu. Nemusí se zaplnit všechna čtyři místa.
- Pokud jsou položky menu, lišta ukazuje **tečky** (sekvence teček); klepnutím na tečky nebo klepnutím či flicknutím na lištu se otevře menu; menu se zavře klepnutím mimo.
- Tlačítka lze **zakázat** (disabled), např. Delete u položek jen pro čtení.
- **Ikony 48 × 48 px**, bílé na průhledném pozadí s alfa kanálem; **kruh kolem ikony kreslí lišta**, nezahrnovat ho do zdroje; barevné ikony se zobrazí nepředvídatelně. Jiné velikosti se škálují se ztrátou kvality.
- Barvy: výchozí barvy systémového motivu, vlastní barvy mohou zhoršit kvalitu ikon, animace menu a spotřebu (u některých displejů).
- Průhlednost: doporučené hodnoty **0, 0,5 a 1**. Při < 1 lišta **překrývá** UI; při 1 se **zmenší stránka** (obsah dostane míň místa).
- Text položky menu doporučeně **14-20 znaků**, jinak vyjede z obrazovky.
- Vlastnosti: `FullScreen` zobrazí/skryje systémovou lištu i ApplicationBar; `Visible` a `Opacity` ovládají jen ApplicationBar [s. 59].
- Orientace na šířku: ApplicationBar a systémová lišta se přesouvají (landscape left / right se liší jejich umístěním) [s. 27-28].
- Alternativy v dokumentu: kontextové menu na položku seznamu [s. 61], plná obrazovka s vlastními kruhovými tlačítky přímo v obsahu (příklad přehrávače s tlačítky předchozí / přehrát / další a tenkým indikátorem „loading…" přes fotku) [s. 30, 56].
- Minimized režim: v dokumentu **není** (viz sekce 3).

**Použití v aplikaci:** (a) Záznam: velká plovoucí tlačítka Pauza / Pokračovat / Ukončit přímo na mapě (vzor s. 30), ApplicationBar na této stránce skrýt nebo jen s průhledností 0 či 0,5; (b) Deník: ApplicationBar s nastavením a případně přepínáním pohledu; (c) Detail: tlačítka sdílení / export a menu s mazáním; (d)-(e) Nastavení a export menu do položek menu do 20 znaků.

### 2.4 Dotyk: cíle, gesta, hold, konflikty, ochrana před omylem

**Cíle** [s. 8-9]:
- doporučený cíl pro každý prvek: „at least 9 mm" ve výšce i šířce;
- viditelný prvek **60-100 %** velikosti cíle; cíl je neviditelný, smí být větší, nikdy ne menší než viditelný prvek;
- **větší než 9 mm** mají být cíle, které se často tisknou, jejichž omyl je závažný (poslání SMS, smazání mailu), frustrující (otevře se nechtěný dialog nebo obrazovka), leží u okraje obrazovky, nebo jsou součástí sekvence úkonů na sousedních cílech (číselník);
- nejmenší povolený prvek **7 mm**; mezi cíli menšími než 7 mm musí být **více než 2 mm**; ilustrace „correct/incorrect" u check boxů [s. 9];
- při nedostatku místa: zvětšit mezery, aby vyšlo 9 mm, nebo použít protáhlé („oblong") ovládací prvky: výška až 7 mm, pokud je šířka **> 20 mm** [s. 9];
- výjimky: klávesnice na obrazovce a odkazy v Internet Exploreru [s. 9]; hry [s. 7].
- Doporučení používat standardní Metro ovládací prvky, které jsou už pro dotyk dimenzované [s. 7, 13] - viz ale varování v 2.1 (mockupy jsou menší než 7 mm na 1020).

**Zásady interakce** [s. 10-11]:
- „Content is the Interface": obsah (fotka, web) je UI a ovládá se přímo dotykem [s. 10];
- gesta napodobují reálné chování (posun fotky); **gesta nepoužívat jako zkratku k úkolu** a používat je jen tak, jak byla zamýšlena [s. 10];
- **základní a běžné úkoly se mají dát splnit jedním prstem** (jedna ruka); vícedotykové gesto vyžaduje „posture shift" [s. 10];
- chování gest má být konzistentní napříč telefonem [s. 10].

**Slovník gest** [s. 13-19]:

| Gesto | Chování (dokument) | Strana |
|---|---|---|
| Tap | prst dolů = vizuální zpětná vazba, **prst nahoru = provede akci**; tap zastaví pohybující se obsah | 14 |
| Double Tap | přepíná mezi přiblíženým a oddáleným stavem (stavy určuje aplikace) | 15 |
| Pan | obsah se „lepí" na prst; směr určuje ovládací prvek; mezistav se vrací na nejbližší stav; pan může i přesouvat/přerovnávat položku | 16 |
| Flick | přesun obsahu; jiné směry se převedou na vodorovný nebo svislý | 17 |
| Pinch / Stretch | plynulý zoom se středem mezi prsty | 18 |
| Touch and Hold | zobrazí **kontextové menu nebo stránku voleb** k položce | 19 |

- Doba držení pro „hold", práh pohybu a časování double tapu v dokumentu **nejsou**.
- Všechny Silverlight ovládací prvky mají vestavěnou podporu těchto gest; vlastní prvky mají reagovat podobně; **rozšiřování gest není podporováno** (jen uvedená gesta) [s. 19].
- Dotyky řetězit je možné: pan může přejít do flicku, tap do double tapu [s. 11].

**Konflikty gest:** výslovně o mapě v dokumentu nic není. Nepřímo: Pivot nesmí přebírat horizontální pan a flick [s. 58]; v panoramě je povolené svislé posouvání jen mimo souběh s horizontálním [s. 54]; „photos and maps do not tilt" (tilt animace stisku se na fotky a mapy nepoužívá) [s. 11].

**Prevence omylů:** dokument nezná potvrzovací dialog ani undo jako vzor. Dává jen: větší cíle pro závažné akce [s. 8], akce se provede až při zvednutí prstu [s. 14] (z toho plyne možnost sjet prstem pryč a akci zrušit, je to moje úvaha), kontextové menu nesmí být jediná cesta k úkolu [s. 61].

**Použití v aplikaci:** (a) tlačítka Pauza / Pokračovat / Ukončit mají být výrazně nad 9 mm (kritéria „frequently touched", „severe error", „edge of screen" [s. 8] splňují všechna najednou; pro rukavice viz sekce 3), Ukončit navíc s potvrzením nebo přidržením; (b) dlouhé podržení v Deníku [s. 19, 61] doplnit druhou cestou (menu v Detailu), protože „context menus should not be the only way" [s. 61]; (c) posuvník času a graf ovládat jedním prstem (pan), ne pinchem [s. 10].

### 2.5 Typografie

- **Písmo:** Segoe UI (Light, Semilight, Semibold) [s. 51, 55]; na zařízení je to ve skutečnosti Segoe WP `[vlastní znalost]`.
- Velikosti z diagramu s. 51 (všechno „Tracking −10", pokud neuvedeno jinak):

| Role | Písmo | Velikost | Strana |
|---|---|---|---|
| titulek panoramy | Segoe UI Light | 140 pt | 51 |
| titulek sekce | Segoe UI Semilight | 54 pt | 51 |
| položka seznamu (list item) | Segoe UI Semilight | 24 pt | 51 |
| text na miniatuře / štítek | Segoe UI Semibold, Track 0 | 15 pt | 51, 55 |

- Titulek stránky a název aplikace: velikosti nejsou v textu; mockupy ukazují Light, velmi velký titulek malými písmeny pod malým VERZÁLKOVÝM názvem aplikace [s. 29, 44, 48]. `[měřeno]`: výška verzálek názvu aplikace asi 16 px; velký titulek stránky má podle textu výšku od horní čáry ascenderů po descendery asi 54-70 px.
- Standardní velikosti písma v SDK `[vlastní znalost, ověřit v ThemeResources]`: Small 18,7; Normal 20; Medium 22,7; MediumLarge 25,3; Large 32; ExtraLarge 42,7; ExtraExtraLarge 54,7; Huge 72 (px).
- **Psaní velkých a malých písmen** [s. 67]:
  - všechna malá: názvy seznamů, názvy skupin seznamů, **text tlačítek a příkazů**, položky seznamu, příklad v poli hledání, odkazy uprostřed věty, **titulek stránky**;
  - Sentence caps (první slovo velkým): popisky check boxů a radio buttonů, progress indicator, stavové / notifikační / vysvětlující texty, toggle switch;
  - VELKÁ: název aplikace, datum a čas, AM / PM;
  - vlastní jména a názvy funkcí se píší normálně i ve Sentence caps.
- **Interpunkce** [s. 68-69]: bez dvojtečky za popiskem ovládacího prvku nebo skupiny; dvojtečka jen před číslem nebo proměnnou („Percent Fragmentation: XX%"); výpustka (…) jen v popiscích progress indicatoru, **ne v nadpisech a ne na tlačítkách**; tečka a koncová interpunkce jen u instruktážního textu, ne na tlačítkách, v titulcích, ani za popiskem volby; otázky ve štítcích raději nepoužívat (ve titulku chybové zprávy nebo dialogu lze); závorky raději ne; „&" lze v nastavení a menu; čárka před posledním prvkem výčtu; jedna mezera za větou.
- **Formátování čísel, jednotky, velké číslo:** v dokumentu **není**. Jediné příklady velkých čísel jsou počítadla na dlaždicích Start (2, 3, 20) v obrázcích [s. 32, 64], bez specifikace. Řádkování: není.
- Slovo o lokalizaci: dokument je anglický, pravidla velikosti písmen a interpunkce pro češtinu nejsou.

**Použití v aplikaci:** (a) velká rychlost: dokument nic neurčuje, vyjít z Light/Semilight se zvýšenou tloušťkou (viz sekce 3); malé jednotky (km/h) a štítky stat dlaždic např. 15 pt Semibold podle miniatur [s. 55]; (b), (c) názvy v seznamech a texty tlačítek malými písmeny [s. 67], datum VERZÁLKAMI [s. 67], ale uživatelské názvy a názvy středisek ponechat v původním tvaru (vlastní jména, s. 67).

### 2.6 Barva a motiv

- Motiv určuje jen **barvy**, ne písma a velikosti ovládacích prvků [s. 32]. Vývojář může přepsat jednotlivé barvy, ale **nesmí vypnout theming** [s. 31].
- Uživatel volí světlý nebo tmavý motiv; **bílé pozadí** všude může zkrátit výdrž na displejích OLED [s. 32].
- Akcentní barvy: pět; **oranžová, modrá, zelená, červená + jedna od výrobce** [s. 32]. Při použití akcentu z motivu se barvy mění podle volby uživatele [s. 32].
- Při explicitním nastavení popředí nebo pozadí ověřit viditelnost v **obou** motivech; případně nastavit obojí, aby kontrast zůstal [s. 32].
- ApplicationBar: výchozí systémové barvy, vlastní jen z vážného důvodu [s. 60].
- Panorama: filtr (transparent black / white) pro čitelnost textu na obrázku [s. 52]; titulky nesmí záviset na pozadí [s. 53, 55]; miniatury s textem 25 % černá maska [s. 55].
- Použití akcentu v ukázkách: dlaždice Start a bubliny zpráv (modrá) [s. 32], řádek s předmětem zprávy v akcentní barvě (oranžová nebo modrá) v seznamu [s. 29, 32, 57]; akcent jako důraz na sekundární řádek položky. Žádná pravidla k tomu v textu nejsou.
- Barvy stavů (úspěch / chyba / varování), poměry kontrastu, použití barvy ve stavu, barva trasy: **není v dokumentu**. V ukázce progress baru [s. 47] jsou stavy „download failed" a „paused" vyjádřeny jen textem pod modrým pruhem, ne barvou.
- Obrázky: pozadí 800 × 480 až 800 × 1024, JPG [s. 52]; fotky se ořezávají na rozpoznatelný motiv [s. 55].

**Použití v aplikaci:** (a), (c) barva trasy a stavů je vlastní rozhodnutí; dokument radí jen ověřit v obou motivech [s. 32] a mít kontrast nezávislý na pozadí (podklady prvků nad mapou) [s. 53, 55]; (g) filtr / maska pro text na fotce střediska [s. 52, 55].

### 2.7 Seznamy

- **Formáty položky** [s. 45-46]: Single Line, Double Line, Single Line with Icon, Double Line with Icon, Single or Double Line with Secondary Hit Target; varianty se zalamováním textu; ikona vlevo i vpravo [s. 46]. Důležité: v CTP se používá `ListBox`, ne `ListView` [s. 33].
- **Více cílů v řádku** (secondary hit target) jen s ListBoxem; primární cíl větší než sekundární; primární **naviguje dál do aplikace**, sekundární provede konkrétní akci [s. 47].
- Seznam v panoramě: položky 24 pt Semilight, rozteč 64 px [s. 51].
- `[měřeno]` (s. 46): rozteč řádků v ukázkách jedno- i dvouřádkových je asi **96 px**; text dvouřádkové položky s ikonou začíná asi 65 px od levého okraje obsahu (x ≈ 89 px); rozteč check boxů v ukázce s. 38 je asi 72 px.
- Seskupení: je zmíněno jen to, že **názvy skupin seznamu** se píší malými písmeny [s. 67]. Jump list, rychlé skoky mezi skupinami: **není**.
- Výběr: jednotlivé volby viz radio / check box [s. 39-40]; pro dynamická data nebo více voleb doporučeno **multi-selection list** místo check boxů nebo radio buttonů [s. 39-40].
- Posouvání: indikátor vpravo (svisle) a dole (vodorovně), objeví se jen při interakci a po chvíli zmizí [s. 31]. **Nevkládat ListBox s velkým obsahem do ScrollVieweru** (výkon) [s. 31].
- Kontextové menu k položce: tap and hold, **max. 5 položek** (kvůli scrollování), zavírá se klepnutím mimo, Backem, výběrem nebo systémovou událostí; **nesmí být jediná cesta k úkolu** [s. 61].
- Prázdný stav, načítání seznamu: výslovná pravidla **nejsou**. Nepřímo: sekci panoramy bez obsahu zvážit schovat [s. 54]; stránku pivotu bez obsahu odebrat jen pokud do ní nemůže přibýt obsah [s. 58]; načítání naznačit tím, že se obsah postupně doplňuje, případně progress bar [s. 12].

**Použití v aplikaci:** (b) Deník: dvouřádkový řádek s ikonou (dlaždice s datem nalevo) a sekundárním cílem jen tehdy, je-li opravdu potřeba; podržení = menu se štítkem, exportem a smazáním (5 položek stačí), ale totéž dostupné i z Detailu [s. 61]; (c) seznam jízd / výtahů: Double Line with Icon [s. 45-46]; (g) seznam středisek: Single / Double Line, filtr přes Pivot [s. 57].

### 2.8 Ovládací prvky

| Prvek | Pravidla (dokument) | Strana |
|---|---|---|
| Push Button | obdélníkový, text nebo obrázek; stavy rest / press / disabled, **bez viditelného focusu**; text **nejvýše dvě slova**, stručně, typicky **sloveso**; mockup: obrys, při stisku invertovaný | 36 |
| Toggle Switch | dvě volby, stavy rest a disabled pro on i off; tap přepíná; **používat střídmě**; popisek Sentence caps; mockup: obdélník s „On" / „Off" | 37-38, 67 |
| Check Box | výběr z více voleb; tap na políčko i popisek = **jeden cíl**; popisek 1-2 řádky; **indeterminate stav nedoporučen**; nepoužívat, pokud je potřeba bohatší rozvržení popisků | 38-39 |
| Radio Button | vzájemně se vylučující volby; popisek 1-2 řádky; při více volbách zvážit ListBox s list view items; indeterminate stav nedoporučen | 39-40 |
| Hyperlink | jen pro navigaci; nedávat blízko sebe více odkazů; na rozbalení „More Details…" použít push button, ne odkaz; nedostupný odkaz, který nelze povolit, nezobrazovat | 41 |
| Slider | spojitý rozsah (hlasitost, jas), min a max; volitelně ukazatel při stisku dráhy; **vodorovně doporučeno** | 42 |
| Text Block | popisek ovládacích prvků nebo skupin; nemění se podle stavu; wrapping | 43 |
| Text Box | editovatelný / read-only; klávesnice se zobrazí automaticky při fokusu; input scope; tap = fokus a výběr; mockup: rest = šedá výplň, fokus = bílá, disabled = obrys; heslo přes PasswordBox | 44 |
| Progress Bar | determinate i indeterminate (marquee); povolený stav může být interaktivní (zastavení); mockup: popisky „paused", „download failed", „Connecting" pod pruhem | 47 |
| Progress Indicator | integrovaný v systémové liště, napříč stránkami, determinate / indeterminate; popisek Sentence caps s výpustkou | 65, 67-68 |
| Message Box | v CTP existuje, „v budoucnu může ale nemusí" být podporován; **žádná pravidla pro vzhled ani potvrzování** | 34 |
| Combo Box, Date Picker, Calendar, Tool Tip, Scroll Bar, Tab Control, Tree View, Data Grid | **nepodporovány** (Combo Box není ve stylu Metro; Scroll Bar a Tool Tip nevhodné pro dotyk) | 34 |
| Open / Save File Dialog | nepodporovány, „you will have to use isolated storage" | 34 |

- **Klávesnice** [s. 22-24]: otevírá se při fokusu a kryje spodní část obrazovky; aplikace má posunout obsah tak, aby text box a kurzor byly vidět; zavírá se klepnutím mimo; zvolit **input scope** pro správné rozložení. Rozložení v tabulce [s. 24]: Default, Text, Email Address, Phone Number (12 kláves), Web Address, Maps, Search, SMS Address. **Číselný vstup bez telefonního číselníku v seznamu není.** `[vlastní znalost]` V SDK pro WP8 existují scopy `Number` a `TelephoneNumber`.
- **Toast** (push) [s. 64]: překrytí aktuální obrazovky, „personally relevant and time critical", hlavně peer-to-peer, aplikace ho musí mít **ve výchozím stavu vypnutý** (opt-in). Je to cloudová push notifikace, ne vzor pro hlášky uvnitř aplikace.
- **Dlaždice (Tile)** [s. 63-64]: viz 2.11.
- Potvrzovací vzory: **v dokumentu nejsou**. Nejbližší: závažný omyl dotyku [s. 8], tón chybových zpráv [s. 66], u nadpisu chybové zprávy nebo dialogu je otazník povolen [s. 69].
- Pozn.: v CTP musí být Toggle Switch, ListBox, ListViewItem, TextBlock a Slider ručně nastylovány [s. 35, 37, 42-43, 45] - u WP8.1 Silverlight už neplatí `[vlastní znalost]`.

**Použití v aplikaci:** (a) přepínač Lyžování / GPS logger je volba ze dvou, dokument nabízí Toggle Switch (střídmě, s. 38) nebo dva Radio Buttony; nikoli Pivot [s. 58]; (d) Nastavení: Toggle Switch pro zapnuto / vypnuto, číselné vstupy Text Box s input scope, výběry ze seznamu mimo dokument (Combo Box nepodporován [s. 34], ListPicker z Toolkitu je mimo dokument); (e)-(f) potvrzení a chyby: dokument jen tón [s. 66]; export souboru: bez Save File Dialog, přes izolované úložiště [s. 34].

### 2.9 Zobrazení dat: velká čísla, dlaždice, grafy, ikony, mapy

- **Velká čísla a dlaždice se statistikami:** pravidla v dokumentu **nejsou**. Nejbližší vizuální vzor je dlaždice Start: velká ikona nebo číslo, malý popisek vlevo dole, počítadlo 37 × 37 v rohu [s. 32, 64]. Mřížka dlaždic z panoramy: 173 / 358 px, mezera 12 px [s. 51].
- **Grafy:** **není**.
- **Ikony:** ikona v ApplicationBar 48 × 48 px, bílá na průhledné, kruh dokreslí lišta [s. 60]; v ukázkách jsou ikony obvykle linkové a v obrysovém kruhu (prvky přehrávače [s. 30, 56], ikony v dvouřádkových položkách [s. 46]); tloušťka čáry a velikost mimo ApplicationBar nejsou specifikovány.
- **Mapa:** „content is the interface", fotky a mapy se nenaklánějí při stisku [s. 10-11]; vstup „Maps" jen jako rozložení klávesnice [s. 24]; ovládání vlastní mapy není v dokumentu.
- **Full-bleed obsah:** pozadí panoramy je obvykle full-bleed [s. 52]; full-screen stránka bez chrome s kruhovými tlačítky nad obsahem [s. 30]. Mockup: titulek a tři kruhová tlačítka přes spodní část fotky a tenký indikátor „loading…" úplně dole [s. 30].

**Použití v aplikaci:** (a) mapa jako „content is the interface" s ovládáním přes obsah (pan, pinch) a overlay tlačítky v kruzích (vzor s. 30); (c) elevation graf, časová osa a barevná trasa v dokumentu nejsou, řešit podle příručky WP8.1 / vlastního návrhu.

### 2.10 Pohyb, přechody, zpětná vazba, vnímaný výkon

- Okamžitá odezva: „UI elements should respond immediately to touch" [s. 11]; odezva **během** gesta, ne po něm [s. 11]; všechny akce s okamžitými a zjevnými důsledky [s. 11].
- Zpětná vazba dotyku: animace **„tilt"**; fotky a mapy se nenaklánějí; lze i pohybem a zvukem [s. 11]. Tlačítko: stav stisknuto vizuálně invertuje [s. 36].
- Dlouhé operace: dát vědět progress barem, ukazovat obsah postupně; **progress bar jen když je třeba, message notification až jako poslední možnost** [s. 12].
- Pohyb v panoramě: paralaxní rychlosti vrstev, sekce stejnou rychlostí jako prst, odjíždění titulků, zacyklení [s. 49, 52-55]; nepoužívat drop-shadow na dynamických prvcích [s. 53].
- Výkon: max. 4 sekce panoramy [s. 54]; velikost obrázku pozadí kvůli výkonu a načítání [s. 52]; lokální obrázky Tile kvůli výkonu a baterii [s. 63]; ListBox ne ve ScrollVieweru [s. 31]; vlastní barvy ApplicationBar mohou zkazit animace menu [s. 60].
- Doby trvání, křivky, přechody stránek (page transitions): **není**.

**Použití v aplikaci:** (a) po klepnutí na Pauzu okamžitá vizuální změna stavu (hned, ne po ukončení výpočtu) [s. 11]; (c) pan na časové ose reaguje během tažení [s. 11]; žádný tilt na mapě [s. 11].

### 2.11 Systém: systémová lišta, zamčení, dlaždice, orientace, splash, full-screen

- **Systémová lišta:** pruh se systémovými stavy, místo je v aplikační ploše vyhrazené; uživatel se jí může dotknout [s. 59]. Progress indicator je součástí lišty [s. 65]. `FullScreen` ji skryje (spolu s ApplicationBar) [s. 30, 59].
- **Zámek:** krátký stisk tlačítka Power vypne displej a zamkne telefon [s. 21]; **hlasitostní tlačítka fungují i při zamčeném telefonu a nelze je přepsat** [s. 21]. Chování aplikace při zamčení, běh na pozadí, GPS na pozadí, lock screen: **není v dokumentu**.
- **Tile** [s. 63-64]: jedna dlaždice na aplikaci, připíná jen uživatel (aplikace nepozná, zda je připnutá); dynamické vlastnosti: obrázek pozadí, počítadlo (badge), titulek; obrázky JPG nebo PNG; **173 × 173 px, notifikační počítadlo 37 × 37, 12 × 12 v rohu**; vrstvy: obrázek pozadí a dynamická textová vrstva s popiskem; všechny potřebné obrázky mít v balíčku (výkon a baterie); titulek panoramy = název Tile [s. 53]. Live Tile s vlastním obsahem kromě počítadla: **není**. `[vlastní znalost]` WP8 přidal šablony Flip / Iconic / Cycle ve více velikostech.
- **Orientace** [s. 27-28]: portrait, landscape left, landscape right; v landscape se liší umístění ApplicationBar a systémové lišty; aplikace musí podporovat více orientací (`SupportedOrientations`), orientaci nelze nastavit programově, jen omezit podporované.
- **Full-screen s overlay ovládáním:** viz 2.9, [s. 30].
- **Splash screen:** **není**.
- Senzory [s. 25-26]: akcelerometr jako 3D senzor sil v osách X, Y, Z; v CTP bez API pro kalibraci; vyšší přesnost vyžaduje kalibrovaná data. Gyroskop, vzorkovací frekvence, běh na pozadí: **není**. GPS je jen zmíněno jako součást hardwaru [s. 6].

**Použití v aplikaci:** (a) Záznam jako full-screen stránka s vlastním ovládáním [s. 30]; (a) při zamčeném telefonu dokument nic neradí, hlasitostní tlačítka nelze využít k ovládání (nelze přepsat) [s. 20-21]; Tile: titulek shodný s názvem aplikace [s. 53].

### 2.12 Hlas a mikrotexty

- **Hlas** „authentic, clear, and reflective of the language used by the audience"; **tón** přátelský, odlehčený, empatický; nikdy rozzlobený nebo mechanický; představit si kamaráda, který pomáhá s telefonem [s. 66].
- **Chyby:** nenabízet strojový výpis typu „Error Code: 4560363"; vysvětlit problém lidsky a pomoci ho opravit; příklad: chybí údaj, napsat, co zadat a že to pustí dál [s. 66].
- Příklady přepisu: „sync your phone" místo „Synchronize the phone device" [s. 66].
- Tlačítka: max. dvě slova, sloveso, malými písmeny [s. 36, 67]. Popisky bez dvojtečky, výpustka jen v progress popiscích [s. 68]. Jedna mezera po větě [s. 69].
- Prázdné stavy, potvrzení, české formulace, jednotky: **není v dokumentu**.

**Použití v aplikaci:** (f) chybové zprávy přátelsky a s návodem (např. ztráta signálu GPS), bez technických kódů [s. 66]; tlačítka potvrzení z jednoho slovesa [s. 36].

### 2.13 Výslovná „nedělat" a antivzory

| Pravidlo | Strana |
|---|---|
| gesta nepoužívat jako zkratku k úkolu, ani jinak, než jsou míněna | 10 |
| cíl menší než 7 mm; cíl menší než viditelný prvek; mezera mezi malými cíli ≤ 2 mm | 8-9 |
| přepisovat hardwarová tlačítka (Back, Start, Search, Camera, Volume, Power) | 20-21 |
| Back jako backspace při psaní | 21 |
| ListBox s velkým obsahem uvnitř ScrollVieweru | 31 |
| Scroll Bar a Tool Tip v dotykovém UI | 34 |
| Toggle Switch ve větším počtu („střídmě") | 38 |
| indeterminate stav u Check Boxu a Radio Buttonu | 39-40 |
| mnoho odkazů blízko sebe; odkaz na „More details…" | 41 |
| tlačítko s více než dvěma slovy (text má být stručný, typicky sloveso) | 36 |
| titulek stránky jako klikací prvek; titulek, který se posouvá | 48 |
| animovat titulek panoramy nebo měnit jeho velikost; drop-shadow na dynamických prvcích | 53 |
| více než čtyři sekce panoramy | 54 |
| pivot přebírající horizontální pan a flick; pivot pro task flow; pivot na nepodobná data | 58 |
| vlastní barvy ApplicationBar bez vážného důvodu; všechna čtyři místa ApplicationBar bez potřeby; text menu delší než 14-20 znaků | 60 |
| kontextové menu jako jediná cesta k úkolu; více než 5 položek | 61 |
| progress bar „bez potřeby"; message notification jako první volba | 12 |
| bílé pozadí všude (OLED, baterie) | 32 |
| barvy nastavené bez kontroly v obou motivech | 32 |
| toast zapnutý ve výchozím stavu | 64 |
| rozzlobený nebo mechanický tón; „Error Code: 4560363" | 66 |
| dvojtečka za popiskem; výpustka v nadpisech a tlačítkách; tečka za volbou check boxu; otázky jako popisky | 68-69 |

### 2.14 Další věci důležité pro záznam / venkovní / dashboard aplikaci

- Filozofie Metro: typografie, která „echoes the visual language of airport and metro system signage", srozumitelnost vede k používání [s. 5]. To podporuje velké čitelné číslo jako hlavní prvek.
- „All basic or common tasks should be completed using a single finger" [s. 10] - přímo platí pro jednoruční ovládání.
- Tap zastaví pohybující se obsah [s. 14] - při pohybu mapy je tap „brzda", ne akce.
- Nejistý výkon: vše „lag" zhoršuje UX [s. 11]; doporučení používat standardní ovládací prvky [s. 7].
- Soubory: místo dialogů Open / Save File použít izolované úložiště [s. 34] (export GPX / XML).
- Tvůrci mohou dokument porušit „where application requirements vary" [s. 5]; hry mají vlastní velikosti cílů [s. 7] - analogicky lze obhájit větší ovládací prvky pro lyžaře (moje úvaha).

## 3. Co by nás mohlo svést špatným směrem

1. **Čísla 34 / 26 / 8 px pro dotyk jsou nepoužitelná.** Odpovídají 96 dpi, ne skutečnému displeji [s. 8]. Na Lumia 1020 je 9 mm asi 74 DIP, 7 mm asi 57 DIP, 2 mm asi 16 DIP (tabulka v 2.1). Ovládací prvky z mockupů (tlačítko asi 49 px, text box asi 47 px) mají na 1020 jen asi 6 mm.
2. **9 mm je pro holý prst, ne pro rukavici.** Dokument o rukavicích, zimě, slunci, spěchu ani jedné ruce na svahu nic neříká. Pro Pauzu / Ukončit a hlavní údaje je rozumné jít výrazně přes 9 mm; asi 12-15 mm (asi 100-120 DIP) `[vlastní doporučení, ne z dokumentu]`.
3. **Panorama a Pivot proti 3D mapě.** Pivot musí zachovat horizontální pan a flick [s. 58], panorama se posouvá horizontálně [s. 54]; mapa polyká dotyky. Dokument tento konflikt neřeší. Mapa se záznamem tedy nesmí být uvnitř panoramy / pivotu, ale na samostatné stránce [vlastní doporučení; v souladu s plánem v `UI-PLAN.md`].
4. **Titulková oblast zabírá asi 25 % výšky** `[měřeno]` a dokument chce rezervovat místo pro titulek na všech stránkách [s. 48]. Na Záznamu je to plýtvání; dokument ale sám počítá s full-screen režimem bez chrome [s. 30].
5. **Příliš tenké písmo.** Titulky panoramy jsou Segoe UI Light 140 pt, seznamy Semilight 24 pt [s. 51]. Při odlesku na sjezdovce a z dálky na ruce je tenké písmo hůř čitelné; pro okamžitou rychlost zvolit tučnější řez `[vlastní doporučení]`.
6. **Všechno malými písmeny.** Dokument chce malá písmena u titulků, tlačítek a položek seznamu [s. 67]; uživatelské názvy a vlastní jména (střediska, sjezdovky) je vhodné nechat v původním tvaru (dokument sám dává výjimku pro vlastní jména ve Sentence caps). Pravidla jsou pro angličtinu; čeština s diakritikou v dokumentu není.
7. **Kontextové menu na podržení v rukavicích.** Tap and hold [s. 19, 61] je pro zmrzlé ruce nepohodlný; navíc „context menu should not be the only way" [s. 61] - dát druhou cestu (menu v Detailu, tlačítka v ApplicationBar).
8. **ApplicationBar není ideální místo pro Ukončit.** Ikony 48 × 48 px s kruhem [s. 60] jsou malé; lišta je na spodním okraji, kde je cíl „difficult to hit" [s. 8] a omyl je závažný [s. 8]. Na Záznamu raději velká tlačítka nad mapou a potvrzení nebo držení.
9. **Průhlednost ApplicationBar:** při 1 se zmenší stránka [s. 60], tj. mapa by se přeskládala; při < 1 překrývá UI [s. 60]. U full-bleed mapy volit 0 nebo 0,5, nebo lištu schovat.
10. **Zastaralé kontroly:** dokument říká, že Message Box, Combo Box, Date Picker, Tool Tip, Panorama a Pivot v CTP nejsou nebo nejsou podporovány [s. 33-34, 49, 57]. Ve WP8.1 Silverlight a v Silverlight Toolkitu jsou `[vlastní znalost]`: `MessageBox`, `CustomMessageBox`, `ListPicker`, `DatePicker`, `ContextMenu`, `ToggleSwitch`, `LongListSelector` s jump listem; Panorama a Pivot jsou hotové prvky. Dokument tedy o nich nic nenapovídá.
11. **„Gesture extensibility is not supported"** [s. 19] a „hardware buttons may not be overridden" [s. 20] jsou zastaralé `[vlastní znalost]`: v Toolkitu je `GestureService` a události Manipulation; Back lze na stránce zachytit (např. zavřít overlay), nikoli ale obecně zablokovat ukončení.
12. **Pět akcentních barev** [s. 32] je zastaralé: WP8 nabízí 20 `[vlastní znalost]`. Aplikace by neměla spoléhat na konkrétní akcent (kontrast k mapě, barvy sjezd / výjezd).
13. **Pivot pro přepínač režimu.** Dokument: pivot není na task flow [s. 58]; přepínač Lyžování / GPS logger je volba ze dvou, patří do Toggle Switch / Radio Button, ne do Pivotu.
14. **Toast notifikace** [s. 64] jsou cloudové push zprávy, ne vzor pro hlášky v aplikaci; „progress bar jen když je třeba, message notification až jako poslední" [s. 12] se týká dlouhých operací, ne ztráty GPS signálu na svahu - tam je potřeba trvalý, nepřehlédnutelný indikátor (dokument to nepokrývá).
15. **Akcelerometr / gyroskop / GPS 1 Hz / běh při zamčeném telefonu:** dokument je pro tuto aplikaci mlčící; akcelerometr jen jako obecný senzor bez vzorkovací frekvence [s. 25-26].
16. **Světlý vs. tmavý motiv:** dokument kvůli baterii OLED varuje před bílým pozadím [s. 32], pro venkovní čitelnost na slunci může být světlý motiv výhodnější; kompromis je třeba rozhodnout v aplikaci. Lumia 1020 má AMOLED displej `[vlastní znalost]`.
17. **Poměr viditelný / cíl:** dokument chce, aby viditelný prvek byl 60-100 % cíle [s. 8]. Pro tlačítka na mapě se vyplatí cíl o něco větší než viditelný tvar (např. viditelné kolečko 44-74 DIP, cíl 74 DIP a víc) a přitom neblokovat dotyky mapy v okolí.
18. **Hold a double tap bez časových hodnot:** double tap = přepínání zoomu [s. 15]; 3D mapa má vlastní chování gest a s tímto pravidlem nemusí být slučitelná (nepokryto).

## 4. Rychlé vyhledávání: téma -> strany

| Téma | PDF strany |
|---|---|
| Cíle dotyku, mm, mezery, výjimky | 8-9, 7 |
| Přepočet mm -> px (poznámka dokumentu) | 8 |
| Gesta (tap, double tap, pan, flick, pinch, hold) | 13-19 |
| Princip „content is the interface", jedna ruka | 10 |
| Dotyková odezva, tilt, okamžitost | 11 |
| Dlouhé operace, progress | 12, 47, 65 |
| Tlačítka hardwaru (Back, Power, Volume) | 20-21 |
| Klávesnice a input scope | 22-24 |
| Akcelerometr | 25-26 |
| Orientace | 27-28 |
| Frame / page / content, hierarchie | 28-29 |
| Full-screen, skrytí chrome | 30, 59 |
| Scroll Viewer, indikátor posunu | 31 |
| Motiv, akcenty, světlý / tmavý | 31-32 |
| Seznam podporovaných / nepodporovaných ovládacích prvků | 33-35 |
| Push Button | 36 |
| Toggle Switch | 37-38 |
| Check Box, Radio Button | 38-40 |
| Hyperlink | 41 |
| Slider | 42 |
| Text Block, Text Box | 43-44 |
| List Box, List View Item, více cílů | 45-47 |
| Progress Bar | 47 |
| Titulek stránky | 29, 44, 48 |
| Panorama (celkem) | 49-56 |
| Panorama: rozměry, písma, mezery | 51 |
| Panorama: pozadí | 52-53 |
| Panorama: sekce a jejich titulky, miniatury | 54-55 |
| Pivot | 57-58 |
| Systémová lišta | 59 |
| ApplicationBar | 59-60 |
| Kontextové menu | 61 |
| Notifikace, Tile, Toast | 62-65 |
| Tile rozměry | 64 |
| Progress Indicator | 65 |
| Hlas a tón, chybové texty | 66 |
| Velká / malá písmena | 67 |
| Interpunkce | 68-69 |
| Princip Metro, výjimky z pravidel | 5, 7 |

## 5. Co dokument nepokrývá

- Ovládání 3D mapy a konflikty gest mapa vs. Panorama / Pivot (jen nepřímo: s. 54, 58).
- Zimní a venkovní provoz: rukavice, odlesk, zima, jedna ruka, dosah palce; dotyk jen pro holý prst.
- Velká čísla a dashboard; dlaždice se statistikami (jen dlaždice Start); formátování čísel a jednotek; grafy; výškový profil; časový posuvník; barevná trasa.
- Barvy stavů (úspěch / chyba / varování), poměry kontrastu, přístupnost.
- Potvrzovací dialogy, undo, ochrana před omylem, rozložení MessageBoxu, hlášky uvnitř aplikace (toast jen jako cloudová push zpráva).
- Prázdné stavy, načítání seznamů (kostry), jump list, seskupení (jen malá písmena v názvu skupiny).
- ListPicker, combo box, date picker (nepodporováno); rozložení stránky nastavení; segmentový přepínač.
- Minimalizovaný režim ApplicationBar, výška ApplicationBar a systémové lišty, tlačítka s popiskem.
- Délka podržení, časování double tapu, doby animací, křivky, přechody stránek.
- Splash screen, lock screen, běh na pozadí, GPS na pozadí, Live Tile s vlastním obsahem, velikosti Tile ve WP8.
- Gyroskop, kompas, vzorkovací frekvence senzorů.
- Hub (WP8.1 WinRT), Action Center, Cortana.
- Lokalizace a pravidla pro češtinu.
- Rozměry běžných ovládacích prvků v px (výška tlačítka, text boxu, check boxu) a okraje obsahu (jen měřeno z mockupů).
- Prohlížeč středisek (vyhledávání, filtr): jen Pivot pro filtrování [s. 57] a obecné seznamy.
