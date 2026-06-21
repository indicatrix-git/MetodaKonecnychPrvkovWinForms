# Soft3D – softvérový 3D renderer (C# WinForms)

Stredové (perspektívne) premietanie počítané čisto matematicky – bez DirectX/OpenGL.
Plátno je `Bitmap` ovládaný cez vlastný pixelový buffer (`SetPixel`/`GetPixel`).

## Spustenie

Možnosť A – cez priložený projekt (Visual Studio 2019/2022):
1. Otvor `Soft3D.csproj`.
2. Build & Run (F5).

Možnosť B – nový WinForms projekt (.NET Framework 4.7/4.8):
1. Vytvor *Windows Forms App (.NET Framework)*.
2. Zmaž vygenerovaný `Form1.cs` aj `Program.cs`.
3. Pridaj sem priložené súbory: `MathTypes.cs`, `Camera.cs`, `Model3D.cs`,
   `FastBitmap.cs`, `Renderer.cs`, `MainForm.cs`, `Program.cs`.
4. Spusti.

## Súbory

| Súbor | Obsah |
|---|---|
| `MathTypes.cs` | `Vector3`, `Matrix4x4`, perspektívna projekčná matica |
| `Camera.cs`    | kamera: pozícia, yaw/pitch/roll, FOV, near/far, view matica |
| `Model3D.cs`   | štruktúra modelu (vertexy + trojuholníky) + 7 ukážkových modelov |
| `FastBitmap.cs`| pixelové plátno: `SetPixel`/`GetPixel`, čiara, výplň trojuholníka |
| `Renderer.cs`  | pipeline + maliarov algoritmus + 3D mriežka |
| `MainForm.cs`  | celé UI (ovládanie kamery, modelu, farieb, režimov) |

## Ovládanie

- **Šípky** – pohyb kamery (hore/dole = vpred/vzad, vľavo/vpravo = strafe),
  **PageUp/PageDown** = hore/dole.
- **Tlačidlá Panning / Rotácia** – posun a otáčanie kamery podľa osí.
- **Číselníky** – presné zadanie pozície, rotácie, FOV, near/far kamery aj modelu.
- **Režim zobrazenia** – Wireframe / Solid mesh / Wireframe + Solid.
- **Textúra** – tlačidlo *Načítať obrázok textúry…* načíta obrázok (PNG/JPG/BMP/GIF)
  a namapuje ho na model; prepínač *Zobraziť s textúrou* prepína medzi textúrou
  a plnou farbou. Textúrovanie je perspektívne-korektné (UV delené w).
- **Farby** – model, pozadie, wireframe, mriežka.
- **Automaticky prepočítať** – ak je vypnuté, prekreslí sa až tlačidlom **PREPOČÍTAŤ**.

## Ako sa definuje model

Model = zoznam **vertexov** (bodov) + zoznam **trojuholníkov** (trojíc indexov).
Trojuholník je najmenší stavebný prvok (simplex). Štvorec = 2 trojuholníky.

```csharp
var m = new Model3D();
// 4 rohy štvorca
m.Vertices.Add(new Vector3(-1, 0, -1)); // 0
m.Vertices.Add(new Vector3( 1, 0, -1)); // 1
m.Vertices.Add(new Vector3( 1, 0,  1)); // 2
m.Vertices.Add(new Vector3(-1, 0,  1)); // 3
// jeden štvorec ako dva trojuholníky (CCW pri pohľade zhora)
m.AddQuad(0, 1, 2, 3, Color.Orange);
```

Zložité telesá (pohár, čajník) sú generované **rotačnou plochou**: zadá sa
2D profil `(polomer, výška)` a `Revolve(...)` ho otočí okolo osi Y.

## Poznámky k 3 úbežníkom

3-bodová perspektíva nie je zvláštny režim – vzniká **automaticky** z perspektívnej
projekčnej matice, keď kamera nie je rovnobežná so žiadnou osou modelu. Otoč kameru
tak, aby si videl kocku „z rohu" (yaw aj pitch ≠ 0) a tri sústavy hrán budú smerovať
k trom rôznym úbežníkom.

## MKP / FEM analýza (priehyb pod bodovou silou)

Nad existujúcou sieťou je doplnený jednoduchý FEM solver (`Fem.cs`) modelujúci
**napnutú membránu** (Poissonova rovnica −T·∇²w = f) lineárnymi trojuholníkovými
prvkami (cotangentný Laplacián). Výsledkom je priehyb uzlov pod bodovou silou.

Ovládanie v sekcii **MKP / FEM analýza**:
- **Bod pôsobenia sily (X, Y, Z)** – v lokálnych súradniciach modelu.
- **Smer sily (X, Y, Z)** – predvolene (0,1,0) = kolmo na rovinu; ľubovoľný vektor.
- **Sila F [N]**, **Tuhosť T**, **Mierka** zobrazenia deformácie.
- **Votknúť okraj** – okrajové uzly w = 0 (pri uzavretých telesách sa ukotví
  najvzdialenejší uzol, aby úloha nebola singulárna).
- **Farbiť podľa napätia / priehybu** – modrá = min, červená = max (legenda vľavo).
- **Zadať bod sily myšou** – klik na model vystrelí lúč z kamery, nájde
  priesečník s trojuholníkom a nastaví bod sily.
- **Spustiť / Zrušiť FEM**.

Funguje pre všetky telesá (pred výpočtom sa zhodné vrcholy „zvaria", aby bola
sieť správne pospájaná). Pre plochú rovinu dáva klasický „stan": vrchol v mieste
sily, nula na votknutom okraji.

Doplnený súbor: `Fem.cs` – FEM solver (membrána/Poisson), cotangentný Laplacián,
hustý lineárny solver, farebná mapa a výber bodu myšou (lúč × trojuholník).
