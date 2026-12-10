namespace AxoClient.DataModel.Settings
{
    public sealed class InstanceFolder
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public bool Collapsed { get; set; }
        public List<string> Instances { get; set; } = [];
    }
}
