namespace AxoClient.DataModel.Instances
{
    public sealed class SharedInstanceLink
    {
        public string PackId { get; set; } = "";

        public string Account { get; set; } = "";
        public bool Owner { get; set; }

        public int Revision { get; set; }

        public List<string> Items { get; set; } = [];

        public string? Fingerprint { get; set; }
    }
}
