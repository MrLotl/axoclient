namespace AxoClient.DataModel.Content
{
    /// <summary>
    /// Eine Mod aus dem Leistungspaket. Zusammengestellt nach den Modpacks, die auf Leistung getrimmt sind (Fabulously
    /// Optimized, Additive, Adrenaline, Sodium Plus, FPS): was dort fast überall drin ist, steht in der Basis.
    /// </summary>
    /// <param name="Key">Fester Schlüssel, auch für die Texte in der Oberfläche.</param>
    /// <param name="Name">Name, falls Modrinth nicht erreichbar ist.</param>
    /// <param name="Group"><c>core</c>, <c>extra</c> oder <c>shaders</c>.</param>
    /// <param name="ProjectIds">Modrinth-Projekte, das erste mit passender Version wird genommen (z. B. Embeddium für Forge).</param>
    /// <param name="ModIds">Mod-Ids, an denen die Mod (oder ein gleichwertiger Ersatz) schon erkannt wird.</param>
    /// <param name="Conflicts">Mod-Ids, mit denen sie nicht zusammen läuft.</param>
    /// <param name="Requires">Schlüssel anderer Paket-Mods, ohne die sie nicht läuft.</param>
    public sealed record PerformanceModDefinition(
        string Key,
        string Name,
        string Group,
        IReadOnlyList<string> ProjectIds,
        IReadOnlyList<string> ModIds,
        IReadOnlyList<string> Conflicts,
        IReadOnlyList<string> Requires);
}
