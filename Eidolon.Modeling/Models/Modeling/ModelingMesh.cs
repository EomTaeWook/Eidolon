using System.Numerics;

namespace Eidolon.Modeling
{
    internal class ModelingMesh
    {
        public const float DefaultGloss = 0.25f;

        public ModelingMesh(string name, Vector3 color, Vector3[] vertices, int[] indices, int[] faces, Vector3[] normals)
        {
            Name = name;
            Color = color;
            Vertices = vertices;
            Indices = indices;
            Faces = faces;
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

        public float Gloss
        {
            get;
            init;
        } = DefaultGloss;

        public bool IsMetal
        {
            get;
            init;
        }

        public Vector3[] Vertices
        {
            get;
        }

        public int[] Indices
        {
            get;
        }

        // Four corners per face. The last corner of a triangle is -1.
        public int[] Faces
        {
            get;
        }

        public Vector3[] Normals
        {
            get;
        }

        // Empty unless the part is painted. The origin is the top left corner of the texture.
        public Vector2[] TextureCoordinates
        {
            get;
            init;
        } = Array.Empty<Vector2>();

        // One texture coordinate number for each entry of Indices.
        public int[] TextureIndices
        {
            get;
            init;
        } = Array.Empty<int>();

        // One texture coordinate number for each entry of Faces.
        public int[] TextureFaces
        {
            get;
            init;
        } = Array.Empty<int>();
    }
}
