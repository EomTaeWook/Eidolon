namespace Eidolon.Modeling
{
    public class ModelingInput
    {
        public ModelingInput(string codexExecutablePath, string codexModel, string codexReasoningEffort, string outputDirectory,string sourceProjectPath, string instructions, IReadOnlyList<ModelingReference> references, int maximumTriangleCount = 0, ModelingAgent agent = ModelingAgent.Codex, string partsProjectPath = "", string engineInstallDirectory = "")
        {
            ArgumentOutOfRangeException.ThrowIfNegative(maximumTriangleCount);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(maximumTriangleCount, 1_000_000);
            CodexExecutablePath = codexExecutablePath;
            CodexModel = codexModel;
            CodexReasoningEffort = codexReasoningEffort;
            EngineInstallDirectory = engineInstallDirectory;
            OutputDirectory = outputDirectory;
            SourceProjectPath = sourceProjectPath ?? string.Empty;
            PartsProjectPath = partsProjectPath ?? string.Empty;
            Instructions = instructions;
            References = references.ToArray();
            MaximumTriangleCount = maximumTriangleCount;
            Agent = agent;
        }

        public string CodexExecutablePath
        {
            get;
        }

        public string CodexModel
        {
            get;
        }

        public string CodexReasoningEffort
        {
            get;
        }

        public string EngineInstallDirectory
        {
            get;
        }

        public string OutputDirectory
        {
            get;
        }

        public string SourceProjectPath
        {
            get;
        }

        public string PartsProjectPath
        {
            get;
        }

        public string Instructions
        {
            get;
        }

        public IReadOnlyList<ModelingReference> References
        {
            get;
        }

        public int MaximumTriangleCount
        {
            get;
        }

        public ModelingAgent Agent
        {
            get;
        }
    }
}
