namespace AxoClient.DataModel.Launch
{
    public sealed class CrashRule
    {
        public string Id { get; set; } = "";
        public List<string> Match { get; set; } = [];

        public List<string> In { get; set; } = [];
        public string Cause { get; set; } = "";
        public List<string> Actions { get; set; } = [];

        public string? FindMod { get; set; }
        public bool Server { get; set; }
    }
}
