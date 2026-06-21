using System;

namespace Soft3D
{
    // =============================================================
    //  KAMERA – kompletne definovaná v 3D scéne
    // -------------------------------------------------------------
    //  Position    : poloha oka (eye) vo svetových súradniciach X,Y,Z
    //  Yaw/Pitch/Roll : rotácia kamery okolo osí (v stupňoch v UI,
    //                   tu držané v radiánoch)
    //      Yaw   = otočenie okolo Y (pozeranie vľavo/vpravo)
    //      Pitch = otočenie okolo X (pozeranie hore/dole)
    //      Roll  = otočenie okolo Z (naklonenie hlavy)
    //  FovYdeg     : zorný uhol (field of view) vo vertikále
    //  Near/Far    : orezové roviny
    //
    //  POHĽADOVÁ MATICA (view) = inverzia svetovej transformácie
    //  kamery. Pre čistú rotáciu + posun platí:
    //      View = R^T * T(-position)
    // =============================================================

    public class Camera
    {
        public Vector3 Position = new Vector3(0, 2, 8);
        public double Yaw = 0;    // radiány
        public double Pitch = 0;
        public double Roll = 0;

        public double FovYdeg = 60;
        public double Near = 0.1;
        public double Far = 500.0;

        // Zložené otočenie kamery vo svete: Ry(yaw) * Rx(pitch) * Rz(roll)
        public Matrix4x4 RotationMatrix()
        {
            return Matrix4x4.RotationY(Yaw)
                 * Matrix4x4.RotationX(Pitch)
                 * Matrix4x4.RotationZ(Roll);
        }

        // Smerové vektory kamery (z otočenia). Forward je -Z v lokále kamery.
        public Vector3 Forward()
        {
            var R = RotationMatrix();
            return new Vector3(-R[0, 2], -R[1, 2], -R[2, 2]).Normalized();
        }
        public Vector3 Right()
        {
            var R = RotationMatrix();
            return new Vector3(R[0, 0], R[1, 0], R[2, 0]).Normalized();
        }
        public Vector3 Up()
        {
            var R = RotationMatrix();
            return new Vector3(R[0, 1], R[1, 1], R[2, 1]).Normalized();
        }

        public Matrix4x4 ViewMatrix()
        {
            // View = R^T * T(-pos)
            var Rt = RotationMatrix().Transposed();
            var T = Matrix4x4.Translation(-Position.X, -Position.Y, -Position.Z);
            return Rt * T;
        }

        public Matrix4x4 ProjectionMatrix(double aspect)
        {
            return Matrix4x4.Perspective(FovYdeg * Math.PI / 180.0, aspect, Near, Far);
        }

        // -------- POHYB / PANNING (relatívne k orientácii kamery) --------
        public void MoveForward(double d) => Position += Forward() * d;
        public void MoveRight(double d)   => Position += Right() * d;
        public void MoveUp(double d)      => Position += Up() * d;

        // Panning vo svetových osiach (absolútne)
        public void MoveWorld(double dx, double dy, double dz)
            => Position += new Vector3(dx, dy, dz);
    }
}
