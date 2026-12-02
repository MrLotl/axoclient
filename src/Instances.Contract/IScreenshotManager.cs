using AxoClient.DataModel.Instances;

namespace AxoClient.Instances.Contract
{
    public interface IScreenshotManager
    {
        IReadOnlyList<ScreenshotInfo> List(string instanceId);

        /// <summary>Screenshots aller Instanzen, die neuesten zuerst, jeweils mit Name und ID der Instanz.</summary>
        Task<IReadOnlyList<ScreenshotInfo>> All(CancellationToken cancellationToken);

        string? PathOf(string instanceId, string file);

        void Rename(string instanceId, string file, string newName);

        void Delete(string instanceId, string file);

        /// <summary>Kennung, unter der geschickte Screenshots wie eine Instanz erscheinen (kann keine echte Instanz-ID sein).</summary>
        string FriendsId { get; }

        /// <summary>Einen geschickten Screenshot ablegen; nur PNG oder JPEG.</summary>
        Task<ScreenshotInfo> SaveReceived(byte[] image, string fileName, ReceivedScreenshot meta, CancellationToken cancellationToken);
    }
}
