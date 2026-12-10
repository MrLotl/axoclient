namespace AxoClient.Game.Contract
{
    public interface IGameVersionHelper
    {
        Task<bool> IsSafeVersion(string? version);

        Task<(int Major, int Minor, int Patch)?> Parse(string version);

        Task<int> Compare(string firstVersion, string secondVersion);

        Task<int> RequiredJava(string mcVersion);

        Task<string> NeoForgeVersionId(string minecraftVersion, string loaderVersion);
    }
}
