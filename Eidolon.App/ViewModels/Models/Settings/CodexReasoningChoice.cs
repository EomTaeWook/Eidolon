using Eidolon.App.Localization;

namespace Eidolon.App.ViewModels
{
    public class CodexReasoningChoice : ObservableObject
    {
        private string _label;

        public CodexReasoningChoice(string effort, string description, StringHelper strings)
        {
            Effort = effort;
            Description = description;
            Localize(strings);
        }

        public string Effort { get; private set; }

        public string Description { get; private set; }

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
            if (string.IsNullOrEmpty(Effort) == true)
            {
                Label = strings.GetString("EidolonText839");
                return;
            }
            Label = Effort;
        }
    }
}
