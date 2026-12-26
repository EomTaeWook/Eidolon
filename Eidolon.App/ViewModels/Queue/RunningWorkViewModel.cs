using Eidolon.Core.Application;

namespace Eidolon.App.ViewModels
{
    public class RunningWorkViewModel : ObservableObject
    {
        private readonly WorkRequest _request;
        private bool _isCancelling;

        public AsyncCommand CancelCommand { get; private set; }

        public string Title
        {
            get
            {
                return _request.NumberedTitle;
            }
        }

        public bool IsCancelling
        {
            get
            {
                return _isCancelling;
            }
            private set
            {
                Set(ref _isCancelling, value);
            }
        }

        public RunningWorkViewModel(WorkRequest request, Action<Exception> onError)
        {
            _request = request;
            CancelCommand = new AsyncCommand(CancelAsync, () => IsCancelling == false, onError);
        }

        internal Task CancelAsync()
        {
            IsCancelling = true;
            return _request.CancelAsync();
        }
    }
}
