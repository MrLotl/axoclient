namespace AxoClient.DataModel.Social
{
    public sealed record PlayerReport(string Id, InboxSender Reporter, InboxSender Target, string Kind, string? Text, List<ReportedMessage> Messages, long Created);
}
