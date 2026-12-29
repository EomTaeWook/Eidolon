using System.Globalization;
using Eidolon.App.Localization;
using Eidolon.Modeling;

namespace Eidolon.App.ViewModels
{
    public class ModelingVersionItem : ObservableObject
    {
        public ModelingVersionItem(ModelingResult result, StringHelper strings)
        {
            Result = result;
            Localize(strings);
        }

        public ModelingResult Result
        {
            get;
            private set;
        }

        public string RequestId
        {
            get
            {
                return Path.GetFileName(Result.DirectoryPath);
            }
        }

        public string Caption
        {
            get;
            private set;
        }

        public void Localize(StringHelper strings)
        {
            string summary = Result.Instructions.ReplaceLineEndings(" ").Trim();
            if (summary.Length == 0)
            {
                summary = strings.GetString("EidolonText870");
            }
            if (Result.IsPreview == true)
            {
                Caption = strings.Format("EidolonText869", summary);
            }
            else
            {
                string completedAt = Result.CompletedAtUtc.ToLocalTime().ToString("MM-dd HH:mm", CultureInfo.InvariantCulture);
                Caption = strings.Format("EidolonText868", Result.Revision, completedAt, summary);
            }
            Raise(nameof(Caption));
        }
    }
}
