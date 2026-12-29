using System.Numerics;

namespace Eidolon.Modeling
{
    internal static class ModelingProjection
    {
        public const int SideCount = 6;

        // X and Y are the two plane axes. Z grows toward the viewer of that side.
        public static Vector3 Project(ModelingSide side, Vector3 point)
        {
            switch (side)
            {
                case ModelingSide.Front:
                    return point;
                case ModelingSide.Back:
                    return new Vector3(point.X, point.Y, -point.Z);
                case ModelingSide.Left:
                    return new Vector3(point.Z, point.Y, point.X);
                case ModelingSide.Right:
                    return new Vector3(point.Z, point.Y, -point.X);
                case ModelingSide.Top:
                    return new Vector3(point.X, point.Z, point.Y);
                default:
                    return new Vector3(point.X, point.Z, -point.Y);
            }
        }

        public static bool FindWeights(Vector2 first, Vector2 second, Vector2 third, Vector2 point, float margin, out Vector3 weights)
        {
            weights = Vector3.Zero;
            float area = Cross(second - first, third - first);
            if (MathF.Abs(area) < 1e-12f)
            {
                return false;
            }
            float secondWeight = Cross(point - first, third - first) / area;
            if (secondWeight < margin)
            {
                return false;
            }
            float thirdWeight = Cross(second - first, point - first) / area;
            if (thirdWeight < margin)
            {
                return false;
            }
            float firstWeight = 1 - secondWeight - thirdWeight;
            if (firstWeight < margin)
            {
                return false;
            }
            weights = new Vector3(firstWeight, secondWeight, thirdWeight);
            return true;
        }

        private static float Cross(Vector2 first, Vector2 second)
        {
            return first.X * second.Y - first.Y * second.X;
        }
    }
}
