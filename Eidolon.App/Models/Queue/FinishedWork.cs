namespace Eidolon.App.Presenters
{
    public class FinishedWork
    {
        public string RequestId { get; }
        public string Title { get; }
        public StudioWorkState State { get; }
        public Exception Failure { get; }

        public FinishedWork(string requestId, string title, StudioWorkState state, Exception failure)
        {
            RequestId = requestId;
            Title = title;
            State = state;
            Failure = failure;
        }
    }
}
