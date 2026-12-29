namespace Eidolon.Modeling
{
    internal class ModelingDraft
    {
        public ModelingDraft(string directoryPath, int projectVersion, int triangleCount, int faceCount, int quadCount, IReadOnlyList<string> notes)
        {
            DirectoryPath = directoryPath;
            ProjectVersion = projectVersion;
            TriangleCount = triangleCount;
            FaceCount = faceCount;
            QuadCount = quadCount;
            Notes = notes;
        }

        public string DirectoryPath
        {
            get;
        }

        public int ProjectVersion
        {
            get;
        }

        public int TriangleCount
        {
            get;
        }

        public int FaceCount
        {
            get;
        }

        public int QuadCount
        {
            get;
        }

        public IReadOnlyList<string> Notes
        {
            get;
        }
    }
}
