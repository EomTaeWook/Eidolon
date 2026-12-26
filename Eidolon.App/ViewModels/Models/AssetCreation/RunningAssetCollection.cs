namespace Eidolon.App.ViewModels
{
    public class RunningAssetCollection
    {
        public string Id { get; }
        public RunningWorkViewModel Work { get; }
        public int ShownFrame { get; set; }

        public RunningAssetCollection(string id, RunningWorkViewModel work)
        {
            Id = id;
            Work = work;
        }
    }
}
