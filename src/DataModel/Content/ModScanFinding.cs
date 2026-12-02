namespace AxoClient.DataModel.Content
{
    /// <summary>
    /// Ein Fund bei der Prüfung einer Mod-Datei. <c>Code</c> benennt das Merkmal (z. B. <c>webhook</c>), <c>Severe</c>: typisch
    /// für Schadsoftware, sonst nur ungewöhnlich. <c>Where</c>: Klasse bzw. Datei im Archiv, in der es gefunden wurde.
    /// </summary>
    public sealed record ModScanFinding(string Code, bool Severe, string Where);
}
