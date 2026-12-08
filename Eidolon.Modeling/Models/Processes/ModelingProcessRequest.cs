namespace Eidolon.Modeling
{
    public class ModelingProcessRequest
    {
        public ModelingProcessRequest(string executable, IReadOnlyList<string> arguments, string workingDirectory, string logPath, string standardInput)
        {
            Executable = executable;
            Arguments = arguments;
            WorkingDirectory = workingDirectory;
            LogPath = logPath;
            StandardInput = standardInput;
        }

        public string Executable
        {
            get;
        }

        public IReadOnlyList<string> Arguments
        {
            get;
        }

        public string WorkingDirectory
        {
            get;
        }

        public string LogPath
        {
            get;
        }

        public string StandardInput
        {
            get;
        }

    }
}
