namespace Eidolon.Modeling
{
    internal class ModelingPlanException : Exception
    {
        public ModelingPlanException(IReadOnlyList<string> problems) : base(string.Join(Environment.NewLine, problems))
        {
            Problems = problems;
        }

        public IReadOnlyList<string> Problems
        {
            get;
        }
    }
}
