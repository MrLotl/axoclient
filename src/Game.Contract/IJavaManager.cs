using AxoClient.DataModel.Game;

namespace AxoClient.Game.Contract
{
    public interface IJavaManager
    {
        Task<int> RequiredMajor(string versionId);

        Task<IReadOnlyList<JavaRuntime>> FindAll(CancellationToken cancellationToken = default);

        Task<int?> ReadMajor(string javawPath, CancellationToken cancellationToken = default);

        Task<bool> IsCompatible(int javaMajor, int required);
    }
}
