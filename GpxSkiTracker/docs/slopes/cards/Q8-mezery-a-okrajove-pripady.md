# Q8. Mezery v datech a okrajové případy (sporty, pomalé dny, restart)

Všechny číselné hodnoty jsou **orientačně zaznamenané hodnoty (ověřit na vlastních datech)**.

## 1. Problém a vstupy

Reálná data mají díry (tunel, les, restart telefonu, pauza), velmi pomalé jezdce, jiné sporty a jiná vozidla (snowcat). Karta shrnuje, jak s tím Slopes počítá.

## 2. Postup a pravidla

### 2.1 Díry a mezery v čase
| Situace | Zacházení |
|---|---|
| mezera >= 1200 s (20 min) mezi body | běžící úsek se ukončí na bodě před mezerou; slučování přes takovou mezeru je zakázáno |
| mezera >= 60 s uvnitř sjezdu následovaná pomalým pohybem (průměr < 1,8 m/s) | konec sjezdu se zpětně přesune před mezeru (GPS ticho dole u stanice) |
| mezera >= 60 s před lanovkou/dole | ořez začátku/konce lanovky (Q1 2.5) |
| mezera po uživatelské pauze >= 30 s | vloží se "ignorovací" přepis (úsek se nezapočítá) |
| špatná přesnost (stromy) | filtr přejde do stavu "recovering", body odloží a později doplní jen ty, co leží na přímce mezi dobrými sousedy (Q3) |
| restart telefonu / zabití aplikace | obnova ze zálohy + log (Q7), mezera > 20 min dělí úsek |
| tunel, kabinka bez GPS | dvě části úseku se potkají přes mezeru; platí pravidla slučování (přerušený úsek se spojí, pokud je mezera < 1200 s a typ/směr/výška odpovídají) |

### 2.2 Krátké a pomalé jízdy
- minimální délka platné jízdy: přímá vzdálenost >= 100 m, pokles > 0; "short shallow" (pokles < 20 m a vzdálenost < 200 m) je zahozeno; "slow short shallow" (ukončená, pokles < 30 m, vzdálenost < 150 m, průměr < 5 m/s) zahozeno;
- aby jízda byla uznána, musí platit alespoň jedno z: max rychlost > 6 m/s, průměrná > 3 m/s, pokles > 50 m. Začátečníci jedoucí pomalu s malým klesáním tedy nemusí projít; delší jízda s poklesem > 50 m projde i při nízké rychlosti;
- výsledná doba úseku musí být > 20 s;
- úsek s mezerou první-poslední <= 1 s je neplatný.

### 2.3 Typy sportů a vybavení
V datech jsou sporty: downhill (lyže/snowboard), backcountry (skialp), běžky (XC), snowcat, sněžnice, psí spřežení, cyklistika (downhill, cyklo), jiné. Vybavení (lyže, snowboard, splitboard, telemark, monoski, sitski, snowbike...) je jen **metadata**: v procesoru úseků se **nepoužívá**.
Chování podle **sportu**:
| Sport | Rozdíl oproti výchozímu |
|---|---|
| downhill | výchozí prahy; navíc odříznutí jízdy autem na konci |
| backcountry | cluster 20 m / 8 uzlů (místo 30 / 3); lanovka: stoupání > 5 m/min, práh 0,7, 40 s; stoupání: 2 m/min, práh 0,55, 50 s, bez bran; slučovací pravidla pro propad lanovky a stoupání (až 180 stupňů azimutu); "ascent" se počítá i pro lanovku |
| snowcat | nemá detektor pěšího stoupání; místo něj vlastní detektor snowcatu; dobu ve snowcatu bere jako "LIFT"; ořez jízdy dolů končí na dwellu v nakládací zóně, ořez "GPS ticha"; sloučení "duchů" před první jízdou |
| XC, sněžnice, psí spřežení, kolo, jiné | výchozí (downhill) větev: **žádné vlastní prahy** (v kódu nenalezeny) |
Rozdíl lanovka vs. snowcat: lanovky se v DB odvozují z mapy (rychlost 1,5 až 8,5 m/s, přímý směr); snowcat nemá DB lanovek, rozpoznává se jinak (karta ho nečetla).

### 2.4 Překlasifikace po záznamu
Aplikace obsahuje úlohy pro hromadné překlasifikování "hike" úseků a "snowcat" dnů a pro opětovné filtrování celé aktivity ze zálohovaných surových bodů. Ruční zásahy (změna typu, rozdělení, smazání) se ukládají jako "override" a při dalším přepočtu mají přednost (ruční úsek se do automatiky nezačleňuje).

## 3. Parametry

| Parametr | Orientačně zaznamenaná hodnota (ověřit na vlastních datech) | Jednotka |
|---|---|---|
| Mezera dělící úsek | 1200 | s |
| Mezera tichého GPS při koncovém ořezu | 60 | s |
| Min. trvání | > 20 | s |
| Min. vzdálenost sjezdu | 100 | m |
| Min. pokles pro uznání pomalé jízdy | > 50 | m |

## 4. Slabá místa

- Hrubé prahy "6 m/s, 3 m/s, 50 m" mohou nesprávně zahodit extrémně pomalou nebo ploché jízdu (začátečníci, plošiny); opačně pomalý přesun s poklesem > 50 m se může stát "jízdou".
- Sporty bez vlastní větve (XC, kolo) se mohou chovat nesprávně.
- Rozlišení snowboard vs. lyže chybí úmyslně: logika je nezávislá na vybavení.

## 5. Co z toho nepůjde na Lumii 1020

- Pokud nahráváme lyžaře a snowboardisty, nic se neztrácí (vybavení neřeší ani Slopes).
- Backcountry/snowcat větve pro naše potřeby nejsou nutné.
- Restart telefonu: stejné řešení z logu; využít 50 Hz akcelerometr jako kontrolu při mezerách (pohyb vs. stání).

## 6. Jistota

- Mezery a limity platnosti: **vysoká**.
- Rozdíly podle sportu: **vysoká** u parametrů, **nízká** u snowcatu (nečteno).
- Že vybavení neovlivňuje výpočet: **střední až vysoká** (nenalezeno použití v procesoru).
