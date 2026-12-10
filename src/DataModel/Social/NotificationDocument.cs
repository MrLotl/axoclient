using AxoClient.Common;

namespace AxoClient.DataModel.Social
{
    public sealed class NotificationDocument : IVersionedDocument
    {
        public int FormatVersion { get; set; } = 1;
        public List<NotificationItem> Local { get; set; } = [];

        public Dictionary<string, long> Processed { get; set; } = [];
    }
}
