using AxoClient.DataModel.Instances;

namespace AxoClient.Instances.Contract
{
    public interface IKeybindConflicts
    {
        Task<IReadOnlyList<KeyConflict>> FindIn(string optionsText);

        Task<IReadOnlyList<KeyConflict>> Find(string instanceId);

        Task Resolve(string instanceId, IReadOnlyList<KeyChange> changes, CancellationToken cancellationToken);
    }
}
