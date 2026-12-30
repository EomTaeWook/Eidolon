namespace Eidolon.App.Services
{
    public class ApplicationUpdateRelease
    {
        internal ApplicationUpdateRelease(string version, Uri page, Uri asset, string digest, long size)
        {
            Version = version;
            ReleasePage = page;
            AssetUrl = asset;
            Sha256 = digest;
            Size = size;
        }

        public string Version { get; }
        public Uri ReleasePage { get; }
        internal Uri AssetUrl { get; }
        public string Sha256 { get; }
        public long Size { get; }
        public bool HasDigest
        {
            get
            {
                return Sha256 != null;
            }
        }
    }
}
