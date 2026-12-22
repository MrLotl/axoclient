namespace AxoClient.Game.Contract
{
    public interface IGameVersionHelper
    {
        bool IsSafeVersion(string? version);

        (int Major, int Minor, int Patch)? Parse(string version);

        int Compare(string firstVersion, string secondVersion);

        int RequiredJava(string mcVersion);

        string NeoForgeVersionId(string minecraftVersion, string loaderVersion);
    }
}
