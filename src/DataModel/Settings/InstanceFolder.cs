namespace AxoClient.DataModel.Settings
{
    /// <summary>Ein Ordner in der Instanzliste: Name, eingeklappt oder nicht, und welche Instanzen darin liegen.</summary>
    public sealed class InstanceFolder
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public bool Collapsed { get; set; }
        public List<string> Instances { get; set; } = [];
    }
}
