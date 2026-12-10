namespace AxoClient.DataModel.Game
{
    public sealed class AxoModEntry
    {
        public List<string> Minecraft { get; set; } = [];
        public List<LoaderType> Loaders { get; set; } = [];
        public string File { get; set; } = "";

        public string Level { get; set; } = "full";

        public string? Sha256 { get; set; }
    }
}
