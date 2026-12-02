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
    }
}
