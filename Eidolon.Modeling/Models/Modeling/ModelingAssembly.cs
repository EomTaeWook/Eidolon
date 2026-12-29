namespace Eidolon.Modeling
{
    internal class ModelingAssembly
    {
        public ModelingAssembly(IReadOnlyList<ModelingMesh> meshes, ModelingTexture texture, IReadOnlyList<string> notes)
        {
            Meshes = meshes;
            Texture = texture;
            Notes = notes;
        }

        public IReadOnlyList<ModelingMesh> Meshes
        {
            get;
        }

        // Null when no part has painted marks.
        public ModelingTexture Texture
        {
            get;
        }

        // Budget reductions and marks without effect. The next review reads them.
        public IReadOnlyList<string> Notes
        {
            get;
        }
    }
}
