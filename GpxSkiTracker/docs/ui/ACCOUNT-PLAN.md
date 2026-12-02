# Účet Slopes v UI: plán (2026-11-30)

Jen účty s e-mailem a heslem. Google a Apple přihlášení nepodporujeme. Pro účty bez hesla je cesta „zapomenuté heslo“ (API viz `docs\slopes\cards\Q11-ucet-synchronizace-sdileni.md`).

## 1. Kde to v aplikaci bude

Doporučuju **kartu nahoře v Nastavení, která otevře vlastní stránku `AccountPage`**. Samostatnou záložku ve spodní liště nedoporučuju: účet se nastaví jednou a pak běží sám, místo v liště by zbytečně zabíral.

```
Nastavení
┌──────────────────────────────────┐
│ [S]  Účet Slopes              >  │   odhlášený: „přihlásit se · stáhne jízdy ze Slopes“
│      jan@mail.cz · sync 12:30    │   přihlášený: jméno, e-mail, poslední synchronizace
└──────────────────────────────────┘
ZOBRAZENÍ ...
```

Účet se ukazuje i tam, kde se používá:
- **Deník:** u dnů ze Slopes malý štítek „Slopes“. Když je uživatel přihlášený, má v hlavičce tlačítko „synchronizovat“ a během synchronizace pruh s průběhem.
- **Dokončení záznamu (později, krok C a D):** přepínač „nahrát do Slopes“ a výběr stavu sněhu.

## 2. Stránka `AccountPage`

### 2.1 Odhlášený: přihlášení po krocích

```
1. e-mail                     2a. má heslo                  2b. účet bez hesla (Google/Apple)
┌──────────────────────┐      ┌──────────────────────┐      ┌──────────────────────────────┐
│ E-mail               │      │ jan@mail.cz          │      │ Tento účet se přihlašuje přes │
│ [jan@mail.cz      ]  │      │ Heslo                │      │ Google. Tady to nejde, ale    │
│                      │      │ [••••••••         ]  │      │ můžeš si nastavit heslo.      │
│ [ pokračovat ]       │      │ [ přihlásit ]        │      │ [ poslat e-mail pro heslo ]   │
│                      │      │ zapomenuté heslo     │      │ (u Google účtu to nemusí jít) │
└──────────────────────┘      └──────────────────────┘      └──────────────────────────────┘
```

- **Krok 1:** `account/emailCheck` rozhodne podle `haspw`, `hassiwg` a `hassiwa`, co se ukáže. Když účet neexistuje: „Účet s tímto e-mailem není. Založ si ho na my.getslopes.com.“ Registraci v aplikaci zatím neděláme.
- **Krok 2a:** `account/signin`. Token se uloží, heslo nikdy. Chyba 422 ukáže text ze serveru.

### 2.2 Zapomenuté heslo / nastavení hesla

```
┌──────────────────────────────────────┐
│ Poslali jsme e-mail na jan@mail.cz.  │
│ Otevři odkaz v e-mailu a zkopíruj    │
│ ho sem (celou adresu).               │
│ [https://my.getslopes.com/passw…  ]  │
│ Nové heslo  [••••••••]               │
│ Znovu       [••••••••]               │
│ [ nastavit heslo a přihlásit ]       │
└──────────────────────────────────────┘
```

- `account/forgot`, pak `account/resetPassword {email, password, password_confirmation, token}`. Token se vytáhne z vloženého odkazu. Uživatel může vložit celou adresu i jen token.
- Odkaz z e-mailu naše aplikace sama nezachytí. WP 8.1 neumí zaregistrovat adresu `https://my.getslopes.com/...`, proto se odkaz vkládá ručně.
- Po úspěchu se aplikace rovnou přihlásí.

### 2.3 Přihlášený

```
┌──────────────────────────────────────┐
│ (avatar) Jan Novák                   │
│          jan@mail.cz                 │
├──────────────────────────────────────┤
│ stahovat jízdy ze Slopes      [ on ] │  krok B
│ poslední synchronizace: dnes 12:30   │
│ staženo 42 dnů                       │
│ [ synchronizovat teď ]               │
├──────────────────────────────────────┤
│ nahrávat jízdy do Slopes     [ off ] │  krok C (později, s varováním)
│ sdílet polohu s přáteli      [ off ] │  krok E (později)
├──────────────────────────────────────┤
│ [ odhlásit ]                         │
└──────────────────────────────────────┘
```

- **Odhlášení:** smaže token. Stažené dny zůstanou v deníku, po potvrzení je jde i smazat.
- **Neplatný token (401):** aplikace se odhlásí a v Nastavení ukáže „Přihlášení ke Slopes vypršelo“.

## 3. Synchronizace (krok B)

- **Kdy:** ručně tlačítkem. Automaticky po startu aplikace nejvýš jednou za 6 h, a jen když se nic nenahrává.
- **Postup:** `account/sync?token=…`, potom každá nová nebo změněná aktivita: `GET activities/{id}` a stažení `GPS.csv`. Aktivita se převede na náš archivní záznam (režim podle `sport_type`, středisko podle `resort_names`). Pak ji přepočítá náš analyzér.
- **Smazaná ve Slopes:** u nás se nesmaže sama, jen dostane označení „smazáno ve Slopes“.
- **Duplicity:** den, který už máme z vlastního záznamu (překryv času víc než 50 %), se nestáhne podruhé.
- **Data:** token synchronizace a mapa `id Slopes → soubor u nás` v `IsolatedStorage`.

## 4. Fáze

| Fáze | Obsah |
|---|---|
| A1 | `Slopes\SlopesAccount` (signin, emailCheck, account, token), karta v Nastavení, `AccountPage` 2.1 a 2.3 bez synchronizace |
| A2 | zapomenuté heslo (2.2) |
| B | synchronizace, štítek a tlačítko v Deníku |
| C, D, E | nahrávání, stav sněhu na Dokončení, přátelé a poloha (každá zvlášť, až po ověření B) |

## 5. Rozhodnutí (2026-11-29)

1. **Kde:** karta v Nastavení otevře vlastní stránku `AccountPage`. Nastavení už samo je samostatná stránka (`SettingsPage`, přes `TopLevelNavigation`), takže při otevření účtu je mapa ze Záznamu už uvolněná a další stránka nic nezhorší. Mapa se uvolní při každém odchodu ze Záznamu (DrawingSurface opustí strom a GPU prostředky zaniknou, to je omezení Silverlightu, ne knihovny). Zmírnění zvlášť: po návratu nenastavovat `_centered = false` a nevolat `CenterOn`, aby se kamera nevracela na nejhrubší LOD.
2. **Deník:** stažené dny se míchají s vlastními, se štítkem „Slopes“.
3. **Synchronizace:** automaticky po startu aplikace (stahování) a po dokončení záznamu nahrání (krok C). V Nastavení účtu zaškrtávátka, které režimy synchronizovat: lyže zapnuté, ostatní (skialpy, turistika, chůze, ostatní) vypnuté. Platí pro stahování i nahrávání.

### Úprava 2.3

Slopes zná sporty `snowdownhill`, `snowbackcountry`, `snowxc`, `snowcat`, `snowshoe`, `snowdogsled`, `cycledownhill`, `cycle`, `other` (viz Q11, kap. 4.1). Turistiku ani chůzi nezná. Mapování našich režimů:

| Náš režim | Slopes | Výchozí |
|---|---|---|
| Lyže | `snowdownhill` | zapnuto |
| Skialpy | `snowbackcountry` | zapnuto |
| Turistika, chůze, záznamník | jen `other` | skryto, nesynchronizovat |

Při stahování se `snowdownhill` a `snowcat` převedou na lyže, `snowbackcountry` na skialpy, ostatní sporty (běžky, sněžnice, kola, other) se podle zaškrtnutí stáhnou jako záznamník, výchozí vypnuto.

```
│ synchronizovat:                      │
│  [x] lyže   [x] skialpy              │
│  [ ] ostatní sporty ze Slopes        │
│      (běžky, sněžnice, kolo…)        │
│ stahovat ze Slopes            [ on ] │
│ nahrávat do Slopes po dokončení [on] │
```

## 6. Stav implementace (2026-11-29)

Pořadí podle uživatele: sdílení polohy, pak „hlasování“ (otázky po dni), pak synchronizace.

| Část | Stav | Soubory |
|---|---|---|
| Klient API, účet (A1 + A2) | hotovo, neotestováno na serveru | `Slopes\SlopesClient.cs`, `Slopes\SlopesAccount.cs`, `AccountPage.xaml(.cs)`, karta v `SettingsPage` |
| Sdílení polohy (E) | hotovo, neotestováno | `Slopes\SlopesBeacon.cs` (track každé 3 min při záznamu, poll po 60 s na Záznamu, clear na konci), `Slopes\FriendsLayer.cs` (avatary jako značky mapy), štítek `FriendsChip` a tap na přítele v `RecordPage` |
| Otázky po dni (D) | hotovo lokálně | `FinishPage`: vybavení, stav sněhu (max 4), poznámka; uloženo v `ArchivedTrackItem.Equipment/SnowConditions/Notes`. Do Slopes se dostane až s nahráním (C). |
| Stahování (B) | hotovo, neotestováno na serveru | `Slopes\SlopesSync.cs` (account/sync, detail, `GPS.csv` -> archivní den; tokenu se věří až po úplném běhu, nejvýš 20 souborů na běh, vlastní dny s překryvem nad 50 % se jen spárují, smazané ve Slopes se jen označí), automaticky po startu nejvýš 1x za hodinu, ručně v Deníku a na stránce účtu |
| Nahrávání (C) | hotovo, neotestováno na serveru, výchozí **vypnuto** | `Slopes\SlopesUpload.cs` (postup viz Q11 kap. 12), po uložení na Dokončení, nebo ručně: Deník, podržet den, „nahrát do Slopes“ |
| gzip | hotovo, otestováno proti Pythonu | `Slopes\GzipCodec.cs` (Silverlight nemá GZipStream) |
| Deník | hotovo | štítek „Slopes · stažený/nahraný/smazáno“, hlavička se stavem a tlačítkem synchronizovat |
| Stránka účtu | hotovo | přepínače stahování, nahrávání a sportů (lyže, skialpy, ostatní) |
| Detail dne | hotovo | vybavení, sníh, poznámka, štítek Slopes |
| Mapa po návratu na Záznam | změněno, neotestováno na telefonu | `RecordPage` má `NavigationCacheMode="Required"` a nevrací kameru na začátek |

Co Slopes po dni opravdu ptá (`complete_recording_dialog_*`): „What Did You Do?“ (sport a vybavení), „How Was the Snow?“ (stav sněhu, nejvýš 4), „Notes“. Hodnocení dne ani fotku v dialogu nemá.

Nejistoty k ověření na telefonu: zda server přijme token v `Authorization` bez předpony a náš `User-Agent`; tvar odpovědi `emailCheck` pro neexistující e-mail; zda `beacon/poll` vrací i `friends` (když ne, jména se doplní z `account/friends`).
