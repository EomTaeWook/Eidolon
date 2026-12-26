using Eidolon.Core.Application;
using Eidolon.Core.Domain;

namespace Eidolon.App.Presenters
{
    public class RunningWork
    {
        public WorkRequest Request { get; }
        public WorkProgress LatestProgress { get; set; }

        public RunningWork(WorkRequest request)
        {
            Request = request;
        }
    }
}
