# Q3. Filtrování GPS bodů

Všechny číselné hodnoty jsou **orientačně zaznamenané hodnoty (ověřit na vlastních datech)**.

## 1. Problém a vstupy

Vstup: proud Android `Location` bodů z poskytovatele "gps" (čas, poloha, výška, hAcc, vAcc, Doppler rychlost, azimut). Cíl: z nich udělat "čistý" proud pro úseky (Q1), bez skoků (stromy, budovy, studený start) a bez vymýšlení dat.

Důležité rozhodnutí designu: **nic se nevyhlazuje a nic se neinterpoluje**. Špatné body se buď přijmou, nebo se zahodí/odloží; poloha přijatého bodu se nemění. Jediná změna hodnoty je rychlost (viz Q4).

## 2. Postup v pořadí zpracování

### 2.1 V záznamové službě (před filtrem)
1. Bod bez známé přesnosti (`hAcc < 0`) se zahodí.
2. Bod starší než poslední přijatý (nesprávné pořadí) se zahodí.
3. Bod s NaN rychlostí se zahodí (zdroj GPS).
4. Bod z jiného kalendářního dne než začátek záznamu se při startu ignoruje; při přechodu přes půlnoc během záznamu se záznam **automaticky pozastaví**.
5. Po uživatelské pauze: pokud je mezera mezi posledním bodem před pauzou a prvním po ní >= 30 s, vloží se "ignorovací" přepis (úsek, který se nemá počítat), čímž se vzniklá díra nepočítá jako pohyb.

### 2.2 Filtr se třemi stavy

```
        start / po pauze / po resetu
                |
          +-----v------+   >=5 dobrých řetězených bodů
          | SETTLING   |   a vzdálenost prvního a posledního >= 40 m
          +-----+------+--------------------------------------+
                                                              v
   +-----------------------+   dobrý bod       +--------------------+
   | RECOVERING_INACCURATE |<-- špatný bod ----|  TRACKING          |
   +-----------+-----------+   (neprojde test) +---------+----------+
               | >=5 dobrých řetězených bodů a >=40 m           ^
               +------------------------------------------------+
```
Nepovolený přechod se zablokuje a zaloguje.

- **Dobrý bod** (`m4595a`): `hAcc <= 60 m` a `vAcc <= 60 m` a rychlost je známá; a navíc (pokud je předchozí bod) projde **testem věrohodnosti** vůči předchozímu surovému bodu ("volná" varianta, viz Q2 bod 4): vertikální rychlost <= 48 m/s, vertikální rychlost <= 5x horizontální rychlost, stojící bod nesmí mít vertikální rychlost > 2 m/s, zrychlení výšky < 6 (nahoru) / 12 (dolů) m/s^2.
- **SETTLING:** body se jen sbírají do bufferu. Zpětným průchodem od nejnovějšího se hledá řetěz po sobě jdoucích dobrých bodů, každý musí projít testem proti sousedovi a časové rozpětí řetězu se omezuje na 40 s mezi nejstarším a nejnovějším při přísném režimu. Až když je v řetězu >= 5 bodů a vzdálenost první-poslední >= 40 m, přejde se do TRACKING a buffer se zpětně přehraje (viz "retroaktivní doplnění").
- **TRACKING:** každý nový bod: dobrý (viz výše) -> přijat a poslán dál; špatný -> přepne se do RECOVERING a bod se odloží.
- **RECOVERING:** body se ukládají do druhého bufferu; po splnění téhož kritéria (>= 5 dobrých, >= 40 m) se vrací do TRACKING a odložené body se přehrají.

### 2.3 Retroaktivní doplnění ("fill")
Při návratu do TRACKING se odložené body prochází: bod je zařazen (zpětně) jen pokud **leží blízko polohy interpolované mezi sousedními přijatými body**:
```
A = poslední přijatý bod před P (v čase), B = první přijatý po P
odhad polohy P = A posunutý ve směru A->B o vzdálenost rychlost(A,B) * (t_P - t_A)
chyba = vzdálenost(P, odhad)
platí: chyba <= 0,25 * vzdálenost(A,B)   a   min(vzdálenost(P,A), vzdálenost(P,B)) <= 0,6 * vzdálenost(A,B)
a  výška P leží v [min(A,B) - 0,15*|ΔA,B|, max(A,B) + 0,15*|ΔA,B|]
a  P projde přísným testem věrohodnosti vůči A i B (22 m/s; 3x; 4/8 m/s^2)
```
Tj. neinterpoluje se nové body, jen se dodatečně přijmou ty původně odložené, které leží na přímce mezi dobrými sousedy (tj. skutečně se po ní pohybovaly).

### 2.4 Úprava rychlosti a odeslání bodu
Každý přijatý bod se ještě převede: viz Q4 (3D rychlost). Bod se **nevysílá**, pokud je od posledně vyslaného bodu rozdíl rychlosti < 1 m/s, uplynulo < 60 s a vzdálenost < `distanceFilter` (nastaveno na 0, takže prakticky vždy vyslán).

### 2.5 V procesoru úseků
- bod stejný jako poslední (stejný čas, souřadnice na 1e-6 stupně, přesnost, rychlost...) se zahodí; bod s časem dřívějším než poslední se zahodí;
- body s dobrou přesností (hAcc <= 60, vAcc <= 60, rychlost >= 0) zahajují "dobrý běh": statistiky (průměrná/max rychlost) se začnou počítat až po **vzdálení o >= 100 m** od prvního dobrého bodu běhu; pokud během toho přijde špatný bod, čekající body se zahodí (obrana proti rychlostním špičkám při opětovném zachycení GPS);
- vzdálenosti mezi body < 1 m se do délky nesčítají (šum při stání).

## 3. Parametry

| Parametr | Orientačně zaznamenaná hodnota (ověřit na vlastních datech) | Jednotka |
|---|---|---|
| Max hAcc / vAcc pro "dobrý" bod | 60 / 60 | m |
| Počet dobrých bodů pro přechod | 5 | ks |
| Min. rozpětí pro přechod | 40 | m |
| Max vertikální rychlost (přísně / volně) | 22 / 48 | m/s |
| Poměr vertikální/horizontální rychlost (přísně / volně) | 3 / 5 | - |
| Zrychlení výšky nahoru (přísně / volně) | 4 / 6 | m/s^2 |
| Zrychlení výšky dolů (přísně / volně) | 8 / 12 | m/s^2 |
| Tolerance interpolace polohy | 0,25 | z délky A-B |
| Pásmo výšky při doplnění | 0,15 | z rozdílu výšek |
| Odložení statistik po dobrém běhu | 100 | m |
| Mezera pro "ignorovací" přepis po pauze | 30 | s |

## 4. Okrajové případy a slabá místa

- Prahy přesnosti 60 m jsou velkorysé; spolehlivost drží především testy mezi sousedy a minimální rozpětí 40 m (zabrání tomu, aby se po chladném startu věřilo shluku bodů na místě).
- GPS "dálkový požadavek 10 m" (Q7) filtruje body ve stání už na úrovni systému.
- Odlehlé hodnoty ve výšce >100 m od posledního čistého bodu měly být testovány (v kódu je podmínka, ale po dekompilaci je podle všeho vždy splněná): **nejisté**.
- Polohy se nikdy nevyhlazují: zubatá trajektorie zůstane; vzdálenost se tím mírně nadhodnocuje (viz Q5).

## 5. Co z toho nepůjde na Lumii 1020

- Android zná `hAcc/vAcc/speed` samostatně; WP8.1 `GeoCoordinate` má `HorizontalAccuracy`, `VerticalAccuracy`, `Speed`, `Course`. Měli bychom je dostat; ověřit, zda `Speed` je nenulová (NaN).
- GPS 1 Hz s plným tokem bodů je pro nás výhoda (Slopes dostává méně bodů díky 10 m filtru).
- Test věrohodnosti lze implementovat beze změny (jen výška, čas, rychlost).
- Z 50 Hz akcelerometru lze dodat nezávislý příznak "stojí/jede" pro testy "stojící bod nesmí skákat".

## 6. Jistota

- Stavový automat (Settling/Tracking/Recovering), kritéria 5 bodů a 40 m, testy skoku: **vysoká**.
- Doplnění odložených bodů přes interpolaci: **střední až vysoká**.
- Přesné řazení pravidel v řetězení (`m4596b`): **střední** (část podmínky se v dekompilátu ztratila).
