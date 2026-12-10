namespace AxoClient.DataModel.Settings
{
    public sealed class DefaultSettings
    {
        public int MemoryMb { get; set; } = 6144;

        public string Java { get; set; } = "auto";
    }
}
