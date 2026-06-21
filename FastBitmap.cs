using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Soft3D
{
    // =============================================================
    //  PLÁTNO NA KRESLENIE PO PIXELOCH
    // -------------------------------------------------------------
    //  Používame Bitmap ako požadované plátno. Aby bolo kreslenie
    //  rýchle (klasický Bitmap.SetPixel je extrémne pomalý, lebo
    //  pri každom volaní zamyká pamäť), držíme si vlastný int[]
    //  buffer (ARGB) a metódy SetPixel/GetPixel zapisujú do neho.
    //  Na konci snímku sa buffer jediným Marshal.Copy prenesie do
    //  Bitmapy (LockBits) → správanie SetPixel/GetPixel zostáva,
    //  ale s rýchlosťou potrebnou pre real-time.
    // =============================================================

    public class FastBitmap
    {
        public int Width, Height;
        public int[] Pixels;        // ARGB, riadok po riadku
        private Bitmap _bmp;

        public FastBitmap(int w, int h)
        {
            Width = w; Height = h;
            Pixels = new int[w * h];
            _bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        }

        // --- základné pixelové operácie (jadro požiadavky) ---
        public void SetPixel(int x, int y, int argb)
        {
            if ((uint)x < (uint)Width && (uint)y < (uint)Height)
                Pixels[y * Width + x] = argb;
        }

        public void SetPixel(int x, int y, Color c) => SetPixel(x, y, c.ToArgb());

        public Color GetPixel(int x, int y)
        {
            if ((uint)x < (uint)Width && (uint)y < (uint)Height)
                return Color.FromArgb(Pixels[y * Width + x]);
            return Color.Empty;
        }

        public void Clear(Color c)
        {
            int v = c.ToArgb();
            for (int i = 0; i < Pixels.Length; i++) Pixels[i] = v;
        }

        // --- úsečka (Bresenhamov algoritmus) ---
        public void DrawLine(int x0, int y0, int x1, int y1, int argb)
        {
            int dx = Math.Abs(x1 - x0), dy = Math.Abs(y1 - y0);
            int sx = x0 < x1 ? 1 : -1;
            int sy = y0 < y1 ? 1 : -1;
            int err = dx - dy;
            while (true)
            {
                SetPixel(x0, y0, argb);
                if (x0 == x1 && y0 == y1) break;
                int e2 = 2 * err;
                if (e2 > -dy) { err -= dy; x0 += sx; }
                if (e2 < dx)  { err += dx; y0 += sy; }
            }
        }

        // --- vyplnenie trojuholníka (barycentrický / edge-function test) ---
        //  Prejde obdĺžnik okolo trojuholníka a pre každý pixel zistí,
        //  či leží vnútri pomocou znamienka troch hranových funkcií.
        public void FillTriangle(double ax, double ay, double bx, double by,
                                 double cx, double cy, int argb)
        {
            int minX = (int)Math.Floor(Math.Min(ax, Math.Min(bx, cx)));
            int maxX = (int)Math.Ceiling(Math.Max(ax, Math.Max(bx, cx)));
            int minY = (int)Math.Floor(Math.Min(ay, Math.Min(by, cy)));
            int maxY = (int)Math.Ceiling(Math.Max(ay, Math.Max(by, cy)));

            if (minX < 0) minX = 0;
            if (minY < 0) minY = 0;
            if (maxX >= Width) maxX = Width - 1;
            if (maxY >= Height) maxY = Height - 1;

            double area = Edge(ax, ay, bx, by, cx, cy);
            if (Math.Abs(area) < 1e-9) return; // degenerovaný trojuholník

            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    double px = x + 0.5, py = y + 0.5;
                    double w0 = Edge(bx, by, cx, cy, px, py);
                    double w1 = Edge(cx, cy, ax, ay, px, py);
                    double w2 = Edge(ax, ay, bx, by, px, py);
                    // všetky rovnaké znamienko (vnútri), bez ohľadu na orientáciu
                    bool inside = (w0 >= 0 && w1 >= 0 && w2 >= 0) ||
                                  (w0 <= 0 && w1 <= 0 && w2 <= 0);
                    if (inside) Pixels[y * Width + x] = argb;
                }
            }
        }

        private static double Edge(double ax, double ay, double bx, double by, double px, double py)
            => (px - ax) * (by - ay) - (py - ay) * (bx - ax);

        // --- vyplnenie trojuholníka TEXTÚROU (perspektívne-korektné) ---
        //  Okrem obrazových súradníc dostáva aj UV rohov a prevrátené w (1/w)
        //  každého vrcholu. UV sa interpolujú delené w a po dosadení sa naspäť
        //  vydelia interpolovaným 1/w – tak je textúra správne skreslená do hĺbky.
        public void FillTriangleTextured(
            double ax, double ay, double bx, double by, double cx, double cy,
            double uA, double vA, double uB, double vB, double uC, double vC,
            double iwA, double iwB, double iwC, Texture tex)
        {
            int minX = (int)Math.Floor(Math.Min(ax, Math.Min(bx, cx)));
            int maxX = (int)Math.Ceiling(Math.Max(ax, Math.Max(bx, cx)));
            int minY = (int)Math.Floor(Math.Min(ay, Math.Min(by, cy)));
            int maxY = (int)Math.Ceiling(Math.Max(ay, Math.Max(by, cy)));

            if (minX < 0) minX = 0;
            if (minY < 0) minY = 0;
            if (maxX >= Width) maxX = Width - 1;
            if (maxY >= Height) maxY = Height - 1;

            double area = Edge(ax, ay, bx, by, cx, cy);
            if (Math.Abs(area) < 1e-9) return;
            double inv = 1.0 / area;

            // atribúty delené w
            double uAw = uA * iwA, vAw = vA * iwA;
            double uBw = uB * iwB, vBw = vB * iwB;
            double uCw = uC * iwC, vCw = vC * iwC;

            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    double px = x + 0.5, py = y + 0.5;
                    // barycentrické váhy (normalizované znamienkovou plochou →
                    // vnútri ⇔ všetky ≥ 0, nezávisle od orientácie)
                    double l0 = Edge(bx, by, cx, cy, px, py) * inv; // váha A
                    double l1 = Edge(cx, cy, ax, ay, px, py) * inv; // váha B
                    double l2 = Edge(ax, ay, bx, by, px, py) * inv; // váha C
                    if (l0 < 0 || l1 < 0 || l2 < 0) continue;

                    double iw = l0 * iwA + l1 * iwB + l2 * iwC;
                    if (iw <= 0) continue;
                    double u = (l0 * uAw + l1 * uBw + l2 * uCw) / iw;
                    double v = (l0 * vAw + l1 * vBw + l2 * vCw) / iw;
                    Pixels[y * Width + x] = tex.Sample(u, v);
                }
            }
        }

        // --- prenos bufferu do Bitmapy na zobrazenie ---
        public Bitmap ToBitmap()
        {
            var data = _bmp.LockBits(new Rectangle(0, 0, Width, Height),
                ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            Marshal.Copy(Pixels, 0, data.Scan0, Pixels.Length);
            _bmp.UnlockBits(data);
            return _bmp;
        }
    }

    // =============================================================
    //  TEXTÚRA – načítaný obrázok ako ARGB buffer na vzorkovanie
    // -------------------------------------------------------------
    //  Obrázok ľubovoľného formátu prekreslíme do 32bppArgb bitmapy
    //  a skopírujeme do int[] poľa. Sample(u,v) vráti farbu texelu
    //  pre dané UV (0..1) s opakovaním (wrap).
    // =============================================================
    public class Texture
    {
        public int Width, Height;
        public int[] Pixels;   // ARGB

        public Texture(Image src)
        {
            Width = src.Width; Height = src.Height;
            Pixels = new int[Width * Height];
            using (var bmp = new Bitmap(Width, Height, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(bmp))
                    g.DrawImage(src, 0, 0, Width, Height);
                var data = bmp.LockBits(new Rectangle(0, 0, Width, Height),
                    ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                Marshal.Copy(data.Scan0, Pixels, 0, Pixels.Length);
                bmp.UnlockBits(data);
            }
        }

        // vzorkovanie: u,v v 0..1, opakovanie (wrap)
        public int Sample(double u, double v)
        {
            u -= Math.Floor(u);
            v -= Math.Floor(v);
            int x = (int)(u * Width);
            int y = (int)((1.0 - v) * Height); // v=0 dole, v=1 hore
            if (x < 0) x = 0; else if (x >= Width) x = Width - 1;
            if (y < 0) y = 0; else if (y >= Height) y = Height - 1;
            return Pixels[y * Width + x];
        }
    }
}
