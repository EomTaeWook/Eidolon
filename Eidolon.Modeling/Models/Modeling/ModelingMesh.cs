using System.Numerics;

namespace Eidolon.Modeling
{
    internal class ModelingMesh
    {
        public ModelingMesh(string name, Vector3 color, Vector3[] vertices, int[] indices, Vector3[] normals)
        {
            Name = name;
            Color = color;
            Vertices = vertices;
            Indices = indices;
            Normals = normals;
        }

        public string Name
        {
            get;
        }

        public Vector3 Color
        {
            get;
        }

        public Vector3[] Vertices
        {
            get;
        }

        public int[] Indices
        {
            get;
        }

        public Vector3[] Normals
        {
            get;
        }
    }
}
