using Eidolon.App.Localization;
using Eidolon.Core.Infrastructure;

namespace Eidolon.App.ViewModels
{
    public class CodexModelChoice : ObservableObject
    {
        private readonly string _displayName;
        private string _label;

        public CodexModelChoice(string model, string displayName, IReadOnlyList<CodexReasoningLevelInfo> reasoningLevels, StringHelper strings)
        {
            Model = model;
            _displayName = displayName;
            ReasoningLevels = reasoningLevels;
            Localize(strings);
        }

        public string Model { get; private set; }

        public IReadOnlyList<CodexReasoningLevelInfo> ReasoningLevels { get; private set; }

        public bool SupportsReasoningEffort(string effort)
        {
            if (string.IsNullOrEmpty(effort) == true)
            {
                return true;
            }
            if (ReasoningLevels.Count == 0)
            {
                return true;
            }
            return ReasoningLevels.Any(level => level.Effort == effort);
        }

        public string Label
        {
            get
            {
                return _label;
            }
            private set
            {
                Set(ref _label, value);
            }
        }

        public void Localize(StringHelper strings)
        {
            if (string.IsNullOrEmpty(Model) == true)
            {
                Label = strings.GetString("EidolonText551");
                return;
            }
            Label = _displayName;
            if (string.IsNullOrWhiteSpace(Label) == true)
            {
                Label = Model;
            }
        }
    }
}
