namespace AxoClient.DataModel.Content
{
    public sealed record ModConfigDocument(string Path, string Format, string Text, string Version, DateTimeOffset Modified);
}
