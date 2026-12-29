using System.Numerics;

namespace Eidolon.Modeling
{
    // A connected group of faces that lies flat on the texture when seen from one side.
    internal class ModelingChart
    {
        public ModelingChart(ModelingSide side, List<int> faces, Vector2 minimum, Vector2 maximum)
        {
            Side = side;
            Faces = faces;
            Minimum = minimum;
            Maximum = maximum;
        }

        public ModelingSide Side
        {
            get;
        }

        public List<int> Faces
        {
            get;
        }

        public Vector2 Minimum
        {
            get;
        }

        public Vector2 Maximum
        {
            get;
        }

        public int X
        {
            get;
            set;
        }

        public int Y
        {
            get;
            set;
        }

        public int Width
        {
            get;
            set;
        }

        public int Height
        {
            get;
            set;
        }
    }
}
