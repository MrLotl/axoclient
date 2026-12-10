namespace AxoClient.DataModel.Settings
{
    public sealed class ViewState
    {
        public string Instances { get; set; } = "grid";

        public double InstancesSize { get; set; } = 0.5;

        public bool InstancesRecent { get; set; } = true;
        public string LocalServers { get; set; } = "list";
        public string Modpacks { get; set; } = "grid";

        public string Content { get; set; } = "grid";

        public double ContentGridSize { get; set; } = 0.5;

        public double ContentListSize { get; set; } = 0.5;
    }
}
