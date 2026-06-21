using System;
using System.Collections.Generic;
using System.Drawing;

namespace Soft3D
{
    // =============================================================
    //  ŠTRUKTÚRA MODELU
    // -------------------------------------------------------------
    //  Model je definovaný ako:
    //    1) zoznam VERTEXOV (bodov v lokálnom priestore modelu)
    //    2) zoznam TROJUHOLNÍKOV (simplexov) – každý trojuholník
    //       je trojica INDEXOV do zoznamu vertexov + farba.
    //
    //  Trojuholník je najmenšia zobraziteľná časť (simplex).
    //  Zložitejšie plochy sa skladajú z trojuholníkov:
    //    - 1 štvorec (quad)  = 2 trojuholníky
    //    - 1 kocka           = 6 stien * 2 = 12 trojuholníkov
    //
    //  PORADIE VERTEXOV v trojuholníku (winding) sa berie proti
    //  smeru hodinových ručičiek (CCW) pri pohľade z vonkajšej
    //  strany – využíva sa na voliteľné orezanie zadných stien.
    //
    //  Model má aj vlastnú transformáciu (Position/Rotation/Scale),
    //  takže ten istý mesh sa dá umiestniť kdekoľvek v scéne.
    // =============================================================

    public struct Tri
    {
        public int A, B, C;   // indexy vertexov
        public Color Color;   // plná farba plôšky
        public Vector2 UvA, UvB, UvC;  // textúrne súradnice rohov (0..1)

        // bez UV – predvolené (pre voľné trojuholníky bez parametrizácie)
        public Tri(int a, int b, int c, Color col)
        {
            A = a; B = b; C = c; Color = col;
            UvA = new Vector2(0, 0); UvB = new Vector2(1, 0); UvC = new Vector2(1, 1);
        }

        // s explicitnými UV
        public Tri(int a, int b, int c, Color col, Vector2 uvA, Vector2 uvB, Vector2 uvC)
        {
            A = a; B = b; C = c; Color = col;
            UvA = uvA; UvB = uvB; UvC = uvC;
        }
    }

    public class Model3D
    {
        public List<Vector3> Vertices = new List<Vector3>();
        public List<Tri> Triangles = new List<Tri>();

        // Lokálna transformácia modelu (v stupňoch pre rotáciu)
        public Vector3 Position = new Vector3(0, 0, 0);
        public Vector3 RotationDeg = new Vector3(0, 0, 0);
        public Vector3 Scale = new Vector3(1, 1, 1);

        public Matrix4x4 WorldMatrix()
        {
            var t = Matrix4x4.Translation(Position.X, Position.Y, Position.Z);
            var rx = Matrix4x4.RotationX(RotationDeg.X * Math.PI / 180.0);
            var ry = Matrix4x4.RotationY(RotationDeg.Y * Math.PI / 180.0);
            var rz = Matrix4x4.RotationZ(RotationDeg.Z * Math.PI / 180.0);
            var s = Matrix4x4.Scale(Scale.X, Scale.Y, Scale.Z);
            // poradie: najprv škála, potom rotácia, potom posun
            return t * (ry * rx * rz) * s;
        }

        // Inverzia svetovej transformácie: world -> local.
        // World = T · R · S  =>  inv = S⁻¹ · Rᵀ · T(-pos)
        public Vector3 WorldToLocal(Vector3 wpt)
        {
            var rx = Matrix4x4.RotationX(RotationDeg.X * Math.PI / 180.0);
            var ry = Matrix4x4.RotationY(RotationDeg.Y * Math.PI / 180.0);
            var rz = Matrix4x4.RotationZ(RotationDeg.Z * Math.PI / 180.0);
            var invR = (ry * rx * rz).Transposed();
            var invT = Matrix4x4.Translation(-Position.X, -Position.Y, -Position.Z);
            var sx = Math.Abs(Scale.X) < 1e-9 ? 1 : 1.0 / Scale.X;
            var sy = Math.Abs(Scale.Y) < 1e-9 ? 1 : 1.0 / Scale.Y;
            var sz = Math.Abs(Scale.Z) < 1e-9 ? 1 : 1.0 / Scale.Z;
            var invS = Matrix4x4.Scale(sx, sy, sz);
            return (invS * invR * invT).TransformPoint(wpt);
        }

        // Prefarbí všetky plôšky na jednu farbu (volá sa z UI)
        public void SetAllColors(Color c)
        {
            for (int i = 0; i < Triangles.Count; i++)
            {
                var tri = Triangles[i];
                tri.Color = c;
                Triangles[i] = tri;
            }
        }

        // Pomocník: pridá quad (štvoruholník) ako 2 trojuholníky.
        // Vrcholy zadané CCW: a-b-c-d. Predvolene sa na štvorec mapuje celá textúra.
        public void AddQuad(int a, int b, int c, int d, Color col)
        {
            AddQuad(a, b, c, d, col,
                new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1));
        }

        // Variant s explicitnými UV pre rohy (pre parametrické plochy:
        // guľa, valec, rovina, rotačná plocha – aby textúra plynulo prešla cez povrch).
        public void AddQuad(int a, int b, int c, int d, Color col,
                            Vector2 uvA, Vector2 uvB, Vector2 uvC, Vector2 uvD)
        {
            Triangles.Add(new Tri(a, b, c, col, uvA, uvB, uvC));
            Triangles.Add(new Tri(a, c, d, col, uvA, uvC, uvD));
        }
    }

    // =============================================================
    //  TOVÁREŇ MODELOV – 5 základných + 2 zložité ukážky
    // =============================================================
    public static class ModelFactory
    {
        public static readonly string[] Names =
        {
            "Kocka", "Valec", "Guľa", "Pyramída", "Rovina (plane)", "Pohár", "Čajník"
        };

        public static Model3D Create(string name, Color col)
        {
            switch (name)
            {
                case "Kocka":          return Cube(col);
                case "Valec":          return Cylinder(col, 32);
                case "Guľa":           return Sphere(col, 24, 16);
                case "Pyramída":       return Pyramid(col);
                case "Rovina (plane)": return Plane(col, 6, 6, 4);
                case "Pohár":          return Cup(col, 32);
                case "Čajník":         return Teapot(col, 32);
                default:               return Cube(col);
            }
        }

        // ---------------- KOCKA: 8 vertexov, 12 trojuholníkov ----------------
        public static Model3D Cube(Color col)
        {
            var m = new Model3D();
            m.Vertices.AddRange(new[]
            {
                new Vector3(-1,-1,-1), new Vector3( 1,-1,-1),
                new Vector3( 1, 1,-1), new Vector3(-1, 1,-1),
                new Vector3(-1,-1, 1), new Vector3( 1,-1, 1),
                new Vector3( 1, 1, 1), new Vector3(-1, 1, 1),
            });
            // každá stena = quad = 2 trojuholníky
            m.AddQuad(0, 3, 2, 1, col); // zadná  (-Z)
            m.AddQuad(4, 5, 6, 7, col); // predná (+Z)
            m.AddQuad(0, 4, 7, 3, col); // ľavá   (-X)
            m.AddQuad(1, 2, 6, 5, col); // pravá  (+X)
            m.AddQuad(3, 7, 6, 2, col); // horná  (+Y)
            m.AddQuad(0, 1, 5, 4, col); // dolná  (-Y)
            return m;
        }

        // ---------------- PYRAMÍDA: štvorcová podstava + vrchol ----------------
        public static Model3D Pyramid(Color col)
        {
            var m = new Model3D();
            m.Vertices.AddRange(new[]
            {
                new Vector3(-1, 0, -1), // 0
                new Vector3( 1, 0, -1), // 1
                new Vector3( 1, 0,  1), // 2
                new Vector3(-1, 0,  1), // 3
                new Vector3( 0, 1.6,0), // 4 vrchol
            });
            // boky
            m.Triangles.Add(new Tri(0, 4, 1, col));
            m.Triangles.Add(new Tri(1, 4, 2, col));
            m.Triangles.Add(new Tri(2, 4, 3, col));
            m.Triangles.Add(new Tri(3, 4, 0, col));
            // podstava (2 trojuholníky)
            m.AddQuad(0, 1, 2, 3, col);
            return m;
        }

        // ---------------- ROVINA: mriežka cols x rows quadov ----------------
        public static Model3D Plane(Color col, int cols, int rows, double size)
        {
            var m = new Model3D();
            for (int z = 0; z <= rows; z++)
                for (int x = 0; x <= cols; x++)
                {
                    double px = (x / (double)cols - 0.5) * 2 * size;
                    double pz = (z / (double)rows - 0.5) * 2 * size;
                    m.Vertices.Add(new Vector3(px, 0, pz));
                }
            int stride = cols + 1;
            for (int z = 0; z < rows; z++)
                for (int x = 0; x < cols; x++)
                {
                    int i0 = z * stride + x;
                    int i1 = i0 + 1;
                    int i2 = i0 + stride + 1;
                    int i3 = i0 + stride;
                    double u0 = x / (double)cols, u1 = (x + 1) / (double)cols;
                    double v0 = z / (double)rows, v1 = (z + 1) / (double)rows;
                    m.AddQuad(i0, i1, i2, i3, col,
                        new Vector2(u0, v0), new Vector2(u1, v0),
                        new Vector2(u1, v1), new Vector2(u0, v1));
                }
            return m;
        }

        // ---------------- VALEC: plášť + 2 viečka ----------------
        public static Model3D Cylinder(Color col, int seg)
        {
            var m = new Model3D();
            double r = 1, h = 1.2;
            // vrchné a spodné kruhy
            for (int i = 0; i < seg; i++)
            {
                double a = 2 * Math.PI * i / seg;
                m.Vertices.Add(new Vector3(r * Math.Cos(a), -h, r * Math.Sin(a))); // dole
                m.Vertices.Add(new Vector3(r * Math.Cos(a),  h, r * Math.Sin(a))); // hore
            }
            int cBot = m.Vertices.Count; m.Vertices.Add(new Vector3(0, -h, 0));
            int cTop = m.Vertices.Count; m.Vertices.Add(new Vector3(0,  h, 0));

            for (int i = 0; i < seg; i++)
            {
                int i0 = (i * 2) % (seg * 2);
                int i1 = ((i + 1) % seg) * 2;
                int b0 = i0, t0 = i0 + 1, b1 = i1, t1 = i1 + 1;
                double u0 = i / (double)seg, u1 = (i + 1) / (double)seg;
                // plášť (u okolo, v po výške)
                m.AddQuad(b0, b1, t1, t0, col,
                    new Vector2(u0, 0), new Vector2(u1, 0),
                    new Vector2(u1, 1), new Vector2(u0, 1));
                // spodné viečko
                m.Triangles.Add(new Tri(cBot, b1, b0, col));
                // vrchné viečko
                m.Triangles.Add(new Tri(cTop, t0, t1, col));
            }
            return m;
        }

        // ---------------- GUĽA: UV sphere (stacks x slices) ----------------
        public static Model3D Sphere(Color col, int slices, int stacks)
        {
            var m = new Model3D();
            double r = 1.3;
            for (int i = 0; i <= stacks; i++)
            {
                double phi = Math.PI * i / stacks;       // 0..PI
                double y = r * Math.Cos(phi);
                double ring = r * Math.Sin(phi);
                for (int j = 0; j <= slices; j++)
                {
                    double th = 2 * Math.PI * j / slices;
                    m.Vertices.Add(new Vector3(ring * Math.Cos(th), y, ring * Math.Sin(th)));
                }
            }
            int stride = slices + 1;
            for (int i = 0; i < stacks; i++)
                for (int j = 0; j < slices; j++)
                {
                    int i0 = i * stride + j;
                    int i1 = i0 + 1;
                    int i2 = i0 + stride + 1;
                    int i3 = i0 + stride;
                    double u0 = j / (double)slices, u1 = (j + 1) / (double)slices;
                    double v0 = i / (double)stacks, v1 = (i + 1) / (double)stacks;
                    m.AddQuad(i0, i1, i2, i3, col,
                        new Vector2(u0, v0), new Vector2(u1, v0),
                        new Vector2(u1, v1), new Vector2(u0, v1));
                }
            return m;
        }

        // ---------------------------------------------------------
        //  ROTAČNÁ PLOCHA – generická pomôcka pre zložité modely.
        //  Z profilu (polomer r v danej výške y) vytvorí teleso
        //  rotáciou okolo osi Y. Takto vieme jednoducho spraviť
        //  pohár, vázu, čajník... len zmenou profilu.
        // ---------------------------------------------------------
        private static Model3D Revolve(Vector3[] profile, int seg, Color col, bool capBottom)
        {
            var m = new Model3D();
            int n = profile.Length;
            for (int i = 0; i < seg; i++)
            {
                double a = 2 * Math.PI * i / seg;
                double ca = Math.Cos(a), sa = Math.Sin(a);
                for (int k = 0; k < n; k++)
                {
                    double r = profile[k].X;
                    double y = profile[k].Y;
                    m.Vertices.Add(new Vector3(r * ca, y, r * sa));
                }
            }
            for (int i = 0; i < seg; i++)
            {
                int next = (i + 1) % seg;
                double u0 = i / (double)seg, u1 = (i + 1) / (double)seg;
                for (int k = 0; k < n - 1; k++)
                {
                    int a0 = i * n + k;
                    int a1 = i * n + k + 1;
                    int b0 = next * n + k;
                    int b1 = next * n + k + 1;
                    double v0 = k / (double)(n - 1), v1 = (k + 1) / (double)(n - 1);
                    m.AddQuad(a0, b0, b1, a1, col,
                        new Vector2(u0, v0), new Vector2(u1, v0),
                        new Vector2(u1, v1), new Vector2(u0, v1));
                }
            }
            if (capBottom)
            {
                int cBot = m.Vertices.Count; m.Vertices.Add(new Vector3(0, profile[0].Y, 0));
                for (int i = 0; i < seg; i++)
                {
                    int next = (i + 1) % seg;
                    m.Triangles.Add(new Tri(cBot, i * n, next * n, col));
                }
            }
            return m;
        }

        // ---------------- POHÁR (rotačná plocha) ----------------
        public static Model3D Cup(Color col, int seg)
        {
            // profil zdola nahor: (polomer, výška)
            var profile = new[]
            {
                new Vector3(0.0,  -1.2, 0), // stred dna
                new Vector3(0.7,  -1.2, 0), // okraj dna
                new Vector3(0.75, -0.6, 0),
                new Vector3(0.85,  0.2, 0),
                new Vector3(0.95,  1.0, 0),
                new Vector3(1.0,   1.2, 0), // vrchný okraj
            };
            return Revolve(profile, seg, col, true);
        }

        // ---------------- ČAJNÍK (zjednodušený, rotačná plocha) ----------------
        // Nie je to slávny Utah teapot (ten potrebuje Bézier plochy a držadlo
        // + hubicu), ale baňaté telo s viečkom – rozoznateľný tvar čajníka.
        public static Model3D Teapot(Color col, int seg)
        {
            var profile = new[]
            {
                new Vector3(0.0,  -1.0, 0),
                new Vector3(0.9,  -1.0, 0),
                new Vector3(1.3,  -0.6, 0),
                new Vector3(1.5,   0.0, 0), // najširšie baňaté telo
                new Vector3(1.3,   0.5, 0),
                new Vector3(0.8,   0.8, 0), // zúženie – krk
                new Vector3(0.85,  0.9, 0),
                new Vector3(0.4,   1.0, 0), // viečko
                new Vector3(0.0,   1.05,0),
            };
            return Revolve(profile, seg, col, true);
        }
    }
}
