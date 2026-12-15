namespace Eidolon.Modeling
{
    public class ModelingResult
    {
        public ModelingResult(string directoryPath, string projectPath, string glbPath, IReadOnlyList<string> renderPaths, int triangleCount)
        {
            DirectoryPath = directoryPath;
            ProjectPath = projectPath;
            GlbPath = glbPath;
            RenderPaths = renderPaths;
            TriangleCount = triangleCount;
        }

        public string DirectoryPath
        {
            get;
        }

        public string ProjectPath
        {
            get;
        }

        public string GlbPath
        {
            get;
        }

        public IReadOnlyList<string> RenderPaths
        {
            get;
        }

        public int TriangleCount
        {
            get;
        }

        public bool ReviewIncomplete
        {
            get;
            internal init;
        }

    }
}
