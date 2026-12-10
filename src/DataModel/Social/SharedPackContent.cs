using System.Text.Json;

namespace AxoClient.DataModel.Social
{
    public sealed record SharedPackContent(string Id, InboxSender Owner, string Name, int Revision, string? Note, string? Payload,
        JsonElement? Envelope, long Updated);
}
