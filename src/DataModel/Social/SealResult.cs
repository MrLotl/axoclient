namespace AxoClient.DataModel.Social
{
    /// <summary>Verschlüsselter Inhalt und die Spieler, die ihn nicht lesen können, weil sie noch keine Schlüssel haben.</summary>
    public sealed record SealResult(ChatEnvelope Envelope, IReadOnlyList<string> WithoutKeys);
}
