namespace Eidolon.Modeling
{
    public class ModelingProgress
    {
        public ModelingProgress(ModelingStage stage, ModelingResult preview = null)
        {
            Stage = stage;
            Preview = preview;
        }

        public ModelingStage Stage
        {
            get;
        }

        public ModelingResult Preview
        {
            get;
        }
    }
}
