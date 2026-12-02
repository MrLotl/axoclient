namespace AxoClient.DataModel.Social
{
    /// <summary>Nächste mögliche Versionen nach der höchsten veröffentlichten.</summary>
    public sealed record ReleaseSuggestions(string Patch, string Minor, string Major);
}
