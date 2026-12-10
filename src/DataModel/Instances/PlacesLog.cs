using AxoClient.Common;

namespace AxoClient.DataModel.Instances
{
    public sealed class PlacesLog : IVersionedDocument
    {
        public int FormatVersion { get; set; } = 1;
        public List<PlaceEntry> Places { get; set; } = [];
    }
}
