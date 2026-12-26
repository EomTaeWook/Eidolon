using Eidolon.Core.Application;

namespace Eidolon.App.Presenters
{
    public class WorkSnapshot
    {
        public IReadOnlyList<WorkRequest> PendingRequests { get; }
        public IReadOnlyList<WorkRequest> RunningRequests { get; }
        public IReadOnlyList<FinishedWork> RecentWorks { get; }

        public WorkSnapshot(IReadOnlyList<WorkRequest> pendingRequests, IReadOnlyList<WorkRequest> runningRequests, IReadOnlyList<FinishedWork> recentWorks)
        {
            PendingRequests = pendingRequests;
            RunningRequests = runningRequests;
            RecentWorks = recentWorks;
        }
    }
}
