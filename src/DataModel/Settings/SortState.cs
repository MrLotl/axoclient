namespace AxoClient.DataModel.Settings
{
    public sealed class SortState
    {
        public string Modpacks { get; set; } = "popular";
        public string AddMods { get; set; } = "popular";

        public string Instances { get; set; } = "recent";
    }
}
