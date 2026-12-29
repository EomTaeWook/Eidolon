namespace Eidolon.Modeling
{
    internal class ModelingDetailStep
    {
        public ModelingDetailStep(int segments, int level, long triangleCount, float error)
        {
            Segments = segments;
            Level = level;
            TriangleCount = triangleCount;
            Error = error;
        }

        // Zero when the part has no radial segments.
        public int Segments
        {
            get;
        }

        public int Level
        {
            get;
        }

        public long TriangleCount
        {
            get;
        }

        public float Error
        {
            get;
        }
    }
}
