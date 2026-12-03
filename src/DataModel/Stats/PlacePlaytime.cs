namespace AxoClient.DataModel.Stats
{
    /// <summary>Ein Server oder eine Einzelspieler-Welt mit Spielzeit, über alle Instanzen.</summary>
    public sealed record PlacePlaytime(string Kind, string Id, string Name, string InstanceId, string InstanceName, long Seconds, DateTimeOffset? LastPlayed);
}
