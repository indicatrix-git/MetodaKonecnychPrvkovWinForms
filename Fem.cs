using System;
using System.Collections.Generic;
using System.Drawing;

namespace Soft3D
{
    // =================================================================
    //  MKP / FEM – metóda konečných prvkov nad existujúcou sieťou
    // -----------------------------------------------------------------
    //  FYZIKÁLNY MODEL: napnutá membrána (Poissonova rovnica)
    //
    //        -T · ∇²w = f
    //
    //  w(x)  = priehyb (posun kolmo na membránu) v danom bode
    //  T     = napnutie / tuhosť membrány [N/m]
    //  f     = plošné/bodové zaťaženie [N]
    //
    //  Prečo tento model: čistá in-plane (membránová/prútová) tuhosť je
    //  pri PLOCHEJ rovine kolmo na ňu nulová → lineárna úloha by bola
    //  singulárna. Napnutá membrána dáva presne očakávaný „stan“ pod
    //  bodovou silou: vrchol v mieste sily, nula na votknutom okraji.
    //
    //  DISKRETIZÁCIA: lineárne trojuholníkové prvky (P1). Elementová
    //  tuhosť = cotangentný Laplacián (štandardná FE matica pre tento
    //  operátor). Globálna matica K je symetrická, pozitívne definitná
    //  po aplikovaní okrajových podmienok (votknutie).
    //
    //  RIEŠENIE: K · w = f  (hustá Gaussova eliminácia s pivotom).
    //  Posun uzla = w · d, kde d je (jednotkový) smer sily.
    //  Napätie prvku ~ T · |∇w| (gradient priehybu).
    // =================================================================

    public class FemParameters
    {
        public Vector3 ForcePointLocal = new Vector3(0, 0, 0); // bod pôsobenia (lokálne)
        public Vector3 ForceDir = new Vector3(0, 1, 0);        // smer sily (znormalizuje sa)
        public double ForceN = 40.0;     // veľkosť sily [N]
        public double Tension = 50.0;    // tuhosť/napnutie membrány T [N/m]
        public bool FixBoundary = true;  // votknúť okrajové uzly (w = 0)
        public bool ColorByStress = false; // false = priehyb, true = napätie
    }

    public class FemResult
    {
        public Vector3[] Disp;    // posun na PÔVODNÝ vrchol (lokálne, mierka 1:1)
        public double[] NodeVal;  // skalár na vrchol pre farbenie
        public double MaxDisp;    // max |w| (skutočná hodnota)
        public double MaxStress;  // max napätie
        public double MinVal, MaxVal; // rozsah NodeVal pre normalizáciu farby
        public int LoadVertex;    // index pôvodného vrcholu, kam išla sila
    }

    public static class FemSolver
    {
        // ---------- hlavný výpočet ----------
        public static FemResult Solve(Model3D mesh, FemParameters p)
        {
            int nOrig = mesh.Vertices.Count;

            // 1) ZVARENIE VRCHOLOV – zlúči zhodné pozície (švy gule/valca/…),
            //    aby bola sieť topologicky správne pospájaná.
            int[] canon = new int[nOrig];
            var map = new Dictionary<long, int>();
            var cpos = new List<Vector3>();
            for (int i = 0; i < nOrig; i++)
            {
                long key = Quant(mesh.Vertices[i]);
                if (!map.TryGetValue(key, out int ci))
                {
                    ci = cpos.Count;
                    map[key] = ci;
                    cpos.Add(mesh.Vertices[i]);
                }
                canon[i] = ci;
            }
            int nc = cpos.Count;

            // 2) ZOSTAVENIE globálnej matice K (cotangentný Laplacián × T)
            double[,] K = new double[nc, nc];
            var edgeCount = new Dictionary<long, int>(); // na detekciu okraja
            foreach (var t in mesh.Triangles)
            {
                int a = canon[t.A], b = canon[t.B], c = canon[t.C];
                if (a == b || b == c || a == c) continue; // degenerovaný
                AddCot(K, cpos, a, b, c, p.Tension);
                CountEdge(edgeCount, a, b);
                CountEdge(edgeCount, b, c);
                CountEdge(edgeCount, c, a);
            }
            for (int i = 0; i < nc; i++) K[i, i] += 1e-9; // jemná regularizácia

            // 3) PRAVÁ STRANA – bodová sila do najbližšieho uzla
            int loadOrig = NearestVertex(mesh.Vertices, p.ForcePointLocal);
            int loadC = canon[loadOrig];
            double[] f = new double[nc];
            f[loadC] += p.ForceN;

            // 4) OKRAJOVÉ PODMIENKY (votknutie, w = 0)
            var fixedSet = new HashSet<int>();
            if (p.FixBoundary)
            {
                foreach (var kv in edgeCount)
                    if (kv.Value == 1) // hrana len v 1 trojuholníku => okraj
                    {
                        fixedSet.Add((int)(kv.Key >> 32));
                        fixedSet.Add((int)(kv.Key & 0xffffffff));
                    }
            }
            // ak nie je žiadny okraj (uzavreté teleso) alebo votknutie vypnuté,
            // ukotvíme aspoň najvzdialenejší uzol od sily (inak je úloha singulárna).
            if (fixedSet.Count == 0)
                fixedSet.Add(FarthestCanonical(cpos, cpos[loadC]));

            foreach (int fdof in fixedSet)
            {
                for (int j = 0; j < nc; j++) { K[fdof, j] = 0; K[j, fdof] = 0; }
                K[fdof, fdof] = 1.0;
                f[fdof] = 0.0;
            }

            // 5) RIEŠENIE K w = f
            double[] w = SolveLinear(K, f);

            // 6) NAPÄTIE na uzol (priemer z priľahlých prvkov, ~ T·|∇w|)
            double[] nodeStress = new double[nc];
            double[] nodeArea = new double[nc];
            foreach (var t in mesh.Triangles)
            {
                int a = canon[t.A], b = canon[t.B], c = canon[t.C];
                if (a == b || b == c || a == c) continue;
                double grad = GradMag(cpos, a, b, c, w);   // |∇w|
                double s = p.Tension * grad;
                double ar = TriArea(cpos[a], cpos[b], cpos[c]);
                nodeStress[a] += s * ar; nodeArea[a] += ar;
                nodeStress[b] += s * ar; nodeArea[b] += ar;
                nodeStress[c] += s * ar; nodeArea[c] += ar;
            }
            for (int i = 0; i < nc; i++)
                if (nodeArea[i] > 1e-12) nodeStress[i] /= nodeArea[i];

            // 7) MAPOVANIE späť na pôvodné vrcholy
            Vector3 d = p.ForceDir.Normalized();
            if (d.Length < 1e-9) d = new Vector3(0, 1, 0);

            var res = new FemResult
            {
                Disp = new Vector3[nOrig],
                NodeVal = new double[nOrig],
                LoadVertex = loadOrig
            };
            double maxAbsW = 0, maxStress = 0;
            for (int i = 0; i < nc; i++)
            {
                if (Math.Abs(w[i]) > maxAbsW) maxAbsW = Math.Abs(w[i]);
                if (nodeStress[i] > maxStress) maxStress = nodeStress[i];
            }
            res.MaxDisp = maxAbsW;
            res.MaxStress = maxStress;

            double mn = double.MaxValue, mx = -double.MaxValue;
            for (int i = 0; i < nOrig; i++)
            {
                int ci = canon[i];
                res.Disp[i] = d * w[ci];
                double val = p.ColorByStress ? nodeStress[ci] : Math.Abs(w[ci]);
                res.NodeVal[i] = val;
                if (val < mn) mn = val;
                if (val > mx) mx = val;
            }
            res.MinVal = mn; res.MaxVal = mx;
            return res;
        }

        // Vytvorí deformovaný + zafarbený model na vykreslenie (renderer ostáva netknutý).
        //
        //  colorByMax : plôška sa zafarbí podľa MAXIMA svojich uzlov (nie priemeru),
        //               takže trojuholníky pri sile dosiahnu skutočne ČERVENÚ.
        //               (priemer rozmazával špičku → ostávalo to žlté)
        //  gamma      : kontrast farby; t -> t^gamma. gamma<1 = viac červenej v strede
        //               spektra (skús 0.5–0.8); gamma=1 = bez úpravy.
        //  colorRef   : ak > 0, použije sa ABSOLÚTNA škála (t = hodnota / colorRef)
        //               namiesto relatívnej (t = hodnota / max v sieti). Pri absolútnej
        //               škále VÄČŠIE F (alebo MENŠIE T) = červenšie. Ak = 0, je relatívna.
        public static Model3D BuildDeformed(Model3D src, FemResult r, double dispScale,
                                            bool colorByMax = true, double gamma = 0.6, double colorRef = 0)
        {
            var m = new Model3D
            {
                Position = src.Position,
                RotationDeg = src.RotationDeg,
                Scale = src.Scale
            };
            for (int i = 0; i < src.Vertices.Count; i++)
                m.Vertices.Add(src.Vertices[i] + r.Disp[i] * dispScale);

            double span = r.MaxVal - r.MinVal;
            if (span < 1e-12) span = 1;

            foreach (var t in src.Triangles)
            {
                // hodnota plôšky: maximum z uzlov (špička → červená), alebo priemer
                double val = colorByMax
                    ? Math.Max(r.NodeVal[t.A], Math.Max(r.NodeVal[t.B], r.NodeVal[t.C]))
                    : (r.NodeVal[t.A] + r.NodeVal[t.B] + r.NodeVal[t.C]) / 3.0;

                // normalizácia na 0..1
                double tt = (colorRef > 1e-12)
                    ? (val - r.MinVal) / colorRef   // absolútna škála (F/T ovplyvní farbu)
                    : (val - r.MinVal) / span;      // relatívna škála (max v sieti = červená)

                if (tt < 0) tt = 0; else if (tt > 1) tt = 1;
                if (gamma > 0 && Math.Abs(gamma - 1.0) > 1e-9) tt = Math.Pow(tt, gamma); // kontrast

                Color c = ColorMap(tt);
                m.Triangles.Add(new Tri(t.A, t.B, t.C, c));
            }
            return m;
        }

        // Modrá (min) → azúrová → zelená → žltá → červená (max)
        public static Color ColorMap(double t)
        {
            if (t < 0) t = 0; else if (t > 1) t = 1;
            double r, g, b;
            if (t < 0.25) { r = 0; g = t / 0.25; b = 1; }
            else if (t < 0.5) { r = 0; g = 1; b = 1 - (t - 0.25) / 0.25; }
            else if (t < 0.75) { r = (t - 0.5) / 0.25; g = 1; b = 0; }
            else { r = 1; g = 1 - (t - 0.75) / 0.25; b = 0; }
            return Color.FromArgb((int)(r * 255), (int)(g * 255), (int)(b * 255));
        }

        // ---------- výber bodu sily myšou: lúč × trojuholníky ----------
        // Vracia true a svetový bod zásahu najbližšieho trojuholníka.
        public static bool Pick(Model3D m, Vector3 origin, Vector3 dir, out Vector3 hitWorld)
        {
            hitWorld = new Vector3(0, 0, 0);
            var world = m.WorldMatrix();
            double best = double.MaxValue;
            bool found = false;
            foreach (var t in m.Triangles)
            {
                Vector3 a = world.TransformPoint(m.Vertices[t.A]);
                Vector3 b = world.TransformPoint(m.Vertices[t.B]);
                Vector3 c = world.TransformPoint(m.Vertices[t.C]);
                if (RayTri(origin, dir, a, b, c, out double tt) && tt < best)
                {
                    best = tt; found = true;
                    hitWorld = origin + dir * tt;
                }
            }
            return found;
        }

        // Möller–Trumbore
        private static bool RayTri(Vector3 o, Vector3 d, Vector3 a, Vector3 b, Vector3 c, out double tHit)
        {
            tHit = 0;
            Vector3 e1 = b - a, e2 = c - a;
            Vector3 pv = Vector3.Cross(d, e2);
            double det = Vector3.Dot(e1, pv);
            if (Math.Abs(det) < 1e-12) return false; // rovnobežný
            double invDet = 1.0 / det;
            Vector3 tv = o - a;
            double u = Vector3.Dot(tv, pv) * invDet;
            if (u < 0 || u > 1) return false;
            Vector3 qv = Vector3.Cross(tv, e1);
            double v = Vector3.Dot(d, qv) * invDet;
            if (v < 0 || u + v > 1) return false;
            double t = Vector3.Dot(e2, qv) * invDet;
            if (t <= 1e-6) return false; // za kamerou / príliš blízko
            tHit = t;
            return true;
        }

        // ---------- pomocné výpočty ----------
        private static long Quant(Vector3 v)
        {
            // zaokrúhli pozíciu na mriežku ~1e-4 a zabal do kľúča
            long x = (long)Math.Round(v.X * 10000);
            long y = (long)Math.Round(v.Y * 10000);
            long z = (long)Math.Round(v.Z * 10000);
            unchecked { return (x * 73856093) ^ (y * 19349663) ^ (z * 83492791); }
        }

        private static void CountEdge(Dictionary<long, int> ec, int i, int j)
        {
            int lo = Math.Min(i, j), hi = Math.Max(i, j);
            long key = ((long)lo << 32) | (uint)hi;
            ec.TryGetValue(key, out int c);
            ec[key] = c + 1;
        }

        // cotangentný príspevok jedného trojuholníka do K (× tension)
        private static void AddCot(double[,] K, List<Vector3> P, int i, int j, int k, double T)
        {
            AddAngle(K, P, i, j, k, T); // uhol pri i -> hrana (j,k)
            AddAngle(K, P, j, k, i, T); // uhol pri j -> hrana (k,i)
            AddAngle(K, P, k, i, j, T); // uhol pri k -> hrana (i,j)
        }

        // uhol pri vrchole 'apex' prispieva ku hrane (p,q)
        private static void AddAngle(double[,] K, List<Vector3> P, int apex, int p, int q, double T)
        {
            Vector3 u = P[p] - P[apex];
            Vector3 v = P[q] - P[apex];
            double cross = Vector3.Cross(u, v).Length;
            if (cross < 1e-12) return;
            double cot = Vector3.Dot(u, v) / cross;
            double wgt = 0.5 * cot * T;
            K[p, q] -= wgt; K[q, p] -= wgt;
            K[p, p] += wgt; K[q, q] += wgt;
        }

        // |∇w| na trojuholníku z troch uzlových hodnôt (lineárne prvky)
        private static double GradMag(List<Vector3> P, int a, int b, int c, double[] w)
        {
            // lokálny 2D rám trojuholníka
            Vector3 pa = P[a], pb = P[b], pc = P[c];
            Vector3 e0 = pb - pa, e1 = pc - pa;
            double len0 = e0.Length;
            if (len0 < 1e-12) return 0;
            Vector3 ux = e0 * (1.0 / len0);
            double e1x = Vector3.Dot(e1, ux);
            Vector3 perp = e1 - ux * e1x;
            double e1y = perp.Length;
            if (e1y < 1e-12) return 0;
            // 2D súradnice: a=(0,0), b=(len0,0), c=(e1x,e1y)
            double area2 = len0 * e1y; // 2*plocha
            double wa = w[a], wb = w[b], wc = w[c];
            // gradient lineárnej (CST) funkcie cez tvarové koeficienty b_*, c_*
            double bA = (0 - e1y), bB = (e1y - 0), bC = 0;
            double cA = (e1x - len0), cB = (0 - e1x), cC = (len0 - 0);
            double gx = (bA * wa + bB * wb + bC * wc) / area2;
            double gy = (cA * wa + cB * wb + cC * wc) / area2;
            return Math.Sqrt(gx * gx + gy * gy);
        }

        private static double TriArea(Vector3 a, Vector3 b, Vector3 c)
            => 0.5 * Vector3.Cross(b - a, c - a).Length;

        private static int NearestVertex(List<Vector3> verts, Vector3 p)
        {
            int best = 0; double bd = double.MaxValue;
            for (int i = 0; i < verts.Count; i++)
            {
                double dd = (verts[i] - p).Length;
                if (dd < bd) { bd = dd; best = i; }
            }
            return best;
        }

        private static int FarthestCanonical(List<Vector3> cpos, Vector3 from)
        {
            int best = 0; double bd = -1;
            for (int i = 0; i < cpos.Count; i++)
            {
                double dd = (cpos[i] - from).Length;
                if (dd > bd) { bd = dd; best = i; }
            }
            return best;
        }

        // Hustá Gaussova eliminácia s čiastočným pivotom (rieši K x = b)
        private static double[] SolveLinear(double[,] A, double[] b)
        {
            int n = b.Length;
            // pracovné kópie
            double[,] M = (double[,])A.Clone();
            double[] x = (double[])b.Clone();
            for (int col = 0; col < n; col++)
            {
                // pivot
                int piv = col; double maxv = Math.Abs(M[col, col]);
                for (int r = col + 1; r < n; r++)
                {
                    double a = Math.Abs(M[r, col]);
                    if (a > maxv) { maxv = a; piv = r; }
                }
                if (piv != col)
                {
                    for (int c = 0; c < n; c++) { var tmp = M[col, c]; M[col, c] = M[piv, c]; M[piv, c] = tmp; }
                    var tb = x[col]; x[col] = x[piv]; x[piv] = tb;
                }
                double d = M[col, col];
                if (Math.Abs(d) < 1e-15) { M[col, col] = 1e-15; d = 1e-15; }
                // eliminácia
                for (int r = col + 1; r < n; r++)
                {
                    double factor = M[r, col] / d;
                    if (factor == 0) continue;
                    for (int c = col; c < n; c++) M[r, c] -= factor * M[col, c];
                    x[r] -= factor * x[col];
                }
            }
            // spätný chod
            for (int row = n - 1; row >= 0; row--)
            {
                double sum = x[row];
                for (int c = row + 1; c < n; c++) sum -= M[row, c] * x[c];
                x[row] = sum / M[row, row];
            }
            return x;
        }
    }
}
