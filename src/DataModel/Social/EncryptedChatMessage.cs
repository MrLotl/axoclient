using System.Text.Json;

namespace AxoClient.DataModel.Social
{
    public sealed record EncryptedChatMessage(long Id, string Sender, string Name, long Created, JsonElement? Envelope, string? Text);
}
