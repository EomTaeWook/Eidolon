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

        public string ObjPath
        {
            get;
            internal init;
        } = string.Empty;

        public string MaterialPath
        {
            get;
            internal init;
        } = string.Empty;

        // The image that the material file reads. Empty when no part has painted marks.
        public string TexturePath
        {
            get;
            internal init;
        } = string.Empty;

        public IReadOnlyList<string> RenderPaths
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
            internal init;
        }

        public int QuadCount
        {
            get;
            internal init;
        }

        public ModelingFaceType FaceType
        {
            get;
            internal init;
        }

        public int MaximumTriangleCount
        {
            get;
            internal init;
        }

        public int MaximumReviewRounds
        {
            get;
            internal init;
        } = ModelingInput.ReviewRoundLimit;

        public int Revision
        {
            get;
            internal init;
        } = 1;

        public string Instructions
        {
            get;
            internal init;
        } = string.Empty;

        public IReadOnlyList<string> PreviousInstructions
        {
            get;
            internal init;
        } = Array.Empty<string>();

        public IReadOnlyList<ModelingReference> References
        {
            get;
            internal init;
        } = Array.Empty<ModelingReference>();

        public string SourceProjectPath
        {
            get;
            internal init;
        } = string.Empty;

        public string PartsProjectPath
        {
            get;
            internal init;
        } = string.Empty;

        public DateTime CompletedAtUtc
        {
            get;
            internal init;
        }

        public bool IsPreview
        {
            get;
            internal init;
        }

        public bool ReviewIncomplete
        {
            get;
            internal init;
        }

        public bool ReviewStopped
        {
            get;
            internal init;
        }
    }
}
