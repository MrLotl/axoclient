namespace AxoClient.DataModel.Instances
{
    // Ein gesicherter Stand einer ganzen Instanz: Version, Loader, Mods, Configs und Spieleinstellungen, ohne Welten.
    public sealed record SnapshotInfo(
        string File,
        string Label,
        string? Reason,
        DateTimeOffset CreatedAt,
        long SizeBytes,
        string Minecraft,
        string Loader,
        int ModCount);
}
