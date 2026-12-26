namespace Eidolon.Core.Application
{
    public class WorkRequest
    {
        private const int PendingState = 0;
        private const int StartedState = 1;
        private const int DiscardedState = 2;

        private readonly TaskCompletionSource<bool> _cancelRequested = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private Task _cancellation = Task.CompletedTask;
        private Action _discarded;
        private int _state = PendingState;

        public string Id { get; }
        public int Number { get; }
        public string Title { get; }
        public bool IsConcurrent { get; }

        public string NumberedTitle
        {
            get
            {
                return "#" + Number + " " + Title;
            }
        }

        internal Func<CancellationToken, Task> Execute { get; private set; }

        internal bool IsPending
        {
            get
            {
                return Volatile.Read(ref _state) == PendingState;
            }
        }

        internal WorkRequest(int number, string title, bool isConcurrent, Func<CancellationToken, Task> execute, Action discarded = null)
        {
            Id = Guid.NewGuid().ToString("N");
            Number = number;
            Title = title;
            IsConcurrent = isConcurrent;
            Execute = execute;
            _discarded = discarded;
        }

        internal bool TryStart()
        {
            return Interlocked.CompareExchange(ref _state, StartedState, PendingState) == PendingState;
        }

        internal bool DiscardPending()
        {
            if (Interlocked.CompareExchange(ref _state, DiscardedState, PendingState) != PendingState)
            {
                return false;
            }
            Discard();
            // 폐기한 요청은 큐에서 빠질 때까지 남으므로 두 콜백이 잡고 있는 입력 데이터를 바로 놓는다.
            Execute = null;
            _discarded = null;
            return true;
        }

        internal void Discard()
        {
            try
            {
                _discarded?.Invoke();
            }
            catch (Exception error)
            {
                Dignus.Log.LogHelper.Error(error);
            }
        }

        internal void StartCancellation(CancellationTokenSource lifetime)
        {
            _cancellation = WaitForCancellationAsync(lifetime);
        }

        public Task CancelAsync()
        {
            _cancelRequested.TrySetResult(true);
            return _cancellation;
        }

        internal async Task FinishAsync()
        {
            _cancelRequested.TrySetResult(false);
            await _cancellation.ConfigureAwait(false);
        }

        private async Task WaitForCancellationAsync(CancellationTokenSource lifetime)
        {
            if (await _cancelRequested.Task.ConfigureAwait(false) == true)
            {
                await lifetime.CancelAsync().ConfigureAwait(false);
            }
        }
    }
}
