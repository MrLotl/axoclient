namespace AxoClient.DataModel.Social
{
    /// <summary>Neue Nachricht: aus dem Verlauf mit einem Freund (<c>Friend</c> = dessen UUID) oder aus der Gruppe (<c>Party</c>).</summary>
    public sealed record ChatEvent(string? Friend, string? Party, ChatMessage Message);
}
