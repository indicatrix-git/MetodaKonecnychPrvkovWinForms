using System;

namespace Soft3D
{
    // =============================================================
    //  ZÁKLADNÁ ALGEBRA / ANALYTICKÁ GEOMETRIA V PRIESTORE
    // -------------------------------------------------------------
    //  Celá grafika stojí len na týchto dvoch typoch + matematike.
    //  Žiadny DirectX / OpenGL – iba vektory a matice 4x4.
    //
    //  Konvencia: STĹPCOVÉ vektory, transformácia = M * v
    //  (out[i] = suma_j M[i,j] * v[j]). Súradnicový systém je
    //  pravotočivý, kamera sa pozerá v smere -Z (ako v OpenGL).
    // =============================================================

    public struct Vector3
    {
        public double X, Y, Z;

        public Vector3(double x, double y, double z) { X = x; Y = y; Z = z; }

        public static Vector3 operator +(Vector3 a, Vector3 b) => new Vector3(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static Vector3 operator -(Vector3 a, Vector3 b) => new Vector3(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static Vector3 operator *(Vector3 a, double s)  => new Vector3(a.X * s, a.Y * s, a.Z * s);
        public static Vector3 operator *(double s, Vector3 a)  => a * s;

        public double Length => Math.Sqrt(X * X + Y * Y + Z * Z);

        public Vector3 Normalized()
        {
            double l = Length;
            if (l < 1e-12) return new Vector3(0, 0, 0);
            return new Vector3(X / l, Y / l, Z / l);
        }

        public static double Dot(Vector3 a, Vector3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

        public static Vector3 Cross(Vector3 a, Vector3 b) => new Vector3(
            a.Y * b.Z - a.Z * b.Y,
            a.Z * b.X - a.X * b.Z,
            a.X * b.Y - a.Y * b.X);
    }

    // 2D vektor – používa sa pre textúrne (UV) súradnice
    public struct Vector2
    {
        public double X, Y;
        public Vector2(double x, double y) { X = x; Y = y; }
    }

    // Matica 4x4 uložená riadkovo: m[row*4 + col]
    public struct Matrix4x4
    {
        public double[] M; // dĺžka 16

        public static Matrix4x4 Identity()
        {
            var r = new Matrix4x4 { M = new double[16] };
            r.M[0] = r.M[5] = r.M[10] = r.M[15] = 1.0;
            return r;
        }

        public double this[int row, int col]
        {
            get => M[row * 4 + col];
            set => M[row * 4 + col] = value;
        }

        // Násobenie matíc: (A*B)
        public static Matrix4x4 operator *(Matrix4x4 a, Matrix4x4 b)
        {
            var r = new Matrix4x4 { M = new double[16] };
            for (int i = 0; i < 4; i++)
                for (int j = 0; j < 4; j++)
                {
                    double s = 0;
                    for (int k = 0; k < 4; k++)
                        s += a.M[i * 4 + k] * b.M[k * 4 + j];
                    r.M[i * 4 + j] = s;
                }
            return r;
        }

        // Transformácia bodu (homogénne, w=1). Vracia aj w pre perspektívne delenie.
        public void Transform(Vector3 v, out double x, out double y, out double z, out double w)
        {
            x = M[0] * v.X + M[1] * v.Y + M[2]  * v.Z + M[3];
            y = M[4] * v.X + M[5] * v.Y + M[6]  * v.Z + M[7];
            z = M[8] * v.X + M[9] * v.Y + M[10] * v.Z + M[11];
            w = M[12] * v.X + M[13] * v.Y + M[14] * v.Z + M[15];
        }

        // Transformácia bodu s w=1 (bez perspektívneho delenia) – pre svetové/pohľadové súradnice.
        public Vector3 TransformPoint(Vector3 v)
        {
            Transform(v, out double x, out double y, out double z, out double w);
            return new Vector3(x, y, z);
        }

        // -------- Stavebné matice --------

        public static Matrix4x4 Translation(double tx, double ty, double tz)
        {
            var r = Identity();
            r[0, 3] = tx; r[1, 3] = ty; r[2, 3] = tz;
            return r;
        }

        public static Matrix4x4 Scale(double sx, double sy, double sz)
        {
            var r = Identity();
            r[0, 0] = sx; r[1, 1] = sy; r[2, 2] = sz;
            return r;
        }

        public static Matrix4x4 RotationX(double a)
        {
            double c = Math.Cos(a), s = Math.Sin(a);
            var r = Identity();
            r[1, 1] = c; r[1, 2] = -s;
            r[2, 1] = s; r[2, 2] = c;
            return r;
        }

        public static Matrix4x4 RotationY(double a)
        {
            double c = Math.Cos(a), s = Math.Sin(a);
            var r = Identity();
            r[0, 0] = c;  r[0, 2] = s;
            r[2, 0] = -s; r[2, 2] = c;
            return r;
        }

        public static Matrix4x4 RotationZ(double a)
        {
            double c = Math.Cos(a), s = Math.Sin(a);
            var r = Identity();
            r[0, 0] = c; r[0, 1] = -s;
            r[1, 0] = s; r[1, 1] = c;
            return r;
        }

        public Matrix4x4 Transposed()
        {
            var r = new Matrix4x4 { M = new double[16] };
            for (int i = 0; i < 4; i++)
                for (int j = 0; j < 4; j++)
                    r[i, j] = this[j, i];
            return r;
        }

        // ---------------------------------------------------------
        //  PERSPEKTÍVNA (STREDOVÁ) PROJEKČNÁ MATICA
        // ---------------------------------------------------------
        //  Toto je jadro stredového premietania. Vďaka deleniu w
        //  (perspektívne delenie) vznikajú úbežníky automaticky.
        //  Ak kamera nie je rovnobežná so žiadnou osou modelu,
        //  vzniknú 3 úbežníky (3-point perspective) prirodzene –
        //  nemusíme ich počítať zvlášť, sú dôsledkom tejto matice.
        // ---------------------------------------------------------
        public static Matrix4x4 Perspective(double fovYrad, double aspect, double near, double far)
        {
            double t = 1.0 / Math.Tan(fovYrad / 2.0);
            var r = new Matrix4x4 { M = new double[16] };
            r[0, 0] = t / aspect;
            r[1, 1] = t;
            r[2, 2] = (far + near) / (near - far);
            r[2, 3] = (2.0 * far * near) / (near - far);
            r[3, 2] = -1.0; // sem ide -z do w → delenie hĺbkou
            return r;
        }
    }
}
