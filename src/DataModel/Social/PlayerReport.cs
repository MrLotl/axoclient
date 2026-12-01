namespace AxoClient.DataModel.Social
{
    /// <summary>Meldung eines Spielers (nur für Admins).</summary>
    public sealed record PlayerReport(string Id, InboxSender Reporter, InboxSender Target, string Kind, string? Text, List<ReportedMessage> Messages, long Created);
}
