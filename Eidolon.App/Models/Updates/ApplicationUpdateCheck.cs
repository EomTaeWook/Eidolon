namespace Eidolon.App.Services
{
    public class ApplicationUpdateCheck
    {
        internal ApplicationUpdateCheck(ApplicationUpdateRelease release, bool hasUpdate, ApplicationUpdateMessageCode installBlockedCode)
        {
            Release = release;
            HasUpdate = hasUpdate;
            InstallBlockedCode = installBlockedCode;
        }

        public ApplicationUpdateRelease Release { get; }
        public bool HasStableRelease
        {
            get
            {
                return Release != null;
            }
        }
        public bool HasUpdate { get; }
        public ApplicationUpdateMessageCode InstallBlockedCode { get; }
        public bool CanInstall
        {
            get
            {
                return HasUpdate == true && InstallBlockedCode == ApplicationUpdateMessageCode.None;
            }
        }
    }
}
