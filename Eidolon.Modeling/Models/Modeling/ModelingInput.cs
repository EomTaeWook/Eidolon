namespace Eidolon.Modeling
{
    public class ModelingInput
    {
        public const int ReviewRoundLimit = 2;
        private const int MaximumPreviousInstructions = 20;

        public ModelingInput(string codexExecutablePath, string codexModel, string codexReasoningEffort, string outputDirectory, string sourceProjectPath, string instructions, IReadOnlyList<ModelingReference> references, int maximumTriangleCount = 0, ModelingAgent agent = ModelingAgent.Codex, string partsProjectPath = "", string engineInstallDirectory = "", ModelingFaceType faceType = ModelingFaceType.Triangle, int maximumReviewRounds = ReviewRoundLimit, bool isFeedback = false)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(maximumTriangleCount);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(maximumTriangleCount, 1_000_000);
            ArgumentOutOfRangeException.ThrowIfNegative(maximumReviewRounds);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(maximumReviewRounds, ReviewRoundLimit);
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
            FaceType = faceType;
            MaximumReviewRounds = maximumReviewRounds;
            IsFeedback = isFeedback;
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

        public ModelingFaceType FaceType
        {
            get;
        }

        public int MaximumReviewRounds
        {
            get;
        }

        // Feedback reuses the reference images and earlier requests recorded with the source result.
        public bool IsFeedback
        {
            get;
        }

        internal int Revision
        {
            get;
            private init;
        } = 1;

        internal IReadOnlyList<string> PreviousInstructions
        {
            get;
            private init;
        } = Array.Empty<string>();

        internal ModelingInput ContinueFrom(ModelingResult source)
        {
            IReadOnlyList<ModelingReference> references = References;
            if (references.Count == 0)
            {
                references = source.References;
            }
            List<string> previousInstructions = new(source.PreviousInstructions);
            if (string.IsNullOrWhiteSpace(source.Instructions) == false)
            {
                previousInstructions.Add(source.Instructions);
            }
            return CopyWithHistory(references, source.Revision + 1, previousInstructions.TakeLast(MaximumPreviousInstructions));
        }

        internal ModelingInput RemoveOldestInstructions()
        {
            return CopyWithHistory(References, Revision, PreviousInstructions.Skip(1));
        }

        private ModelingInput CopyWithHistory(IReadOnlyList<ModelingReference> references, int revision, IEnumerable<string> previousInstructions)
        {
            return new ModelingInput(CodexExecutablePath, CodexModel, CodexReasoningEffort, OutputDirectory, SourceProjectPath, Instructions, references, MaximumTriangleCount, Agent, PartsProjectPath, EngineInstallDirectory, FaceType, MaximumReviewRounds, IsFeedback)
            {
                Revision = revision,
                PreviousInstructions = previousInstructions.ToArray()
            };
        }
    }
}
