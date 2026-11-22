.acclog v2: spec sheet
Soubor je little-endian, jen se připisuje a hlavička má 32 B. Za ní následuje proud položek dvou typů, synchronizační položka a záznam. Verzi 1 čtečka nečte.

Hlavička (32 B)
Offset	Typ	Pole
0	char[4]	magic ACCL
4	u8	verze (2)
5	u8	příznaky: bit0 = ukládá se std, bit1 = je gyroskop
6	u16	velikost hlavičky (32)
8	i64	základní čas, .NET UTC ticks (100 ns od 1. 1. 0001)
16	u16	frekvence akcelerometru, 1/100 Hz
18	u16	frekvence záznamů, 1/100 Hz (0 = každé čtení senzoru)
20	u8	filtr: 0 žádný, 1 box, 2 triangular
21	u8	rezervováno
22	u16	jednotek akcelerometru na g (5000)
24	u16	minimální interval senzoru, ms
26	u16	použitý interval senzoru, ms
28	u16	jednotek gyroskopu na °/s (16)
30	u16	interval gyroskopu, ms
Proud položek
Sync položka (5 B): 0xFF + i32 čas v ms od základního času. Zapíše se před prvním záznamem, po mezeře delší než 254 ms nebo po záporném rozdílu a nejméně každých 250 záznamů.
Záznam: u8 delta (ms od předchozí položky, nejvýš 254), pak podle příznaků:
Pole	Typ	Podmínka
akcelerometr X, Y, Z (střed)	3 × i16	vždy
akcelerometr std X, Y, Z	3 × u16	příznak std
gyroskop X, Y, Z (střed)	3 × i16	příznak gyroskop
gyroskop std X, Y, Z	3 × u16	gyroskop i std
Velikost záznamu: 7 B (jen akcelerometr), 13 B (+ std, nebo + gyroskop), 25 B (obojí + std).

Hodnoty
Čas záznamu = základní čas + poslední sync čas + součet delt.
Akcelerometr: hodnota / 5000 g, osy zařízení. Gyroskop: hodnota / 16 °/s (rozsah ±2047).
Std: stejné jednotky jako střed, ale nezáporné (u16, max 65534).
Chybějící hodnota: i16 = -32768, u16 = 65535.
Poškození: pokud soubor končí rozpracovanou položkou, čtečka ji ignoruje. Při navázání po pádu se přeruší na poslední celou položku.