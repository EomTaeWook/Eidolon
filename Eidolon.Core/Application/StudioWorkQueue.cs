using System.Collections.Immutable;
using Dignus.Collections;
using Dignus.Log;

namespace Eidolon.Core.Application
{
    public class StudioWorkQueue : IAsyncDisposable
    {
        private const int ClosingFlag = int.MinValue;

        private readonly SynchronizedArrayQueue<WorkRequest> _requests = new();
        private readonly SemaphoreSlim _signal = new(0);
        private readonly CancellationTokenSource _lifetime = new();
        private readonly TaskCompletionSource _enqueueDrained = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _disposed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly Task _worker;
        private ImmutableList<WorkRequest> _runningRequests = ImmutableList<WorkRequest>.Empty;
        private int _concurrencyLimit = 1;
        private int _enqueueState;
        private int _lastRequestNumber;

        public event Action Changed;

        public bool IsIdle
        {
            get
            {
                // 실행 목록 등록이 대기 해제보다 먼저이므로 대기 상태부터 읽어야 시작 중인 요청을 놓치지 않는다.
                if (_requests.Any(request => request.IsPending == true) == true)
                {
                    return false;
                }
                return Volatile.Read(ref _runningRequests).Count == 0;
            }
        }

        public string CurrentTitle
        {
            get
            {
                WorkRequest request = Volatile.Read(ref _runningRequests).FirstOrDefault();
                if (request == null)
                {
                    return string.Empty;
                }
                return request.Title;
            }
        }

        public int ConcurrencyLimit
        {
            get
            {
                return Volatile.Read(ref _concurrencyLimit);
            }
            set
            {
                ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
                Volatile.Write(ref _concurrencyLimit, value);
                _signal.Release();
            }
        }

        public StudioWorkQueue()
        {
            _worker = Task.Run(ProcessAsync);
        }

        public IReadOnlyList<WorkRequest> GetPendingRequests()
        {
            return _requests.Where(request => request.IsPending == true).ToArray();
        }

        public IReadOnlyList<WorkRequest> GetRunningRequests()
        {
            return Volatile.Read(ref _runningRequests);
        }

        public WorkRequest Enqueue(string title, bool isConcurrent, Func<CancellationToken, Task> execute, Action discarded = null)
        {
            ArgumentNullException.ThrowIfNull(execute);
            WorkRequest request = new(Interlocked.Increment(ref _lastRequestNumber), title, isConcurrent, execute, discarded);
            EnterEnqueue();
            try
            {
                _requests.Add(request);
                _signal.Release();
            }
            finally
            {
                if (Interlocked.Decrement(ref _enqueueState) == ClosingFlag)
                {
                    _enqueueDrained.TrySetResult();
                }
            }
            Changed?.Invoke();
            return request;
        }

        private void EnterEnqueue()
        {
            while (true)
            {
                int state = Volatile.Read(ref _enqueueState);
                if (state < 0)
                {
                    throw new ObjectDisposedException(nameof(StudioWorkQueue));
                }
                if (Interlocked.CompareExchange(ref _enqueueState, state + 1, state) == state)
                {
                    return;
                }
            }
        }

        public bool DiscardPending(string requestId)
        {
            WorkRequest request = _requests.FirstOrDefault(pending => pending.Id == requestId);
            if (request == null)
            {
                return false;
            }
            if (request.DiscardPending() == false)
            {
                return false;
            }
            _signal.Release();
            Changed?.Invoke();
            return true;
        }

        public void ClearPending()
        {
            foreach (WorkRequest request in _requests)
            {
                request.DiscardPending();
            }
            _signal.Release();
            Changed?.Invoke();
        }

        private async Task ProcessAsync()
        {
            List<Task> executions = new();
            try
            {
                while (true)
                {
                    await _signal.WaitAsync(_lifetime.Token).ConfigureAwait(false);
                    executions.RemoveAll(execution => execution.IsCompleted == true);
                    StartPendingRequests(executions);
                }
            }
            catch (OperationCanceledException) when (_lifetime.IsCancellationRequested == true)
            {
            }
            finally
            {
                await Task.WhenAll(executions).ConfigureAwait(false);
            }
        }

        private void StartPendingRequests(List<Task> executions)
        {
            // 대기열에서 꺼내는 곳은 이 작업자뿐이므로 확인한 맨 앞 요청이 꺼낼 때까지 바뀌지 않는다.
            while (_requests.Count > 0)
            {
                WorkRequest request = _requests.Peek();
                if (request.IsPending == true)
                {
                    if (CanStart(request) == false)
                    {
                        return;
                    }
                    ImmutableInterlocked.Update(ref _runningRequests, running => running.Add(request));
                    if (request.TryStart() == true)
                    {
                        executions.Add(ExecuteAsync(request));
                    }
                    else
                    {
                        ImmutableInterlocked.Update(ref _runningRequests, running => running.Remove(request));
                    }
                }
                _requests.Read();
            }
        }

        private bool CanStart(WorkRequest request)
        {
            ImmutableList<WorkRequest> running = Volatile.Read(ref _runningRequests);
            if (running.Count == 0)
            {
                return true;
            }
            if (request.IsConcurrent == false)
            {
                return false;
            }
            if (running.Any(item => item.IsConcurrent == false) == true)
            {
                return false;
            }
            return running.Count < ConcurrencyLimit;
        }

        private async Task ExecuteAsync(WorkRequest request)
        {
            using CancellationTokenSource requestLifetime = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
            request.StartCancellation(requestLifetime);
            try
            {
                Changed?.Invoke();
                requestLifetime.Token.ThrowIfCancellationRequested();
                await request.Execute(requestLifetime.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (requestLifetime.IsCancellationRequested == true)
            {
                request.Discard();
            }
            catch (Exception error)
            {
                LogHelper.Error(error);
            }
            finally
            {
                try
                {
                    await request.FinishAsync().ConfigureAwait(false);
                }
                catch (Exception error)
                {
                    LogHelper.Error(error);
                }
                ImmutableInterlocked.Update(ref _runningRequests, running => running.Remove(request));
                _signal.Release();
                Changed?.Invoke();
            }
        }

        public async ValueTask DisposeAsync()
        {
            int state = Interlocked.Or(ref _enqueueState, ClosingFlag);
            if (state < 0)
            {
                await _disposed.Task.ConfigureAwait(false);
                return;
            }
            try
            {
                if (state > 0)
                {
                    await _enqueueDrained.Task.ConfigureAwait(false);
                }
                ClearPending();
                try
                {
                    await _lifetime.CancelAsync().ConfigureAwait(false);
                }
                finally
                {
                    try
                    {
                        await _worker.ConfigureAwait(false);
                    }
                    finally
                    {
                        _signal.Dispose();
                        _lifetime.Dispose();
                    }
                }
                _disposed.TrySetResult();
            }
            catch (Exception error)
            {
                _disposed.TrySetException(error);
                throw;
            }
        }

    }
}
