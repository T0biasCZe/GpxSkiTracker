# GpxSkiTracker – aktuální přehled projektu

## Co projekt dělá

GpxSkiTracker je aplikace pro Windows Phone 8.1 (Silverlight), která:

- nahrává GPS body během lyžování,
- umožňuje Start / Pause / Stop + režim Warmup,
- ukládá session do archivu,
- analyzuje jízdy (nahoru / dolů / čekání),
- přiřazuje jízdy ke sjezdovkám a lanovkám podle resort metadata (XML),
- zobrazuje výsledky analýzy v UI,
- umí zobrazit výškový graf (ručně vykreslený),
- zobrazuje vybranou sekci jízdy na mapě.

---

## Technologie a architektura

- **Platforma:** Windows Phone 8.1 Silverlight
- **Jazyky:** C#, XAML
- **Pattern:** jednoduché MVVM (ViewModels + DataBinding)
- **Mapa:** vlastní `TobikSoft.WPControls.TileMapControl`
- **Mapové dlaždice:** Mapy.cz winter tiles (API URL v custom kontrolu)
- **Analýza:** vlastní logika nad GPS trasou a resort metadaty

---

## Hlavní části projektu (stručně)

- `MainPage.xaml` / `MainPage.xaml.cs`  
  Hlavní UI (Panorama) + ovládání trackingu, graf, archiv, mapa sekcí.

- `ViewModels/MainViewModel.cs`  
  Stav aplikace, kolekce bodů, texty/progress pro UI, spuštění analýzy.

- `Analysis/*`  
  Modely a služby pro detekci sekcí, výpočet statistik, mapování na resort data.

- `Data/Resorts/*.xml`  
  Definice resortů, lanovek a sjezdovek (včetně polygonů).

- `Controls/TileMapControl.xaml` + `.xaml.cs`  
  Vlastní mapový control s tile cachingem a overlayem trasy.

---

## Aktuální stav mapy (po posledních úpravách)

Mapová část byla předělána z `Microsoft.Phone.Maps.Controls.Map` na vlastní `TileMapControl`.

Aktuální tok:

1. Uživatel vybere sekci jízdy.
2. V `MainPage.xaml.cs` se sekce převede na seznam `GpsNode`.
3. Volá se `SectionsMap.SetTrackData(...)`.
4. Mapa se centruje přes `SectionsMap.CenterOnGps(...)`.
5. `TileMapControl` indexuje body do dlaždic a renderuje overlay čáru nad podkladovou mapou.

Doplněno bylo také čištění overlayů při změně dat, aby se staré čáry nekumulovaly.

---

## Stav dat resortu (Jasná)

V `Data/Resorts/jasna.xml` byly doplněny nové sjezdovky (polygony), mimo jiné:

- Lúčky
- Habarka
- Vrcholová
- Vyhliadkova
- Slalomák
- Zalomená
- Jelení Grúň
- Otupné
- Padák
- Vrbická
- Snowparková
- Chaletová
- Petry Vlhové
- Slnečná
- Tréninková

To zlepšuje přesnost detekce a přiřazení jízd v analýze.

---

## Poznámky

- Projekt obsahuje reference i na další mapové knihovny (`Mapsui`, `BruTile`), ale aktuální aktivní mapové UI je custom `TileMapControl`.
- Pro vykreslení overlaye v custom mapě je použit `WriteableBitmapEx`.

---

## Rychlé shrnutí

Projekt je funkční ski-tracker s archivem, analýzou jízd, resort metadaty a vlastní mapovou komponentou pro vizualizaci vybraných sekcí trasy.