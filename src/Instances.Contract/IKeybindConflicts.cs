using AxoClient.DataModel.Instances;

namespace AxoClient.Instances.Contract
{
    public interface IKeybindConflicts
    {
        IReadOnlyList<KeyConflict> FindIn(string optionsText);

        IReadOnlyList<KeyConflict> Find(string instanceId);

        Task Resolve(string instanceId, IReadOnlyList<KeyChange> changes, CancellationToken cancellationToken);
    }
}
