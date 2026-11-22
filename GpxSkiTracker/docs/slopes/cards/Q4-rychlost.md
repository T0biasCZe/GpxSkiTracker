# Q4. Rychlost, maximální rychlost, průměrná rychlost

Všechny číselné hodnoty jsou **orientačně zaznamenané hodnoty (ověřit na vlastních datech)**.

## 1. Problém a vstupy

Vstup: Doppler rychlost z GPS čipu (`Location.getSpeed`, m/s; záporné/nedostupné = chybí), poloha, výška, čas. Cíl: rychlost pro klasifikaci (Q1), max rychlost jízdy a dne, průměrná rychlost jízdy.

Základní volba: **spoléhají na Doppler rychlost čipu**, ne na rozdíl poloh. Rozdíl poloh se použije jen jako záloha, když Doppler chybí.

## 2. Postup

### 2.1 Fúze na "3D rychlost" (ve filtru, před úseky)
Pro každý přijatý bod:
```
dt   = |t - t_předchozího_čistého|
vv   = |alt - alt_předchozího| / dt                        (vertikální rychlost, m/s)
vh   = Doppler rychlost bodu; pokud chybí: vzdálenost(bod, předchozí) / dt
buffer B = posledních <= 4 hodnot vv   (jen když dt <= 120 s)
```
Vynulování bufferu B (obrana před přenosem staré vertikální rychlosti přes zastavení):
```
dt > 20 s                                           -> B.clear
předchozí rychlost > 8 m/s a
    sqrt(vv^2 + v_Doppler^2) < předchozí_rychlost/3 -> B.clear   (prudký pokles)
předchozí rychlost > 8 m/s a v_Doppler < 1 a vv < 1  -> B.clear
předchozí rychlost <= 8 m/s a v_Doppler < 1          -> B.clear
```
Rychlost, která jde dál:
```
|B| >= 2:         v = sqrt(vh^2 + mean(B)^2)
|B| == 1 a v_Doppler < 3,5 a vv < 1,5*v_Doppler a mean(B) < 1,5*v_Doppler:  v = sqrt(vh^2 + mean(B)^2)
jinak:            v = původní Doppler rychlost
```
Je to tedy **3D rychlost** (horizontální složka + průměr posledních vertikálních složek). Na prudkých sjezdech je o pár procent vyšší než čistě horizontální.

### 2.2 Max rychlost jízdy
Průběžně se sleduje maximum `v` přes body úseku (a bod, kde nastalo). Ochrana proti špičkám je nepřímá:
1. brány kvality a testy skoku (Q3) a Doppler zdroj (žádná špička z rozdílu poloh);
2. statistiky rychlosti se připočítávají **s odkladem**: v "dobrém běhu" přesnosti se body odkládají, dokud se bod nevzdálí o >= 100 m od prvního dobrého bodu běhu; špatný bod odložené body zahodí;
3. platnost jízdy a ořez (body mimo ořez do statistik nepatří).
Žádné okno ani medián přes max rychlost jsem nenašel; max je prostý `max` přes platné body.

Max rychlost dne = maximum přes platné **sjezdy**; lanovky se nepočítají.

### 2.3 Průměrná rychlost jízdy
Průměr vážený vzdáleností, jen přes body s rychlostí >= 1 m/s v době, kdy je ve "dobrém běhu":
```
w_i  = vzdálenost(i-1, i) / 2
v_prům = sum(v_i * w_i) / sum(w_i)           pro v_i >= 1 m/s
```
Je to tedy "průměrná rychlost pohybu", bez stání. Celková rychlost (vzdálenost / čas) se zjevně dá dopočítat z vzdálenosti a trvání, ale samostatná hodnota se v kódu nepočítá. Uživatelské rozhraní u jízdy ukazuje tuto vážený průměr.

### 2.4 Rychlost při klasifikaci
Pro Q1 se používá rychlost z okna 10 bodů (průměr, podíl bodů v pásmu rychlostí). Při aktuální "3D rychlosti" je rychlost lanovky typicky 1,5 až 8,5 m/s.

## 3. Parametry

| Parametr | Orientačně zaznamenaná hodnota (ověřit na vlastních datech) | Jednotka |
|---|---|---|
| Buffer vertikálních rychlostí | 4 | vzorky |
| Platný rozestup vzorků do bufferu | <= 120 | s |
| Vymazání bufferu při mezeře | > 20 | s |
| Prahy "prudký pokles rychlosti" | 8 m/s a pokles pod třetinu | - |
| Minimální rychlost pro průměr | 1,0 | m/s |
| Odklad statistik | 100 | m |

## 4. Okrajové případy a slabá místa

- Max rychlost bez dalšího vyhlazení je závislá na kvalitě Doppleru čipu; špičky zachytí hlavně brány a odklad.
- 3D rychlost mírně nadhodnocuje horizontální rychlost na strmých úsecích; je to záměr (maximum odpovídá "rychlosti po svahu").
- Chybějící Doppler (rychlost < 0) se nahrazuje rychlostí z polohy, takže tyto body mohou být zašuměné.

## 5. Co z toho nepůjde na Lumii 1020

- Pokud `GeoCoordinate.Speed` na WP8.1 není Doppler (u starších čipů často rozdíl poloh), bude max rychlost více zašuměná: potom nutné okno/medián přes 3 až 5 bodů a odmítnutí bodů s `hAcc` > ~30 m pro max rychlost.
- 1 Hz je pro tento postup v pořádku. Navíc máme akcelerometr: lze ho použít jako kontrolu "skutečně se pohybujeme" (rozptyl zrychlení).

## 6. Jistota

- 3D fúze rychlosti (vzorce a mazání bufferu): **vysoká**.
- Max rychlost bez okna, odklad 100 m: **vysoká**.
- Vážený průměr: **vysoká**.
- Přesné místo, kde se zobrazuje "celková" průměrná rychlost: **nenalezeno**.
