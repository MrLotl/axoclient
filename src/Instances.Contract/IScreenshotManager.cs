using AxoClient.DataModel.Instances;

namespace AxoClient.Instances.Contract
{
    public interface IScreenshotManager
    {
        Task<IReadOnlyList<ScreenshotInfo>> List(string instanceId);

        Task<IReadOnlyList<ScreenshotInfo>> All(CancellationToken cancellationToken);

        string? PathOf(string instanceId, string file);

        Task Rename(string instanceId, string file, string newName);

        Task Delete(string instanceId, string file);

        string FriendsId { get; }

        Task<ScreenshotInfo> SaveReceived(byte[] image, string fileName, ReceivedScreenshot meta, CancellationToken cancellationToken);
    }
}
