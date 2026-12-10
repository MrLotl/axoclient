namespace AxoClient.DataModel.Content
{
    public sealed class ModAdaptResult
    {
        public int Updated { get; set; }
        public List<string> Disabled { get; } = [];
        public int Failed { get; set; }
    }
}
