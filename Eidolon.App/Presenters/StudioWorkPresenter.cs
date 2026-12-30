using Avalonia.Threading;
using Dignus.DependencyInjection.Attributes;
using Dignus.Log;
using Eidolon.App.Localization;
using Eidolon.Core.Application;
using Eidolon.Core.Domain;

namespace Eidolon.App.Presenters
{
    [Injectable(Dignus.DependencyInjection.LifeScope.Singleton)]
    public class StudioWorkPresenter : IAsyncDisposable
    {
        private const int MaximumRecentWorks = 20;

        private readonly StudioWorkQueue _queue;
        private readonly StringHelper _strings;
        private readonly List<RunningWork> _runningWorks = new List<RunningWork>();
        private readonly List<FinishedWork> _recentWorks = new List<FinishedWork>();
        private IProgress<WorkProgress> _progress;
        private bool _closing;
        private CancellationTokenSource _scheduledDelay;
        private Func<CancellationToken, Task> _scheduledAction;
        private string _scheduledTitle;
        private bool _scheduledReady;
        private bool _scheduledExecuting;
        private WorkRequest _scheduledRequest;

        public bool HasScheduledWork
        {
            get
            {
                return _scheduledAction != null || _scheduledExecuting == true;
            }
        }

        public event Action Started;
        public event Action<WorkProgress> ProgressChanged;
        public event Action<StudioWorkState, Exception> Finished;
        public event Action QueueChanged;

        public bool IsIdle
        {
            get
            {
                return _queue.IsIdle;
            }
        }

        public string CurrentTitle
        {
            get
            {
                return _queue.CurrentTitle;
            }
        }

        public int RunningCount
        {
            get
            {
                return _runningWorks.Count;
            }
        }

        public WorkProgress LatestProgress
        {
            get
            {
                if (_runningWorks.Count == 0)
                {
                    return null;
                }
                return _runningWorks[0].LatestProgress;
            }
        }

        // 단독으로 실행하는 요청의 진행 통로다. 함께 실행하는 요청은 실행 콜백이 받은 진행 통로를 사용한다.
        public IProgress<WorkProgress> Progress
        {
            get
            {
                return _progress;
            }
        }

        public int ConcurrencyLimit
        {
            get
            {
                return _queue.ConcurrencyLimit;
            }
            set
            {
                _queue.ConcurrencyLimit = value;
            }
        }

        public StudioWorkPresenter(StudioWorkQueue queue, StringHelper strings)
        {
            _queue = queue;
            _strings = strings;
            _queue.Changed += OnQueueChanged;
        }

        public IReadOnlyList<WorkRequest> GetPendingRequests()
        {
            return _queue.GetPendingRequests();
        }

        public IReadOnlyList<WorkRequest> GetRunningRequests()
        {
            return _queue.GetRunningRequests();
        }

        // 조회하는 동안에도 작업자가 요청을 옮기므로 대기·실행 순서로 읽고 요청마다 가장 나중 상태 하나만 남긴다.
        public WorkSnapshot GetSnapshot()
        {
            IReadOnlyList<WorkRequest> pendingRequests = _queue.GetPendingRequests();
            IReadOnlyList<WorkRequest> startedRequests = _queue.GetRunningRequests();
            HashSet<string> startedIds = startedRequests.Select(request => request.Id).ToHashSet();
            HashSet<string> finishedIds = _recentWorks.Select(work => work.RequestId).ToHashSet();
            return new WorkSnapshot(pendingRequests.Where(request => startedIds.Contains(request.Id) == false).ToArray(), startedRequests.Where(request => finishedIds.Contains(request.Id) == false).ToArray(), _recentWorks.ToArray());
        }

        public WorkProgress GetProgress(string requestId)
        {
            RunningWork work = _runningWorks.FirstOrDefault(running => running.Request.Id == requestId);
            if (work == null)
            {
                return null;
            }
            return work.LatestProgress;
        }

        public WorkRequest Enqueue(string title, Func<CancellationToken, Task> action, Action discarded = null)
        {
            return Enqueue(title, false, (progress, token) => action(token), discarded);
        }

        public WorkRequest Enqueue(string title, bool isConcurrent, Func<IProgress<WorkProgress>, CancellationToken, Task> action, Action discarded = null)
        {
            if (_closing == true)
            {
                throw new ObjectDisposedException(nameof(StudioWorkPresenter));
            }
            WorkRequest request = null;
            request = _queue.Enqueue(title, isConcurrent, token => ExecuteQueuedAsync(() => RunAsync(request, action, token)), () =>
            {
                RecordDiscarded(() => request);
                discarded?.Invoke();
            });
            QueueChanged?.Invoke();
            LogHelper.Info(_strings.GetString("EidolonText247") + " " + title);
            return request;
        }

        public void ScheduleWhenIdle(string title, Func<CancellationToken, Task> action)
        {
            CancelScheduled();
            if (_closing == true)
            {
                return;
            }
            _scheduledTitle = title;
            _scheduledAction = action;
            _scheduledDelay = new CancellationTokenSource();
            _ = PrepareScheduledAsync(_scheduledDelay.Token);
            QueueChanged?.Invoke();
        }

        public void CancelScheduled()
        {
            _scheduledDelay?.Cancel();
            _scheduledDelay?.Dispose();
            _scheduledDelay = null;
            _scheduledAction = null;
            _scheduledTitle = null;
            _scheduledReady = false;
            QueueChanged?.Invoke();
        }

        private async Task PrepareScheduledAsync(CancellationToken token)
        {
            try
            {
                await Task.Delay(TimeSpan.FromMilliseconds(600), token);
                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    if (token.IsCancellationRequested == true)
                    {
                        return;
                    }
                    if (_closing == true)
                    {
                        return;
                    }
                    _scheduledReady = true;
                    EnqueueScheduled();
                });
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested == true)
            {
            }
        }

        private void EnqueueScheduled()
        {
            if (_scheduledReady == false)
            {
                return;
            }
            if (_queue.IsIdle == false)
            {
                return;
            }
            if (_closing == true)
            {
                return;
            }
            Func<CancellationToken, Task> action = _scheduledAction;
            string title = _scheduledTitle;
            _scheduledDelay?.Dispose();
            _scheduledDelay = null;
            _scheduledAction = null;
            _scheduledTitle = null;
            _scheduledReady = false;
            _scheduledExecuting = true;
            _scheduledRequest = Enqueue(title, action);
        }

        // 실행 직전에 취소된 요청은 작업자 스레드에서 폐기되므로 기록은 UI 스레드에서 남긴다.
        private void RecordDiscarded(Func<WorkRequest> getRequest)
        {
            if (Dispatcher.UIThread.CheckAccess() == true)
            {
                RecordFinished(getRequest(), StudioWorkState.Cancelled, null);
                return;
            }
            Dispatcher.UIThread.Post(() => RecordFinished(getRequest(), StudioWorkState.Cancelled, null));
        }

        private void RecordFinished(WorkRequest request, StudioWorkState state, Exception failure)
        {
            // Every request ends here, also one that was discarded or cancelled before its action started.
            if (request == _scheduledRequest)
            {
                _scheduledExecuting = false;
                _scheduledRequest = null;
                QueueChanged?.Invoke();
            }
            _recentWorks.Insert(0, new FinishedWork(request.Id, request.Title, state, failure));
            if (_recentWorks.Count > MaximumRecentWorks)
            {
                _recentWorks.RemoveAt(MaximumRecentWorks);
            }
        }

        public bool DiscardPending(string requestId)
        {
            if (_queue.DiscardPending(requestId) == false)
            {
                return false;
            }
            QueueChanged?.Invoke();
            return true;
        }

        public void ClearPending()
        {
            _queue.ClearPending();
            QueueChanged?.Invoke();
        }

        private void OnQueueChanged()
        {
            Dispatcher.UIThread.Post(() =>
            {
                if (_closing == true)
                {
                    return;
                }
                EnqueueScheduled();
                QueueChanged?.Invoke();
            });
        }

        private async Task ExecuteQueuedAsync(Func<Task> run)
        {
            Task work = await Dispatcher.UIThread.InvokeAsync<Task>(run);
            await work.ConfigureAwait(false);
        }

        private async Task RunAsync(WorkRequest request, Func<IProgress<WorkProgress>, CancellationToken, Task> action, CancellationToken token)
        {
            RunningWork work = new RunningWork(request);
            IProgress<WorkProgress> progress = new Progress<WorkProgress>(value =>
            {
                if (_closing == true)
                {
                    return;
                }
                if (_runningWorks.Contains(work) == false)
                {
                    return;
                }
                work.LatestProgress = value;
                ProgressChanged?.Invoke(value);
            });
            _runningWorks.Add(work);
            if (request.IsConcurrent == false)
            {
                _progress = progress;
            }
            StudioWorkState state = StudioWorkState.Succeeded;
            Exception failure = null;
            try
            {
                Started?.Invoke();
                token.ThrowIfCancellationRequested();
                await action(progress, token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested == true)
            {
                state = StudioWorkState.Cancelled;
            }
            catch (Exception error)
            {
                state = StudioWorkState.Failed;
                failure = error;
                LogHelper.Error(error);
            }
            finally
            {
                _runningWorks.Remove(work);
                if (request.IsConcurrent == false)
                {
                    _progress = null;
                }
                RecordFinished(request, state, failure);
                Finished?.Invoke(state, failure);
            }
        }

        public async ValueTask DisposeAsync()
        {
            _closing = true;
            CancelScheduled();
            _queue.Changed -= OnQueueChanged;
            await _queue.DisposeAsync();
        }
    }
}
