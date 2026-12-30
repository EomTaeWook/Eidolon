using System.Numerics;

namespace Eidolon.Modeling
{
    // A connected group of patches that lies flat on the texture when seen from one side.
    internal class ModelingChart
    {
        public ModelingChart(ModelingSide side, List<int> patches, Vector2 minimum, Vector2 maximum)
        {
            Side = side;
            Patches = patches;
            Minimum = minimum;
            Maximum = maximum;
        }

        public ModelingSide Side
        {
            get;
        }

        public List<int> Patches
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
