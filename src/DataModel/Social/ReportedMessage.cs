namespace AxoClient.DataModel.Social
{
    public sealed record ReportedMessage(bool FromTarget, string Text, long Created);
}
