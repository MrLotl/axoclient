namespace AxoClient.DataModel.Content
{
    /// <summary>
    /// Eine Mod aus einem Mod-Bündel (Leistung oder Empfohlen). Nur Mods, die nicht auf dem Server liegen müssen: auf
    /// Modrinth steht für den Server „nicht nötig“ oder „optional“.
    /// </summary>
    /// <param name="Key">Fester Schlüssel, auch für die Texte in der Oberfläche.</param>
    /// <param name="Name">Name, falls Modrinth nicht erreichbar ist.</param>
    /// <param name="Group">Gruppe im Bündel, z. B. <c>core</c> oder <c>looks</c>.</param>
    /// <param name="Preselected">Beim Öffnen schon angehakt.</param>
    /// <param name="ProjectIds">Modrinth-Projekte, das erste mit passender Version wird genommen (z. B. Embeddium für Forge).</param>
    /// <param name="ModIds">Mod-Ids, an denen die Mod (oder ein gleichwertiger Ersatz) schon erkannt wird.</param>
    /// <param name="Conflicts">Mod-Ids, mit denen sie nicht zusammen läuft.</param>
    /// <param name="Requires">Schlüssel anderer Mods im selben Bündel, ohne die sie nicht läuft.</param>
    public sealed record BundleModDefinition(
        string Key,
        string Name,
        string Group,
        bool Preselected,
        IReadOnlyList<string> ProjectIds,
        IReadOnlyList<string> ModIds,
        IReadOnlyList<string> Conflicts,
        IReadOnlyList<string> Requires);
}
